# Status

Audited 2026-12-15 against baseline `eb61c25` plus the isometric map/artwork views and launcher fixes on macOS arm64. This file records measured state. [PLAN.md](PLAN.md) owns scope and acceptance criteria, [HISTORY.md](HISTORY.md) records the timeline, and [status-matrix.md](status-matrix.md) holds generated coverage.

| Measurement | Value | Source |
|---|---|---|
| Tests | **5,812 passed, 0 failed** across 15 projects | `dotnet test dotnet/UAF.slnx -c Release` |
| Source | 11 projects, ~117,600 C# lines | `find dotnet/src -name '*.cs'` excluding `bin`/`obj` |
| Port commits | 478 since 2026-07-25; baseline `eb61c25` is on `origin/master` | `git log`, `git status -sb` |
| Corpus | 11 of 11 expected items present locally | `tools/corpus-report.py` |
| Event types | 44 design types; 42 read and write; 2 have no serialized shape (`InnEvent`, `GPDLEvent`) | `tools/status-matrix.py` |
| GPDL | 370 of 386 sub-opcodes implemented; 2 callable blocked, 14 unreachable | `tools/status-matrix.py` |
| Editor | 9 wired tabs; 131 generated dialog templates remain unwired | `dotnet/src/UAFedit` |
| Release artifacts | Rebuilt locally in `out/release` for `5.30-486-g6e5158f`; macOS `.app` bundles are ad-hoc signed, not notarized | filesystem |

## Confirmed capabilities

| Area | State | Evidence |
|---|---|---|
| Serialization | Modern design files and all 42 serializable event types read/write; save → load → save is byte-identical on five designs | `UAF.Serialization.Tests`, `SaveGameFixpointTests`, round-trip tests |
| Rules/scripting | GPDL compiler matches reference goldens; Forth VM runs the shipped AI script; 370/386 GPDL sub-opcodes | `UAF.Scripting.Tests`, `GpdlOracleDiffTests` |
| Player | Level walk, events, combat with spells and AI, town services, camp, party, inventory, save/load; character creation runs except initial spell selection | `UAFcore.Tests` |
| Event execution | Corpus event sweep reports no event type in the shipped designs is inert; `PlayMovieEvent` skips cleanly without a video host | `EventTypeCoverageTests`, `EventMovieTests` |
| Editor | Modern-template New, item/monster/spell/special-ability editors, event editor, level map tools, per-pane undo, playtest | `UAFedit.*.Tests`, `GameLauncherTests` |
| Map editing | Walls, blockage, zones, backdrops, step events, wall-slot/blockage sync, duplicate/delete level, per-level undo; optional 2:1 isometric view with 90° rotation, wall faces, facing highlights and compass; Wireframe/Artwork styles with keyed wall/door/overlay art and rotation-dependent backface culling | `LevelEditTests`, `IsometricMap*Tests`, `IsometricArtworkTests`, `LevelsViewTests` |
| Importer | FRUA conversion end-to-end on `HEIRS`, `TUTORIAL`, `SL4-FATH`; oracle diff harness | `UAF.Import.Frua.Tests`, `FruaImportOracleDiffTests` |
| Media | PNG, BMP/PCX/JPG/TGA via SDL3_image, WAV/MP3, MIDI; fullscreen, window persistence, vsync and HiDPI flag | `UAF.Media.Tests`, `SdlHeadlessTests`, `WindowStateTests` |
| Packaging/docs | Tag release workflow, checksums, version stamping, third-party notices, crash log, MkDocs site | `.github/workflows/`, `docs/CONTRIBUTING.md`, `THIRD-PARTY-NOTICES.md` |

## Open work

### P0

