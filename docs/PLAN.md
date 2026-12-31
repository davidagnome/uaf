# Delivery plan

- **Measured state:** [STATUS.md](STATUS.md), audited 2026-12-30 at `f33f045`
- **Timeline:** [HISTORY.md](HISTORY.md)
- **Historical log:** [archive/PORTING-PLAN-2026-08-30.md](archive/PORTING-PLAN-2026-08-30.md), kept unchanged
- **Decisions:** [ADR index](adr/README.md) · [DIVERGENCES.md](DIVERGENCES.md) · [SERIALIZATION.md](SERIALIZATION.md)

## 1. Goal

Play, import and edit Forgotten Realms: Unlimited Adventures and Dungeon Craft designs on Windows, macOS and Linux without data loss. Existing designs and their formats are the product; the game and editor surface may be modernized.

### Definition of done (1.0)

1. **Player:** every design in the corpus and an expanded sample opens, plays to the end, saves, loads and passes visual review. No corpus event reaches a fallthrough. Video, sound, outdoor combat, spells and scripts match the reference or have accepted divergences.
2. **Editor:** a new design can be created, every record type edited, validated, saved, reopened, loaded by the reference editor without a new warning, and playtested. Undo/redo and atomic saves are present.
3. **Platforms:** signed/notarized self-contained builds for Windows, macOS (Intel and Apple Silicon) and Linux are produced from a tag with checksums and third-party notices.
4. **Proof:** tests, corpus sweep, visual suite and release checklist are green and the corpus tests actually ran.
5. **Docs:** README, STATUS, PLAN, HISTORY, migration, contributor guide, ADRs, divergences and release notes are current.

### Non-goals for 1.0

- New game rules, classes, races, spells or rebalancing.
- Format changes beyond what the reference writes.
- Multiplayer, cloud saves, accounts, telemetry, mobile, consoles, WebAssembly, VR or a plugin marketplace.
- AI-generated content, a GPU scene graph, or localization beyond languages the original shipped.

## 2. Constraints and decisions

- **Fidelity first** for serialization, rules, events, GPDL and Forth. UI, windowing, audio and video backends may be redesigned.
- `UAFcore` is the headless-testable engine library; `UAFcore.App` is the SDL3 host; `UAFedit` is Avalonia and is not referenced by the engine; `UAF.Serialization` owns the format.
- **Read from the loading branch.** Refuse a shape the writer cannot represent rather than guessing. Stage files and move them atomically; never overwrite a design the user merely opened; keep backups on upgrade.
- **Compatibility contract:** read every version the reference reads; write current records and header; import fixed-format FRUA files with documented divergences; preserve fields in `.pty` saves; resolve assets case-insensitively.
- **Decisions live in ADRs:** [FFmpeg optional](adr/0001-ffmpeg-optional.md), [workflow editor](adr/0002-workflow-editor.md), [modern template](adr/0003-modern-template.md), [Bcd1 refused](adr/0004-bcd1-refused.md), [SDL3/ppy](adr/0005-sdl3-ppy.md), [software framebuffer](adr/0006-no-gpu-abstraction.md).
- **Status comes from code and tests, not prose.** Regenerate [status-matrix.md](status-matrix.md) with `python3 tools/status-matrix.py --write`; measure the corpus with `python3 tools/corpus-report.py`.

**Priority:** P0 is required for 1.0; P1 is wanted for 1.0 or needs a documented 1.1 waiver; P2 is post-1.0 unless cheap.

## 3. Open work

Only open items are listed. Closed IDs: `SR-01`, `SR-03`, `SR-11`; `PL-01`–`PL-06`, `PL-10`–`PL-11`; `ED-11`, `ED-13`, `ED-18`, `ED-19`; `RE-01`, `RE-06`–`RE-08`; `QA-01`, `QA-08`, `QA-10`. Partial progress stays in the open row.

### 3.1 Serialization and compatibility (SR)

