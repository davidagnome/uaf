# Status

Audited 2026-12-30 at `f33f045` (player menu parity on top of `9b81db7`), with `out/publish` and
`out/release` still the regenerated macOS arm64 build for `5.30-489-g31e650b`; hosted CI details
remain from `1760b9f`. This file records measured state. [PLAN.md](PLAN.md) owns scope and
acceptance criteria, [HISTORY.md](HISTORY.md) records the timeline, and
[status-matrix.md](status-matrix.md) holds generated coverage.

| Measurement | Value | Source |
|---|---|---|
| Tests | **5,827 passed, 0 failed** across 15 projects | `dotnet test dotnet/UAF.slnx -c Release` (local, all 11 corpus items present) |
| Source | 11 projects, 458 C# files, ~118,300 lines | `find dotnet/src -name '*.cs'` excluding `bin`/`obj` |
| Port commits | 535 since 2026-07-25; `f33f045` restores the player start/exploration/combat menus | `git log`, `git status -sb` |
| Corpus | 11 of 11 expected items present locally; `--require` exits 0 | `python3 tools/corpus-report.py --require` |
| Event types | 44 design types; 42 read and write; 2 have no serialized shape (`InnEvent`, `GPDLEvent`); local designs use 27 types | `tools/status-matrix.py`, local event sweep |
| GPDL | 370 of 386 sub-opcodes implemented; 2 callable blocked, 14 unreachable | `tools/status-matrix.py` |
| Editor | 9 wired tabs; 131 generated dialog templates remain unwired | `dotnet/src/UAFedit` |
| Release artifacts | `out/publish` and `out/release` regenerated 2026-12-30 for `5.30-489-g31e650b`: four RIDs published; four macOS `.app`/zip pairs, Windows zip, Linux tar.gz, `SHA256SUMS` and all macOS bundle signatures verify; macOS bundles ad-hoc signed, not notarized; no AppImage | filesystem, `shasum -a 256 -c`, `codesign --verify --deep --strict` |
| Hosted CI | `.NET` failed on `1760b9f` (Windows/Ubuntu tests; macOS cancelled); `Docs` build passed, Pages deploy failed 404; Oracle last passed at `eb61c25`; Release workflow has no runs | `gh run list/view`, 2026-12-30 |

## Confirmed capabilities

