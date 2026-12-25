#!/usr/bin/env python3
"""Run every probes/*.cs through C#/.NET, the Analyzer, Stage-0 and vib-self and record what each one does.

A verdict never fails the run; only a probe that did not run does. Build first with
`eng/conformance/run-conformance.sh features`.
"""

import argparse
import concurrent.futures
import os
import re
import signal
import subprocess
import sys
import tempfile
from pathlib import Path

REPO = Path(__file__).resolve().parents[2]
PROBES = Path(__file__).resolve().parent / "probes"
SCRIPT = REPO / "eng/conformance/run-conformance.sh"
TOOL = REPO / "eng/conformance/bin/Release/net11.0/vib-conformance.dll"
SELF = REPO / "src/vib-self/bin/Release/net11.0/vib-self.dll"
SRC = REPO / "src"
LEGS = ["stage0-O0-asan", "stage0-O3-asan", "self-O0-asan", "self-O3-asan"]
ENV = {**os.environ, "CONF_SKIP_BUILD": "1"}


def run(command, timeout, cwd=REPO):
    """(exit, stdout, stderr); exit is None on a timeout. The whole process group dies with the timeout."""
    process = subprocess.Popen(command, cwd=cwd, env=ENV, stdout=subprocess.PIPE, stderr=subprocess.PIPE,
                               start_new_session=True)
    try:
        out, err = process.communicate(timeout=timeout)
        code = process.returncode
    except subprocess.TimeoutExpired:
        os.killpg(process.pid, signal.SIGKILL)
        out, err = process.communicate()
        code = None
    return code, out.decode(errors="replace"), err.decode(errors="replace")


def crashed(code, text):
    return code is not None and (code < 0 or code >= 128 or "Unhandled exception" in text or "Stack overflow" in text)


def ids(text):
    """The diagnostic IDs in `ID@line:column message` or `error ID: message` text."""
    return sorted(set(re.findall(r"\b((?:VIB|CS)\d{3,4})(?=[@:])", text)))


def oracle_fields(output):
    start = output.rfind("\nvalidity: ")
    if start < 0:
        return None
    fields = {}
    for line in output[start + 1:].splitlines():
        key, separator, value = line.partition(": ")
        if separator:
            key = key.split(" (errors under")[0]
            fields[key] = f"{fields[key]}\n{value}" if key in fields else value
    needed = ("sdk-roslyn errors", "sdk-roslyn warnings", "analyzer", "stage0 check")
    return fields if all(k in fields for k in needed) else None


def verdict(code, text):
    """One compiler's cell from a `check` command."""
    if code is None:
        return "TIMEOUT"
    if code == 0:
        return "accept"
    found = ids(text)
    if code == 1 and found:
        return " ".join(found)
    return f"CRASH exit {code}"


def sanitizer_of(text):
    found = re.search(r"(AddressSanitizer|LeakSanitizer): ([a-zA-Z0-9\- ]+)", text)
    return f"{found.group(1)}: {found.group(2).strip()}" if found else ""


def self_natives(path, work):
    """vib-self's own -O0 and -O3 binaries, for a program the conformance tool does not execute."""
    runs = {}
    for level in ("-O0", "-O3"):
        leg = f"self{level}-asan"
        binary = work / leg
        code, out, err = run(["dotnet", str(SELF), "build", str(path), "--sysroot", str(SRC), level, "--asan",
                              "--cc", "clang-18", "-o", str(binary)], 180)
        if code != 0 or not binary.exists():
            runs[leg] = f"build failed (exit {code}): {(out + err)[:1500]}"
            continue
        code, out, err = run([str(binary)], 30, cwd=work)
        shown = "TIMEOUT" if code is None else f"exit={code} out=[{out[:600]}] err=[{err[:1500]}]"
        runs[leg] = shown.replace("\n", "|")
    return runs