| ID | P | Gap | Acceptance |
|---|---|---|---|
| SR-02 | P0 | Legacy `classes.dat` CL1–CL4, `races.dat` RaceV1 (below RaceV2) and `baseclass.dat` below Bcd5 (including Bcd1) conversion; modern template is done | Conversions match reference; Bcd1 has guided migration and documented policy |
| SR-04 | P1/P2 | Very old reader branches refused: `GLOBAL_STATS` <0.661, spell-special 0.6991–0.842, `MONEY_SACK` <0.911, packed spell parameters, `spellLimitsType` <0.780 | Implement with fixture or document matching reference refusal |
| SR-05 | P1 | `PIC_DATA::SetDefaults` unported; constructing `PIC_DATA` from an int is needed for some character/monster writes | New record write with a defaulted picture; test |
| SR-06 | P2 | `EncodeOldDicePlusText` unported; legacy dice shapes cannot be written | Only if an editor path needs legacy output; otherwise document |
| SR-07 | P2 | `SPECIAL_ABILITIES` name/type overload in `traits.dat`/`spellgroups.dat` is refused | Reader/writer with fixture, or documented refusal |
| SR-08 | P1 | Legacy event `characterID` cannot be resolved because the NPC roster is read past | Positive character keys resolve; `LegacyIds` clears; level writes |
| SR-09 | P0 | Round-trip/fixpoint coverage is not every file of every design; fuzzing is narrow | Every corpus file round-trips or refuses with reason; second save is byte fixpoint; property tests |
| SR-10 | P0 | User-facing docs refreshed 2026-12-30; stale code comments and citations remain (overlaps QA-07) | Correct or link tests; no known-false "not ported" claim in touched files |

### 3.2 Player and engine (PL)

| ID | P | Gap | Acceptance |
|---|---|---|---|
| PL-07 | P1 | Monster spell target choice via Forth: design AI script ranks actions and legal `AutoPick` fallback exists; target-selection script seam is not wired into spell casting yet | AI uses design target script; legal fallback; test |
| PL-08 | P1 | Turn undead summary and production `TURN_ATTEMPT` wiring (`GetAdjSkillValue(Skill_Turn)`, `SA_Turn`, `TURN_DATA`); application half (`TurnUndead.Resolve`/`Apply`), `GlobalScripts`, and `CombatSession.TurnAttempt` seam exist | Cleric level and per-type counts match reference; script filters categories; test |
| PL-09 | P1 | Level drain (`PreDrainLevel`) | Drain and restore across save/load match reference |
| PL-12 | P1 | FFmpeg decoder assembly and playback; `PlayMovieEvent` dispatch and skip are done | Movie plays, skips or degrades cleanly without FFmpeg |
| PL-13 | P1 | Several events sharing one cell (`EVENT_CONTROL` chain) | All events on a cell fire in order; test |
| PL-14 | P1 | `GenerateOutdoorCombatMap` and wilderness tile groups 100–134 | Outdoor encounters generate a wilderness map; test |
| PL-15 | P1 | Viewport squares 3 and 4 | Frames match reference; no clipped geometry |
| PL-16 | P1 | Combat/guided-tour animation and engine clock/task model | Animations play; guided tour pauses; timed events do not block input |
| PL-17 | P1 | Remaining spell scripts and hooks (`SpellRecord.Scripts`, `$RUN_*`, `DOES_SPELL_ATTACK_SUCCEED`, `SCRIBE_OR_WHATEVER`, begin/end); non-combat `SPELL_CASTER_LEVEL` is done | Spell scripts run; test per hook |
| PL-18 | P1 | `$GREP`/`$WIGGLE` need the Spencer engine; default host throws | Compatible patterns/captures; oracle tests |
| PL-19 | P2 | `CompileScript` embedded blob and `BINOP_FETCHTEXT` | Design using embedded scripts runs; test |
| PL-20 | P2 | Aura sprite (`AddSprite`/`RemoveSprite`) not drawn | Aura overlays render; visual |
| PL-21 | P2 | NPC removal side effects (`DCNPC_*.chr`, morale restore) | Removal matches reference; test |
| PL-22 | P2 | Small hooks: `WhoPays` encumbrance, inventory class/ready hooks, training thief-skill recalculation, `KNOWABLE_SPELLS` probability and creation spell screen host (`SpellAvailability`/`SpellScreenFor` APIs exist unwired), current-event picture, computed skill reads via `GetAdjSkillValue`; hit-dice, `SPELL_CASTER_LEVEL`, `IS_BASECLASS_ALLOWED` and logic-block inputs/actions/chaining are done | Grouped tests; each names its reference line |
| PL-23 | P0 | Save/load full-state audit; fixpoint passes locally on five designs; full corpus and lost-field review remain; combat state if reference supports it. Hosted `.NET` CI currently fails with no theory data when local reference designs are absent | Fixpoint for every corpus design; no lost field; CI green with missing local fixtures |
| PL-24 | P0 | Performance: baseline exists and was re-measured 2026-12-30 (`docs/PERFORMANCE.md`); CI regression gate and 4K measurement remain | Benchmark suite; frame budget documented; no regression |
| PL-26 | P2 | Inventory polish: gray disabled commands per selected row, money-drop quantity prompt, character `IDENTIFY` script hook | Worn/spent items gray; money prompts; `IDENTIFY` scripts run |

