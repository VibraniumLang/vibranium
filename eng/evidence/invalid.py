#!/usr/bin/env python3
"""Invalid-C# evidence: the mutation campaign split over seeds, on the managed and the native self compiler.

eng/mutation cannot split one campaign, so every job runs its own seed. Both compilers get the same seeds, which makes
their verdicts on every program comparable.

  invalid.py matrix             prints the GitHub job matrix for eng/evidence/invalid-plan.txt
  invalid.py job --dir DIR ...  checks one campaign (DIR/results), writes DIR/job.json, prints Markdown, exits 1 unless clean
  invalid.py total --dir DIR    adds up all jobs under DIR, prints Markdown, exits 1 unless a pass
"""
import argparse
import hashlib
import json
import os
import shutil
import sys
from collections import Counter
from pathlib import Path

PLAN = Path(__file__).with_name("invalid-plan.txt")
COMPILERS = ["managed", "native"]
# mode: seeds, mutants per job, bases per source group, mutants each compiler must reach
MODES = {"trial": (1, 300, 8, 300), "full": (6, 9_000, 400, 50_000)}


def read_plan():
    plan = {}
    for line in PLAN.read_text().splitlines():
        line = line.strip()
        if line and not line.startswith("#"):
            key, _, value = line.partition("=")
            plan[key.strip()] = value.strip()
    if plan.get("mode") not in MODES or not plan.get("base_seed"):
        sys.exit("invalid-plan.txt needs mode=trial|full and base_seed=<text>")
    return plan


def jobs():
    plan = read_plan()
    seeds, limit, bases, _ = MODES[plan["mode"]]
    out = []
    for n in range(seeds):
        digest = hashlib.sha256(f"{plan['base_seed']}/{n}".encode()).digest()
        seed = int.from_bytes(digest[:4], "big") >> 1
        out += [{"slot": f"{c}-{n + 1}", "compiler": c, "seed": seed, "limit": limit, "bases": bases} for c in COMPILERS]
    return out


def is_invalid(finding):
    """C#-invalid: a genuine error or an explicitly promoted warning (docs/MUTATION.md, section 1)."""
    return finding["ErrorKind"] != "blanket-warning"


def examine(folder, job):
    """The counts of one campaign, and every reason why it isn't clean."""
    results = folder / "results"
    try:
        findings = [json.loads(line) for line in (results / "findings.jsonl").read_text().splitlines()]
        statistics = json.loads((results / "statistics.json").read_text())
        settings = json.loads((results / "settings.json").read_text())
    except (OSError, ValueError):
        return None, [], ["no complete result: the campaign crashed or was stopped"]
    problems = []
    if settings["Seed"] != job["seed"] or settings["Limit"] != job["limit"]:
        problems.append("the campaign's seed or limit is not the planned one")
    if statistics["KeptMutants"] < job["limit"] or statistics["ElapsedSeconds"] <= 0:
        problems.append(f"only {statistics['KeptMutants']} of {job['limit']} mutants, or the campaign did not finish")
    counts = Counter()
    defects = Counter()
    for f in findings:
        verdicts = {"self": f["Self"]["Status"], "Stage-0": f["Stage0"]["Status"], "Analyzer": f["Analyzer"]["Status"]}
        invalid = is_invalid(f)
        counts["C#-invalid"] += invalid
        counts["warning-only"] += not invalid
        if not invalid and verdicts["self"] != verdicts["Stage-0"]:
            counts["warning-only, self and Stage-0 differ"] += 1
        if invalid and verdicts["self"] == "reject" and f["Cuts"]:
            counts["rejected, but the program also contains a cut"] += 1
        for frontend, status in verdicts.items():
            if status not in ("accept", "reject"):
                defects[(frontend, status, f["FirstCsId"], f["Severity"])] += 1
            elif status == "accept" and invalid:
                defects[(frontend, "accept", f["FirstCsId"], f["Severity"])] += 1
    counts["mutants"] = statistics["KeptMutants"]
    counts["bases"] = statistics["SeedsValid"]
    counts["repros that did not reproduce"] = statistics["ReproFailures"]
    if defects:
        problems.append(f"{sum(defects.values())} wrong verdicts under {len({k[2] for k in defects})} first keys")
    if statistics["BaseSelfFailures"]:
        problems.append(f"self crashed or timed out on {statistics['BaseSelfFailures']} valid base programs")
    # Exit 1 and 2 are explained by the findings; a repro that does not reproduce is a tool result, not a verdict.
    if job["status"] not in (0, 1, 2) or (job["status"] == 1 and not defects) or (job["status"] == 2 and not problems and not statistics["ReproFailures"]):
        problems.append(f"run-mutation.sh exited {job['status']} for a reason the results do not show")
    if job["asanStatus"] != 0 or not (results / "asan.jsonl").exists():
        problems.append("asan mode did not finish")
    return {"counts": counts, "defects": defects, "settings": settings, "statistics": statistics}, findings, problems


