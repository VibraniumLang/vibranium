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
so they then wait for each other. Pushing again to the same branch cancels its running jobs. Delete the branches when
the results are saved: artifacts expire, so download the `*-total` and `total-*` artifacts for the release record.

## Read a result

Each run ends in a job named Total. Its page starts with the verdict, then lists every reason for a failure. The other
jobs' pages and artifacts hold the details. A part passes only when Total is green and says **PASS**. `TRIAL` and
`PARTIAL RUN` are never evidence. A missing, crashed, stopped or short job always makes the part fail.

**Fuzzing** (16 jobs, 110,000 programs over four generator profiles). Pass:
* at least 100,000 programs;
* no bucket and no disagreement, except a bucket of an approved cut.

Total adds up programs, executed programs and buckets by status and root, and says whether the second half of the
jobs found a bucket the first half had not. Both halves hold the same mix of profiles. "Leads to vet" are shapes that
SPEC rejects and every compiler accepted; they don't fail the run, but someone must look at them.
To repeat one program: `run-conformance.sh replay --seed S --index I --exec --profile P`, with the values from the
bucket's `info.json`.

**Seeded bugs** (one job per bug in `mutations.py`, plus one for the clean tree). Each job plants one bug, builds, and
runs the four conformance steps of the normal CI gate with fresh seeds. A bug is caught when a step reports a bucket or
a matrix violation that the clean tree doesn't have. Pass:
* at least 90 % of the bugs are caught;
* every missed bug really was built and run to the end.

A bug's own job is green when its steps ran to the end, caught or not. Read the evidence column to see that each
finding is the planted bug. The list was fixed before the first run: never drop or change a bug because it was missed.
When a compiler change breaks an edit, `seed-bug.py verify` says so; repair it so that it plants the same bug.

**Views of temporaries** (4 jobs, 700 small programs from `temporaries.py`). Each program has the verdict that SPEC 3.3
gives it, and goes through C#, the Analyzer, Stage-0 and self; accepted ones also run on .NET and natively at `-O0` and
`-O3` with ASan and LSan. Pass:
* every program is as expected.

A failure of the kind `probe` means the program itself is wrong, not the compiler: C# rejects or accepts it
unexpectedly. `unsound` and `run` are the serious ones. Four programs that SPEC doesn't decide are listed apart; for
them the compilers must only agree and run cleanly.

**Invalid C#** (12 jobs: six seeds of 9,000 mutants, each on the managed `vib-self.dll` and on the native `vib-stage2`).
Pass:
* at least 50,000 mutants on each compiler;
* no frontend accepts a C#-invalid program, crashes or times out;
* both compilers give the same verdict on every program they both checked.

The mutation tool can't split one campaign, so the seeds overlap a little; Total shows how many different programs were
checked. Safety-relevant accepts are also built and run under ASan and LSan. A repro that no longer reproduces after
reduction is only listed, because it says nothing about a compiler.

## How long it takes

Estimates for GitHub's `ubuntu-24.04` runners, not counting the wait for free runners:

| Part | Longest job | Based on |
|---|---|---|
| Fuzzing, full | about 45 min | measured CI rates; the extended profile's rate is assumed |
| Seeded bugs | 10 to 15 min per job, 37 jobs, 16 at once | the CI times of the same four steps |
| Views of temporaries | 15 to 30 min | assumed 10 s for an accepted program |
| Invalid C#, full | about 60 min, after 6 min for the bootstrap | assumed 5 mutants per second |

## Limits of the tools that the scripts work around

* The conformance gate looks at buckets only. A disagreement whose reduction fails leaves no bucket, so `fuzz.py` also
  checks the signatures.
* Neighbouring conformance seeds share most of their program seeds, so the scripts derive every seed from a hash.
* The conformance tool has no build-only mode; the scripts use `features`, its cheapest mode.