def probe(path):
    result = {"name": path.stem, "ran": True, "messages": []}
    say = result["messages"].append
    code, out, err = run([str(SCRIPT), "run", str(path), "--exec", "--exec-accepted", "--profile", "soundness"], 600)
    fields = oracle_fields(out) if code == 0 else None
    import time
    began = time.monotonic()
    check_code, check_out, check_err = run(["dotnet", str(SELF), "check", str(path), "--sysroot", str(SRC)], 300)
    result["seconds"] = time.monotonic() - began
    result["self"] = verdict(check_code, check_out + check_err)
    runs = {}
    if fields is not None:
        errors = fields["sdk-roslyn errors"]
        result["csharp"] = "none" if errors == "none" else " ".join(ids(errors))
        analyzer = fields["analyzer"]
        result["analyzer"] = "CRASH" if " CRASH " in analyzer else "accept" if analyzer == "none" else " ".join(ids(analyzer))
        stage0 = fields["stage0 check"]
        result["stage0"] = "CRASH" if " CRASH " in stage0 else "accept" if stage0 == "OK" else " ".join(ids(stage0)) or "reject"
        say(f"C# errors: {errors}")
        say(f"C# warnings: {fields['sdk-roslyn warnings']}")
        say(f"Analyzer: {analyzer}")
        say(f"Stage-0: {stage0}")
        for key, value in fields.items():
            if key.endswith(" run"):
                runs[key[:-4]] = value
            elif key.split("-")[0] in ("managed", "stage0", "self", "DISAGREEMENT") and key != "self check" and key != "stage0 check":
                say(f"{key}: {value}")
    elif code is None or crashed(code, out + err):
        how = "timed out" if code is None else f"crashed (exit {code})"
        say(f"conformance tool {how}: {(out + err)[-3000:]}")
        result["csharp"] = result["analyzer"] = "tool " + how
        vib = REPO / "src/vib/bin/Release/net11.0/vib.dll"
        vib_code, vib_out, vib_err = run(["dotnet", str(vib), "check", str(path), "--sysroot", str(SRC)], 120)
        result["stage0"] = verdict(vib_code, vib_out + vib_err)
        say(f"Stage-0 (vib check): {(vib_out + vib_err)[:3000]}")
    else:
        result["ran"] = False
        result["csharp"] = result["analyzer"] = result["stage0"] = "DID NOT RUN"
        say(f"the conformance tool gave no result (exit {code}): {(out + err)[-3000:]}")
    say(f"vib-self (exit {check_code}):\n{(check_out + check_err).strip()[:4000]}")
    if result["self"] == "accept" and not any(leg.startswith("self-") for leg in runs):
        with tempfile.TemporaryDirectory() as work:
            runs.update(self_natives(path, Path(work)))
    for leg, value in runs.items():
        say(f"{leg} run: {value}")
    managed = runs.get("managed")
    natives = {leg: value for leg, value in runs.items() if leg != "managed"}
    outputs = [f".NET {managed}"] if managed else []
    if natives:
        different = {leg: value for leg, value in natives.items() if value != managed}
        if managed and not different:
            outputs.append(f"{len(natives)} native legs the same")
        else:
            outputs += [f"{leg} {value}" for leg, value in different.items()]
            if len(natives) > len(different):
                outputs.append(f"{len(natives) - len(different)} other legs the same")
    result["outputs"] = "; ".join(outputs) or "not run"
    reports = [f"{leg}: {sanitizer_of(value)}" for leg, value in natives.items() if sanitizer_of(value)]
    result["sanitizer"] = "; ".join(reports) or (f"clean ({len(natives)} legs)" if natives else "-")
    return result


def cell(text, limit=160):
    text = text.replace("\n", " ").replace("|", "¦")
    return text if len(text) <= limit else text[:limit] + "..."


def table(results):
    rows = ["| Probe | C# errors | Analyzer | Stage-0 | vib-self | Outputs | Sanitizer |", "|---|---|---|---|---|---|---|"]
    for r in results:
        rows.append("| " + " | ".join([r["name"], r["csharp"], r["analyzer"], r["stage0"], r["self"],
                                       f"{r.get('seconds', 0):.1f} s; " + cell(r["outputs"]), cell(r["sanitizer"])]) + " |")
    return "\n".join(rows) + "\n"


def main():
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument("--out", required=True)
    parser.add_argument("--jobs", type=int, default=2)
    args = parser.parse_args()
    missing = [str(p) for p in (TOOL, SELF) if not p.exists()]
    paths = sorted(PROBES.glob("*.cs"))
    if missing or not paths:
        sys.exit(f"nothing to run: missing {missing}, {len(paths)} probes")
    out = Path(args.out)
    out.mkdir(parents=True, exist_ok=True)

    def one(path):
        try:
            return probe(path)
        except Exception as error:  # a harness failure of one probe must not lose the others
            return {"name": path.stem, "ran": False, "csharp": "DID NOT RUN", "analyzer": "-", "stage0": "-",
                    "self": "-", "outputs": "-", "sanitizer": "-", "messages": [repr(error)]}

    results = []
    with concurrent.futures.ThreadPoolExecutor(args.jobs) as pool:
        for r in pool.map(one, paths):
            results.append(r)
            print(f"::group::{r['name']}: C# {r['csharp']} / {r['analyzer']} / {r['stage0']} / {r['self']}")
            print("\n".join(r["messages"]))
            print("::endgroup::", flush=True)

    summary = table(results)
    details = "".join(f"\n## {r['name']}\n\n```\n{(PROBES / (r['name'] + '.cs')).read_text()[:3000]}```\n\n```\n"
                      + "\n".join(r["messages"]) + "\n```\n" for r in results)
    (out / "report.md").write_text(summary + details)
    print(summary)
    if os.environ.get("GITHUB_STEP_SUMMARY"):
        with open(os.environ["GITHUB_STEP_SUMMARY"], "a") as file:
            file.write(summary)
    lost = [r["name"] for r in results if not r["ran"]]
    if lost:
        print(f"did not run: {', '.join(lost)}")
    return 1 if lost else 0


if __name__ == "__main__":
    sys.exit(main())
