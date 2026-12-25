# Release evidence kit

Four workflows that collect the test evidence for a Vibranium release on GitHub's runners. They run on temporary
branches named `tmp/evidence-*` and are never merged. Every part checks first that the tree equals the release commit
outside the kit's own files (`check-tree.sh`), so a result counts for that commit.

| Part | Workflow | Runs on a push to | Settings |
|---|---|---|---|
| Fuzzing | `evidence-fuzz.yml` | `tmp/evidence-fuzz*` | `fuzz-plan.txt` |
| Seeded bugs | `evidence-seeded.yml` | `tmp/evidence-seeded*` | `seeded-plan.txt`, `mutations.py` |
| Views of temporaries | `evidence-temporaries.yml` | `tmp/evidence-temporaries*` | none |
| Invalid C# | `evidence-invalid.yml` | `tmp/evidence-invalid*` | `invalid-plan.txt` |

## Start a part on a commit

1. Make a branch at the release commit and put the kit on it: `eng/evidence/` and `.github/workflows/evidence-*.yml`.
2. Write the full hash of the release commit into `release-commit.txt`. It must already be on GitHub.
3. Set the part's plan file. `mode=trial` is a short run that proves only that the workflow works; `mode=full` is the
   evidence. Give every full run a new `base_seed`, so that it tests programs nobody has tuned for.
4. Commit, then push that commit to a branch of the part's name, for example
   `git push origin HEAD:refs/heads/tmp/evidence-fuzz-1`.

The four parts are independent and can run at the same time, but GitHub limits how many jobs an account runs at once,
so they then wait for each other. Pushing again to the same branch cancels its running jobs. **Never use GitHub's re-run
buttons**: every part saves each job's run attempt and fails on anything but the first, because a re-run could turn a
real failure into a pass. Push a new commit instead. Delete the branches when
the results are saved: artifacts expire, so download the `*-total` and `total-*` artifacts for the release record.

## Read a result

Each run ends in a job named Total. Its page starts with the verdict and the release commit, then lists every reason for
a failure. The other jobs' pages and artifacts hold the details. A part passes only when Total is green and says
**PASS**. `TRIAL` and `PARTIAL RUN` are never evidence. A missing, crashed, stopped, short or re-run job always makes the
part fail.

**Fuzzing** (16 jobs, 110,000 programs over four generator profiles). Pass:
* at least 100,000 programs;
* no bucket and no disagreement, except a bucket of an approved cut;
* at most 0.1 % generator errors in a job, and at most 1 % of the executed programs skipped or with a leg excused.

Total adds up programs, executed programs and buckets by status and root, lists the skipped and excused programs, and
says what the second half of the jobs found that the first half had not: buckets, catalog tags, anchor pairs and leads.
Both halves hold the same mix of profiles. "Leads to vet" are shapes that SPEC rejects and every compiler accepted; they
don't fail the run, but the verdict line counts them and someone must look at them.
To repeat one program: `run-conformance.sh replay --seed S --index I --exec --profile P`, with the values from the
bucket's `info.json`.

**Seeded bugs** (one job per bug in `mutations.py` and `fresh.py`, plus one for the clean tree). Each job plants one bug,
builds, and runs the four conformance steps of the normal CI gate with fresh seeds. It then replays its findings on the planted
tree, puts the sources back, removes every `bin` and `obj` folder, rebuilds, and replays them again. A bug is caught
only by a finding that:
* the clean tree's job does not have in any step (the same seeds);
* reproduces on the planted tree;
* gives no disagreement at all on the reverted, rebuilt tree, which built the same files as the clean tree's job.

A compiler crash counts only through the same replay. A timeout never counts. Pass:
* at least 90 % of the catalog bugs are caught;
* there are at least 20 fresh bugs; they are run and reported but their recall does not decide the verdict;
* every bug built files that differ from the clean job's, and every missed bug was run to the end;
* the four bugs that only corrupt or leak memory (B4, R2, D1, XD1) are each caught by an ASan or LSan finding, else
  the part fails as "sanitizers not proven on";
* `mutations.py` and `fresh.py` have the SHA-256 that `seeded-plan.txt` pins.

