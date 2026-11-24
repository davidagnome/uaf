#!/usr/bin/env python3
"""Capture player frames for vision review.

Writes PNGs into the gitignored dev-screenshots/ directory. The engine's `--dump` mode writes raw
RGBA plus a .dim file; this converts that to a format a person or a vision model can look at.

    python3 tools/dev-screenshots.py [design ...]

Defaults to the committed template plus the local corpus designs when they are present.
"""

from __future__ import annotations

import os
import subprocess
import sys
from pathlib import Path

ROOT = Path(__file__).resolve().parent.parent
OUT = ROOT / "dev-screenshots"
PROJECT = ROOT / "dotnet" / "src" / "UAFcore.App"


def default_designs() -> list[Path]:
    candidates = [ROOT / "src" / "UAFWinEd" / "DefaultDesign.dsn"]
    candidates += [ROOT / "reference" / name
                   for name in ("SomethingWild.dsn", "Case.dsn", "Ambassador's_Letter")]
    return [p for p in candidates if (p / "Data" / "game.dat").exists()]


def convert(raw: Path, dim: Path, png: Path) -> None:
    width, height = (int(v) for v in dim.read_text().strip().lower().split("x"))
    try:
        from PIL import Image
    except ImportError:
        subprocess.run(
            ["ffmpeg", "-y", "-loglevel", "error", "-f", "rawvideo",
             "-pixel_format", "rgba", "-video_size", f"{width}x{height}",
             "-i", str(raw), str(png)],
            check=True,
        )
        return

    Image.frombytes("RGBA", (width, height), raw.read_bytes()).save(png)


def capture(design: Path, steps: int, png: Path) -> str:
    raw = OUT / f".{png.stem}.rgba"
    dim = OUT / f".{png.stem}.rgba.dim"
    env = dict(os.environ, SDL_VIDEODRIVER="dummy", SDL_AUDIODRIVER="dummy")
    result = subprocess.run(
        ["dotnet", "run", "--project", str(PROJECT), "-c", "Release", "--no-build",
         "--", str(design), "--dump", str(raw), "--steps", str(steps)],
        cwd=ROOT, env=env, text=True, capture_output=True,
    )
    if result.returncode != 0 or not raw.exists() or not dim.exists():
        raise RuntimeError(
            f"{design.name} --steps {steps} failed ({result.returncode}):\n"
            f"{result.stdout}\n{result.stderr}"
        )

    convert(raw, dim, png)
    raw.unlink(missing_ok=True)
    dim.unlink(missing_ok=True)
    return result.stdout.strip().splitlines()[0] if result.stdout.strip() else ""


def main() -> int:
    designs = [Path(a).resolve() for a in sys.argv[1:]] or default_designs()
    if not designs:
        print("no designs found; pass one or check out reference/", file=sys.stderr)
        return 2

    OUT.mkdir(exist_ok=True)
    subprocess.run(["dotnet", "build", str(ROOT / "dotnet" / "UAF.slnx"),
                    "-c", "Release", "--nologo", "-v", "quiet"], check=True, cwd=ROOT)

    for design in designs:
        name = design.name.removesuffix(".dsn").replace(" ", "-").replace("'", "")
        for label, steps in (("start", 0), ("event", 200)):
            png = OUT / f"{name}-{label}.png"
            header = capture(design, steps, png)
            print(f"{png.relative_to(ROOT)}  {header}")

    return 0


if __name__ == "__main__":
    raise SystemExit(main())
