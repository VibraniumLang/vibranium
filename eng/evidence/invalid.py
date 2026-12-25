#!/usr/bin/env python3
"""Invalid-C# evidence: the mutation campaign split over seeds, on the managed and the native self compiler.

eng/mutation cannot split one campaign, so every job runs its own seed on its own share of the base programs. Both
compilers get the same seeds and shares, which makes their verdicts on every program comparable.

  invalid.py matrix             prints the GitHub job matrix for eng/evidence/invalid-plan.txt
  invalid.py shard --index N --of M
                                in a GitHub job, after the build: removes the corpus files of the other jobs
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

sys.dont_write_bytecode = True
import common  # noqa: E402

HERE = Path(__file__).resolve().parent
REPO = HERE.parent.parent
PLAN = HERE / "invalid-plan.txt"
COMPILERS = ["managed", "native"]
BINARY = {"managed": "self/vib-self.dll", "native": "self/vib-stage2"}
FRONTENDS = ["Self", "Stage0", "Analyzer"]
# Corpus folders of eng/mutation that a job may thin out. src/Vibranium.Std is also the sysroot, so every job keeps it.
SPLIT = ["samples", "tests/Vibranium.Tests", "src/vib-self", "eng/conformance/corpus"]
# mode: seeds, mutants per job, bases per source group, different mutants each compiler must reach
MODES = {"trial": (2, 300, 8, 500), "full": (8, 9_000, 400, 50_000)}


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
        out += [{"slot": f"{c}-{n + 1}", "compiler": c, "seed": seed, "limit": limit, "bases": bases, "shard": n, "shards": seeds}
                for c in COMPILERS]
    return out


def shares(root, count):
    """Which job checks which corpus file: each folder is dealt out by size, so that the jobs hold about the same amount."""
    owner = {}
    for folder in SPLIT:
        files = [p for p in (root / folder).rglob("*.cs") if not {"bin", "obj"} & set(p.relative_to(root).parts)]
        load = [0] * count
        for size, name in sorted((-p.stat().st_size, p.relative_to(root).as_posix()) for p in files):
            share = load.index(min(load))
            load[share] -= size
            owner[name] = share
    return owner


def cmd_shard(args):
    if os.environ.get("GITHUB_ACTIONS") != "true":
        sys.exit("shard deletes corpus files from the checkout, so it runs only in a GitHub job")
    if not 0 <= args.index < args.of:
        sys.exit("--index must be under --of")
    owner = shares(REPO, args.of)
    others = [name for name, share in owner.items() if share != args.index]
    for name in others:
        (REPO / name).unlink()
    print(f"share {args.index + 1} of {args.of}: kept {len(owner) - len(others)} corpus files, removed {len(others)}")


def is_invalid(finding):
    """C#-invalid: a genuine error or an explicitly promoted warning (docs/MUTATION.md, section 1)."""
    return finding["ErrorKind"] != "blanket-warning"


def recheck(results, findings):
    """The tool checks one program per first CS ID again. Another verdict on the re-check fails the job; another order of
    the same C# errors does not. Returns the problems and how many repros only changed that order."""
    problems, reordered, checked = [], 0, set()
    for path in sorted((results / "repros").glob("*.json")):
        repro = json.loads(path.read_text())
        original = repro["Original"]
        checked.add(path.stem)
        # A repro of an accepted program may be reduced; then it is another program. The reducer keeps only self's
        # verdict, so Stage-0 and the Analyzer may answer differently, but they must still answer.
        same = hashlib.sha256(path.with_suffix(".cs").read_bytes()).hexdigest() == original["Hash"]
        before, after = ([e["Id"] for e in side["Errors"]] for side in (original, repro))
        keys = ["CS0649.zero-safe" if e["Id"] == "CS0649" and e["ZeroSafe"] else e["Id"] for e in repro["Errors"]]
        moved = []
        for name in FRONTENDS:
            then, now = original[name], repro[name]
            if same or name == "Self":
                holds = now["Status"] == then["Status"] and (not same or sorted(now["Ids"]) == sorted(then["Ids"]))
            else:
                holds = now["Status"] in ("accept", "reject")
            if not holds:
                moved.append(f"{name} {then['Status']} {then['Ids']} became {now['Status']} {now['Ids']}")
        if same and sorted(before) != sorted(after):
            moved.append(f"C# errors {before} became {after}")
        if moved:
            problems.append(f"{path.stem}: another verdict on the re-check: {', '.join(moved)}")
        elif keys[:1] != [path.stem] and path.stem in keys:
            reordered += 1
    missing = sorted({f["FirstCsId"] for f in findings} - checked)
    if missing:
        problems.append(f"{len(missing)} first keys have no repro: {', '.join(missing[:5])}")
    return problems, reordered