- **SR-02** — legacy `classes.dat` CL1–CL4, `races.dat` RaceV1–V2 and `baseclass.dat` Bcd1 conversion; Bcd1 has no guided migration. The modern template is done.
- **SR-09** — round-trip/fixpoint coverage is not yet every file of every design; fuzzing is narrow.
- **SR-10 / QA-07** — stale comments/docs remain outside this pass; correct on touch and link tests.
- **PL-23** — save/load fixpoint passes on five designs; full corpus audit and lost-field review remain.
- **PL-24 / MD-07 / QA-06** — performance baseline exists; CI budget gate and 4K measurement remain.
- **ED-01** — no committed triage for the 131 generated dialog templates.
- **ED-02** — overlay preview, cell contents, level reorder and access overlay remain. Map brushes, level duplicate/delete and the optional isometric map view are done.
- **ED-03** — shared cross-pane undo history, dirty tracking and crash recovery remain; per-pane undo is done.
- **ED-04** — shared art/sound/item/monster/spell/NPC/key/ability pickers remain.
- **ED-05** — event editor is incomplete for subdialogs, global events, logic-block workflows and some fields.
- **ED-06** — class/race/trait/spellgroup editors and full coverage of every record field remain.
- **ED-07** — character/NPC editor remains.
- **ED-08** — art/sound browser, preview and import remain.
- **ED-10** — validation panel remains.
- **ED-12** — save/upgrade UX remains partial: backups, legacy conversion, reference-load check, bulk upgrade.
- **MD-08** — real-hardware QA matrix remains.
- **IM-04 / IM-05** — `RUNELORD` and CI oracle diff remain; imported play/save/load loop remains.
- **RE-02** — macOS signing and notarization remain.
- **RE-10** — `docs/RELEASE.md` exists but is not signed off.
- **QA-02 / QA-03** — no committed reference visual oracle or CI visual gate; capture and comparison harnesses exist.
- **QA-04** — corpus reporting exists; pinned fixture bundle for hosted CI remains.

### P1

- **SR-04** old reader branches; **SR-05** `PIC_DATA` defaults; **SR-08** legacy event character IDs; **SR-11** short-read verification.
- **PL-07** monster spell targeting via Forth; **PL-08** turn undead summary and `TURN_ATTEMPT` hook; **PL-09** level drain; **PL-12** FFmpeg playback (event dispatch done); **PL-13** shared-cell event chains; **PL-14** outdoor combat maps; **PL-15** viewport squares 3 and 4; **PL-16** animation/clock model; **PL-17** remaining spell scripts/hooks (`SPELL_CASTER_LEVEL` done); **PL-18** `$GREP`/`$WIGGLE`.
- **ED-09** script editor/compiler errors; **ED-14** FRUA import wizard and batch/CLI; **ED-15** preferences/recent files/help; **ED-16** cross-platform UI/keyboard QA.
- **MD-01** FFmpeg adapter; **MD-02** XMI→MIDI; **MD-04** high-DPI screenshot review and frame pacing (fullscreen/persistence/vsync/HiDPI flag done); **MD-05** gamepad/touch/remapping; **MD-06** audio polish.
- **IM-01** import UI/batch; **IM-03** FRUA sound/music import; **IM-06** broader divergence/migration coverage.
- **RE-03** Windows signing; **RE-04** portable Linux packages; **RE-05** first-run/error UX; **RE-09** beta feedback.
- **QA-05** more property/fuzz coverage; **QA-09** test matrix/coverage policy.

### P2

- **SR-06** legacy dice shapes; **SR-07** special-abilities overload.
- **PL-19** embedded `CompileScript` blobs; **PL-20** aura sprites; **PL-21** NPC removal side effects; **PL-22** remaining hooks (encumbrance, inventory class/ready hooks, training thief/spell recalculation, `KNOWABLE_SPELLS` probability and creation spell selection via `SpellScreenFor`, current-event picture, `LogicBlock.ProcessLBInput`); **PL-26** inventory polish.
- **MD-03** PSD decoder; **IM-02** GLB/PCX/LBM art import; **ED-17** access overlay.

## Verification limits

- `reference/` is gitignored; tests return early when a corpus item is absent. Local runs had all 11 items, but hosted CI fetches only `dc-default`. Hosted CI has not run since the isometric artwork work was added.
- Visual review uses local `dev-screenshots/`; there is no committed reference-frame oracle or CI visual gate yet.
- The local test run is macOS arm64 only; Windows and Linux are not locally verified.
- `out/release` artifacts are local builds; macOS bundles pass local ad-hoc `codesign --verify --deep --strict` but have no Developer ID signing or notarization yet.
- Full details: [status-matrix.md](status-matrix.md), [PLAN.md](PLAN.md), [DIVERGENCES.md](DIVERGENCES.md), [RELEASE.md](RELEASE.md).
