# ADR 0005 — SDL3 through the ppy bindings

**Status:** Accepted (2026-11-23)

## Decision

The game host uses SDL3 for window, presentation, input and audio through the `ppy.SDL3-CS` family
of bindings. The engine and the editor do not reference SDL.

## Why

SDL3 is zlib-licensed, cross-platform, and ships native binaries for every RID the port targets.
The binding is thin and already exercised by the spike and the headless test suite. It replaces
DirectDraw/DirectSound and the MFC window layer without putting a platform type into `UAFcore`.

## Consequence

`UAF.Media.Sdl` isolates the SDL bindings and is referenced only by the player host
`UAFcore.App`; the engine (`UAFcore`) and editor (`UAFedit`) remain SDL-free. The headless tests
force the dummy drivers so the same code path runs on CI.
