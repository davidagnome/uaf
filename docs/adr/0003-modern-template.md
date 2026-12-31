# ADR 0003 — New designs start from a modern template

**Status:** Accepted (2026-12-12)

## Decision

File > New copies `dotnet/src/UAFedit/DefaultDesign.dsn`, whose databases are `Bcd5`/`CL5`/`RaceV3`
and whose level is written at the port's level version. The reference's legacy template in
`src/UAFWinEd/DefaultDesign.dsn` remains the oracle fixture.

## Why

The legacy template ships `Bcd1`/`CL1`/`RaceV1` records. The port deliberately refuses those
shapes, so a new design copied from it has three unreadable database categories and cannot be fully
saved. The modern template was produced by the reference editor's own `-savedesign` path and then
given a port-written level, so it is both modern and reference-loadable.

## Consequence

`DesignTemplate.Locate` prefers the modern template; `LocateLegacy` keeps the old fixture available
for migration tests. The editor packages the template beside the executable, or in
`Contents/Resources` inside a macOS `.app` bundle.