### 3.3 Editor (ED)

| ID | P | Gap | Acceptance |
|---|---|---|---|
| ED-01 | P0 | No committed triage for 131 generated dialog templates versus 9 wired tabs | Matrix classifies every dialog as covered/merge/rebuild/retire |
| ED-02 | P0 | Map editing has wall, blockage, zone, backdrop and step-event brushes, wall-slot sync, duplicate/delete level, per-level undo and the isometric Wireframe/Artwork view; open: overlay preview, cell contents, level reorder (access overlay is ED-17) | Remaining map tools and level reorder; test |
| ED-03 | P0 | Per-pane undo and dirty-state tracking exist; shared cross-pane undo history and crash recovery remain | Every edit undoable/redoable; crash preserves unsaved design |
| ED-04 | P0 | Shared pickers for art, sound, item, monster, spell, NPC, key and ability | Every picker filters, previews and returns a valid key |
| ED-05 | P0 | Event editor incomplete for subdialogs, global events, logic-block workflows and some fields | Every editable type can be created/edited; chain preview; validation |
| ED-06 | P0 | Class/race/trait/spellgroup editors and full coverage of every record field are incomplete | Every record-model field editable; save/reopen |
| ED-07 | P0 | Character/NPC editor remains | Create/edit a character; save; playtest |
| ED-08 | P0 | Art/sound browser, preview and import remain | Browse, preview, assign and replace assets |
| ED-09 | P1 | Spell and special-ability script fields compile with error lists; standalone script editor and broader script-field coverage remain | Compile errors shown with line numbers |
| ED-10 | P0 | Cross Reference reports missing/unreferenced art and sound; validation panel for links, broken keys, scripts and version coherence remains | Pre-save report; only real errors block |
| ED-12 | P0 | Save/upgrade UX partial: backups, legacy conversion, reference-load check, bulk upgrade | Save never corrupts; upgrade explained; reference opens result |
| ED-14 | P1 | FRUA import wizard and batch/CLI | Import from UI/CLI with progress and named errors |
| ED-15 | P1 | Preferences, recent files, window state, help/about | Persist across launches |
| ED-16 | P1 | Cross-platform UI QA, keyboard navigation and accessibility | 100%/200% screenshots on 3 OS; keyboard reachable |
| ED-17 | P2 | Access overlay and other reference map modes | Access mode renders; test |

### 3.4 Media and platform (MD)

| ID | P | Gap | Acceptance |
|---|---|---|---|
| MD-01 | P1 | FFmpeg decoder assembly (optional, packaged, licensed) | `.avi` decodes; no-FFmpeg build skips cutscene |
| MD-02 | P1 | XMI→MIDI conversion and FRUA sound/music import | FRUA `.XMI` plays via MeltySynth; import test |
| MD-03 | P2 | PSD decoder | Only if a design needs it; otherwise document |
| MD-04 | P1 | Fullscreen, persistence, vsync and HiDPI flag are done; high-DPI/retina screenshot review and frame pacing remain | 100%/200% screenshots on 3 OS; frame pacing |
| MD-05 | P1 | Gamepad/touch input and key remapping | Controller and touch drive game; bindings persist |
| MD-06 | P1 | Audio polish: soundfont discovery, missing files, volumes, queues | No crash on missing sound; volume/pause correct |
| MD-07 | P0 | Performance benchmarks and budgets | CI benchmark; 60 fps target; memory budget |
| MD-08 | P0 | Real-hardware QA matrix | Windows 10/11, macOS Intel/ARM, Linux X11/Wayland, case-sensitive FS, audio devices |

### 3.5 Importer (IM)