def examine(folder, job):
    """The counts of one campaign, and every reason why it isn't clean."""
    results = folder / "results"
    try:
        findings = [json.loads(line) for line in (results / "findings.jsonl").read_text().splitlines()]
        statistics = json.loads((results / "statistics.json").read_text())
        settings = json.loads((results / "settings.json").read_text())
        bases = [json.loads(line) for line in (results / "bases.jsonl").read_text().splitlines()]
    except (OSError, ValueError):
        return None, [], ["no complete result: the campaign crashed or was stopped"]
    problems = []
    if settings["Seed"] != job["seed"] or settings["Limit"] != job["limit"]:
        problems.append("the campaign's seed or limit is not the planned one")
    hashes = settings["DependencyHashes"]
    ran = BINARY[job["compiler"]]
    if not job.get("builtSha256") or hashes.get(ran) != job["builtSha256"] or any(k in hashes for k in BINARY.values() if k != ran):
        problems.append(f"the compiler that ran is not the {ran.removeprefix('self/')} built for this run")
    if statistics["KeptMutants"] < job["limit"] or statistics["ElapsedSeconds"] <= 0:
        problems.append(f"only {statistics['KeptMutants']} of {job['limit']} mutants, or the campaign did not finish")
    if not bases:
        problems.append("no valid base program was recorded")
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
    if defects:
        problems.append(f"{sum(defects.values())} wrong verdicts under {len({k[2] for k in defects})} first keys")
    if statistics["BaseSelfFailures"]:
        problems.append(f"self crashed or timed out on {statistics['BaseSelfFailures']} valid base programs")
    changed, reordered = recheck(results, findings)
    problems += changed
    counts["repros that did not reproduce"] = statistics["ReproFailures"]
    counts["of these, only another order of C# errors"] = reordered
    if statistics["ReproFailures"] > reordered:
        problems.append(f"{statistics['ReproFailures'] - reordered} repros did not reproduce for more than the order of the C# errors")
    # Exit 1 and 2 must be explained by the findings or the repros.
    if job["status"] not in (0, 1, 2) or (job["status"] == 1 and not defects) or (job["status"] == 2 and not problems and not reordered):
        problems.append(f"run-mutation.sh exited {job['status']} for a reason the results do not show")
    if job["asanStatus"] != 0 or not (results / "asan.jsonl").exists():
        problems.append("asan mode did not finish")
    return {"counts": counts, "defects": defects, "settings": settings, "statistics": statistics, "bases": bases}, findings, problems


def native_evidence(folder):
    path = folder / "results" / "asan.jsonl"
    if not path.exists():
        return []
    return [json.loads(line) for line in path.read_text().splitlines() if line.strip()]


def is_p0(evidence):
    return evidence["Run"] in ("asan-error", "lsan-leak") or evidence["Run"].startswith("signal-") or evidence["Build"] in ("clang-rejected-ir", "self-build-crash")


