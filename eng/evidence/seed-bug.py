#!/usr/bin/env python3
"""Seeded-bug recall: plants one bug of mutations.py, runs the four conformance steps of the CI gate, and compares.

  seed-bug.py list                    prints the catalog
  seed-bug.py verify                  checks that every edit applies to this tree (exactly one match each)
  seed-bug.py matrix                  prints the GitHub job matrix for seeded-plan.txt, the clean tree first
  seed-bug.py plant ID                edits the working tree (ID clean: no edit)
  seed-bug.py run ID --out DIR        builds and runs the steps, writes DIR/result.json; exits 1 unless all steps ended
  seed-bug.py total --dir DIR         compares every bug with the clean tree; exits 1 when recall is under 90 %
"""
import argparse
import hashlib
import json
import os
import re
import subprocess
import sys
from pathlib import Path

sys.dont_write_bytecode = True
import mutations  # noqa: E402

HERE = Path(__file__).resolve().parent
REPO = HERE.parent.parent
SCRIPT = REPO / "eng" / "conformance" / "run-conformance.sh"
STEPS = ["default", "activation", "soundness", "matrix"]
REQUIRED = 0.90
CLEAN = "clean"


def read_plan():
    plan = {}
    for line in (HERE / "seeded-plan.txt").read_text().splitlines():
        line = line.strip()
        if line and not line.startswith("#"):
            key, _, value = line.partition("=")
            plan[key.strip()] = value.strip()
    if not plan.get("base_seed") or not plan.get("count", "").isdigit() or not plan.get("bugs"):
        sys.exit("seeded-plan.txt needs bugs, base_seed and count")
    known = [b["id"] for b in mutations.BUGS]
    if len(set(known)) != len(known):
        sys.exit("mutations.py has two bugs with the same id")
    wanted = known if plan["bugs"] == "all" else [b.strip() for b in plan["bugs"].split(",") if b.strip()]
    unknown = [b for b in wanted if b not in known]
    if unknown:
        sys.exit("unknown bugs in seeded-plan.txt: " + ", ".join(unknown))
    return plan, wanted


def find_bug(bug_id):
    for b in mutations.BUGS:
        if b["id"] == bug_id:
            return b
    sys.exit("unknown bug " + bug_id)


def edited(bug):
    """The new text of every file the bug edits; exits when an edit does not match exactly once."""
    texts = {}
    for file, old, new in bug["edits"]:
        text = texts.get(file)
        if text is None:
            text = (REPO / file).read_bytes().decode("utf-8")
        found = text.count(old)
        if found != 1 or old == new:
            sys.exit(f"{bug['id']}: an edit of {file} matches {found} times instead of once; the compiler source changed")
        texts[file] = text.replace(old, new)
    return texts


def cmd_verify():
    for bug in mutations.BUGS:
        edited(bug)
    print(f"{len(mutations.BUGS)} bugs, {sum(len(b['edits']) for b in mutations.BUGS)} edits: every edit applies to this tree")


def cmd_matrix():
    _, wanted = read_plan()
    print(json.dumps({"id": [CLEAN] + wanted}))


def cmd_plant(bug_id):
    if bug_id == CLEAN:
        print("clean tree: nothing is planted")
        return
    bug = find_bug(bug_id)
    for file, text in edited(bug).items():
        (REPO / file).write_bytes(text.encode("utf-8"))
    changed = subprocess.run(["git", "diff", "--name-only"], cwd=REPO, check=True, capture_output=True, text=True).stdout.split()
    if sorted(changed) != sorted({e[0] for e in bug["edits"]}):
        sys.exit(f"{bug_id}: unexpected files changed: {changed}")
    print(f"planted {bug_id}: {bug['title']}")


def seed_for(plan, step):
    # Hashed because the generator mixes seed and index: neighbouring seeds share program seeds.
    digest = hashlib.sha256(f"{plan['base_seed']}/{step}".encode()).digest()
    return str(int.from_bytes(digest[:8], "big") >> 1)


def conformance(args, env, log):
    with open(log, "w") as out:
        return subprocess.run([str(SCRIPT), *args], cwd=REPO, env={**os.environ, **env}, stdout=out, stderr=subprocess.STDOUT).returncode


