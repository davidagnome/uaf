#!/usr/bin/env python3
"""Report which reference designs are present, and fail loudly when asked to require them.

The corpus lives under gitignored `reference/`; most tests that use it return early when a
design is absent, so a green run on a bare checkout is not proof the real data was exercised.
This script makes the distinction visible: the default report is informational, while `--require`
turns a missing item into a non-zero exit.

Usage:
    python3 tools/corpus-report.py
    python3 tools/corpus-report.py --require
    python3 tools/corpus-report.py --root /path/to/checkout
"""

from __future__ import annotations

import argparse
import os
import sys
from pathlib import Path

ROOT = Path(__file__).resolve().parent.parent

# (display name, path relative to the checkout, kind)
CORPUS = [
    ("DefaultDesign (committed template)", "src/UAFWinEd/DefaultDesign.dsn", "design"),
    ("Modern template", "dotnet/src/UAFedit/DefaultDesign.dsn", "design"),
    ("SomethingWild", "reference/SomethingWild.dsn", "design"),
    ("Case", "reference/Case.dsn", "design"),
    ("Ambassador's Letter", "reference/Ambassador's_Letter", "design"),
    ("dc-default (5.28 data)", "reference/dc-default/data-files", "design"),
    ("ci-tier3 (LZW fixture)", "reference/ci-tier3", "design"),
    ("HEIRS (FRUA)", "reference/Unlimited Adventures -ENG/DESIGNS/UA/HEIRS.DSN", "frua"),
    ("TUTORIAL (FRUA)", "reference/Unlimited Adventures -ENG/DESIGNS/UA/TUTORIAL.DSN", "frua"),
    ("SL4-FATH (FRUA)", "reference/example_dsn/SL4-FATH.DSN", "frua"),
    ("RUNELORD (FRUA)", "reference/RUNELORD.DSN", "frua"),
]


def is_design(path: Path) -> bool:
    return (path / "Data" / "game.dat").is_file() or (path / "game.dat").is_file()


def describe(path: Path, kind: str) -> tuple[bool, str]:
    if not path.exists():
        return False, "missing"

    if kind == "design":
        if not is_design(path):
            return False, "no game.dat"
        data = path / "Data" if (path / "Data").is_dir() else path
        levels = len(list(data.glob("*.lvl")))
        return True, f"{levels} level file{'s' if levels != 1 else ''}"

    if not path.is_dir():
        return False, "not a directory"
    files = sum(1 for p in path.rglob("*") if p.is_file())
    return True, f"{files} files"


def main() -> int:
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--root", type=Path, default=ROOT,
                        help="checkout to inspect (default: the repository containing this script)")
    parser.add_argument("--require", action="store_true",
                        help="exit non-zero when any expected corpus item is missing")
    args = parser.parse_args()

    root = args.root.resolve()
    rows = []
    missing = []

    for name, relative, kind in CORPUS:
        path = root / relative
        present, detail = describe(path, kind)
        rows.append((name, kind, present, detail, relative))
        if not present:
            missing.append((name, relative))

    print(f"# Corpus coverage ({root})\n")
    print("| Corpus item | Kind | State | Detail |")
    print("|---|---|---|---|")
    for name, kind, present, detail, _ in rows:
        state = "present" if present else "**missing**"
        print(f"| {name} | {kind} | {state} | {detail} |")

    available = len(rows) - len(missing)
    print(f"\n**{available} of {len(rows)} corpus items are present.**")

    if missing:
        summary = "Missing: " + ", ".join(name for name, _ in missing)
        if os.environ.get("GITHUB_ACTIONS") == "true":
            print(f"::warning title=Reference corpus incomplete::{summary}")
        else:
            print(f"warning: {summary}", file=sys.stderr)

    if args.require and missing:
        return 1

    return 0


if __name__ == "__main__":
    raise SystemExit(main())