| Area | State | Evidence |
|---|---|---|
| Serialization | Modern design files and all 42 serializable event types read/write; save → load → save is a byte fixpoint locally on `SomethingWild`, `Case`, `Ambassador's_Letter`, `ci-tier3` and `dc-default`; design round-trips cover the committed templates and available corpus designs | `UAF.Serialization.Tests`, `SaveGameFixpointTests`, `UAFedit.RoundTrip.Tests` |
| Rules/scripting | GPDL compiler matches reference goldens; Forth VM runs the shipped AI script and a real design's `AI_Script.BLK`; 370/386 GPDL sub-opcodes; spell-resolution script hooks remain unwired (PL-17) | `UAF.Scripting.Tests`, `GpdlOracleDiffTests`, `ForthAiEquivalenceTests`, `SpellCasterLevelTests` |
| Player | SDL3 host; no-argument launch opens the native design folder picker; explicit path, `--help`, `--version`, `--dump` (raw RGBA + `.dim`), and `--benchmark` work; normal play opens the Start → party menu flow with an empty party, all 23 SomethingWild design characters plus saved characters in Add Character, working create/add/remove/modify/view/load/save, and Begin Adventuring/Exit; exploration has the Adventure bar with cast/view/camp/search/look/inventory wired and AREA explicitly marked unimplemented; combat draws its anchored command ribbon and accepts shortcuts; level walk, events, combat with spells/AI, town services, camp, party, inventory and save/load work; character creation runs with the creation spell-screen host still unwired | `MenuParityTests`, `DesignStartupTests`, `UAFcore.Tests`, `SdlHeadlessTests` |
| Event execution | 42 event types have readers/writers and dispatch paths; the local `EventTypeCoverageTests` sweep finds no inert event in the `.dsn` roots it scans (26 types); `EventWalkTests` walks 22 levels / 6,234 events across `Case`, `Ambassador's_Letter`, `SomethingWild` and `dc-default`; the type-coverage sweep's `*.dsn` glob omits `Ambassador's_Letter`, which holds the corpus's `FlowControl` use | `EventTypeCoverageTests`, `EventWalkTests`, `EventTypesAbsentFromCorpusTests` |
| Editor | Modern-template New; item/monster/spell/special-ability editors; event editor; level map tools with per-pane undo and dirty-state tracking; playtest launcher; Cross Reference reports missing and unreferenced art/sound | `UAFedit.*.Tests`, `GameLauncherTests`, `CrossReferenceTests` |
| Map editing | Wall, blockage, zone, backdrop and step-event brushes; duplicate/delete level; wall-slot/blockage sync; per-level undo/redo; optional 2:1 isometric view with 90° rotation, wall faces, facing highlights and compass; Wireframe/Artwork styles with keyed wall/door/overlay art and backface culling; open: overlay preview, cell contents, level reorder and access overlay | `LevelEditTests`, `IsometricMap*Tests`, `IsometricArtworkTests`, `LevelsViewTests`, `ShellWindowTests` |
| Importer | FRUA conversion covers `HEIRS`, `SL4-FATH`, and `RUNELORD` (item database); `HEIRS` and `SL4-FATH` have import → load → walk → render tests; `TUTORIAL` is a header/reader fixture only; the oracle diff harness needs a manually produced reference import; no editor wizard or user CLI; art references remain placeholders and sounds are dropped as in the reference | `UAF.Import.Frua.Tests`, `FruaImportLoadsTests`, `FruaImportOracleDiffTests` |
| Media | Managed PNG, WAV/MP3 and MIDI synthesis (MeltySynth); BMP/PCX/JPG/TGA via SDL3_image; fullscreen, window persistence, vsync and HiDPI flag; no AVI/FFmpeg playback, XMI→MIDI or PSD decode | `UAF.Media.Tests`, `SdlHeadlessTests`, `WindowStateTests` |
| Packaging/docs | Tag/manual Release workflow, `tools/release.sh`/`publish.sh`, checksums, version stamping, third-party notices, crash log and MkDocs site; macOS bundles are ad-hoc signed (not notarized), Windows artifacts are unsigned, and the Linux AppImage step was skipped locally because `appimagetool` is absent; docs build strictly locally, but the hosted Pages deploy fails because Pages is not enabled for the workflow | `.github/workflows/`, `tools/release.sh`, `docs/RELEASE.md`, `mkdocs build --strict`, `gh run view` |

## Open work

### P0

- **SR-02** — legacy `classes.dat` CL1–CL4, `races.dat` RaceV1 and `baseclass.dat` below Bcd5 conversion; `Bcd1` has no guided migration. The modern template is done.
- **SR-09** — round-trip/fixpoint coverage is not yet every file of every design; fuzzing is narrow.
- **SR-10 / QA-07** — user-facing docs were refreshed 2026-12-30; stale code comments and citations remain outside this pass.
- **PL-23** — save/load fixpoint passes locally on five designs; full corpus audit and lost-field review remain. Hosted `.NET` CI currently fails because this theory has no data when the local reference designs are absent.
- **PL-24 / MD-07 / QA-06** — performance baseline re-measured 2026-12-30; CI budget gate and 4K measurement remain.
- **ED-01** — no committed triage for the 131 generated dialog templates.
- **ED-02** — overlay preview, cell contents and level reorder remain. Map brushes, duplicate/delete level, per-level undo and the optional isometric/Wireframe/Artwork map are done; access overlay is tracked as ED-17.
- **ED-03** — per-pane undo and dirty-state tracking exist; shared cross-pane history and crash recovery remain.
- **ED-04** — shared art/sound/item/monster/spell/NPC/key/ability pickers remain.
- **ED-05** — event editor is incomplete for subdialogs, global events, logic-block workflows and some fields.
- **ED-06** — class/race/trait/spellgroup editors and full coverage of every record field remain.
- **ED-07** — character/NPC editor remains.
- **ED-08** — art/sound browser, preview and import remain.
- **ED-10** — Cross Reference reports missing/unreferenced resources; a validation panel for links, broken keys, scripts and version coherence remains.
- **ED-12** — save/upgrade UX remains partial: backups, legacy conversion, reference-load check, bulk upgrade.
- **MD-08** — real-hardware QA matrix remains.
- **IM-04 / IM-05** — `HEIRS` and `SL4-FATH` import/load/render; `RUNELORD` conversion and `TUTORIAL` reader fixtures exist; `TUTORIAL` whole-design e2e, `RUNELORD` load/play, CI oracle diff and imported save/load loop remain.
- **RE-02** — macOS Developer ID signing and notarization remain; local release scripts only ad-hoc sign.
- **RE-10** — `docs/RELEASE.md` exists but is not signed off; no release tag has been built by the Release workflow.
- **QA-02 / QA-03** — no committed reference visual oracle or CI visual gate; capture and comparison harnesses exist, including isometric/artwork capture tests.
- **QA-04** — corpus reporting exists; pinned fixture bundle for hosted CI and an event sweep that includes `Ambassador's_Letter` remain. Hosted `.NET` CI is red on Windows/Ubuntu due to an empty fixpoint theory when only `dc-default` is fetched.

