# Modern design template

`DesignTemplate.CreateAt` copies this folder for File > New. It is the port's modern
template, not the reference editor's legacy fixture at `src/UAFWinEd/DefaultDesign.dsn`.

## Provenance

Generated on 2026-12-12 from the committed legacy template:

1. The reference `UAFWinEd.exe` (built with the oracle flags) re-saved a copy of
   `src/UAFWinEd/DefaultDesign.dsn` with `-dumpjson <out> -savedesign`. `saveDesign` stamps the
   design at 5.29 and converts the tagged databases to their storing shapes: `Bcd5` records in
   `baseclass.dat`, `CL5` in `classes.dat`, and `RaceV3` in `races.dat`.
2. `UAFcore.DesignSaver.SaveLevel` wrote the copied `Level001.lvl` at the port's level version,
   after `LoadedDesign` upgraded its numeric event keys through `EventIdUpgrade`.

The reference editor then loaded the result with `-dumpjson` and reported `ok: true`.

## What is deliberately absent

`CVS`, `bass.dll`, `Verify.txt`, `detailTrace.txt`, the reference executable and the generated
`config_Old.txt` are build or run artefacts, not design data. `DesignTemplate` copies only `Data`
and `Resources`, so they would never reach a new design anyway.

The data files here are covered by the repository's GPL v2 licence; they are derived from the
project's own `DefaultDesign` fixture.
