#!/usr/bin/env python3
"""Seeded-bug recall: plants one bug of mutations.py, runs the four conformance steps of the CI gate, and compares.

  seed-bug.py list                    prints the catalog
  seed-bug.py verify                  checks that every edit applies to this tree (exactly one match each)
  seed-bug.py matrix                  prints the GitHub job matrix for seeded-plan.txt, the clean tree first
  seed-bug.py plant ID                edits the working tree (ID clean: no edit)
  seed-bug.py run ID --out DIR        builds and runs the steps; for a bug, replays its findings on the planted tree and
                                      on the reverted, rebuilt tree; writes DIR/result.json; exits 1 unless all steps ended
  seed-bug.py total --dir DIR         compares every bug with the clean tree; writes to --out (default: here), never DIR;
                                      exits 1 unless a pass
"""
import argparse
import hashlib
import json
import os
import re
import shutil
import signal
import subprocess
import sys
from collections import Counter
from pathlib import Path

sys.dont_write_bytecode = True
import common  # noqa: E402
import fresh  # noqa: E402
import mutations  # noqa: E402

HERE = Path(__file__).resolve().parent
REPO = HERE.parent.parent
SCRIPT = REPO / "eng" / "conformance" / "run-conformance.sh"
FUZZ_STEPS = ["default", "activation", "soundness"]
STEPS = FUZZ_STEPS + ["matrix"]
# What the build puts into the compilers that the steps run.
BUILT = ["eng/conformance/bin/Release/net11.0/*.dll", "src/vib-self/bin/Release/net11.0/*.dll",
         "src/Vibranium.Core/Native/x86_64-linux-gnu/vib_rt.ll", "src/Vibranium.Std/Native/x86_64-linux-gnu/vib_std.ll"]
REQUIRED = 0.90
FRESH_MINIMUM = 20
# The gate is on the catalog. The fresh bugs are run the same way and only reported.
BUGS = [dict(b, set="catalog") for b in mutations.BUGS] + [dict(b, set="fresh") for b in fresh.BUGS]
PINNED = {"catalog_sha256": "mutations.py", "fresh_sha256": "fresh.py"}
# These bugs only corrupt or leak memory: each one caught by a sanitizer shows that ASan and LSan are really on.
SANITIZED = ["B4-stage0-vec-growth", "R2-runtime-reserve-short", "D1-stage0-overwrite-leak", "XD1-self-option-payload-leak"]
# A catch counts once, under the first of these that it has.
KINDS = {"output": "a wrong verdict or output", "sanitizer": "a sanitizer", "crash": "a crash"}
# Per step and kind: how many findings are replayed at most, and after how many that reproduce the replays stop.
ATTEMPTS, WANTED = 8, 3
CLEAN = "clean"


def digest(name):
    return hashlib.sha256((HERE / name).read_bytes()).hexdigest()


def read_plan():
    plan = {}
    for line in (HERE / "seeded-plan.txt").read_text().splitlines():
        line = line.strip()
        if line and not line.startswith("#"):
            key, _, value = line.partition("=")
            plan[key.strip()] = value.strip()
    if not plan.get("base_seed") or not plan.get("count", "").isdigit() or not plan.get("bugs") or not all(plan.get(k) for k in PINNED):
        sys.exit("seeded-plan.txt needs bugs, base_seed, count, catalog_sha256 and fresh_sha256")
    known = [b["id"] for b in BUGS]
    if len(set(known)) != len(known):
        sys.exit("two bugs have the same id")
    wanted = known if plan["bugs"] == "all" else [b.strip() for b in plan["bugs"].split(",") if b.strip()]
    unknown = [b for b in wanted if b not in known]
    if unknown:
        sys.exit("unknown bugs in seeded-plan.txt: " + ", ".join(unknown))
    return plan, wanted


def catalog_problems(plan):
    return [f"{name} is not the list that seeded-plan.txt pins (its SHA-256 is {digest(name)})"
            for key, name in PINNED.items() if plan[key] != digest(name)]


def find_bug(bug_id):
    for b in BUGS:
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
    for bug in BUGS:
        edited(bug)
    print(f"{len(BUGS)} bugs, {sum(len(b['edits']) for b in BUGS)} edits: every edit applies to this tree")


def cmd_matrix():
    plan, wanted = read_plan()
    for problem in catalog_problems(plan):
        sys.exit(problem)
    print(json.dumps({"id": [CLEAN] + wanted}))