| ID | P | Gap | Acceptance |
|---|---|---|---|
| IM-01 | P1 | Importer library exists; editor wizard, batch and user CLI with progress and errors remain | One flow imports a design; errors name file and reason |
| IM-02 | P2 | FRUA art references stay placeholders (matching the reference); `.GLB` unpack, DAX extraction, PCX/LBM decode and art naming remain | Imported designs carry their art without manual extraction |
| IM-03 | P1 | FRUA sound/music import | Imported event sounds/music play |
| IM-04 | P0 | `HEIRS` and `SL4-FATH` import/load/walk/render; `RUNELORD` converts (items) and `TUTORIAL` has header/reader fixtures; `TUTORIAL` whole-design e2e, `RUNELORD` load/play, and CI oracle diff remain | Four designs import, load and play; diff explained |
| IM-05 | P0 | Imported designs load/walk/render in tests; save/load loop on imported designs remains | Imported design survives full loop |
| IM-06 | P1 | Migration guide refreshed 2026-12-30; broader importer divergence/loss documentation remains | Every deliberate improvement/loss documented |

### 3.6 Release and operations (RE)

| ID | P | Gap | Acceptance |
|---|---|---|---|
| RE-02 | P0 | macOS Developer ID signing and notarization; local bundles are only ad-hoc signed | `spctl` accepts app; notarization ticket stapled |
| RE-03 | P1 | Windows MSIX/signing | Signed installer or zip with SmartScreen plan |
| RE-04 | P1 | Linux AppImage/Flatpak; tar.gz exists, AppImage step requires `appimagetool` and was skipped locally | At least one portable package |
| RE-05 | P1 | Design folder picker exists for no-argument player launch; error dialogs and editor first-run remain | New user opens a design without reading a log |
| RE-09 | P1 | Beta program and feedback | Designers test real modules; issues triaged |
| RE-10 | P0 | Release checklist written (`docs/RELEASE.md`); sign-off remains and the Release workflow has no runs | Checklist signed; no P0 open |

### 3.7 Quality and documentation (QA)

| ID | P | Gap | Acceptance |
|---|---|---|---|
| QA-02 | P0 | Reference visual oracle from Windows C++ build/CrossOver | Reference frames stored for player and editor scenes |
| QA-03 | P0 | Player/editor capture and comparison tools exist; reference captures and CI visual gate remain | Frame hashes and visual review; regressions fail |
| QA-04 | P0 | Corpus report and warning exist; pinned fixture bundle for hosted CI and an event sweep including `Ambassador's_Letter` remain. Hosted `.NET` CI currently fails on empty fixpoint theory data when only `dc-default` is fetched | CI fails or warns loudly if corpus absent; critical tests ran |
| QA-05 | P1 | Property/fuzz tests for archive, writers and events | Random structures round-trip; malformed input fails cleanly |
| QA-06 | P0 | Performance benchmark regression gate (overlaps PL-24/MD-07) | CI records frame time; budget enforced |
| QA-07 | P0 | User-facing docs refreshed 2026-12-30; remaining stale code comments and citations need reconciliation (overlaps SR-10) | No known-false "not ported" in touched code |
| QA-09 | P1 | Test matrix, flaky-test policy and coverage report | Tests grouped by layer; no silent retries |

## 4. Milestones

| Milestone | Scope | Exit criterion | Status |
|---|---|---|---|
| M0 — Baseline and archive | Archive old log; install plan, status and timeline; generate matrix; release tagging | Plan/status/history live; archive linked; matrix current; baseline tests green | Done locally; baseline `f33f045`; hosted CI is red on the recorded `1760b9f` run (see STATUS.md) |
| M1 — Player 0.9 | PL-23, PL-24, QA-02/03/04, MD-07 | Corpus sweep has no unimplemented corpus event; fixpoint covers corpus; frame budget; visual suite; 0.9 artifacts | In progress; local fixpoint on five designs, re-measured baseline and corpus report exist; hosted CI and visual oracle remain |
| M2 — Editor 0.95 | ED-01–08, ED-10, ED-12, SR-02, SR-09, IM-01/04/05, QA-03 editor | New → edit map/events/DBs → validate → save → reference opens → playtest; undo/redo; modern template | In progress; modern template, editors, map tools including isometric Wireframe/Artwork, playtest, per-pane undo and dirty tracking exist |
| M3 — Media/platform | MD-01–06, PL-08, PL-12, PL-14–18, IM-02/03 | Video works or degrades; FRUA music; outdoor combat; DPI/input; 3-OS QA | In progress; fullscreen, window state, vsync and HiDPI flag exist |
| M4 — Release 1.0 | RE-02–05, RE-09–10, docs, beta, signing, checklist | Signed/notarized artifacts; no P0 open; beta triaged; docs current | Partial; release/tag workflows, checksums, version stamping, notices, crash log, local ad-hoc-signed macOS bundles, docs build and checklist exist; no signed release or hosted Pages deployment |
| M5 — 1.1 | Completeness IDs | Items done or explicitly declined | Deferred |