def native_evidence(folder):
    path = folder / "results" / "asan.jsonl"
    if not path.exists():
        return []
    return [json.loads(line) for line in path.read_text().splitlines() if line.strip()]


def is_p0(evidence):
    return evidence["Run"] in ("asan-error", "lsan-leak") or evidence["Run"].startswith("signal-") or evidence["Build"] in ("clang-rejected-ir", "self-build-crash")


def cmd_job(args):
    folder = Path(args.dir)
    job = {"slot": args.slot, "compiler": args.compiler, "seed": args.seed, "limit": args.limit, "status": args.status,
           "asanStatus": args.asan_status, "commit": os.environ.get("GITHUB_SHA", "")}
    data, findings, problems = examine(folder, job)
    job["problems"] = problems
    (folder / "job.json").write_text(json.dumps(job, indent=2) + "\n")
    print(f"## {args.slot}: seed {args.seed}, {args.limit} mutants\n")
    print("**Clean.**\n" if not problems else "**Not clean:** " + "; ".join(problems) + "\n")
    if data:
        report = folder / "results" / "report.md"
        if report.exists():
            print(report.read_text()[:300_000])
        # Only programs with a wrong verdict are kept; the seed regenerates the rest.
        wrong = {f["Path"] for f in findings if (f["Self"]["Status"] != "reject" or f["Stage0"]["Status"] != "reject" or f["Analyzer"]["Status"] != "reject") and is_invalid(f)}
        for path in (folder / "results" / "mutants").glob("*.cs"):
            if f"mutants/{path.name}" not in wrong:
                path.unlink()
        shutil.rmtree(folder / "results" / "bases", ignore_errors=True)
    return 1 if problems else 0