### P1

- **SR-04** old reader branches; **SR-05** `PIC_DATA` defaults; **SR-08** legacy event character IDs.
- **PL-07** monster spell target selection via Forth (design AI ranking and legal `AutoPick` fallback exist; target-selection hook not wired); **PL-08** production wiring of the `TURN_ATTEMPT` hook and summary (application half, `GlobalScripts` and `TurnAttempt` seam exist); **PL-09** level drain; **PL-12** FFmpeg playback (event dispatch and skip are done); **PL-13** shared-cell event chains; **PL-14** outdoor combat maps; **PL-15** viewport squares 3 and 4; **PL-16** animation/clock model; **PL-17** remaining spell scripts/hooks (`SPELL_CASTER_LEVEL` is done); **PL-18** `$GREP`/`$WIGGLE`.
- **ED-09** spell and special-ability script fields compile with error lists; a standalone script editor and full script coverage remain.
- **ED-14** FRUA import wizard and batch/CLI; **ED-15** preferences/recent files/editor window state/help/about; **ED-16** cross-platform UI/keyboard QA.
- **MD-01** FFmpeg adapter; **MD-02** XMI→MIDI and FRUA sound/music import; **MD-04** high-DPI screenshot review and frame pacing (fullscreen/persistence/vsync/HiDPI flag done); **MD-05** gamepad/touch/remapping; **MD-06** audio polish.
- **IM-01** import UI/batch/CLI; **IM-03** FRUA sound/music import; **IM-06** broader divergence and migration coverage.
- **RE-03** Windows signing; **RE-04** Linux AppImage/Flatpak (tar.gz exists; AppImage requires `appimagetool`); **RE-05** first-run/error UX (design picker exists; error dialogs and editor first-run remain); **RE-09** beta feedback.
- **QA-05** more property/fuzz coverage; **QA-09** test matrix/coverage policy.

### P2

- **SR-06** legacy dice shapes; **SR-07** special-abilities overload.
- **PL-19** embedded `CompileScript` blobs; **PL-20** aura sprites; **PL-21** NPC removal side effects; **PL-22** remaining hooks (WhoPays encumbrance, inventory ready hooks, training thief-skill recalculation, `KNOWABLE_SPELLS` probability, creation spell screen host, current-event picture, computed skill reads via `GetAdjSkillValue`; hit-dice, `SPELL_CASTER_LEVEL`, `IS_BASECLASS_ALLOWED` and logic-block inputs/actions/chaining are done); **PL-26** inventory polish.
- **MD-03** PSD decoder; **IM-02** GLB/PCX/LBM and DAX art import; **ED-17** access overlay.

## Verification limits

- `reference/` is gitignored; tests return early when a corpus item is absent. The local run had all 11 items present, but hosted CI fetches only the `dc-default` tier-3 fixture, and several tests still return early without other fixtures.
- Hosted `.NET` run `49715746802` (2026-12-16 UTC) failed on Ubuntu and Windows at `SaveGameFixpointTests.Save_load_save_is_a_fixpoint` with `No data found` when the local reference designs were absent; the macOS job was cancelled. `generated-code-is-current` passed. The `Docs` run `49715746823` built the site but its deploy job failed with 404 because GitHub Pages is not enabled. The last `Oracle` run passed at `eb61c25`; the `Release` workflow has never run.
- The event type-coverage sweep enumerates `reference/*.dsn`, so it currently scans `SomethingWild` and `Case` and does not include `Ambassador's_Letter` or the bare `dc-default` folder; `EventWalkTests` separately walks all 22 levels of the four main designs.
- Visual review uses local gitignored `dev-screenshots/`; the isometric/artwork tests write review images only when `UAF_SCREENSHOT_DIR` is set. There is no committed reference-frame oracle or CI visual gate yet.
- The local test run is macOS arm64 only; Windows and Linux are not locally verified and the hosted Windows/Ubuntu jobs currently fail.
- `out/release` artifacts are local builds: macOS bundles pass local ad-hoc `codesign --verify --deep --strict` (including after `ditto` extraction), but there is no Developer ID signing or notarization; Windows artifacts are unsigned; no Linux AppImage was built locally.
- Full details: [status-matrix.md](status-matrix.md), [PLAN.md](PLAN.md), [DIVERGENCES.md](DIVERGENCES.md), [RELEASE.md](RELEASE.md).