The critical path is M2 (editor), with M1 and M3 parallel after their shared proof infrastructure. Do not start long-tail P2 items before 1.0 unless cheap.

## 5. Verification

| Layer | Command or owner | Requirement |
|---|---|---|
| Unit | `dotnet test dotnet/UAF.slnx -c Release` | All tests pass; current baseline is in [STATUS.md](STATUS.md) |
| Oracle | `oracle-cpp.yml`, `GpdlOracleDiffTests`, importer diff | C++ reference output remains ground truth |
| Serialization | `UAF.Serialization.Tests`, `SaveGameFixpointTests`, round-trip tests | No lost fields; second save is a byte fixpoint |
| Corpus | `python3 tools/corpus-report.py [--require]` | Required mode fails loudly when a corpus item is absent |
| Docs | `mkdocs build --strict` | Site builds without broken links or warnings |
| Release | `tools/release.sh`, tag workflow, [RELEASE.md](RELEASE.md) | Checksums verify; signed packages once credentials exist |

CI and review rules:

- Do not silently skip corpus tests. Hosted CI fetches only `dc-default`; broader corpus coverage must be explicit.
- The .NET workflow runs Linux, Windows and macOS (currently red on Windows/Ubuntu — see [STATUS.md](STATUS.md)); the oracle workflow remains the reference build and golden check.
- Every P0 gap gets a test that fails before and passes after; every refusal names the version and reason; every divergence is listed in [DIVERGENCES.md](DIVERGENCES.md).

### Visual gates

| Gate | When | Pass condition |
|---|---|---|
| V0 — Smoke frame | Every change touching rendering/UI | Not blank; expected screen; no binding error text |
| V1 — Player scenes | Every player milestone | Reviewed against reference for layout, fonts, colour and content |
| V2 — Editor scenes | Every editor milestone | Each pane at 100% and 200%, empty and populated; no clipping, overlap or dead controls; keyboard reachable |
| V3 — Motion | Combat, spell, guided-tour or movie milestones | Short recordings match reference timing closely enough to feel the same |
| V4 — Platform matrix | Before 0.95 and 1.0 | Same scenes on Windows, macOS Intel/ARM, Linux X11/Wayland and case-sensitive filesystem |
| V5 — Failure review | Any failed gate | Failing frame plus written cause; fixed or accepted in `DIVERGENCES.md` |

Tools: `UAFcoreApp --dump` (raw RGBA plus `.dim`; `tools/dev-screenshots.py` converts to PNG), the headless editor screenshot tests (including isometric/artwork capture tests), `tools/dev-screenshots.py` and `tools/compare-screenshots.py`. Captures stay in gitignored `dev-screenshots/` unless a fixture is deliberately committed.

## 6. Documentation map

| File | Role |
|---|---|
| [STATUS.md](STATUS.md) | Measured live state and verification limits |
| [PLAN.md](PLAN.md) | Scope, constraints, open work, milestones and verification (this file) |
| [HISTORY.md](HISTORY.md) | Short milestone timeline |
| [status-matrix.md](status-matrix.md) | Generated event, GPDL, editor, media and corpus coverage |
| [PERFORMANCE.md](PERFORMANCE.md) | Software framebuffer benchmark baseline and budgets |
| [SCREENSHOTS.md](SCREENSHOTS.md) | Visual review workflow and capture commands |
| [SERIALIZATION.md](SERIALIZATION.md) | File-format reference and invariants |
| [MIGRATION.md](MIGRATION.md) | Design migration guide |
| [DIVERGENCES.md](DIVERGENCES.md) | Accepted differences from the reference |
| [CONTRIBUTING.md](CONTRIBUTING.md) | Build, test, oracle and change rules |
| [RELEASE.md](RELEASE.md) | 1.0 release checklist and signing status |
| [PORTING-PLAN.md](PORTING-PLAN.md) | Redirect to the current plan and archived porting log |
| [adr/](adr/README.md) | Architecture decisions |
| [archive/](archive/README.md) | Retired plans and format archaeology |