def cmd_total(args):
    root = Path(args.dir)
    plan = read_plan()
    required = MODES[plan["mode"]][3]
    problems, rows, commits, binaries = [], [], set(), {c: set() for c in COMPILERS}
    counts = {c: Counter() for c in COMPILERS}
    defects = {}
    programs = {c: {} for c in COMPILERS}
    evidence = []
    for want in jobs():
        folder = root / f"invalid-{want['slot']}"
        try:
            job = json.loads((folder / "job.json").read_text())
        except (OSError, ValueError):
            problems.append(f"{want['slot']}: no result was uploaded")
            rows.append(f"| {want['slot']} | {want['seed']} | {want['limit']} | – | – | no result |")
            continue
        if any(job[k] != want[k] for k in ("slot", "compiler", "seed", "limit")):
            problems.append(f"{want['slot']}: not the planned job")
        commits.add(job["commit"])
        data, findings, found = examine(folder, job)
        problems += [f"{want['slot']}: {p}" for p in found]
        if data is None:
            rows.append(f"| {want['slot']} | {want['seed']} | {want['limit']} | – | – | no complete result |")
            continue
        c = want["compiler"]
        counts[c].update(data["counts"])
        for key, n in data["defects"].items():
            defects.setdefault(key, Counter())[c] += n
        for f in findings:
            programs[c][(want["seed"], f["Hash"])] = f["Self"]["Status"]
        binaries[c].add(next(v for k, v in data["settings"]["DependencyHashes"].items() if k in ("self/vib-self.dll", "self/vib-stage2")))
        evidence += [(want["slot"], e) for e in native_evidence(folder)]
        rows.append(f"| {want['slot']} | {want['seed']} | {want['limit']} | {data['counts']['mutants']} | {data['statistics']['ElapsedSeconds'] / 60:.0f} | {'clean' if not found else 'not clean'} |")
    for c in COMPILERS:
        if counts[c]["mutants"] < required:
            problems.append(f"{c}: only {counts[c]['mutants']} mutants, {required} are required")
    if len(binaries["native"]) > 1:
        problems.append("the native jobs used different vib-stage2 binaries")
    if len(commits) > 1:
        problems.append("the jobs ran on different commits")
    both = programs["managed"].keys() & programs["native"].keys()
    differ = [k for k in both if programs["managed"][k] != programs["native"][k]]
    if differ:
        problems.append(f"managed and native self give different verdicts on {len(differ)} programs, e.g. {', '.join(h[:20] for _, h in sorted(differ)[:5])}")
    if not both:
        problems.append("no program ran on both self compilers")
    p0 = [(slot, e) for slot, e in evidence if is_p0(e)]
    full = plan["mode"] == "full"
    verdict = ("PASS" if full else "TRIAL CLEAN (not release evidence)") if not problems else ("FAIL" if full else "TRIAL NOT CLEAN")
    out = [f"# Invalid C#: {verdict}\n",
           f"Mode {plan['mode']}, base seed `{plan['base_seed']}`, commit {', '.join(sorted(commits)) or 'unknown'}.\n"]
    out += [f"* {p}" for p in problems]
    out += ["\n| | managed self | native self |\n|---|---|---|"]
    keys = ["mutants", "C#-invalid", "warning-only", "warning-only, self and Stage-0 differ", "rejected, but the program also contains a cut", "bases", "repros that did not reproduce"]
    out += [f"| {k} | {counts['managed'][k]} | {counts['native'][k]} |" for k in keys]
    unique = {c: len({h for _, h in programs[c]}) for c in COMPILERS}
    out.append(f"| different programs | {unique['managed']} | {unique['native']} |")
    out.append(f"| compiler SHA-256 | {', '.join(sorted(binaries['managed'])) or '–'} | {', '.join(sorted(binaries['native'])) or '–'} |")
    every = programs["managed"].keys() | programs["native"].keys()
    out.append(f"\nPrograms that both compilers checked: {len(both)} of {len(every)}, different verdicts: {len(differ)}.")
    if defects:
        out += ["\n| Frontend | Verdict on C#-invalid input | First key | Severity | managed runs | native runs |\n|---|---|---|---|---|---|"]
        out += [f"| {k[0]} | {k[1]} | {k[2]} | {k[3]} | {n['managed']} | {n['native']} |" for k, n in sorted(defects.items())]
    else:
        out.append("\nNo frontend accepted a C#-invalid program, crashed or timed out.")
    if evidence:
        out.append(f"\nAccepted programs built and run under ASan and LSan (safety-relevant keys): {len(evidence)}, **memory error, leak, bad IR or crash: {len(p0)}**.")
        out += ["\n| Job | First key | Program | Build | Run |\n|---|---|---|---|---|"]
        out += [f"| {slot} | {e['Id']} | {e['Path']} | {e['Build']} | {e['Run']} |" for slot, e in evidence[:200]]
    else:
        out.append("\nasan mode had nothing to build: no safety-relevant key was accepted.")
    out += ["\n| Job | Seed | Planned | Mutants | Minutes | Result |\n|---|---|---|---|---|---|", *rows]
    text = "\n".join(out) + "\n"
    print(text)
    (root / "total.md").write_text(text)
    return 1 if problems else 0


def main():
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    sub = parser.add_subparsers(dest="command", required=True)
    sub.add_parser("matrix")
    job = sub.add_parser("job")
    job.add_argument("--dir", required=True)
    job.add_argument("--slot", required=True)
    job.add_argument("--compiler", required=True, choices=COMPILERS)
    job.add_argument("--seed", required=True, type=int)
    job.add_argument("--limit", required=True, type=int)
    job.add_argument("--status", required=True, type=int)
    job.add_argument("--asan-status", required=True, type=int)
    sub.add_parser("total").add_argument("--dir", required=True)
    args = parser.parse_args()
    if args.command == "matrix":
        print(json.dumps({"include": jobs()}))
        return 0
    return cmd_job(args) if args.command == "job" else cmd_total(args)


if __name__ == "__main__":
    sys.exit(main())
