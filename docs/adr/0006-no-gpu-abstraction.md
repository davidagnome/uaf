# ADR 0006 — The software framebuffer is the rendering contract

**Status:** Accepted (2026-11-23)

## Decision

The engine renders into the managed 640×480 `Surface`. The host may scale that surface through
SDL. There is no GPU scene graph, shader pipeline or retained renderer abstraction.

## Why

The reference is a software blitter, and the product's fidelity is in its palette, clipping and
1:1 art. A GPU abstraction would add a second rendering model to keep in step and would make the
visual oracle depend on a driver.

## Consequence

Performance work is measured in the software path (`docs/PERFORMANCE.md`); presentation cost is
separate. Effects that need a GPU are out of scope for 1.0.