def fuzz_step(step, plan, out):
    folder = out / step
    folder.mkdir()
    env = {"CONF_SKIP_BUILD": "1", "CONF_FAIL_ON": "open", "CONF_PROFILE": step, "CONF_SEED": seed_for(plan, step),
           "CONF_COUNT": plan["count"], "CONF_OUT": str(folder)}
    status = conformance(["ci", "--minutes", "20"], env, folder / "run.log")
    result = {"exit": status, "finished": False, "findings": []}
    try:
        summary = json.loads((folder / "summary.json").read_text())
    except (OSError, ValueError):
        return result
    log = (folder / "run.log").read_text(errors="replace")
    skipped = len(re.findall(r"^\[[\d:]+\] generator error at index", log, re.M))
    result["programs"] = summary["programs"]
    result["finished"] = status in (0, 1) and summary["programs"] + skipped == int(plan["count"]) and summary["executed"] > 0
    first = {s["signature"]: s["firstProgram"] for s in summary["signatures"]}
    for b in summary["buckets"]:
        if not b["category"].startswith("known-cut") and b["signature"] not in [f["key"] for f in result["findings"]]:
            result["findings"].append({"key": b["signature"], "first": first[b["signature"]]})
    return result


def matrix_step(out):
    folder = out / "matrix"
    folder.mkdir()
    status = conformance(["matrix"], {"CONF_SKIP_BUILD": "1", "CONF_FAIL_ON": "open"}, folder / "run.log")
    result = {"exit": status, "finished": False, "findings": []}
    text = (folder / "run.log").read_text(errors="replace")
    rows = [line.split("\t") for line in text.splitlines() if "\tverdict=" in line]
    end = re.search(r"^matrix: (\d+) rows;", text, re.M)
    result["programs"] = len(rows)
    result["finished"] = status in (0, 1) and end is not None and int(end.group(1)) == len(rows) > 0
    for n, row in enumerate(rows):
        verdict = next(c for c in row if c.startswith("verdict="))[len("verdict="):]
        if verdict not in ("OK", "OK*"):
            result["findings"].append({"key": f"row {n + 1} {row[0]}: {verdict} ({row[2]} {row[3]} {row[4]}, {row[5]})", "first": n})
    return result


def cmd_run(bug_id, out_dir):
    plan, _ = read_plan()
    out = Path(out_dir).resolve()
    out.mkdir(parents=True, exist_ok=True)
    result = {"id": bug_id, "commit": os.environ.get("GITHUB_SHA", ""), "baseSeed": plan["base_seed"], "count": plan["count"], "built": False, "steps": {}}
    # `features` is the script's cheapest mode; it builds the compilers and the tool first.
    built = conformance(["features"], {}, out / "build.log")
    result["built"] = built == 0
    if result["built"]:
        for step in STEPS:
            print(f"step {step}", flush=True)
            result["steps"][step] = matrix_step(out) if step == "matrix" else fuzz_step(step, plan, out)
    else:
        print((out / "build.log").read_text(errors="replace")[-8000:])
    (out / "result.json").write_text(json.dumps(result, indent=2) + "\n")
    ok = result["built"] and all(result["steps"][s]["finished"] for s in STEPS)
    summary = [f"## {bug_id}\n"]
    if bug_id != CLEAN:
        bug = find_bug(bug_id)
        summary.append(f"{bug['layer']}: {bug['title']}\n\n```diff")
        summary.append(subprocess.run(["git", "diff", "-U1"], cwd=REPO, check=True, capture_output=True, text=True).stdout + "```\n")
    if not result["built"]:
        summary.append("**The tree does not build.**\n")
    for step, r in result["steps"].items():
        summary.append(f"* {step}: {'finished' if r['finished'] else '**not finished**'}, exit {r['exit']}, {len(r['findings'])} findings (not yet compared with the clean tree)")
        summary += [f"  * `{f['key'][:200]}`" for f in r["findings"][:8]]
    text = "\n".join(summary) + "\n"
    print(text)
    if os.environ.get("GITHUB_STEP_SUMMARY"):
        with open(os.environ["GITHUB_STEP_SUMMARY"], "a") as f:
            f.write(text)
    return 0 if ok else 1


def is_weak(key):
    """A finding that a slow machine alone can produce; it does not count as a detection."""
    return key.startswith("run-timeout") or key.startswith("frontend-crash | self | timeout")


