#!/usr/bin/env python3
"""Compare two screenshots for a visual regression review.

    python3 tools/compare-screenshots.py port.png reference.png [--out diff.png]

Both images must have the same dimensions. Exits non-zero when the mean absolute channel
difference exceeds --mean (default 0.02, i.e. 2% of full scale) or more than --changed (default
0.05) of pixels differ by more than --pixel-threshold (default 8). Those defaults are deliberately
loose: fonts, antialiasing and platform compositing differ before any product defect does. Tighten
them for a pair captured on the same machine from the same build.
"""

from __future__ import annotations

import argparse
import sys
from pathlib import Path


def load(path: Path):
    try:
        from PIL import Image
    except ImportError:
        print("Pillow is required (pip install pillow)", file=sys.stderr)
        raise SystemExit(2)
    return Image.open(path).convert("RGB")


def main() -> int:
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("port", type=Path)
    parser.add_argument("reference", type=Path)
    parser.add_argument("--out", type=Path, default=None, help="write a difference image")
    parser.add_argument("--mean", type=float, default=0.02,
                        help="maximum mean absolute channel difference, 0-1")
    parser.add_argument("--changed", type=float, default=0.05,
                        help="maximum fraction of pixels that differ visibly")
    parser.add_argument("--pixel-threshold", type=int, default=8,
                        help="per-channel difference counted as a changed pixel")
    args = parser.parse_args()

    a = load(args.port)
    b = load(args.reference)
    if a.size != b.size:
        print(f"size mismatch: {a.size} against {b.size}", file=sys.stderr)
        return 2

    from PIL import ImageChops

    diff = ImageChops.difference(a, b)
    raw = diff.tobytes()
    mean = sum(raw) / (len(raw) * 255)

    changed = sum(1 for i in range(0, len(raw), 3)
                  if max(raw[i], raw[i + 1], raw[i + 2]) > args.pixel_threshold)
    ratio = changed / (len(raw) / 3)

    print(f"{args.port.name} vs {args.reference.name}: {a.size[0]}x{a.size[1]}, "
          f"mean difference {mean:.4%}, changed pixels {ratio:.2%}")

    if args.out is not None:
        diff.save(args.out)
        print(f"difference image: {args.out}")

    if mean > args.mean or ratio > args.changed:
        print(f"FAIL: mean {mean:.4%} > {args.mean:.2%} or changed {ratio:.2%} > "
              f"{args.changed:.2%}", file=sys.stderr)
        return 1

    return 0


if __name__ == "__main__":
    raise SystemExit(main())