def git(*args):
    return subprocess.run(["git", *args], cwd=REPO, check=True, capture_output=True, text=True).stdout


def cmd_plant(bug_id):
    if bug_id == CLEAN:
        print("clean tree: nothing is planted")
        return
    bug = find_bug(bug_id)
    for file, text in edited(bug).items():
        (REPO / file).write_bytes(text.encode("utf-8"))
    changed = git("diff", "--name-only").split()
    if sorted(changed) != sorted({e[0] for e in bug["edits"]}):
        sys.exit(f"{bug_id}: unexpected files changed: {changed}")
    print(f"planted {bug_id}: {bug['title']}")


def seed_for(plan, step):
    # Hashed because the generator mixes seed and index: neighbouring seeds share program seeds.
    digest = hashlib.sha256(f"{plan['base_seed']}/{step}".encode()).digest()
    return str(int.from_bytes(digest[:8], "big") >> 1)


def conformance(args, env, log, timeout=None):
    with open(log, "w") as out:
        process = subprocess.Popen([str(SCRIPT), *args], cwd=REPO, env={**os.environ, **env}, stdout=out,
                                   stderr=subprocess.STDOUT, start_new_session=True)
        try:
            return process.wait(timeout)
        except subprocess.TimeoutExpired:
            os.killpg(process.pid, signal.SIGKILL)
            process.wait()
            return -1


def binaries():
    return {p.relative_to(REPO).as_posix(): hashlib.sha256(p.read_bytes()).hexdigest() for pattern in BUILT for p in sorted(REPO.glob(pattern))}


def is_weak(key):
    """A finding that a slow machine alone can produce; it does not count as a detection."""
    return key.startswith("run-timeout") or key.startswith("frontend-crash | self | timeout")


def kind_of(key, seen=()):
    """seen: every disagreement of the same program. A verdict that differs only because a compiler crashed is a crash."""
    if any(s.startswith(("frontend-crash", "managed-crash")) and not is_weak(s) for s in [key, *seen]):
        return "crash"
    if key.startswith("native-build-failure") and re.search("panic|exception", key):
        return "crash"
    return "sanitizer" if key.startswith("sanitizer") else "output"


def identity(step, key):
    """What must be absent from the clean tree: the whole signature, or for the matrix the row."""
    return key.split(":")[0] if step == "matrix" else key


def fuzz_step(step, plan, out):
    folder = out / step
    folder.mkdir()
    env = {"CONF_SKIP_BUILD": "1", "CONF_FAIL_ON": "open", "CONF_PROFILE": step, "CONF_SEED": seed_for(plan, step),
           "CONF_COUNT": plan["count"], "CONF_OUT": str(folder)}
    status = conformance(["ci", "--minutes", "20"], env, folder / "run.log")
    result = {"exit": status, "finished": False, "findings": [], "signatures": []}
    try:
        summary = json.loads((folder / "summary.json").read_text())
    except (OSError, ValueError):
        return result
    log = (folder / "run.log").read_text(errors="replace")
    skipped = len(re.findall(r"^\[[\d:]+\] generator error at index", log, re.M))
    result["programs"] = summary["programs"]
    result["finished"] = status in (0, 1) and summary["programs"] + skipped == int(plan["count"]) and summary["executed"] > 0
    result["signatures"] = sorted({s["signature"] for s in summary["signatures"] + summary["buckets"]})
    categories = {}
    for b in summary["buckets"]:
        categories.setdefault(b["signature"], []).append(b["category"])
    # Signatures whose reduction failed have no bucket, and count too. The summary lists the most frequent first.
    for s in summary["signatures"]:
        found = categories.get(s["signature"], [])
        if not found or any(not c.startswith("known-cut") for c in found):
            result["findings"].append({"key": s["signature"], "first": s["firstProgram"], "kind": kind_of(s["signature"])})
    return result


