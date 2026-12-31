# Performance baseline

The engine renders into a managed 640×480 software framebuffer; presentation (SDL3 streaming
texture, letterboxing to the window) is separate and GPU-side. This page records the drawing
budget the blitter owns, the command that measures it, and the numbers a change should be
compared against.

## How to measure

```bash
SDL_VIDEODRIVER=dummy SDL_AUDIODRIVER=dummy \
  dotnet run --project dotnet/src/UAFcore.App -c Release -- \
  reference/SomethingWild.dsn --benchmark
```

The mode loads the design, warms up for 10 frames, renders 300, and reports milliseconds per
frame, frames per second, managed bytes allocated per frame and live managed memory. It never
opens a window.

## Baseline (2026-12-30)

Machine: Apple M4 Pro, macOS 27.3.1 arm64, .NET SDK 11.0.100 running the Release `net10.0` build.

| Design | Frame time | FPS | Allocation/frame | Live managed |
|---|---:|---:|---:|---:|
| `reference/SomethingWild.dsn` (23 characters, 8 levels) | **0.79 ms** | ~1,260 | 6.3 KB | 14.4 MB |
| `dotnet/src/UAFedit/DefaultDesign.dsn` (modern empty template, 0 characters, 1 level) | 0.32 ms | ~3,110 | 2.1 KB | 4.7 MB |

The 60 fps budget is **16.67 ms/frame**, so the software path has roughly 21× headroom on
`SomethingWild` and 52× on the empty template at 640×480. The earlier 2026-11-23 baseline was
0.72 ms on `SomethingWild`; compare only runs on the same machine, runtime and build. A 4K window
changes the presentation cost, not the framebuffer cost; the framebuffer is still 640×480 and SDL
scales it with nearest-neighbour sampling.

## Budget

- **Normal:** ≤ 4 ms/frame at 640×480.
- **Investigate:** > 8 ms/frame, or > 64 KB/frame allocated.
- **Blocking:** > 16.67 ms/frame on the reference machine.

A regression is only meaningful on the same machine and design. Record the design, runtime and
machine beside any new number; do not compare a laptop baseline with a CI runner.

## Not measured here

- SDL presentation and window compositing.
- Audio mixing, MIDI synthesis and music decoding.
- Design loading and level transitions.
- Memory held by native SDL/FFmpeg resources.

Those are separate costs and should get their own measurements before a release.
