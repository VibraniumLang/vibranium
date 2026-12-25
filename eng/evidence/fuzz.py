#!/usr/bin/env python3
"""Fuzz evidence: the job matrix, one job's result and the total (see eng/evidence/README.md).

  fuzz.py matrix            prints the GitHub job matrix for eng/evidence/fuzz-plan.txt
  fuzz.py job --out DIR     checks one finished job, writes DIR/job.json, prints Markdown, exits 1 unless clean
  fuzz.py total --dir DIR   adds up all jobs under DIR, prints Markdown, writes DIR/total.json, exits 1 unless a pass
"""
import argparse
import hashlib
import json
import os
import re
import sys
from collections import Counter
from pathlib import Path

sys.dont_write_bytecode = True
import common  # noqa: E402

PLAN = Path(__file__).with_name("fuzz-plan.txt")
PROFILES = ["default", "extended", "activation", "soundness"]
# mode: rounds of the four profiles, programs per job, programs the whole run must reach
MODES = {
    "trial": (1, {p: 300 for p in PROFILES}, 1_100),
    "full": (4, {"default": 7_500, "extended": 7_000, "activation": 7_000, "soundness": 6_000}, 100_000),
}
STATUS = {"new": "new", "known": "open", "known-cut": "cut", "regression": "fixed (regression)"}


def read_plan():
    plan = {}
    for line in PLAN.read_text().splitlines():
        line = line.strip()
        if line and not line.startswith("#"):
            key, _, value = line.partition("=")
            plan[key.strip()] = value.strip()
    if plan.get("mode") not in MODES or not plan.get("base_seed"):
        sys.exit("fuzz-plan.txt needs mode=trial|full and base_seed=<text>")
    return plan


def jobs():
    """Profiles alternate, so both halves of the job order hold the same mix of profiles."""
    plan = read_plan()
    rounds, counts, _ = MODES[plan["mode"]]
    out = []
    for r in range(rounds):
        for p in PROFILES:
            # Hashed because the generator mixes seed and index: neighbouring seeds share program seeds.
            digest = hashlib.sha256(f"{plan['base_seed']}/{p}/{r}".encode()).digest()
            seed = int.from_bytes(digest[:8], "big") >> 1
            # A string: the workflow would round a number of this size.
            out.append({"slot": f"{len(out) + 1:02d}", "profile": p, "seed": str(seed), "count": counts[p]})
    return out


def bucket_root(category):
    prefix, _, root = category.partition(":")
    return STATUS.get(prefix, prefix), root or "(no root)"


def check_job(job, summary):
    """Every reason why this job isn't clean."""
    problems = []
    if summary is None:
        return ["no readable summary.json: the run crashed or was stopped"]
    options = summary["options"]
    if (summary["seed"], options["Profile"], options["Count"]) != (job["seed"], job["profile"], job["count"]):
        problems.append("the run's seed, profile or count is not the planned one")
    missing = job["count"] - summary["programs"]
    if missing != job["generatorErrors"]:
        problems.append(f"{missing} of {job['count']} programs were not run ({job['generatorErrors']} generator errors explain a part): time limit or engine errors")
    if job["generatorErrors"] * 1000 > job["count"]:
        problems.append(f"{job['generatorErrors']} generator errors, more than 0.1 % of the programs")
    if job["engineErrors"]:
        problems.append(f"{job['engineErrors']} engine errors")
    if summary["executed"] == 0:
        problems.append("no program was executed")
    buckets = [b for b in summary["buckets"] if not b["category"].startswith("known-cut")]
    if buckets:
        problems.append(f"{len(buckets)} buckets")
    # The tool's own gate looks at buckets only; a disagreement whose reduction failed has a signature but no bucket.
    bare = [s for s in summary["signatures"] if s["minimized"] == 0]
    if bare:
        problems.append(f"{len(bare)} disagreement signatures without a bucket")
    if job["status"] != 0 and not problems:
        problems.append(f"run-conformance.sh exited {job['status']}")
    return problems


def load(path):
    try:
        return json.loads(path.read_text())
    except (OSError, ValueError):
        return None


def cmd_job(args):
    out = Path(args.out)
    job = {"slot": args.slot, "profile": args.profile, "seed": args.seed, "count": args.count, "status": args.status,
           "attempt": common.run_attempt()}
    log = (out / "run.log").read_text(errors="replace") if (out / "run.log").exists() else ""
    job["generatorErrors"] = len(re.findall(r"^\[[\d:]+\] generator error at index", log, re.M))
    job["engineErrors"] = len(re.findall(r"^\[[\d:]+\] (?:engine|reduce) error at index", log, re.M))
    job["commit"] = os.environ.get("GITHUB_SHA", "")
    problems = check_job(job, load(out / "summary.json"))
    job["problems"] = problems
    (out / "job.json").write_text(json.dumps(job, indent=2) + "\n")
    print(f"## Job {args.slot}: {args.profile}, seed {args.seed}, {args.count} programs\n")
    print("**Clean.**\n" if not problems else "**Not clean:** " + "; ".join(problems) + "\n")
    report = out / "report.md"
    if report.exists():
        print(report.read_text()[:900_000])
    return 1 if problems else 0