def matrix_step(out, name="matrix"):
    folder = out / name
    folder.mkdir()
    status = conformance(["matrix"], {"CONF_SKIP_BUILD": "1", "CONF_FAIL_ON": "open"}, folder / "run.log")
    result = {"exit": status, "finished": False, "findings": [], "signatures": []}
    text = (folder / "run.log").read_text(errors="replace")
    rows = [line.split("\t") for line in text.splitlines() if "\tverdict=" in line]
    end = re.search(r"^matrix: (\d+) rows;", text, re.M)
    result["programs"] = len(rows)
    result["finished"] = status in (0, 1) and end is not None and int(end.group(1)) == len(rows) > 0
    for n, row in enumerate(rows):
        verdict = next(c for c in row if c.startswith("verdict="))[len("verdict="):]
        if verdict not in ("OK", "OK*"):
            seen = row[9].split(" ; ") if len(row) > 9 and row[9] else []
            kinds = {kind_of(s, seen) for s in seen} or {"output"}
            result["findings"].append({"key": f"row {n + 1} {row[0]}: {verdict} ({row[2]} {row[3]} {row[4]}, {row[5]})", "first": n,
                                       "kind": next(k for k in ("crash", "sanitizer", "output") if k in kinds)})
    result["signatures"] = sorted(identity("matrix", f["key"]) for f in result["findings"])
    return result


def replay(plan, step, finding, asan, log):
    """Every disagreement of the finding's program on the tree as it is built now, or None when the replay did not end."""
    args = ["replay", "--seed", seed_for(plan, step), "--index", str(finding["first"]), "--exec"] + (["--asan"] if asan else [])
    status = conformance(args + ["--profile", step], {"CONF_SKIP_BUILD": "1"}, log, timeout=600)
    report = log.read_text(errors="replace").rsplit("\nvalidity: ", 1)
    if status != 0 or len(report) != 2:
        return None
    return [line.removeprefix("DISAGREEMENT: ") for line in report[1].splitlines() if line.startswith("DISAGREEMENT: ")]


def replay_planted(plan, out, result):
    """Marks the findings that reproduce on the planted tree."""
    logs = out / "replay"
    logs.mkdir(exist_ok=True)
    number = 0
    for step in FUZZ_STEPS:
        tried, confirmed = Counter(), Counter()
        for f in result["steps"][step]["findings"]:
            kind = f["kind"]
            if is_weak(f["key"]) or tried[kind] >= ATTEMPTS or confirmed[kind] >= WANTED:
                continue
            tried[kind] += 1
            # The soundness profile always runs ASan. The others ran it on a few programs only, which changes the signature.
            for asan in [False] if step == "soundness" else [kind == "sanitizer", kind != "sanitizer"]:
                number += 1
                seen = replay(plan, step, f, asan, logs / f"planted-{number}.log")
                f["onSeeded"] = seen is not None and f["key"] in seen
                if f["onSeeded"]:
                    f["asan"], f["kind"] = asan, kind_of(f["key"], seen)
                    confirmed[kind] += 1
                    break
    rows = result["steps"]["matrix"]["findings"]
    if rows:
        again = matrix_step(out, "matrix-planted")
        keys = {f["key"] for f in again["findings"]} if again["finished"] else set()
        for f in rows:
            f["onSeeded"] = f["key"] in keys


def revert(bug, out):
    """Puts the clean sources back and builds them from nothing."""
    git("checkout", "--", *sorted({e[0] for e in bug["edits"]}))
    if git("status", "--porcelain", "--untracked-files=no").strip():
        sys.exit("the tree still has changes after the revert")
    for folder in ("src", "eng/conformance"):
        for path in [p for p in (REPO / folder).rglob("*") if p.name in ("bin", "obj") and p.is_dir()]:
            shutil.rmtree(path, ignore_errors=True)
    return conformance(["features"], {}, out / "rebuild.log") == 0


def replay_reverted(plan, out, result):
    """A finding that reproduced on the planted tree must be gone here."""
    number = 0
    for step in FUZZ_STEPS:
        for f in result["steps"][step]["findings"]:
            if f.get("onSeeded"):
                number += 1
                seen = replay(plan, step, f, f["asan"], out / "replay" / f"reverted-{number}.log")
                # Any disagreement of this program on the clean sources means that it proves nothing about the bug.
                f["onClean"] = None if seen is None else bool(seen)
    rows = [f for f in result["steps"]["matrix"]["findings"] if f.get("onSeeded")]
    if rows:
        again = matrix_step(out, "matrix-reverted")
        still = {identity("matrix", f["key"]) for f in again["findings"]}
        for f in rows:
            f["onClean"] = identity("matrix", f["key"]) in still if again["finished"] else None


