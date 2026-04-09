#!/usr/bin/env python3
"""Repo audit script: scans source, looks for risky patterns, computes sizes, and runs build/tests."""
import json
import os
import re
import shutil
import subprocess
import sys
from pathlib import Path


ROOT = Path(__file__).resolve().parents[1]


def find_files(root, ext):
    return list(root.rglob(f"*{ext}"))


PATTERNS = {
    "process_start": re.compile(r"Process\.Start\(|System\.Diagnostics\.Process"),
    "dll_import": re.compile(r"DllImport\(|\[DllImport\("),
    "unsafe": re.compile(r"\bunsafe\b"),
    "task_run": re.compile(r"Task\.Run\(|Task\.Delay\(|ContinueWith\(|async void\b"),
    "httpclient_send": re.compile(r"HttpClient\.|SendAsync\(|PostAsync\(|GetAsync\("),
    "presence_telemetry": re.compile(r"PresenceTelemetry|PresenceTelemetryService|X-iFate-Shared-Secret|PresenceTelemetryShareWorldCoordinates"),
    "ipc": re.compile(r"GetIpcProvider|GetIpcSubscriber|EzIPC|Ipc"),
}


def scan_source():
    cs_files = find_files(ROOT, ".cs")
    csproj_files = find_files(ROOT, ".csproj")
    sln_files = find_files(ROOT, ".sln")

    pattern_matches = {k: [] for k in PATTERNS}
    totals = {"cs_files": len(cs_files), "csproj_files": len(csproj_files), "sln_files": len(sln_files)}

    total_lines = 0
    for f in cs_files:
        try:
            text = f.read_text(encoding='utf-8', errors='ignore')
        except Exception:
            continue
        total_lines += text.count("\n") + 1
        for name, rx in PATTERNS.items():
            for m in rx.finditer(text):
                # get line number
                lineno = text.count('\n', 0, m.start()) + 1
                pattern_matches[name].append({"file": str(f.relative_to(ROOT)), "line": lineno, "snippet": text[m.start():m.end()+80].splitlines()[0]})

    totals["total_lines"] = total_lines
    return totals, pattern_matches


def large_dirs(threshold_mb=10):
    findings = []
    for child in ROOT.iterdir():
        if child.is_dir():
            size = 0
            for p in child.rglob("*"):
                if p.is_file():
                    try:
                        size += p.stat().st_size
                    except Exception:
                        pass
            mb = size / (1024.0 * 1024.0)
            if mb >= threshold_mb:
                findings.append({"dir": str(child.relative_to(ROOT)), "size_mb": round(mb, 2)})
    return findings


def run_cmd(cmd, cwd=ROOT):
    try:
        proc = subprocess.run(cmd, cwd=cwd, shell=True, capture_output=True, text=True, timeout=300)
        return proc.returncode, proc.stdout + proc.stderr
    except Exception as e:
        return 1, str(e)


def run_build_and_tests():
    results = {}
    # build solution
    code, out = run_cmd("dotnet build iFate.sln -c Release")
    results['build'] = {'code': code, 'output': out}

    # run tests if present
    test_proj = ROOT / "Tests" / "iFate.Tests" / "iFate.Tests.csproj"
    if test_proj.exists():
        code, out = run_cmd(f"dotnet test {test_proj} -c Release --no-restore --verbosity minimal")
        results['tests'] = {'code': code, 'output': out}
    else:
        results['tests'] = {'code': 2, 'output': 'No test project found.'}

    return results


def main():
    print("Starting python audit...")
    totals, patterns = scan_source()
    print(json.dumps({"totals": totals}, indent=2))

    # print pattern summary
    for name, items in patterns.items():
        print(f"\nPattern '{name}': {len(items)} matches")
        for it in items[:5]:
            print(f"  {it['file']}:{it['line']} -> {it['snippet']}")

    # large directories
    big = large_dirs(threshold_mb=5)
    print(f"\nLarge directories (>=5 MB): {len(big)}")
    for b in big:
        print(f"  {b['dir']}: {b['size_mb']} MB")

    # run build and tests unless explicitly skipped
    bt = {'build': {'code': 0, 'output': 'skipped'}, 'tests': {'code': 0, 'output': 'skipped'}}
    if os.getenv('SKIP_DOTNET') != '1':
        print('\nRunning dotnet build and tests...')
        bt = run_build_and_tests()
    print('\nBuild output code:', bt['build']['code'])
    print(bt['build']['output'][:2000])
    print('\nTests output code:', bt['tests']['code'])
    print(bt['tests']['output'][:2000])

    summary = {
        'totals': totals,
        'pattern_counts': {k: len(v) for k, v in patterns.items()},
        'large_dirs': big,
        'build_tests': {k: v['code'] for k, v in bt.items()}
    }

    out_path = ROOT / 'artifacts' / 'python_audit_summary.json'
    out_path.parent.mkdir(parents=True, exist_ok=True)
    out_path.write_text(json.dumps(summary, indent=2))
    print(f"\nAudit summary written to: {out_path}")


if __name__ == '__main__':
    main()