def cmd_job(args):
    folder = Path(args.dir)
    job = {"slot": args.slot, "compiler": args.compiler, "seed": args.seed, "limit": args.limit, "shard": args.shard,
           "status": args.status, "asanStatus": args.asan_status, "builtSha256": args.built_sha256,
           "attempt": common.run_attempt(), "commit": os.environ.get("GITHUB_SHA", "")}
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
    folder_out = common.output_folder(args.out, root)
    plan = read_plan()
    seeds, _, _, required = MODES[plan["mode"]]
    full = plan["mode"] == "full"
    stage2 = os.environ.get("STAGE2_SHA256", "")
    owner = shares(REPO, seeds)
    problems, rows, commits, binaries = [], [], set(), {c: set() for c in COMPILERS}
    counts = {c: Counter() for c in COMPILERS}
    defects, attempts, evidence = {}, {}, []
    programs = {c: set() for c in COMPILERS}
    verdicts, others, base_verdicts, job_bases, leads = {}, {}, {}, {}, set()
    for want in jobs():
        folder = root / f"invalid-{want['slot']}"
        try:
            job = json.loads((folder / "job.json").read_text())
        except (OSError, ValueError):
            problems.append(f"{want['slot']}: no result was uploaded")
            rows.append(f"| {want['slot']} | {want['seed']} | {want['limit']} | – | – | no result |")
            continue
        if any(job.get(k) != want[k] for k in ("slot", "compiler", "seed", "limit", "shard")):
            problems.append(f"{want['slot']}: not the planned job")
        commits.add(job["commit"])
        attempts[want["slot"]] = job.get("attempt", "")
        c = want["compiler"]
        data, findings, found = examine(folder, job)
        if c == "native" and (not stage2 or job.get("builtSha256") != stage2):
            found.append("the vib-stage2 of this job is not the one the bootstrap job built")
        if data is None:
            problems += [f"{want['slot']}: {p}" for p in found]
            rows.append(f"| {want['slot']} | {want['seed']} | {want['limit']} | – | – | no complete result |")
            continue
        foreign = sorted({b["Origin"].split("#")[0] for b in data["bases"]
                          if owner.get(b["Origin"].split("#")[0], want["shard"]) != want["shard"]})
        if foreign:
            found.append(f"used base programs of another job's share, such as {foreign[0]}")
        problems += [f"{want['slot']}: {p}" for p in found]
        counts[c].update(data["counts"])
        for key, n in data["defects"].items():
            defects.setdefault(key, Counter())[c] += n
        for f in findings:
            programs[c].add(f["Hash"])
            verdicts.setdefault(f["Hash"], set()).add(f["Self"]["Status"])
            for name in ("Stage0", "Analyzer"):
                others.setdefault((name, f["Hash"]), set()).add(f[name]["Status"])
            if not is_invalid(f) and f["Self"]["Status"] != f["Stage0"]["Status"]:
                leads.add((f["Hash"], f["FirstCsId"]))
        for b in data["bases"]:
            base_verdicts.setdefault(b["Hash"], set()).add(b["Self"])
        job_bases[(c, want["shard"])] = {b["Hash"] for b in data["bases"]}
        binaries[c].add(data["settings"]["DependencyHashes"].get(BINARY[c], "missing"))
        evidence += [(c, want["slot"], e) for e in native_evidence(folder)]
        rows.append(f"| {want['slot']} | {want['seed']} | {want['limit']} | {data['counts']['mutants']} | {data['statistics']['ElapsedSeconds'] / 60:.0f} | {'clean' if not found else 'not clean'} |")
    problems += common.attempt_problems(attempts)
    for c in COMPILERS:
        if len(programs[c]) < required:
            problems.append(f"{c}: only {len(programs[c])} different mutants, {required} are required")
    if len(binaries["native"]) > 1:
        problems.append("the native jobs used different vib-stage2 binaries")
    if len(commits) > 1:
        problems.append("the jobs ran on different commits")
    both = programs["managed"] & programs["native"]
    differ = sorted(h for h, v in verdicts.items() if len(v) > 1)
    if differ:
        problems.append(f"self gave different verdicts on {len(differ)} mutants, e.g. {', '.join(h[:20] for h in differ[:5])}")
    unsteady = sorted(k for k, v in others.items() if len(v) > 1)
    if unsteady:
        problems.append(f"Stage-0 or the Analyzer gave different verdicts on {len(unsteady)} mutants, e.g. {', '.join(f'{n} {h[:20]}' for n, h in unsteady[:5])}")
    if not both:
        problems.append("no mutant ran on both self compilers")
    base_differ = sorted(h for h, v in base_verdicts.items() if len(v) > 1)
    if base_differ:
        problems.append(f"self gave different verdicts on {len(base_differ)} valid base programs, e.g. {', '.join(h[:20] for h in base_differ[:5])}")
    for shard in range(seeds):
        managed, native = job_bases.get(("managed", shard)), job_bases.get(("native", shard))
        if managed is not None and native is not None and managed != native:
            problems.append(f"seed {shard + 1}: managed and native self checked different valid base programs ({len(managed ^ native)} apart)")
    p0 = [(slot, e) for _, slot, e in evidence if is_p0(e)]
    if p0:
        problems.append(f"{len(p0)} accepted programs showed a memory error, a leak, bad IR or a crash natively")
    built = {c: sum(e["Build"] == "built" for compiler, _, e in evidence if compiler == c) for c in COMPILERS}
    if full:
        problems += [f"{c}: asan mode built no program, so it shows nothing" for c in COMPILERS if not built[c]]
    verdict = ("PASS" if full else "TRIAL CLEAN (not release evidence)") if not problems else ("FAIL" if full else "TRIAL NOT CLEAN")
    note = f", {len(leads)} leads to vet" if leads else ""
    out = [f"# Invalid C#: {verdict}{note} (release commit {common.release_commit()})\n",
           f"Mode {plan['mode']}, base seed `{plan['base_seed']}`, run commit {', '.join(sorted(commits)) or 'unknown'}.\n"]
    out += [f"* {p}" for p in problems]
    out += ["\n| | managed self | native self |\n|---|---|---|"]
    keys = ["mutants", "C#-invalid", "warning-only", "warning-only, self and Stage-0 differ", "rejected, but the program also contains a cut",
            "bases", "repros that did not reproduce", "of these, only another order of C# errors"]
    out += [f"| {k} | {counts['managed'][k]} | {counts['native'][k]} |" for k in keys]
    out.append(f"| different mutants (required {required}) | {len(programs['managed'])} | {len(programs['native'])} |")
    out.append(f"| programs built and run under ASan and LSan | {built['managed']} | {built['native']} |")
    out.append(f"| compiler SHA-256 | {', '.join(sorted(binaries['managed'])) or '–'} | {', '.join(sorted(binaries['native'])) or '–'} |")
    every = programs["managed"] | programs["native"]
    out.append(f"\nDifferent mutants that both compilers checked: {len(both)} of {len(every)}, different verdicts: {len(differ)}.")
    out.append(f"Different valid base programs: {len(base_verdicts)}, different verdicts: {len(base_differ)}.")
    if leads:
        out.append("\nLeads to vet, warning-only (C#-valid) mutants on which self and Stage-0 differ: "
                   + ", ".join(f"{key} `{h[:20]}`" for h, key in sorted(leads)[:20]))
    if defects:
        out += ["\n| Frontend | Verdict on C#-invalid input | First key | Severity | managed runs | native runs |\n|---|---|---|---|---|---|"]
        out += [f"| {k[0]} | {k[1]} | {k[2]} | {k[3]} | {n['managed']} | {n['native']} |" for k, n in sorted(defects.items())]
    else:
        out.append("\nNo frontend accepted a C#-invalid mutant, crashed or timed out on one.")
    if evidence:
        out.append(f"\nAccepted programs built and run under ASan and LSan: {len(evidence)}, **memory error, leak, bad IR or crash: {len(p0)}**.")
        out += ["\n| Job | First key | Program | Build | Run |\n|---|---|---|---|---|"]
        shown = sorted(evidence, key=lambda item: not is_p0(item[2]))[:200]
        out += [f"| {slot} | {e['Id']} | {e['Path']} | {e['Build']} | {e['Run']} |" for _, slot, e in shown]
    else:
        out.append("\nasan mode had nothing to build: self accepted no mutant.")
    out += ["\n| Job | Seed | Planned | Mutants | Minutes | Result |\n|---|---|---|---|---|---|", *rows]
    text = "\n".join(out) + "\n"
    print(text)
    (folder_out / "total.md").write_text(text)
    return 1 if problems else 0


def main():
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    sub = parser.add_subparsers(dest="command", required=True)
    sub.add_parser("matrix")
    shard = sub.add_parser("shard")
    shard.add_argument("--index", required=True, type=int)
    shard.add_argument("--of", required=True, type=int)
    job = sub.add_parser("job")
    job.add_argument("--dir", required=True)
    job.add_argument("--slot", required=True)
    job.add_argument("--compiler", required=True, choices=COMPILERS)
    job.add_argument("--seed", required=True, type=int)
    job.add_argument("--limit", required=True, type=int)
    job.add_argument("--status", required=True, type=int)
    job.add_argument("--asan-status", required=True, type=int)
    job.add_argument("--shard", required=True, type=int)
    job.add_argument("--built-sha256", required=True)
    total = sub.add_parser("total")
    total.add_argument("--dir", required=True)
    total.add_argument("--out", default=".")
    args = parser.parse_args()
    if args.command == "matrix":
        print(json.dumps({"include": jobs()}))
        return 0
    if args.command == "shard":
        cmd_shard(args)
        return 0
    return cmd_job(args) if args.command == "job" else cmd_total(args)


if __name__ == "__main__":
    sys.exit(main())