def cmd_run(bug_id, out_dir):
    plan, _ = read_plan()
    # A shallow clone would name the checked-out commit instead of the generator's last change.
    if git("rev-parse", "--is-shallow-repository").strip() != "false":
        sys.exit("run needs the full history (checkout with fetch-depth: 0)")
    generator = git("log", "-1", "--format=%H", "HEAD", "--", "eng/conformance").strip()
    out = Path(out_dir).resolve()
    out.mkdir(parents=True, exist_ok=True)
    result = {"id": bug_id, "commit": os.environ.get("GITHUB_SHA", ""), "generator": generator, "attempt": common.run_attempt(), "baseSeed": plan["base_seed"],
              "count": plan["count"], "built": False, "replayed": False, "binaries": {}, "reverted": {}, "steps": {}}
    # `features` is the script's cheapest mode; it builds the compilers and the tool first.
    built = conformance(["features"], {}, out / "build.log")
    result["built"] = built == 0
    diff = git("diff", "-U1")

    def save():
        (out / "result.json").write_text(json.dumps(result, indent=2) + "\n")

    if result["built"]:
        result["binaries"] = binaries()
        for step in STEPS:
            print(f"step {step}", flush=True)
            result["steps"][step] = matrix_step(out) if step == "matrix" else fuzz_step(step, plan, out)
        save()
        if bug_id != CLEAN:
            print("replaying the findings on the planted tree", flush=True)
            replay_planted(plan, out, result)
            save()
            if any(f.get("onSeeded") for step in result["steps"].values() for f in step["findings"]):
                print("reverting, rebuilding and replaying on the clean sources", flush=True)
                if revert(find_bug(bug_id), out):
                    result["reverted"] = binaries()
                    replay_reverted(plan, out, result)
                    result["replayed"] = True
                else:
                    print((out / "rebuild.log").read_text(errors="replace")[-8000:])
            else:
                result["replayed"] = True
    else:
        print((out / "build.log").read_text(errors="replace")[-8000:])
    save()
    ok = result["built"] and all(result["steps"][s]["finished"] for s in STEPS)
    summary = [f"## {bug_id}\n"]
    if bug_id != CLEAN:
        bug = find_bug(bug_id)
        summary.append(f"{bug['layer']}: {bug['title']}\n\n```diff\n{diff}```\n")
    if not result["built"]:
        summary.append("**The tree does not build.**\n")
    for step, r in result["steps"].items():
        summary.append(f"* {step}: {'finished' if r['finished'] else '**not finished**'}, exit {r['exit']}, {len(r['findings'])} findings (not yet compared with the clean tree)")
        replayed = [f for f in r["findings"] if "onSeeded" in f]
        for f in (replayed or r["findings"])[:8]:
            notes = [f"reproduces on the planted tree: {f['onSeeded']}"] if "onSeeded" in f else []
            notes += [f"on the clean sources: {f['onClean']}"] if "onClean" in f else []
            summary.append(f"  * `{f['key'][:200]}` {'; '.join(notes)}")
    text = "\n".join(summary) + "\n"
    print(text)
    if os.environ.get("GITHUB_STEP_SUMMARY"):
        with open(os.environ["GITHUB_STEP_SUMMARY"], "a") as f:
            f.write(text)
    return 0 if ok else 1


def judge(result, clean, known):
    """The catches of one bug, the problems that make its result unusable, and notes."""
    if result is None:
        return [], ["no result"], []
    if not result["built"]:
        return [], ["does not build"], []
    broken, notes = [], [f"{s} did not finish" for s in STEPS if not result["steps"][s]["finished"]]
    if result["binaries"] == clean["binaries"]:
        broken.append("built the same files as the clean tree, so nothing was planted in them")
    fresh = [(s, f) for s in STEPS for f in result["steps"][s]["findings"] if identity(s, f["key"]) not in known[s]]
    strong = [(s, f) for s, f in fresh if not is_weak(f["key"])]
    confirmed = [(s, f) for s, f in strong if f.get("onSeeded") is True]
    if strong and not result["replayed"]:
        broken.append("the replays did not finish")
    if confirmed and result["reverted"] != clean["binaries"]:
        broken.append("the reverted tree did not build the clean tree's files, so its replays prove nothing")
    catches = [(s, f) for s, f in confirmed if f.get("onClean") is False]
    if not catches:
        if confirmed:
            notes.append("what reproduces on the planted tree does so on the clean sources too, or the replay there failed")
        elif strong:
            notes.append("no new finding reproduced on the planted tree")
        elif fresh:
            notes.append("only timeouts, check by hand")
    return ([] if broken else catches), broken, notes