def cmd_total(directory):
    root = Path(directory)
    plan, wanted = read_plan()
    problems = []

    def load(bug_id):
        try:
            r = json.loads((root / f"seeded-{bug_id}" / "result.json").read_text())
        except (OSError, ValueError):
            return None
        return r if r["id"] == bug_id and r["baseSeed"] == plan["base_seed"] and r["count"] == plan["count"] else None

    clean = load(CLEAN)
    if clean is None or not clean["built"] or not all(clean["steps"][s]["finished"] for s in STEPS):
        problems.append("the clean tree has no complete result, so nothing can be compared")
        clean = None
    known = {s: {f["key"] for f in clean["steps"][s]["findings"]} for s in STEPS} if clean else {}
    rows, caught_by, missed, commits = [], {}, [], {clean["commit"]} if clean else set()
    for bug_id in wanted:
        bug = find_bug(bug_id)
        r = load(bug_id)
        hits, weak, notes = {}, [], []
        if r is None:
            notes.append("no result")
        elif not r["built"]:
            notes.append("does not build")
        elif clean:
            commits.add(r["commit"])
            for s in STEPS:
                step = r["steps"][s]
                if not step["finished"]:
                    notes.append(f"{s} did not finish")
                new = [f for f in step["findings"] if f["key"] not in known[s]]
                strong = [f for f in new if not is_weak(f["key"])]
                weak += [f for f in new if is_weak(f["key"])]
                if strong:
                    hits[s] = strong
        if hits:
            caught_by[bug_id] = list(hits)
        else:
            missed.append(bug_id)
            if weak:
                notes.append("only timeouts, check by hand")
        if notes and not hits:
            problems.append(f"{bug_id}: " + ", ".join(notes))
        evidence = next(iter(hits.values()))[0] if hits else None
        shown = evidence["key"].replace("|", "\\|")[:160] if evidence else ""
        rows.append(f"| {bug_id} | {bug['layer']} | {bug['title']} | {'caught' if hits else '**missed**'} | {', '.join(hits)} | {shown} | {', '.join(notes)} |")
    if len(commits) > 1:
        problems.append("the jobs ran on different commits")
    recall = len(caught_by) / len(wanted) if wanted else 0.0
    if recall < REQUIRED:
        problems.append(f"recall {recall:.1%} is under {REQUIRED:.0%}")
    full = len(wanted) == len(mutations.BUGS)
    if full:
        verdict = "FAIL" if problems else "PASS"
    else:
        verdict = "PARTIAL RUN (not release evidence)"
    digest = hashlib.sha256((HERE / "mutations.py").read_bytes()).hexdigest()
    out = [f"# Seeded-bug recall: {verdict}\n",
           f"**{len(caught_by)} of {len(wanted)} bugs caught ({recall:.1%}, required {REQUIRED:.0%}).** Commit {', '.join(sorted(commits)) or 'unknown'}, "
           f"base seed `{plan['base_seed']}`, {plan['count']} programs per fuzz step, catalog SHA-256 `{digest}`.\n"]
    out += [f"* {p}" for p in problems]
    if missed:
        out.append("* Missed: " + ", ".join(missed))
    if clean:
        baseline = [f"{s}: `{k}`" for s in STEPS for k in sorted(known[s])]
        out.append("* Clean tree: " + ("no finding in any step" if not baseline else "**has findings of its own**, which never count as a detection: " + "; ".join(baseline)))
        out += ["\n| Steps | Caught |\n|---|---|"]
        for n in range(1, len(STEPS) + 1):
            steps = STEPS[:n]
            out.append(f"| {' + '.join(steps)} | {sum(any(s in c for s in steps) for c in caught_by.values())}/{len(wanted)} |")
        for s in STEPS:
            only = [b for b, c in caught_by.items() if c == [s]]
            out.append(f"| only {s} | {', '.join(only) or '–'} |")
    out += ["\nA detection is a finding the clean tree does not have; read the evidence column to see that it is the planted bug.",
            "\n| Bug | Layer | What is planted | Result | Steps | Evidence | Notes |\n|---|---|---|---|---|---|---|", *rows]
    text = "\n".join(out) + "\n"
    print(text)
    (root / "total.md").write_text(text)
    (root / "total.json").write_text(json.dumps({"verdict": verdict, "recall": recall, "caught": caught_by, "missed": missed, "problems": problems, "plan": plan, "catalogSha256": digest, "commits": sorted(commits)}, indent=2) + "\n")
    return 1 if problems else 0


def main():
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    sub = parser.add_subparsers(dest="command", required=True)
    for name in ("list", "verify", "matrix"):
        sub.add_parser(name)
    sub.add_parser("plant").add_argument("id")
    run = sub.add_parser("run")
    run.add_argument("id")
    run.add_argument("--out", required=True)
    sub.add_parser("total").add_argument("--dir", required=True)
    args = parser.parse_args()
    if args.command == "list":
        for b in mutations.BUGS:
            print(f"{b['id']}\t{b['layer']}\t{b['title']}")
    elif args.command == "verify":
        cmd_verify()
    elif args.command == "matrix":
        cmd_matrix()
    elif args.command == "plant":
        cmd_plant(args.id)
    elif args.command == "run":
        return cmd_run(args.id, args.out)
    else:
        return cmd_total(args.dir)
    return 0


if __name__ == "__main__":
    sys.exit(main())