def cmd_total(args):
    root = Path(args.dir)
    folder_out = common.output_folder(args.out, root)
    plan = read_plan()
    planned = jobs()
    required = MODES[plan["mode"]][2]
    totals, validity, leads, uncovered = Counter(), Counter(), Counter(), None
    groups, problems, rows, commits = {}, [], [], set()
    attempts, skipped = {}, []
    # What each half of the job order saw at least once.
    seen = [{"catalog tags": set(), "anchor pairs": set(), "leads": set()} for _ in range(2)]
    for n, want in enumerate(planned):
        folder = root / f"fuzz-{want['slot']}"
        job, summary = load(folder / "job.json"), load(folder / "summary.json")
        name = f"job {want['slot']} ({want['profile']})"
        if job is None:
            problems.append(f"{name}: no result was uploaded")
            rows.append(f"| {want['slot']} | {want['profile']} | {want['seed']} | {want['count']} | – | – | – | – | no result |")
            continue
        if any(job[k] != want[k] for k in want):
            problems.append(f"{name}: not the planned job")
        commits.add(job["commit"])
        attempts[name] = job.get("attempt", "")
        found = check_job(job, summary)
        problems += [f"{name}: {p}" for p in found]
        if summary is None:
            rows.append(f"| {want['slot']} | {want['profile']} | {want['seed']} | {want['count']} | – | – | – | – | no summary |")
            continue
        for key in ("programs", "executed", "nonTerminatingSkipped", "nativeStackExhausted", "nativeSlowExcused"):
            totals[key] += summary[key]
        totals[f"programs in {want['profile']}"] += summary["programs"]
        validity.update(summary["validity"])
        for tag, v in summary["vibInvalidTags"].items():
            if v["acceptedByAll"]:
                leads[tag] += v["acceptedByAll"]
        missing_tags = set(summary["uncoveredCatalogTags"])
        uncovered = missing_tags if uncovered is None else uncovered & missing_tags
        half = 0 if n < len(planned) / 2 else 1
        seen[half]["catalog tags"].update(summary["tagCoverage"])
        seen[half]["anchor pairs"].update(summary["anchorPairs"])
        seen[half]["leads"].update(tag for tag, v in summary["vibInvalidTags"].items() if v["acceptedByAll"])
        skipped += [(want["slot"], want["seed"], want["profile"], s) for s in summary["nonTerminatingPrograms"]]
        entries = [(*bucket_root(b["category"]), b["signature"], " ".join(b["minTags"]), b["hits"]) for b in summary["buckets"]]
        entries += [("no bucket", "(reduction failed)", s["signature"], "", s["hits"]) for s in summary["signatures"] if s["minimized"] == 0]
        for status, rid, signature, tags, hits in entries:
            g = groups.setdefault((status, rid, signature, tags), {"hits": 0, "slots": [], "halves": set()})
            g["hits"] += hits
            g["slots"].append(want["slot"])
            g["halves"].add(half)
        rows.append(f"| {want['slot']} | {want['profile']} | {want['seed']} | {want['count']} | {summary['programs']} | {summary['executed']} | {summary['seconds'] / 60:.1f} | {len(summary['buckets'])} | {'clean' if not found else 'not clean'} |")
    if totals["programs"] < required:
        problems.append(f"only {totals['programs']} programs, {required} are required")
    if len(commits) > 1:
        problems.append("the jobs ran on different commits")
    problems += common.attempt_problems(attempts)
    not_compared = totals["nonTerminatingSkipped"] + totals["nativeStackExhausted"] + totals["nativeSlowExcused"]
    if plan["mode"] == "full" and not_compared * 100 > totals["executed"]:
        problems.append(f"{not_compared} programs were skipped or had a leg excused, more than 1 % of the {totals['executed']} executed")
    late = sorted(k for k, g in groups.items() if g["halves"] == {1})
    late_signatures = {k[2] for k in late} - {k[2] for k, g in groups.items() if 0 in g["halves"]}
    late_roots = {k[:2] for k in late} - {k[:2] for k, g in groups.items() if 0 in g["halves"]}

    full = plan["mode"] == "full"
    verdict = ("PASS" if full else "TRIAL CLEAN (not release evidence)") if not problems else ("FAIL" if full else "TRIAL NOT CLEAN")
    note = f", {len(leads)} leads to vet" if leads else ""
    print(f"# Fuzz evidence: {verdict}{note} (release commit {common.release_commit()})\n")
    print(f"Mode {plan['mode']}, base seed `{plan['base_seed']}`, run commit {', '.join(sorted(commits)) or 'unknown'}.\n")
    for p in problems:
        print(f"* {p}")
    print(f"\n* Programs: **{totals['programs']}** (required {required}; " + ", ".join(f"{p} {totals['programs in ' + p]}" for p in PROFILES) + ")")
    print(f"* Executed (accepted by every frontend): **{totals['executed']}**")
    print("* C# validity: " + ", ".join(f"{k} {v}" for k, v in sorted(validity.items())))
    print(f"* Comparison skipped or a leg excused: {totals['nonTerminatingSkipped']} non-terminating, {totals['nativeStackExhausted']} stack exhaustion, {totals['nativeSlowExcused']} slow native leg")
    print(f"* Buckets: **{len(groups)}** distinct (signature and tags)")
    if late:
        print(f"* Second half (jobs {planned[len(planned) // 2]['slot']} and later) against the first: **{len(late)} buckets the first half did not have**, {len(late_signatures)} of them with a new signature text and {len(late_roots)} new roots")
    else:
        print("* Second half against the first: **no bucket that the first half did not have**")
    for what in seen[0]:
        new = sorted(seen[1][what] - seen[0][what])
        print(f"* {what.capitalize()} first seen in the second half: {len(new)}" + "".join(f" `{item}`" for item in new[:20]))
    print("* Catalog tags no job generated: " + (", ".join(f"`{t}`" for t in sorted(uncovered or [])) or "none"))
    if leads:
        print("* Leads to vet, SPEC-invalid shapes that every frontend accepted: " + ", ".join(f"`{t}` {n}" for t, n in leads.most_common()))
    if groups:
        print("\n| Status | Root | Buckets | Hits |\n|---|---|---|---|")
        by_root = {}
        for (status, rid, _, _), g in groups.items():
            r = by_root.setdefault((status, rid), [0, 0])
            r[0] += 1
            r[1] += g["hits"]
        for (status, rid), (count, hits) in sorted(by_root.items()):
            print(f"| {status} | {rid} | {count} | {hits} |")
        print("\n| Status | Root | Signature | Jobs | Only in the second half |\n|---|---|---|---|---|")
        for key, g in sorted(groups.items())[:300]:
            signature = key[2].replace("|", "\\|")
            print(f"| {key[0]} | {key[1]} | {signature[:200]} | {', '.join(sorted(set(g['slots'])))} | {'yes' if g['halves'] == {1} else 'no'} |")
    if skipped:
        print(f"\nNon-terminating, stack-exhausted and slow programs (each job lists up to 200; {len(skipped)} listed):")
        print("\n| Job | Profile | Seed | Index | Reason |\n|---|---|---|---|---|")
        for slot, seed, profile, s in skipped[:400]:
            print(f"| {slot} | {profile} | {seed} | {s['index']} | {s['reason']} |")
    print("\n| Job | Profile | Seed | Planned | Programs | Executed | Minutes | Buckets | Result |\n|---|---|---|---|---|---|---|---|---|")
    print("\n".join(rows))
    (folder_out / "total.json").write_text(json.dumps({
        "verdict": verdict, "plan": plan, "commits": sorted(commits), "problems": problems, "totals": totals, "validity": validity,
        "newInSecondHalf": [list(k) for k in late], "leads": leads, "releaseCommit": common.release_commit(),
        "buckets": [{"status": k[0], "root": k[1], "signature": k[2], "tags": k[3], "hits": g["hits"], "jobs": sorted(set(g["slots"]))} for k, g in sorted(groups.items())],
    }, indent=2) + "\n")
    return 1 if problems else 0


def main():
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    sub = parser.add_subparsers(dest="command", required=True)
    sub.add_parser("matrix")
    job = sub.add_parser("job")
    job.add_argument("--out", required=True)
    job.add_argument("--slot", required=True)
    job.add_argument("--profile", required=True)
    job.add_argument("--seed", required=True)
    job.add_argument("--count", required=True, type=int)
    job.add_argument("--status", required=True, type=int)
    total = sub.add_parser("total")
    total.add_argument("--dir", required=True)
    total.add_argument("--out", default=".")
    args = parser.parse_args()
    if args.command == "matrix":
        print(json.dumps({"include": jobs()}))
        return 0
    return cmd_job(args) if args.command == "job" else cmd_total(args)


if __name__ == "__main__":
    sys.exit(main())