def cmd_total(directory, out_dir="."):
    root = Path(directory)
    folder = common.output_folder(out_dir, root)
    plan, wanted = read_plan()
    problems = catalog_problems(plan)
    attempts = {}

    def load(bug_id):
        try:
            r = json.loads((root / f"seeded-{bug_id}" / "result.json").read_text())
        except (OSError, ValueError):
            return None
        attempts[bug_id] = r.get("attempt", "")
        return r if r["id"] == bug_id and r["baseSeed"] == plan["base_seed"] and r["count"] == plan["count"] else None

    clean = load(CLEAN)
    if (clean is None or not clean["built"] or not all(clean["steps"][s]["finished"] for s in STEPS)
            or not all(any(Path(name).match(pattern) for name in clean["binaries"]) for pattern in BUILT)):
        problems.append("the clean tree has no complete result, so nothing can be compared")
        clean = None
    # The control: every signature of the clean run, whichever step saw it.
    every = {k for s in FUZZ_STEPS for k in clean["steps"][s]["signatures"]} if clean else set()
    known = {s: every for s in FUZZ_STEPS}
    known["matrix"] = set(clean["steps"]["matrix"]["signatures"]) if clean else set()
    rows, caught_by, kinds_of, missed, commits = [], {}, {}, [], {clean["commit"]} if clean else set()
    generators = {clean.get("generator", "")} if clean else set()
    for bug_id in wanted:
        bug = find_bug(bug_id)
        r = load(bug_id)
        catches, broken, notes = judge(r, clean, known) if clean else ([], [], [])
        if r is not None:
            commits.add(r["commit"])
            generators.add(r.get("generator", ""))
        if broken or not catches and any("did not finish" in n or "only timeouts" in n for n in notes):
            problems.append(f"{bug_id}: " + ", ".join(broken + notes))
        kinds = [k for k in KINDS if any(f["kind"] == k for _, f in catches)]
        kinds_of[bug_id] = kinds
        if catches:
            caught_by[bug_id] = [s for s in STEPS if any(s == step for step, _ in catches)]
        else:
            missed.append(bug_id)
        evidence = next((f["key"] for k in kinds[:1] for _, f in catches if f["kind"] == k), "")
        shown = evidence.replace("|", "\\|")[:160]
        remarks = broken + notes + ([f"narrow: {bug['narrow']}".replace("|", "\\|")] if bug["narrow"] else [])
        rows.append(f"| {bug_id} | {bug['layer']} | {bug['set']} | {bug['title']} | {'caught' if catches else '**missed**'} "
                    f"| {', '.join(KINDS[k] for k in kinds)} | {', '.join(caught_by.get(bug_id, []))} | {shown} | {', '.join(remarks)} |")
    problems += common.attempt_problems(attempts)
    if len(commits) > 1:
        problems.append("the jobs ran on different commits")
    if clean and (len(generators) != 1 or "" in generators):
        problems.append("the jobs did not all record the same generator commit")
    sets = {name: [b for b in wanted if find_bug(b)["set"] == name] for name in ("catalog", "fresh")}
    hits = {name: [b for b in ids if b in caught_by] for name, ids in sets.items()}
    recall = {name: len(hits[name]) / len(ids) if ids else None for name, ids in sets.items()}
    full = len(wanted) == len(BUGS)
    if sets["catalog"] and recall["catalog"] < REQUIRED:
        problems.append(f"catalog recall {recall['catalog']:.1%} is under {REQUIRED:.0%}")
    if full and len(sets["fresh"]) < FRESH_MINIMUM:
        problems.append(f"only {len(sets['fresh'])} fresh bugs, {FRESH_MINIMUM} are required: the run would have no recall figure "
                        "for bugs the tool has not seen")
    unproven = [b for b in SANITIZED if (full or b in wanted) and "sanitizer" not in kinds_of.get(b, [])]
    if unproven:
        problems.append("sanitizers not proven on: " + ", ".join(unproven))
    if full:
        verdict = "FAIL" if problems else "PASS"
    else:
        verdict = "PARTIAL RUN (not release evidence)"
    share = {name: "none" if value is None else f"{value:.1%}" for name, value in recall.items()}
    reported = f"{share['fresh']} reported" if sets["fresh"] else "none"
    out = [f"# Seeded bugs: {verdict} (catalog {share['catalog']}, fresh {reported}) (release commit {common.release_commit()})\n",
           f"**Gate: {len(hits['catalog'])} of {len(sets['catalog'])} catalog bugs caught ({share['catalog']}), {REQUIRED:.0%} required. "
           "The conformance tool was tuned on these bugs, so this is a regression check of the tool, not a recall estimate.**\n",
           f"**Fresh bugs, written after the generator was frozen and never used to tune it: {len(hits['fresh'])} of {len(sets['fresh'])} "
           f"caught ({share['fresh']}). Reported, not gated; this is the only recall figure for bugs the tool has not seen.**\n"]
    for name, ids in sets.items():
        first = Counter(kinds_of[b][0] for b in ids if kinds_of.get(b))
        out.append(f"* {name.capitalize()} bugs caught " + ", ".join(f"by {words} {first[k]}" for k, words in KINDS.items())
                   + " (each once, under the first of these that caught it).")
    out.append(f"\nRun commit {', '.join(sorted(commits)) or 'unknown'}, generator commit {', '.join(sorted(generators - {''})) or 'unknown'}, "
               f"base seed `{plan['base_seed']}`, {plan['count']} programs per fuzz step, catalog SHA-256 `{digest('mutations.py')}`, "
               f"fresh SHA-256 `{digest('fresh.py')}`.\n")
    out += [f"* {p}" for p in problems]
    for name, ids in sets.items():
        if set(ids) & set(missed):
            out.append(f"* {name.capitalize()} bugs missed: " + ", ".join(b for b in ids if b in missed))
    if clean:
        baseline = [f"`{k}`" for k in sorted(every | known["matrix"])]
        out.append("* Clean tree: " + ("no finding in any step" if not baseline else "**has findings of its own**, which never count as a detection: " + "; ".join(baseline)))
        out += ["\n| Steps | Catalog | Fresh |\n|---|---|---|"]
        for n in range(1, len(STEPS) + 1):
            steps = STEPS[:n]
            counts = [f"{sum(any(s in caught_by[b] for s in steps) for b in hits[name])}/{len(sets[name])}" for name in sets]
            out.append(f"| {' + '.join(steps)} | {' | '.join(counts)} |")
        for s in STEPS:
            only = [", ".join(b for b in hits[name] if caught_by[b] == [s]) or "–" for name in sets]
            out.append(f"| only {s} | {' | '.join(only)} |")
    out += ["\nA detection is a finding that the clean run does not have, that reproduces on the planted tree and not on the reverted, "
            "rebuilt one. Read the evidence column to see that it is the planted bug.",
            "\n| Bug | Layer | Set | What is planted | Result | Caught by | Steps | Evidence | Notes |\n|---|---|---|---|---|---|---|---|---|", *rows]
    text = "\n".join(out) + "\n"
    print(text)
    (folder / "total.md").write_text(text)
    (folder / "total.json").write_text(json.dumps({
        "verdict": verdict, "releaseCommit": common.release_commit(), "catalogRecall": recall["catalog"], "freshRecall": recall["fresh"],
        "fresh": hits["fresh"], "freshMissed": [b for b in sets["fresh"] if b in missed], "caught": caught_by, "kinds": kinds_of,
        "missed": missed, "problems": problems, "plan": plan, "catalogSha256": digest("mutations.py"), "freshSha256": digest("fresh.py"),
        "generator": sorted(generators), "commits": sorted(commits)}, indent=2) + "\n")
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
    total = sub.add_parser("total")
    total.add_argument("--dir", required=True)
    total.add_argument("--out", default=".")
    args = parser.parse_args()
    if args.command == "list":
        for b in BUGS:
            print(f"{b['id']}\t{b['set']}\t{b['layer']}\t{b['title']}")
    elif args.command == "verify":
        cmd_verify()
    elif args.command == "matrix":
        cmd_matrix()
    elif args.command == "plant":
        cmd_plant(args.id)
    elif args.command == "run":
        return cmd_run(args.id, args.out)
    else:
        return cmd_total(args.dir, args.out)
    return 0


if __name__ == "__main__":
    sys.exit(main())
