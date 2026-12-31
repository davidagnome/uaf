# History

Short timeline of the .NET 10 port. The full 2026 porting log, including format archaeology and
code citations, remains in [archive/PORTING-PLAN-2026-08-30.md](archive/PORTING-PLAN-2026-08-30.md).

| Date | Milestone | Outcome | Evidence |
|---|---|---|---|
| 2026-07-25 | Port started | .NET solution and first port commits on top of the existing C++ repository | `22a9315` |
| 2026-07-26–30 | Oracle, readers, GPDL and media foundation | C++ JSON oracle and golden fixture; archive/LZW and record readers; GPDL compiler/VM; SDL3 framebuffer, PNG, fonts and media interfaces | `186d321`, `37ac749`, `5b5bc87`, `4642542` |
| 2026-08-01–06 | Player engine and serialization writers | Level walk, events, combat, town services, character creation, savegames and archive/record writers; Phase 1 exit met | `7d01699`, `c45652f`, `b76dd16`, `cabbb53` |
| 2026-08-09–15 | Rules and scripting | GPDL compiler goldens match the reference; Forth VM runs the shipped AI script; reachable GPDL sub-opcodes implemented (370/386; 2 blocked, 14 unreachable) | `dca373d`, `cb329ee`, `GpdlOracleDiffTests` |
| 2026-08-15–23 | Editor foundation | Shell and database editors, save/reopen, File > New, JSON character files and legacy level-key upgrades; reference editor opens a port-saved design | `a54d821`, `9dbeaf1`, `489508f`, `UAFedit.Oracle.Tests` |
| 2026-08-29 | FRUA importer | Fixed-format FRUA files and 35 event types convert; `HEIRS` and `SL4-FATH` import/load/render; `RUNELORD` item conversion and `TUTORIAL` header fixtures; manual oracle diff harness | `d95ac81`, `90bf173`, `8126f45`, `FruaImportLoadsTests`, `FruaImportOracleDiffTests` |
| 2026-08-29–30 | Packaging and launch | Self-contained publish, case-insensitive assets, window scaling, `tools/release.sh`, design picker added (no-argument launch fixed 2026-12-15) and editor path launch | `f994242`, `de8eef5`, `e95b3dd`, `86788f5` |
| 2026-11-23 | Plan reset and player/editor increments | Old plan archived; vision plan installed; inventory USE/DROP/IDENTIFY, camp QUIT, combat SPEED, remaining event writers, map editing/playtest, save projections, benchmark and screenshot tools | `848a39b`, `66c6424`–`7827821` |
| 2026-12-12 | Event execution and editor editing | Modern template, text tokens, Encounter/Tavern/Movie events, item/monster undo, corpus report and tag release workflow | `8b378dc`, `f4931ff`, `8dbe13e`, `45ec561`, `284d48a` |
| 2026-12-13 | Hooks, fixpoint, presentation and release docs | Spell/ability/event undo, duplicate/delete level, constitution hit-dice bonus, `SPELL_CASTER_LEVEL`, `IS_BASECLASS_ALLOWED`, five-design save/load fixpoint, fullscreen/window state/vsync/HiDPI, crash log, MkDocs site setup, ADRs, release checklist and version stamping | `01a921d`, `2bf77fc`, `67847c6` |
| 2026-12-15 | Status audit | Measured state separated into `STATUS.md`; plan and timeline shortened; generated status matrix refreshed | `docs/STATUS.md`, `docs/PLAN.md`, `docs/HISTORY.md` |
| 2026-12-15 | Isometric map view | Optional flat 2:1 isometric level-editor map with 90° rotation, inset wall faces, door gaps, facing highlights, hover preview and compass; top-down remains default | `IsometricMap*Tests`, `LevelsViewTests`, `editor-levels-isometric.png` screenshot test |
| 2026-12-15 | Isometric artwork style | Wireframe/Artwork style toggle; PNG wall/door/overlay sheets cropped to slot E, keyed, composited with slot rules, and drawn on camera-facing walls; backfaces render wireframe | `IsometricArtworkTests`, `editor-levels-artwork.png` screenshot test |
| 2026-12-15 | Launcher and release bundle fixes | No-argument launch opens the native design picker; fixed `Data/game.dat` file check; version stamping; macOS `.app` bundles moved resources/signing into valid ad-hoc bundles and `ditto` zips preserve signatures | `DesignStartupTests`, `tools/release.sh`, `codesign --verify --deep --strict` |
| 2026-12-30 | Documentation accuracy audit | STATUS, PLAN, HISTORY, MIGRATION, DIVERGENCES, RELEASE, SCREENSHOTS, PERFORMANCE, README and ADRs refreshed against `1760b9f`; status matrix regenerated; local 5,812 tests and 11/11 corpus verified; benchmark re-measured; hosted CI failures recorded | `docs/STATUS.md`, `tools/status-matrix.py`, `gh run view` |
| 2026-12-30 | Isometric rotation fix | Quarter-turn rotation now turns logical grid axes before the fixed 2:1 projection, keeping the diamond proportions and vertical wall faces at 90°/270°; rotated isometric views recenter when no cell is selected | `IsometricMapGeometryTests`, `IsometricMapLayoutTests`, `ShellWindowTests` |
