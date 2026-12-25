"""What every evidence part records and checks."""
import os
import sys
from pathlib import Path


def release_commit():
    return Path(__file__).with_name("release-commit.txt").read_text().strip()


def output_folder(out, read):
    """Where a Total writes: never into the results it reads, which may be the only saved copy."""
    folder, read = Path(out).resolve(), Path(read).resolve()
    if folder == read or read in folder.parents:
        sys.exit("--out must be a folder outside --dir")
    folder.mkdir(parents=True, exist_ok=True)
    return folder


def run_attempt():
    return os.environ.get("GITHUB_RUN_ATTEMPT", "")


def attempt_problems(recorded):
    """recorded maps each job to the run attempt it saved. Only a first attempt counts: a re-run could hide a failure."""
    wrong = sorted(f"{name} ({value or 'not recorded'})" for name, value in recorded.items() if value != "1")
    if run_attempt() != "1":
        wrong.append(f"the Total job ({run_attempt() or 'not recorded'})")
    if not wrong:
        return []
    return [f"run attempt is not 1 in {len(wrong)} jobs: {', '.join(wrong[:8])}. Push a new commit instead of re-running"]