**The gate is not a recall estimate.** The catalog bugs (`mutations.py`) are ones the conformance tool was tuned on, the
U bugs included: the generator was widened after a rehearsal that showed which ones it missed. Their recall shows that
the tool still finds what it was taught. The fresh bugs (`fresh.py`) are written after the generator is frozen, without
reading it. Their recall is the only estimate for unknown bugs; the page prints it beside the gate and names the missed
ones. Whatever quotes these results, the release notes included, gives the fresh figure beside the catalog figure,
never the gate alone. `fresh.py` is empty so far, so a full run fails until it is written.

The page also gives the generator commit (the last change of `eng/conformance`), which every job records, and how many
bugs of each set were caught by a wrong verdict or output, by a sanitizer only, and by a crash only. A bug marked
narrow can be shown by few programs only. The reverted build is compared byte for byte with the clean job's; if a new
runner image ever breaks that equality, the result is a FAIL, never a PASS.

A bug's own job is green when its steps ran to the end, caught or not. Read the evidence column to see that each
finding is the planted bug. Never drop or change a bug because it was missed. When a compiler change breaks an edit,
`seed-bug.py verify` says so; repair it so that it plants the same bug, and write the new SHA-256 of the file
(`sha256sum eng/evidence/mutations.py eng/evidence/fresh.py`) into `seeded-plan.txt`. To add up saved results again:
`seed-bug.py total --dir RESULTS --out ELSEWHERE`; no Total writes into the folder it reads.

**Views of temporaries** (4 jobs, 700 small programs from `temporaries.py`). Each program has the verdict that SPEC 3.3
gives it, and goes through C#, the Analyzer, Stage-0 and self; accepted ones also run on .NET and natively at `-O0` and
`-O3` with ASan and LSan. Pass:
* every program is as expected, and a rejection is reported in the probe's own lines, not in a helper;
* in every job, a probe built by each compiler at `-O0` and `-O3` with `--asan` really has ASan in it
  (`ASAN_OPTIONS=help=1` lists its flags).

A failure of the kind `probe` means the program itself is wrong, not the compiler: C# rejects or accepts it
unexpectedly. `unsound` and `run` are the serious ones.

**Invalid C#** (16 jobs: eight seeds of 9,000 mutants, each on the managed `vib-self.dll` and on the native
`vib-stage2`). Pass:
* at least 50,000 **different** mutants on each compiler;
* no frontend accepts a C#-invalid mutant, crashes or times out;
* self gives the same verdict wherever it checked the same program: managed and native, mutants and valid base
  programs, and across the seeds;
* the tool's second check of one program per error ID gives the same verdicts (only another order of the same C# errors
  is excused);
* no accepted program shows a memory error, a leak, bad IR or a crash when built and run under ASan and LSan (every
  accept that is C#-valid is built too, a few per error ID);
* each job ran the compiler that was built for this run: the native jobs the `vib-stage2` of the bootstrap job.

The mutation tool can't split one campaign, so every seed is a campaign of its own on its own share of the base
programs: after the build, each job removes the other jobs' files from `samples`, `tests/Vibranium.Tests`, `src/vib-self`
and `eng/conformance/corpus`. `src/Vibranium.Std` is also the compilers' library, so every job keeps it, and its mutants
are the ones the seeds can repeat. Warning-only mutants on which self and Stage-0 differ are listed as leads to vet.

## How long it takes

Estimates for GitHub's `ubuntu-24.04` runners, not counting the wait for free runners:

| Part | Longest job | Based on |
|---|---|---|
| Fuzzing, full | about 45 min | measured CI rates; the extended profile's rate is assumed |
| Seeded bugs | 20 to 35 min per job; 75 jobs with 20 fresh bugs, 16 at once, about 3 hours in all (55 jobs now) | the CI times of the same four steps; the replays and the rebuild are assumed |
| Views of temporaries | 15 to 30 min | assumed 10 s for an accepted program |
| Invalid C#, full | 60 to 80 min, after 6 min for the bootstrap | a trial run's 3 to 6 mutants per second; the ASan builds are assumed |

## Limits of the tools that the scripts work around

* The conformance gate looks at buckets only. A disagreement whose reduction fails leaves no bucket, so `fuzz.py` also
  checks the signatures.
* Neighbouring conformance seeds share most of their program seeds, so the scripts derive every seed from a hash.
* The conformance tool has no build-only mode; the scripts use `features`, its cheapest mode.
