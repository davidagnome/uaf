# Dungeon Craft — Vision and Delivery Plan

**Status:** Proposed, 2026-11-23  
**Supersedes:** `docs/PORTING-PLAN.md` (archived as `docs/archive/PORTING-PLAN-2026-08-30.md`)  
**Baseline commit:** `86788f5` — “Open a design on the editor's launch when a path is given” (2026-08-30)  
**Audience:** maintainers, contributors, design authors, release engineers

---

## 0. How to read this plan

This is the forward plan for the remaining work on the .NET 10 / C# port of Dungeon Craft.
It replaces the 10,633-line porting log, which is now a historical document. The old plan is
still valuable — it contains the format archaeology and the lessons that made the port possible —
but it is no longer a reliable statement of what is done or what is next.

Three rules govern this document:

1. **The plan is forward-looking.** Historical findings belong in
   [`SERIALIZATION.md`](SERIALIZATION.md) if they are format facts,
   in an ADR if they are decisions, or in the archive if they are simply history. This plan must
   not grow into another lab notebook.
2. **Every status claim has evidence.** A claim is either measured from code (`EventBodyWriter.CanWrite`,
   the VM switch, the test suite) or linked to a test. The old plan's prose counts drifted badly;
   the new plan uses a generated status matrix instead.
3. **Every milestone is accepted visually as well as mechanically.** “Tests pass” is necessary but
   not sufficient. A milestone is done when a person has looked at the rendered game and editor and
   the frames match the vision. This is the plan's *vision-awareness*: the product vision drives
   the workstreams, and screenshots are part of the exit criteria.

**Priority:**

- **P0** — required for 1.0. A 1.0 release without it would break a vision promise.
- **P1** — strongly wanted for 1.0; may slip to 1.1 with a documented caveat.
- **P2** — completeness and polish; explicitly post-1.0 unless it becomes cheap.

**Size:** S = ≤ 3 days, M = 1–2 weeks, L = 3–6 weeks, XL = > 6 weeks. Sizes assume one
experienced engineer who knows the codebase.

---

## 1. Vision

### 1.1 The product

> **Dungeon Craft is the living, cross-platform home of Forgotten Realms: Unlimited Adventures and
> Dungeon Craft designs.** Every design that ever worked should open, play and be editable on
> Windows, macOS and Linux, without data loss. The game should be faithful enough that a 1993
> module feels unchanged; the tools should be good enough for the next generation of authors.

This is a preservation project with a modern surface: the *content* and the *format* are the
product, while the windowing, audio, input and editor UI are allowed to be redesigned.

### 1.2 The four promises

| Promise | What it means | What would break it |
|---|---|---|
| **Every design plays** | Read every version the reference reads, import FRUA modules, execute every event and rule a loadable design can contain | A design opens but silently skips content; an event, spell or script reaches a “not implemented” fallthrough |
| **Every design survives editing** | Open, edit, save and reopen without loss; an upgrade is coherent; a refusal is explicit and explained | A save loses a field, writes an incoherent version mix, or corrupts a design on failure |
| **Every desktop is first-class** | Self-contained builds, native window/audio/input, case-insensitive assets, no Wine | A feature works only on Windows; a path is case-sensitive; a build needs a system .NET |
| **Every claim is proven** | Oracle diffs, round trips, corpus playthroughs, golden frames, visible inspection | “Green” CI that silently skips the corpus; a status count carried forward without re-measuring |

### 1.3 Who it is for

| Persona | Job to be done | Success looks like |
|---|---|---|
| **Player** | Play an existing design, old or new, on any desktop | Opens the design, plays to the end, saves/loads, video and sound work, no visible gaps |
| **Design author** | Edit maps, events, databases, art and scripts; test and publish | Creates a design from scratch, edits every record, saves, playtests, and the reference editor loads it |
| **FRUA importer** | Bring a DOS module into the modern engine | One command/UI flow produces a playable design; art and sound are carried over where possible |
| **Contributor/maintainer** | Change the port without breaking compatibility | Clear architecture, generated status, meaningful tests, no oral history required |

### 1.4 Definition of done (1.0)

1. **Player:** every design in the committed corpus and an expanded community sample opens, plays
   to its end, saves, loads and is visually reviewed. No event type used by a shipped design reaches
   a fallthrough. Video, sound, outdoor combat, spells and scripts behave as the reference does, or
   the divergence is listed and accepted.
2. **Editor:** a new design can be created, every record type edited, validated, saved, reopened and
   played without touching a text editor. A design saved by `UAFedit` loads in `UAFWinEd.exe`
   without a new warning. Undo/redo and atomic saves are present.
3. **Platforms:** signed/notarized, self-contained Windows, macOS (Intel and Apple Silicon) and
   Linux builds are produced by CI from a tag, with checksums and third-party notices.
4. **Proof:** the test suite, corpus playthrough, visual frame suite and release checklist are green
   *and* the corpus tests actually ran (no silent skips).
5. **Documentation:** README, migration guide, contributor guide, ADRs and this plan are current;
   the old plan is archived and linked.

### 1.5 Non-goals

Explicitly out of scope for 1.0, to keep the project shippable:

- New game rules, new classes/races/spells, or rebalancing.
- Changing the design file format beyond what the reference itself writes.
- Multiplayer, cloud saves, accounts, telemetry.
- Mobile, consoles, WebAssembly, VR.
- A general-purpose modding API or plugin marketplace.
- Localisation into languages the original never shipped.
- Replacing the software blitter with a GPU scene graph.
- AI-generated content inside the product.

These can be revisited after 1.0, but they are not “remaining features” and must not enter the
critical path.

---

## 2. Principles and constraints

### 2.1 Engineering principles that earned their place

These are carried forward from the porting log because they are still the rules that keep the
project honest:

1. **Fidelity first where fidelity is the product.** Serialization, rules, event behaviour, GPDL
   and Forth. Redesign freely where the old shape has no value: windowing, audio backend, editor UI.
2. **Read the loading branch, from its start.** Every serialization bug in the port came from
   transcribing a fragment. The storing branch is not the reader.
3. **Refuse rather than guess.** A writer that cannot represent a shape must say so and leave the
   file untouched. A reader that cannot parse a shape must name the version and the field.
4. **Designs are user data.** Build the whole file in memory, write through a staging file, move
   atomically, never overwrite a design the user merely opened, and keep backups on upgrade.
5. **A passing test proves nothing if its fixture shares the code's misreading.** Prefer assertions
   over real data; for visual work, prefer a real reference frame over a self-generated golden.
6. **Render the thing and look at it.** Six shipped defects were invisible to a green suite and
   obvious in one frame. This plan makes that habit a gate, not an anecdote.
7. **Generate tables and status; do not type them.** `DesignVersion`, the GPDL opcodes and the
   strength table are mechanically extracted. The same rule now applies to event/file/dialog
   coverage matrices.
8. **Do not carry a number forward across a turn.** Re-measure or link to the test that owns the
   number. The old plan's “239 of 387” is the cautionary tale.

### 2.2 Architecture constraints

- `UAFcore` is a library; `UAFcore.App` is the SDL3 host. The engine must stay headless-testable.
- `UAFedit` is the Avalonia editor and must not be referenced by the engine.
- `UAF.Serialization` owns the format and the record model. `UAF.Data` holds `DesignConfig`.
- The software framebuffer is the shared rendering contract; only presentation differs.
- Case-insensitive asset resolution is a first-class rule on macOS/Linux.
- The game loop may run synchronously today, but any timed work (animations, guided tours, spell
  expiry) must be expressible in the engine's clock model without blocking the UI.
- Native dependencies are optional at runtime where the product can degrade gracefully
  (FFmpeg, SDL3_image, soundfonts).
- No Windows-only API may reach `UAFcore`, `UAF.Serialization`, `UAF.Rules` or `UAF.Scripting`.

### 2.3 Compatibility contract

| Surface | Contract |
|---|---|
| Design input | Read every version the reference editor/engine reads; the engine-facing floor is `VersionSpellNames` (0.998101), the editor-facing floor is the oldest shape the reference accepts |
| Design output | Write the current shape (5.24 records, 5.26 header) with coherent databases; a saved design must load in the reference editor |
| FRUA input | Import the fixed-format DOS files; deliberate divergences are listed and are improvements, not losses |
| Save games | Read/write the engine's own `.pty`; a save produced by the port must load in the port and preserve every field it read |
| Assets | Case-insensitive resolution; PNG decoded identically; legacy formats via SDL3_image where available |
| Licensing | Project remains GPL v2; optional FFmpeg assembly is GPL v3-compatible and documented |

---

## 3. Verified current state

### 3.1 Snapshot (2026-12-12)

| Fact | Value | Evidence |
|---|---|---|
| HEAD | `0eae3bb` | `git log -1` |
| Last commit | 2026-12-12 | `git log` |
| Port commits | 471 since 2026-07-25 | `git log --since=2026-07-25` |
| Working tree | clean after the modern-template commit | `git status` |
| C# source | ~114,000 lines across 11 projects | `dotnet/src` line count |
| Test suite | **5,759 tests, all passing on macOS arm64** | full `dotnet test` run, 2026-12-12 |
| CI | last known green at the 2026-11-23 baseline; the new commit has not been pushed | `gh run list` |
| Published artifacts | `win-x64`, `osx-arm64`, `osx-x64`, `linux-x64` in `out/publish`; these predate the November fixes | filesystem |
| Editor views | 9 wired tabs (inspector + 8 editing/inspection panes); 131 generated dialog templates not wired | `dotnet/src/UAFedit` |
| Status matrix | Generated from source at `docs/status-matrix.md` | `tools/status-matrix.py` |
| Old plan | 10,633 lines, archived 2026-11-23 | `wc -l docs/archive/PORTING-PLAN-2026-08-30.md` |

Work resumed on 2026-11-23 with 20 commits; HEAD is that day's last commit. The plan below starts
from this baseline. The 2026-11-23 snapshot in the archived plan is historical.

### 3.2 What is already done

| Layer | State | Verification |
|---|---|---|
| **Phase 0 — build + oracle** | Complete | C++ builds in CI; golden JSON committed |
| **Phase 1 — serialization** | Complete for reading and writing the modern shape | Every file kind round-trips; shipped databases byte-identical; Phase 1 exit met |
| **Phase 2 — rules/scripting** | GPDL compiler byte-identical to reference; Forth VM runs the shipped AI script; **370 of 386 sub-opcodes implemented**, 2 callable blocked, 14 unnamed/unreachable | `GpdlOracleDiffTests`, `GpdlVirtualMachineTests`, commit `cb329ee` |
| **Phase 3 — media** | Software framebuffer/blitter, fonts, PNG, audio/MIDI, SDL presentation, movie player abstraction | 399 media tests; headless drivers |
| **Phase 4 — engine** | Playable: design picker, level walk, events, combat with spells/AI, town services, camp (11/12), party menu (12/12), save/load, character creation; **26 event types exercised by the corpus; every event type has an executor, and `PlayMovieEvent` skips cleanly when no video host is installed** | `UAFcore.Tests`, `EventTypeCoverageTests`, manual runs |
| **Combat treasure** | `COMBAT_TREASURE` staged before a fight now merges into the post-combat spoils (items, money and item XP), and the stage clears on win, loss or flight | `CombatAftermathTests`, `Game.SettleCombat` |
| **Event writers** | All 42 event types a design can contain write; `InnEvent`/`GPDLEvent` have no serialized shape | `EventWriterCorpusTests`, `RemainingEventWriterTests` |
| **Legacy level IDs** | `LoadedDesign.Level` upgrades the template's numeric event keys through the design databases; the raw codec refuses without them, by design | `LevelLegacyUpgradeTests` |
| **Character effects** | Runtime spell effects are projected into the savegame and restored without replaying the stacking rules | `SaveGameProjectionTests`, `SpellEffectList.Restore` |
| **Party speed** | Saved and loaded; a fight starts at the party's speed and the SPEED menu writes back to it | `SaveGameProjectionTests`, `CombatSessionTests` |
| **Performance baseline** | `UAFcoreApp --benchmark`; `SomethingWild` at 0.72 ms/frame, 6.3 KB/frame, 14.4 MB live on macOS arm64 | `docs/PERFORMANCE.md` |
| **Screenshot review** | Player frames via `tools/dev-screenshots.py`; editor frame via the headless Skia test; `tools/compare-screenshots.py` for a port-vs-reference diff; captures land in gitignored `dev-screenshots/` | `docs/SCREENSHOTS.md` |
| **Editor playtest** | File > Playtest launches the game on the open design, from a published executable or the development project | `GameLauncherTests` |
| **Map editing, first slice** | Wall, blockage, zone, backdrop and step-event brushes/table with per-level undo/redo; wall-slot selection and blockage are shared between the Wall Slots tab and the map toolbar; Duplicate Level copies a level into the first free slot and updates `game.dat`; Delete Level removes the file and table row behind a two-click confirmation; edits survive switching levels, save and a fresh read | `LevelEditTests` |
| **Editor undo** | Item, monster, spell, special-ability and event forms keep undo/redo history; Save and Revert clear it | `ItemDatabaseTests`, `MonsterDatabaseTests`, `SpellEditorTests`, `SpecialAbilityEditorTests`, `EventEditorEditingTests` |
| **Text tokens** | `^D`/`^H`/`^M`, party slots `^1`–`^12`, bare `^`, and global-ASL `^a`–`^z` expand in displayed event text and journal entries; the `^10`–`^12` and `^9`/`^13` edge cases follow the reference's live branch | `TextTokensTests`, `EventTextTests` |
| **Encounter event** | Menu of five options, `allowedUpClose`/`onlyUpClose` filtering, `DecreaseRange`, zero-range result, and combat/talk/escape chains; the approach sprite is not drawn yet | `EventEncounterTests` |
| **Tavern tales and services** | `TAVERN_TALES` collectors feed the tavern; FIGHT/DRINK/LISTEN/EXIT work, drinks accumulate trigger points and chain, and tales are told in order or at random with the once-only rule | `EventTavernTests` |
| **Save fixpoint** | Save → load → save is byte-identical for the checked corpus designs; a refused save is reported rather than treated as a failure | `SaveGameFixpointTests` |
| **Window state** | F11/Alt+Enter toggles fullscreen; size, position and fullscreen mode persist in the user application-data folder and restore on launch | `WindowInputTests`, `WindowStateTests`, `SdlHeadlessTests` |
| **Class creation hook** | `IS_BASECLASS_ALLOWED` runs per baseclass with race and gender; an `N` answer removes the class from creation | `CharacterCreationTests` |
| **Spell caster level** | A spell's `SpellCasterLevel` ability overrides the caster level for a non-combat cast; no/non-numeric answer keeps the caster's own level | `SpellCasterLevelTests` |
| **Constitution hit points** | A new character and training levels receive the class table's constitution bonus per baseclass, clamped to the 25-entry index | `HitDiceBonusTests`, `TrainingTests` |
| **Movie events** | `PlayMovieEvent` passes the filename and mode to a synchronous host hook and chains; no host means skip, which is the no-FFmpeg path | `EventMovieTests` |
| **Inventory** | The screen is wired to the live party; USE (item spell or use-event, charges), DROP (live floor contents, saved and loaded) and IDENTIFY (shop free/paid) run | `EventInventoryScreenTests`, `SaveGameProjectionTests` |
| **Camp QUIT** | Asks `QUIT THE GAME?`; YES stops the run, NO returns to camp | `EventCampTests` |
| **Combat SPEED** | The 1–9 game-speed menu sets the automatic-fight delay; the setting does not end the turn | `CombatSessionTests`, `UAFcore.App` |
| **Phase 5 — editor** | Shell, inspector, level/map view, event editor, database editors for items, monsters, spells and special abilities, settings, cross-reference, save/new; reference editor loads a port-saved design | `UAFedit.*.Tests`, `UAFedit.Oracle.Tests` |
| **Modern template** | File > New copies a modern design (`Bcd5`/`CL5`/`RaceV3`, 5.29 databases, a 5.24 `Level001.lvl`); the reference editor loads a design saved from it without a new warning | `NewDesignTests`, `UAFedit.Oracle.Tests` |
| **Phase 6 — FRUA importer** | End-to-end on `HEIRS`, `TUTORIAL`, `SL4-FATH`; oracle diff harness green; monster/NPC/class improvements over reference | `FruaImportOracleDiffTests`, `FruaImportLoadsTests` |
| **Phase 7 — packaging** | Case-insensitive assets, self-contained publish, Windows/macOS/Linux packaging, migration guide, window scaling; `tools/release.sh` writes `SHA256SUMS` and the tag workflow publishes it | `tools/release.sh`, `.github/workflows/release.yml`, `out/publish` |

### 3.3 Truth-up: where the old plan is wrong

The old plan is a log, not a current status. These discrepancies matter because they distort the
remaining-work estimate. The archive keeps the full history; this table is the current correction.

| Old claim | Measured now | Evidence |
|---|---|---|
| “239 of 387 GPDL sub-opcodes” | **370 of 386 implemented**, 2 callable blocked, 14 unnamed/unreachable | `GpdlVirtualMachine` switch; commit `cb329ee` |
| “30 of 44 event types write” | **42 write**, 2 have no serialized shape (`InnEvent`, `GPDLEvent`) | `EventBodyWriter.CanWrite` |
| “Phases 5 and 7 have not started” | Both started; editor has 9 wired tabs; Phase 7 has packaging | `docs/PORTING-PLAN.md` later sections; code |
| “Combat results screen not ported” | `SettleCombat`/`CombatAftermath` implements XP, loot and the treasure screen | `Game.cs`, `CombatAftermath.cs` |
| “Party time / `ProcessTimeSensitiveData` not ported” | `PartyTime.Advance` is implemented and wired through `Runner.ProcessTime` | `Game.cs:495`, `PartyTime.cs` |
| “`RDRCOMP`/`RDREXEC` not ported” | Implemented as `DiceFormula` | `UAF.Rules/DiceFormula.cs` |
| “`DefaultDesign`'s `game.dat` cannot be read” | Reads; round-trip compares 5 files; 4 files still refuse (`baseclass.dat` Bcd1, `classes.dat` CL1, `races.dat` RaceV1, `Level000.lvl`) | `RoundTripTests` output |
| “148 GPDL sub-opcodes” | 16 enum names unimplemented; only 2 named/callable | VM switch |
| “The Forth VM is partial” | Complete, including `RunTHINK` and six filters | `ForthMachine`, tests |
| “`$GET_CHAR_EFFAC` unported” | Ported | test history; doc correction |
| “`DefaultDesign` refused on all writable files” | Still true for the legacy fixture (refused on 4, above); File > New now copies a modern template, which saves coherently | `RoundTripTests`, `NewDesignTests` |

**Action:** before any new feature work, replace prose counts in code comments and docs with links
to the generated matrix (QA-01) and correct the stale comments cited above (QA-07). The current
matrix is [`status-matrix.md`](status-matrix.md), produced by `tools/status-matrix.py`.

### 3.4 What the current state means

The hard, high-risk port — the byte-compatible archive, the scripting VMs, the data model, the
importer — is **done and oracle-backed**. What remains is mostly:

1. A **small number of player-visible gaps** concentrated in inventory/camp commands, a few combat
   options, turn undead, outdoor maps, video and a handful of script hooks.
2. A **large editor gap**: the main panes work, but the 118 MFC dialogs have not been turned into
   workflows. Map editing has its first slice (walls, blockage, zones, backdrops and step events,
   with per-level undo/redo); wall-slot selection now drives the paint tool, but overlay art is
   still not previewed, and level add/delete/reorder, cell contents, the access overlay and a
   shared undo history remain open. The legacy fixture still cannot be fully saved; File > New
   now starts from a modern template instead.
3. **Platform polish**: FFmpeg, XMI, high-DPI/input, signing/notarization, real-hardware QA.
4. **Truth maintenance**: stale comments, corpus tests that silently skip in CI, and a plan that
   no longer reflects the code.

That is a very different shape from “the port is 75% done” in the abstract. The remaining effort is
**concentrated in the editor and release engineering**, not in the format layer.

---

## 4. Workstreams and tasks

The IDs below are referenced by milestones and tests. “Confidence” says whether the gap is
confirmed by code, likely but unverified, or a verification task.

### 4.1 Serialization and compatibility (SR)

| ID | Gap | Conf. | P | Size | Depends | Acceptance |
|---|---|---|---|---|---|---|
| **SR-01** | ~~Five event types have readers but no writers~~ — **done 2026-11-23**: `FlowControl`, `HealParty`, `JournalEvent`, `PlayMovieEvent`, `TakePartyItems` write and round-trip | — | — | — | — | `RemainingEventWriterTests` |
| **SR-02** | **Modern template done 2026-12-12**: File > New no longer inherits the legacy `Bcd1`/`CL1`/`RaceV1` databases. **Still open:** converting an existing legacy design in place — `classes.dat` CL1–CL4, `races.dat` RaceV1–V2 and `baseclass.dat` Bcd1 still refuse to write, and Bcd1 has no guided migration yet | Partial | P0 | L | — | CL/Race conversions match reference; Bcd1 has a guided migration and a documented policy |
| **SR-03** | ~~`DefaultDesign`'s `Level000.lvl` refuses numeric event keys~~ — **the editor path works 2026-11-23**: `LoadedDesign.Level` runs `EventIdUpgrade` against the databases and the level writes. The raw codec still refuses, by design | — | — | — | — | `LevelLegacyUpgradeTests` |
| **SR-04** | Very old reader branches refused: `GLOBAL_STATS` < 0.661 vault, 0.6991–0.842 spell-special, `MONEY_SACK` < 0.911, packed spell parameters, `spellLimitsType` < 0.780 | Confirmed | P1/P2 | M | — | Each either implemented with a real fixture or formally documented as matching a reference refusal |
| **SR-05** | `PIC_DATA::SetDefaults` unported; constructing a `PIC_DATA` from an int is needed to write some character/monster records | Likely | P1 | S | — | New `.chr`/record writes with a defaulted picture; test |
| **SR-06** | `EncodeOldDicePlusText` unported; legacy dice shapes cannot be written | Confirmed | P2 | S | — | Only if an editor path needs legacy output; otherwise document |
| **SR-07** | `SPECIAL_ABILITIES` name/type overload unported; trailing block in `traits.dat`/`spellgroups.dat` refused | Confirmed | P2 | S | — | Reader/writer with fixture, or explicit documented refusal |
| **SR-08** | Legacy event `characterID` cannot be resolved: the NPC roster is read past, not into | Confirmed | P1 | S/M | — | Positive character keys resolve; `LegacyIds` clears; level writer accepts |
| **SR-09** | Round-trip/fixpoint coverage is not yet every file of every design, and fuzzing is narrow | Likely | P0 | M | — | All corpus files round-trip or are refused with reason; second save is a byte fixpoint; property tests for archive |
| **SR-10** | Some test comments and code comments claim “not ported” for features that now work | Confirmed | P0 | S | QA-01 | Comments corrected or linked to tests; no false “not ported” in touched files |
| **SR-11** | `DefaultDesign` short-read tolerance: verify it is genuinely fixed and guarded | Verify | P1 | S | — | `TruncatedGameDataTests` covers both framings; no regression |

**Approach notes.** SR-02 is the pivotal one. The reference itself refuses `Bcd1`, so the port
should not invent a byte-level conversion for it; instead:

- Ship a **modern template** with `Bcd5`/`CL5`/`RaceV3` and a modern `Level001.lvl`.
- Offer a **guided migration** for old `Bcd1` designs: import `baseclass.txt` or explicitly
  acknowledge that the file stays legacy and the design cannot be fully upgraded.
- Implement the editor-only CL/Race conversions so designs like `DefaultDesign` can be modernized
  without a reference round trip.

### 4.2 Player and engine (PL)

| ID | Gap | Conf. | P | Size | Depends | Acceptance |
|---|---|---|---|---|---|---|
| **PL-01** | ~~Inventory `USE`~~ — **done 2026-11-23**: item spell or use-event, charge spent first | — | — | — | — | `EventInventoryScreenTests` |
| **PL-02** | ~~Inventory `DROP`~~ — **done 2026-11-23** for ordinary items, including live floor contents and save/load; money's quantity prompt remains | — | — | — | — | `EventInventoryScreenTests`, `SaveGameProjectionTests` |
| **PL-03** | ~~Inventory `IDENTIFY`~~ — **done 2026-11-23** for the shop's free/paid service; the character `IDENTIFY` script hook remains | — | — | — | — | `EventInventoryScreenTests` |
| **PL-04** | ~~Camp `QUIT`~~ — **done 2026-11-23**: confirmation, then the host stops the run | — | — | — | — | `EventCampTests` |
| **PL-05** | ~~Combat `SPEED`~~ — **done 2026-11-23**: 1–9 menu sets `CombatSession.Speed`; the host uses it as the auto-fight delay | — | — | — | — | `CombatSessionTests` |
| **PL-06** | ~~Combat spell aim for `SelectedByCount`, `TouchedTargets`, `SelectByHitDice`~~ — **already implemented** in `BeginSpellTargeting`; the old comment was stale | — | — | — | — | `CombatSessionTests`; visual |
| **PL-07** | Monster spell target choice via Forth | Confirmed | P1 | M | Forth | AI uses the design's script; legal fallback; test |
| **PL-08** | Turn undead summary + `TURN_ATTEMPT` hook: `GetAdjSkillValue(Skill_Turn)`, the `SA_Turn` integer table, per-monster `TURN_DATA` (`successDie`, min/max affected, whatToDo, numToTurn), the script hook, and the application half already in `TurnUndead` | Confirmed | P1 | L | PL-22 (skill computation) | A cleric's turn level and per-type counts match the reference; the design's `TURN_ATTEMPT` script filters categories; test |
| **PL-09** | Level drain (`PreDrainLevel`) | Confirmed | P1 | M | — | Drain and restore across save/load; reference behaviour |
| **PL-10** | ~~Text token expander (`^D`, `^a`–`^z`)~~ — **done 2026-12-12**: `TextTokens.Expand` implements `PreProcessText`, wired to displayed event text and journal collection | — | — | — | — | `TextTokensTests`, `EventTextTests` |
| **PL-11** | ~~`EncounterEvent` (monsters approach) and `TavernTales` inert~~ — **done 2026-12-12**: the encounter menu, distance filtering and speed branches execute; `TavernTales` collectors feed the tavern, and DRINK/LISTEN consume the tales. The approach sprite is still not drawn | — | — | — | — | `EventEncounterTests`, `EventTavernTests` |
| **PL-12** | **Event execution done 2026-12-12:** `PlayMovieEvent` hands the file and mode to the host and chains; a null host skips it. **Still open:** the FFmpeg decoder assembly and presentation (MD-01) | Partial | P1 | M | MD-01 | Movie plays, skips, or degrades cleanly without FFmpeg |
| **PL-13** | Several events sharing one cell (`EVENT_CONTROL` cell chain) | Confirmed | P1 | S/M | — | All events on a cell fire in order; test |
| **PL-14** | `GenerateOutdoorCombatMap` and wilderness tile groups (`DBL_HIGH_*`/`SGL_HIGH_*`, 100–134) | Confirmed | P1 | L | — | Outdoor encounters generate a wilderness map; synthetic/corpus test |
| **PL-15** | Remaining viewport squares (3 and 4) | Confirmed | P1 | M | — | Visual frame matches reference; no clipped geometry |
| **PL-16** | Combat/guided-tour animation and the engine clock/task model | Confirmed | P1 | L | — | Animations play; guided tour pauses; timed events do not block input |
| **PL-17** | Spell scripts and named hooks: `SpellRecord.Scripts`, `$RUN_*_SCRIPTS`, `SPELL_CASTER_LEVEL`, `DOES_SPELL_ATTACK_SUCCEED`, `SCRIBE_OR_WHATEVER`, begin/end | Confirmed | P1 | L | GPDL host | A design's spell scripts run; tests per hook |
| **PL-18** | `$GREP` / `$WIGGLE` need the Spencer engine; default host throws | Confirmed | P1 | M | — | Reference-compatible patterns/captures; oracle tests |
| **PL-19** | `CompileScript` embedded blob and `BINOP_FETCHTEXT` | Confirmed | P2 | M | — | A design using embedded scripts runs; test |
| **PL-20** | Aura sprite (`AddSprite`/`RemoveSprite`) not drawn | Confirmed | P2 | S | — | Aura overlays render; visual |
| **PL-21** | NPC removal side effects (`DCNPC_*.chr`, morale restore) | Confirmed | P2 | S | — | Party removal writes/keeps the character as reference does |
| **PL-22** | Small rule/hook completions: `WhoPays` encumbrance, inventory class check/ready hooks, training thief/spell recalcs, `CertainProbability`, current-event picture, `LogicBlock.ProcessLBInput`. **Done 2026-12-13:** rolled-character and training constitution bonuses via `HIT_DICE_LEVEL_BONUS`, `SPELL_CASTER_LEVEL` for non-combat casts, and the character-creation `IS_BASECLASS_ALLOWED` veto. Training thief/spell recalcs remain | Partial | P2 | M | — | Grouped test; each names its reference line |
| **PL-23** | Save/load full-state audit; combat state if the reference supports it. **Done so far:** floor contents, staged combat treasure, character spell effects, party speed, and a save→load→save byte fixpoint over `SomethingWild`, `Case`, `Ambassador's_Letter`, `ci-tier3` and the upstream 5.28 `dc-default` data set | Partial | P0 | M | — | Fixpoint save/load for every corpus design; no lost field |
| **PL-24** | Performance: 60 fps target at 4K scaling and low memory. **Baseline measured 2026-11-23** (`docs/PERFORMANCE.md`); CI regression gate and 4K presentation measurement remain | Verify | P0 | M | — | Benchmark suite; frame budget documented; no regression gate |
| **PL-26** | Inventory polish: gray the command entries for the selected row (`ITEMS_MENU_DATA::OnUpdateUI`), the money-drop quantity prompt, and the character `IDENTIFY` script hook | Confirmed | P2 | S | — | A worn item grays DROP, a spent wand grays USE, money opens the quantity prompt, `IDENTIFY` scripts run |

**Approach notes.** PL-01/02/03 are the same screen and should be one work item with three
commands. `DROP` is the expensive one because it needs the mutable `CELL_LEVEL_CONTENTS` table that
`SaveGameProjection` still writes empty; do that first. PL-06 and PL-05 are both combat-menu
completeness and should ship together. PL-08 is larger than the old plan implied: the application
half is written, but the summary needs `GetAdjSkillValue(Skill_Turn)` and `SA_Turn`, so schedule it
with PL-22. PL-17 is the largest engine item; implement it with a test host that records which hook
fired, then wire one hook at a time.

### 4.3 Editor (ED)

The editor is the largest remaining product gap. The current editor is a solid **read/inspect and
record-edit** tool; it is not yet a full authoring environment.

| ID | Gap | Conf. | P | Size | Depends | Acceptance |
|---|---|---|---|---|---|---|
| **ED-01** | Dialog/workflow triage: 131 generated templates, 9 wired tabs, no agreed target UX | Confirmed | P0 | S | — | A committed matrix classifies every dialog as covered/merge/rebuild/retire |
| **ED-02** | Map editing is read-only. **Started 2026-11-23:** wall, blockage, zone, backdrop and step-event editing with per-level undo/redo and save. **2026-12-12:** wall-slot selection and blockage are shared with the map toolbar. **2026-12-13:** Duplicate Level copies the grid/tables/events and adds the `game.dat` row; Delete Level removes the file and table row behind a two-click confirmation. Still open: overlay preview, cell contents, reorder levels, access overlay | Partial | P0 | L | ED-01 | Paint walls/doors/overlays/backgrounds/blockage/zones/step events; add/delete/reorder levels; undo |
| **ED-03** | Undo/redo, dirty tracking and crash recovery. **Started:** map edits have per-level undo/redo; **2026-12-12:** item, monster, spell and special-ability forms and the event editor have undo/redo with Save/Revert clearing the history. **Still open:** one shared cross-pane history, and crash recovery | Partial | P0 | L | ED-02 | Every edit is undoable/redoable; a crash does not lose an unsaved design |
| **ED-04** | Shared pickers: art, sound, item, monster, spell, NPC, key, ability | Confirmed | P0 | M/L | ED-01 | Every picker opens, filters, previews and returns a valid key |
| **ED-05** | Event editor completeness for every event type a design can contain (42; `InnEvent`/`GPDLEvent` have no serialized shape), subdialogs, chains, triggers, global events, logic blocks | Partial | P0 | L | ED-04 | Every editable type can be created/edited; chain preview; validation |
| **ED-06** | Database editors: all fields for items, monsters, spells, classes, races, abilities, traits, spellgroups, special abilities | Partial | P0 | L | ED-04 | Every field in the record model is editable; save/reopen |
| **ED-07** | Character/NPC editor | Confirmed | P0 | M | ED-04 | Edit/create a character; save; playtest |
| **ED-08** | Art/sound browser, preview, import | Confirmed | P0 | M | ED-04 | Browse design assets, preview, assign, replace |
| **ED-09** | Script editor with GPDL compile/check and error list | Partial | P1 | M | — | Compile errors shown with line numbers |
| **ED-10** | Validation panel: links, missing assets, broken keys, scripts, version coherence | Confirmed | P0 | M | ED-05/06 | Pre-save report; blocks only on real errors; warnings explained |
| **ED-11** | ~~Playtest from editor~~ — **done 2026-11-23**: File > Playtest launches `UAFcoreApp` or `dotnet run` on the open design | — | — | — | — | `GameLauncherTests` |
| **ED-12** | Save/upgrade UX: atomic writes, backups, legacy conversion, reference-load check, bulk upgrade | Partial | P0 | M | SR-02/03 | Save never corrupts; upgrade is explained; reference opens the result |
| **ED-13** | ~~Modern template/new design: no Bcd1/CL1/RaceV1 in new designs~~ — **done 2026-12-12**: `dotnet/src/UAFedit/DefaultDesign.dsn` is a modern template committed with the editor, copied beside the executable and preferred by `DesignTemplate.Locate`; the legacy fixture stays in `src/UAFWinEd` | — | — | — | — | `NewDesignTests`, `UAFedit.Oracle.Tests` |
| **ED-14** | FRUA import wizard + batch/CLI | Confirmed | P1 | M | IM-01 | Import from the UI and command line with progress/errors |
| **ED-15** | Preferences, recent files, window state, help/about | Confirmed | P1 | S | — | Persist across launches |
| **ED-16** | Cross-platform UI QA, keyboard navigation, accessibility | Confirmed | P1 | M | — | Screenshots at 100%/200% on 3 OS; keyboard reachable |
| **ED-17** | Access overlay and other reference map modes | Confirmed | P2 | S | — | Access mode renders; test |

**Approach notes — the editor must not be a 1:1 MFC clone.** The generated AXAML is a layout
reference, not a shipping UI. Build **workflows**:

1. **Design home** — open/new/recent, design identity, settings, status, validation summary.
2. **Levels & maps** — level list, visual map editor, wall/door/overlay/background/blockage tools,
   zones, step events, entry points, cell contents, access overlay.
3. **Events** — event list, inspector, type-specific panels, chain graph, triggers, global events,
   logic blocks.
4. **Databases** — one editor shell with record lists and typed forms for items, monsters, spells,
   classes, races, abilities, traits, spellgroups, special abilities.
5. **Characters & NPCs** — party/NPC rosters, character sheet, inventory, spells.
6. **Art & sound** — browser, preview, assignment, import.
7. **Scripts** — GPDL source, compile, test, error list.
8. **Import/export** — FRUA wizard, design package export.
9. **Playtest** — launch, return, compare.
10. **Preferences/help** — platform, paths, audio, input, about.

The 131 generated templates map into these workflows; many will be retired rather than ported.
ED-01 is the decision that prevents months of accidental dialog cloning.

### 4.4 Media and platform (MD)

| ID | Gap | Conf. | P | Size | Depends | Acceptance |
|---|---|---|---|---|---|---|
| **MD-01** | FFmpeg decoder assembly (optional, packaged, licensed) | Confirmed | P1 | M | — | `.avi` movies decode; no-FFmpeg build degrades to a skipped cutscene |
| **MD-02** | XMI→MIDI conversion for FRUA; sound/music import | Confirmed | P1 | M | — | FRUA `.XMI` plays via MeltySynth; import test |
| **MD-03** | PSD decoder | Confirmed | P2 | S | — | Only if a design needs it; document otherwise |
| **MD-04** | High-DPI/retina, fullscreen, vsync, window persistence. **Fullscreen, persistence, vsync and the high-density window flag done 2026-12-13:** F11/Alt+Enter toggle presentation, size/position/fullscreen are saved per user and restored, and the SDL renderer requests vsync with the HiDPI flag. **Still open:** actual high-DPI/retina screenshot review and frame pacing on each OS | Partial | P1 | M | — | 100%/200% screenshots on 3 OS; frame pacing |
| **MD-05** | Gamepad/touch input and key remapping | Confirmed | P1 | M | — | Controller and touch drive the game; bindings persist |
| **MD-06** | Audio polish: soundfont discovery, missing files, volumes, queues | Partial | P1 | S | — | No crash on missing sound; volume/pause correct |
| **MD-07** | Performance benchmarks and budgets | Confirmed | P0 | M | — | CI benchmark; 60 fps at target; memory budget |
| **MD-08** | Real-hardware QA matrix | Confirmed | P0 | S/M | — | Windows 10/11, macOS Intel/ARM, Linux X11/Wayland, case-sensitive FS, audio devices |

**Approach notes.** FFmpeg is the only heavy native dependency and the only GPL v3 link. Keep it in
`UAF.Media.Video.FFmpeg` (or equivalent), load it only if present, and ship a build without it for
users who cannot accept the licence. The movie player abstraction already exists; the work is the
adapter, native packaging and tests. MD-02 may be as simple as a converter plus importer wiring, but
verify XMI variants first.

### 4.5 Importer (IM)

| ID | Gap | Conf. | P | Size | Depends | Acceptance |
|---|---|---|---|---|---|---|
| **IM-01** | Import UI/batch/CLI, progress and error reporting | Confirmed | P1 | M | — | One flow imports a design; failures name the file and reason |
| **IM-02** | `.GLB` unpack, PCX/LBM decode, art naming (beyond the reference) | Confirmed | P2 | L | — | Imported designs carry their art without a manual extraction step |
| **IM-03** | FRUA sound/music import | Confirmed | P1 | M | MD-02 | Sounds/music referenced by imported events play |
| **IM-04** | Corpus e2e: `HEIRS`, `TUTORIAL`, `SL4-FATH`, `RUNELORD`; oracle diff in CI | Partial | P0 | M | — | Four designs import, load and play; diff explained |
| **IM-05** | Imported design play/save/load | Confirmed | P0 | S/M | IM-04 | Imported design survives a full loop |
| **IM-06** | Known divergences/migration docs | Partial | P1 | S | — | Document lists every deliberate improvement/loss |

### 4.6 Release and operations (RE)

| ID | Gap | Conf. | P | Size | Depends | Acceptance |
|---|---|---|---|---|---|---|
| **RE-01** | ~~Commit editor packaging; release CI on tags; checksums; version stamping~~ — **done 2026-12-12**: `tools/release.sh` emits `SHA256SUMS`; `.github/workflows/release.yml` builds every RID on a `v*` tag, verifies the checksums and attaches the artifacts and checksum file to the GitHub release | — | — | — | — | `tools/release.sh`, `.github/workflows/release.yml` |
| **RE-02** | macOS signing and notarization | Confirmed | P0 | M | RE-01 | `spctl` accepts the `.app`; notarization ticket stapled |
| **RE-03** | Windows MSIX/signing | Confirmed | P1 | M | RE-01 | Signed installer or zip with SmartScreen reputation plan |
| **RE-04** | Linux AppImage/Flatpak | Confirmed | P1 | M | RE-01 | At least one portable package; both if time |
| **RE-05** | First-run/error UX (design picker, missing config, bad design) | Partial | P1 | S | — | A new user can open a design without reading a log |
| **RE-06** | ~~Crash logs and diagnostics~~ — **done 2026-12-13**: both hosts install `CrashLog.Install`, which appends the exception, runtime and OS to `UAFCrash.txt` beside the app (falling back to the user application-data folder) | — | — | — | — | `CrashLogTests` |
| **RE-07** | ~~License notices/source offer (GPL v2, optional FFmpeg GPL v3)~~ — **done 2026-12-13**: `THIRD-PARTY-NOTICES.md` lists the runtime/UI/media/test dependencies, the GPL v2 source offer and the FFmpeg optional-assembly policy | — | — | — | — | `THIRD-PARTY-NOTICES.md` |
| **RE-08** | ~~README, docs site, contributor guide~~ — **done 2026-12-13**: `docs/CONTRIBUTING.md` covers build/test/oracle, and `.github/workflows/pages.yml` builds the MkDocs site and deploys it to GitHub Pages from `master` (Pages must use the GitHub Actions source) | — | — | — | — | `docs/CONTRIBUTING.md`, `.github/workflows/pages.yml` |
| **RE-09** | Beta program and feedback | Confirmed | P1 | ongoing | — | Designers test real modules; issues triaged |
| **RE-10** | 1.0 release checklist. **Started 2026-12-13:** `docs/RELEASE.md` records the pre-tag checks, tag command, post-release checks and unsigned-build caveat; sign-off remains | Partial | P0 | S | all | Checklist signed; no P0 open |

### 4.7 Quality and documentation (QA)

| ID | Gap | Conf. | P | Size | Depends | Acceptance |
|---|---|---|---|---|---|---|
| **QA-01** | Generated status matrix from code/tests (files, events, GPDL, dialogs, media) | Confirmed | P0 | S | — | `dotnet run` emits a matrix; plan/README link it |
| **QA-02** | Reference visual oracle from a Windows C++ build/CrossOver | Confirmed | P0 | M | — | Reference frames stored for player and editor scenes |
| **QA-03** | Golden frames/screenshots for player and editor. **Player and editor capture harnesses exist** (`tools/dev-screenshots.py`, headless Skia test) and `tools/compare-screenshots.py` compares a port frame to a reference frame; reference captures and the CI gate remain | Partial | P0 | M | QA-02 | Frame hashes + visual review; regressions fail |
| **QA-04** | **Started 2026-12-12:** `tools/corpus-report.py` reports every expected design in the job summary, warns when one is absent, and `workflow_dispatch` can require the corpus. **Still open:** a pinned/cached bundle so the required mode can run on hosted runners | Partial | P0 | S/M | — | CI fails or warns loudly if corpus absent; critical tests ran |
| **QA-05** | Property/fuzz tests for archive/writers/events | Partial | P1 | M | — | Random structures round-trip; malformed input fails cleanly |
| **QA-06** | Performance benchmarks and regression gate | Confirmed | P0 | S/M | — | CI records frame time; budget enforced |
| **QA-07** | Reconcile stale comments/docs/citations | Confirmed | P0 | S | QA-01 | No known-false “not ported” in touched code |
| **QA-08** | Archive old plan; install this plan; update links | Confirmed | P0 | S | — | `docs/PLAN.md` live; old plan in `docs/archive/`; stub keeps links |
| **QA-09** | Test matrix, flaky-test policy, coverage report | Partial | P1 | S | — | Tests grouped by layer; no flaky retries without issue |
| **QA-10** | ~~ADRs for major decisions~~ — **done 2026-12-13**: `docs/adr/` has the six initial records and an index | — | — | — | — | `docs/adr/README.md` |

---

## 5. Delivery plan

### 5.1 Release trains

| Train | Name | Theme | Target |
|---|---|---|---|
| **0.9** | Player Preview | Every shipped design plays end to end; media/platform basics | ~2 months after resumption |
| **0.95** | Editor Preview | New design → edit → save → reference load → playtest | ~4 months |
| **1.0** | Author Release | Complete player + editor + signed packages + docs | ~5–7 months with two engineers |
| **1.1** | Completeness | Long-tail formats, outdoor combat, GLB art, extra polish | post-1.0 |

Timeline assumptions: one full-time engineer, **7–10 months to 1.0**; two engineers splitting
player/editor, **4–6 months**. The ranges are honest; the editor is the variable.

### 5.2 Milestones

| Milestone | Scope | Exit criterion | Duration |
|---|---|---|---|
| **M0 — Truth, archive, baseline** | QA-08, QA-01, QA-07 (start), RE-01, commit working tree, tag baseline | `docs/PLAN.md` live; old plan archived; status matrix committed; CI green | 2–4 days |
| **M1 — Player 0.9** | PL-23, PL-24, QA-02/03/04, MD-07 | Scripted corpus playthrough: no `[not implemented]` for corpus events; 60 fps; visual suite reviewed; 0.9 artifacts built | 8–10 weeks |
| **M2 — Editor 0.95** | ED-01..08, ED-10..13, SR-02, SR-09, IM-01/04/05, QA-03 editor | New design → edit map/events/DBs → validate → save → reference editor opens → playtest; undo/redo; modern template | 12–16 weeks (overlap M1) |
| **M3 — Media/platform** | MD-01..06, PL-08/11/12/14/15/16/17/18 as scheduled, IM-02/03 | Video plays; FRUA music plays; outdoor combat; DPI/input; 3-OS QA matrix | 8–12 weeks (overlap) |
| **M4 — Release 1.0** | RE-02..10, docs, beta, signing, release checklist | Signed/notarized artifacts; no P0 open; beta feedback triaged; docs current | 4–6 weeks |
| **M5 — 1.1** | SR-04/06/07, PL-19..22, ED-17, IM-02, legacy floor | Completeness items done or explicitly declined | post-1.0 |

### 5.3 Critical path and parallel tracks

```
M0 truth/archive
   │
   ├─ M1 player ───────────────┐
   │    (inventory, camp,      │
   │     combat, turn undead,  │
   │     saves, performance)   │
   │                           ├─ M4 release
   ├─ M2 editor ───────────────┤   (signing, beta, docs)
   │    (triage, map tools,    │
   │     pickers, validation,  │
   │     undo, playtest)       │
   │                           │
   └─ M3 media/platform ───────┘
        (FFmpeg, XMI, DPI,
         input, outdoor maps)
```

- **Critical path:** M0 → M2 (editor) → M4. The editor is the long pole.
- **Parallelizable:** M1 and M3 can run alongside M2 after the first two weeks.
- **Do not start** SR-04/06/07, PL-19..22, ED-17, IM-02 before 1.0 unless they become trivially
  cheap; they are completeness, not promise-breaking.

### 5.4 What ships in 0.9 vs 1.0

**0.9 (player preview, unsigned):**
- Player gaps closed for corpus-visible content.
- Full save/load; performance acceptable.
- Video optional (skip if absent); outdoor maps may still be indoor with a warning.
- Editor remains a preview; not the headline.

**1.0 (author release):**
- Editor workflows complete, undo/redo, validation, modern template, import wizard.
- Signed/notarized packages.
- Video and FRUA sound; outdoor combat; core script hooks.
- Docs, migration guide, ADRs, release checklist.

---

## 6. Vision gates: the visual acceptance protocol

The old plan's most valuable habit was “render the thing and look at it.” This section makes that
habit enforceable.

### 6.1 Gate definitions

| Gate | When | What is captured | Pass condition |
|---|---|---|---|
| **V0 — Smoke frame** | Every change set touching rendering/UI | `UAFcoreApp --dump` or editor screenshot | Not blank; expected screen; no binding error text |
| **V1 — Player scene suite** | Every player milestone | Dungeon view, town menu, inventory, combat, spell targeting, treasure, journal, character sheet, save/load, design picker | Reviewed side by side with reference; layout, fonts, colors and content correct |
| **V2 — Editor scene suite** | Every editor milestone | Each workflow pane at 100% and 200% scaling, empty and populated | No clipping, overlap, unreadable text or dead controls; keyboard reachable |
| **V3 — Motion** | Combat/spell/movie milestones | Short recordings/GIFs of combat, spell cast, guided tour, movie | Timing and animation match reference closely enough to feel the same |
| **V4 — Platform matrix** | Before 0.95 and 1.0 | Same scenes on Windows, macOS Intel/ARM, Linux X11/Wayland, case-sensitive FS | No platform-specific visual or layout defect |
| **V5 — Failure review** | Any red gate | The failing frame plus a written cause | Fixed or accepted as a listed divergence; never ignored |

### 6.2 Failure criteria

A frame fails if any of these is visible:

- A black/blank frame or missing art where the reference draws content.
- `[<name> here -- not implemented]` for an event the corpus uses.
- Text clipping, overlap, wrong font, or unreadable contrast.
- A control that is present but dead, or a menu entry that cannot be reached.
- Wrong aspect ratio, stretched pixels, or a letterbox that cuts off UI.
- A dialog that opens behind another window or cannot be dismissed.
- The reference and port disagree on a screen the milestone claims to match, without a written
  divergence note.

### 6.3 Tooling

- `UAFcoreApp --dump <design> <out.png>` for one frame.
- A headless screenshot harness that starts a scripted game state and captures a frame.
- Editor screenshot automation (Avalonia headless or a real display in CI).
- Perceptual hash comparison plus a human/agent visual review; the hash catches drift, the review
  catches “technically not different but visibly wrong.”
- Reference captures from a Windows C++ build under CrossOver or a real Windows VM, stored outside
  the repo if licensing requires, with hashes committed.

---

## 7. Verification strategy

### 7.1 Test layers

| Layer | What it proves | Current state | Remaining work |
|---|---|---|---|
| Unit | Rules, parsers, VM, renderer | Strong (5,759 tests) | Keep green; add for new hooks |
| Oracle diff | C# matches C++ on real data | Strong for serialization, GPDL, importer | Extend to new writers and visual frames |
| Round trip | Load → save → reload loses nothing | Strong on corpus | Every file/design; fuzz; fixpoint in CI |
| Corpus playthrough | Every event/level executes | Partial | Scripted run of all designs; fail on fallthrough |
| Visual | Frames match the product vision | Weak (self-goldens) | Reference oracle + scene suites |
| Performance | Frame budget and memory | Baseline measured (`docs/PERFORMANCE.md`) | CI regression gate; 4K presentation measurement |
| Release | Installers work on clean machines | Partial | Signed packages, clean-VM matrix |

### 7.2 CI rules

1. **No silent corpus skips.** If a test needs `reference/`, CI must fetch a pinned fixture bundle
   or mark the job as incomplete loudly. A green run must never mean “the important tests returned
   early.”
2. **The oracle workflow stays.** C++ build, dump, GPDL goldens and import harness remain the
   ground truth.
3. **The .NET workflow runs all three OS.** Headless SDL drivers are forced; visual tests use
   fixture frames, not a display.
4. **Release workflow on tags.** Build, sign, package, checksum, publish; no manual artifact.
5. **Failure artifacts.** A red test uploads the input, the frame and the log.

### 7.3 Test-count targets

Do not chase a number. Track:
- Every P0 gap has at least one test that fails before and passes after.
- Every visual gate has a stored frame and a review note.
- Every refusal has a test naming the version and reason.
- Every deliberate divergence is listed in `docs/DIVERGENCES.md` (new) or the migration guide.

---

## 8. Risks and mitigations

| Risk | Impact | Mitigation |
|---|---|---|
| **Editor scope explodes** (118 dialogs, perfectionism) | 1.0 slips indefinitely | ED-01 triage; workflow-based UX; P0 only; timebox; generated layouts as reference, not target |
| **Legacy formats with no fixtures** | Silent mis-parse or endless archaeology | Oracle/binary analysis; explicit support floor; refuse rather than guess; document |
| **Visual regressions invisible to tests** | Shipped UI defects | Vision gates; reference frames; human/agent review; frame hashes |
| **FFmpeg GPL v3 and native packaging** | Licence or distribution problem | Optional assembly; consent at build; notices; no-FFmpeg fallback |
| **Signing credentials unavailable** | Unsigned 1.0 | Start RE-02 early; ship unsigned beta; document SmartScreen/Gatekeeper workarounds |
| **Corpus absent in CI** | Green but unproven | QA-04 pinned fixture bundle/cache; fail loudly |
| **Performance of software blitter at 4K** | Not playable on high-DPI | Profile early; dirty rects; nearest-neighbour scaling; frame budget |
| **Data loss on save** | User trust destroyed | Atomic writes, staging, backups, round-trip, reference load |
| **Plan/docs drift again** | Wrong priorities | Generated status matrix; plan hygiene; ADRs; archive |
| **Bus factor** | Abandonment | Small, documented workstreams; tests as specification; contributor guide |
| **Scope creep into new features** | Never ships | Non-goals; P0 gate; “does it serve a promise?” |

---

## 9. Decisions needed

These are the decisions that should be taken before or during M0. Each has a recommended default;
record the final choice as an ADR.

| Decision | Options | Recommendation | Why |
|---|---|---|---|
| **Editor UX** | 1:1 port of 118 MFC dialogs vs workflow-based redesign | **Workflow-based**, generated layouts as reference | The old dialogs are a means, not the product; 1:1 would dominate the schedule |
| **FFmpeg** | Required vs optional assembly | **Optional assembly**, documented GPL v3 | Preserves GPL v2 option and lets a design without movies run on a lean build |
| **Bcd1 policy** | Invent conversion vs modern template + guided migration | **Modern template + guided migration** | The reference itself refuses Bcd1; inventing bytes would diverge |
| **Release order** | Player first vs editor first vs both | **Player 0.9 first**, editor 0.95/1.0 | Proves the core product sooner; editor is the long pole and can run in parallel |
| **Signing** | Signed 1.0 vs unsigned | **Signed**, credentials acquired in M0 | A preservation project should not ask users to bypass Gatekeeper/SmartScreen |
| **Support floor** | Every historical version vs match reference | **Match reference**: engine 0.998101+, editor oldest accepted | Keeps scope finite and behaviour defensible |
| **Beta** | Internal only vs community designers | **Community beta** during 0.95 | Real designs find what fixtures cannot |
| **Docs site** | Keep in repo vs GitHub Pages | **Repo first**, Pages after 1.0 | Avoid a second publishing pipeline before release |

---

## 10. Documentation, archive, and plan hygiene

### 10.1 The old plan is archived

Performed on 2026-11-23:

```bash
mkdir -p docs/archive
git mv docs/PORTING-PLAN.md docs/archive/PORTING-PLAN-2026-08-30.md
```

`docs/archive/README.md` records the archive:

```markdown
# Archived plans

## PORTING-PLAN-2026-08-30.md

The 2026 porting log, archived on 2026-11-23 when the project moved to
[PLAN.md](../PLAN.md). It is the historical record of how the port was
reverse-engineered: the format archaeology, the oracle work, the traps and the
lessons. **It is not a current status document.** Later sections supersede
earlier ones, and several counts in it are stale — see the truth-up table in
PLAN.md §3.3.

Section numbers cited by code comments and external documents (for example
“§3.2” or “§7 Phase 0”) refer to this archived plan. Those sections remain the
authority for the historical details they describe.

Format facts that are still authoritative live in [SERIALIZATION.md](../SERIALIZATION.md).
User-facing migration instructions live in [MIGRATION.md](../MIGRATION.md).
```

This document is installed as `docs/PLAN.md`. The archive operation above is recorded here as the
reference procedure; it was performed on 2026-11-23.

`docs/PORTING-PLAN.md` remains as a short redirect so existing code comments and links do not
break:

```markdown
# Porting plan moved

The porting plan was archived on 2026-11-23. The current plan is [PLAN.md](PLAN.md).
The historical record is
[archive/PORTING-PLAN-2026-08-30.md](archive/PORTING-PLAN-2026-08-30.md), and historical
section numbers cited by code comments refer to that document.

Format facts remain in [SERIALIZATION.md](SERIALIZATION.md); user-facing migration
instructions are in [MIGRATION.md](MIGRATION.md).
```

Update links:

- `README.md` — point “docs” at `PLAN.md`, `SERIALIZATION.md`, `MIGRATION.md`; add `dotnet/`,
  `oracle/` and `tools/` to the folder list.
- `docs/SERIALIZATION.md` — change the “strategy and schedule live in PORTING-PLAN.md” line to
  `PLAN.md`.
- `oracle/golden/README.md` — point at `PLAN.md` §7 (verification).
- Code comments that cite `docs/PORTING-PLAN.md` — leave the redirect working; update on touch,
  not by a mass rewrite. Add the new plan's section numbers only where a comment is already being
  edited.

### 10.2 Plan hygiene rules

1. **This plan stays under ~1,200 lines.** If it grows, something belongs in `SERIALIZATION.md`
   (format fact), `docs/adr/` (decision), `docs/DIVERGENCES.md` (accepted behaviour difference) or
   the archive (history).
2. **Status is generated, not narrated.** `tools/status-matrix` (or a test) emits the event/file/
   dialog/GPDL coverage; the plan links to it.
3. **A milestone update is a diff, not an append.** Replace the milestone row; do not add a new
   “as ported” section.
4. **No number without a command.** Counts in the plan must cite the script/test that produced them.
5. **Every deliberate divergence gets a row** in `docs/DIVERGENCES.md` with the reference line and
   the reason.
6. **ADRs are one page.** Start with: “Use FFmpeg as an optional GPL v3 assembly”, “Workflow-based
   editor”, “Modern template for new designs”, “Bcd1 remains refused”, “SDL3/ppy binding stays”,
   “No GPU abstraction”.

### 10.3 Documentation set after 1.0

| File | Audience | Content |
|---|---|---|
| `README.md` | Everyone | What it is, screenshots, download, build, run |
| `docs/PLAN.md` | Maintainers | This plan |
| `docs/SERIALIZATION.md` | Contributors | Format reference (unchanged role) |
| `docs/MIGRATION.md` | Design authors | How to move a design, what changes |
| `docs/DIVERGENCES.md` | Maintainers/designers | Every deliberate difference from the reference |
| `docs/CONTRIBUTING.md` | Contributors | Build, test, oracle, PR rules, architecture |
| `docs/adr/*.md` | Maintainers | Decisions and their reasons |
| `docs/archive/*` | Historians | Old plans and logs |

---

## 11. Immediate next actions

These are the first ten things to do when implementation starts. They are deliberately small and
mostly unblock the rest.

1. **Review and commit the working tree.** `tools/release.sh` adds editor packaging; confirm the
   change is intended, then commit it as “Package the editor beside the game”. Tag the baseline
   `baseline-2026-08-30` once the tree is clean.
2. **Archive the old plan** (QA-08) exactly as §10.1, install this plan as `docs/PLAN.md`, update
   the README and `SERIALIZATION.md` links, and verify the redirect stub.
3. **Generate the status matrix** (QA-01): event types read/write/execute, files read/write/refuse,
   GPDL sub-opcodes, editor dialogs wired/generated, media formats. Commit it under `docs/status/`.
4. **Correct the truth-up comments** (QA-07) in `Game.cs`, `CombatSession.cs`, `PartyTime.cs`,
   `TurnUndead.cs`, `RoundTripTests` and the old plan's top block references.
5. **Put the corpus in CI** (QA-04): a pinned, cached fixture bundle for `SomethingWild`, `Case`,
   `HEIRS`, `TUTORIAL`, `SL4-FATH`, `RUNELORD` (or a public equivalent), with a loud skip.
6. **Scope turn undead** (PL-08): the old plan implied this was a one-day hook. It is not — the
   summary needs `GetAdjSkillValue(Skill_Turn)`, the `SA_Turn` integer table and per-monster
   `TURN_DATA`. Schedule it with the skill computation (PL-22); the application half is already
   written.
7. **Inventory** — **done 2026-11-23** (PL-01..03): USE, DROP and IDENTIFY run against the live
   party; DROP persists through the savegame tail. Remaining polish (menu gray states, money-drop
   quantity, `IDENTIFY` scripts) is PL-26.
8. **Combat SPEED** — **done 2026-11-23** (PL-05): the 1–9 menu sets the automatic-fight delay.
9. **All five remaining event writers** — **done 2026-11-23** (SR-01): `FlowControl`, `HealParty`,
   `JournalEvent`, `PlayMovieEvent` and `TakePartyItems` write and round-trip.
10. **Create the modern template** (ED-13/SR-02) — **done 2026-12-12**: File > New copies a
    `Bcd5`/`CL5`/`RaceV3` design with a modern level; `NewDesignTests` asserts the save is
    coherent and `UAFedit.Oracle.Tests` asserts the reference opens it without a new warning.

Then start M1 in earnest. Do not begin with the GPDL long tail or GLB art; they are not on the
critical path.

---

## Appendix A — Status matrix template

Commit a generated Markdown/CSV table with these columns:

| Kind | Name | Read | Write | Execute | Test | Note |
|---|---|---|---|---|---|---|
| Event | `FlowControl` | yes | **no** | yes | `FlowControlTests` | SR-01 |
| Event | `PlayMovieEvent` | yes | yes | yes (skips without a host) | `EventMovieTests` | PL-12, SR-01 |
| File | `baseclass.dat Bcd1` | yes | **no** | — | `RoundTripTests` | SR-02 |
| File | `classes.dat CL1` | yes | **no** | — | `RoundTripTests` | SR-02 |
| File | `Level000.lvl` legacy IDs | yes | **no** | — | `RoundTripTests` | SR-03 |
| GPDL | `$RUN_CHAR_PS_SCRIPTS` | — | — | **blocked** | `GpdlVirtualMachineTests` | reference-defined-nowhere |
| Dialog | `IDD_ITEMEDITOR` | — | — | covered by pane | — | ED-01 |
| Media | `AVI` | **no** | — | **no** | — | MD-01 |
| Media | `XMI` | **no** | — | **no** | — | MD-02 |

The matrix is the source of truth for “how far along”; the plan's prose links to it.

## Appendix B — Editor dialog triage

Classify every generated template into one of four buckets. The default is **retire**; a dialog
must earn its way in by supporting a P0 workflow.

| Bucket | Meaning | Examples |
|---|---|---|
| **Covered** | A pane already does the job; template is reference only | `GLOBALDATA`, `ITEMDB`, `MONSTERDB`, `SPELLDB`, `EVENTVIEWER`, `CrossReference`, `ZONEDLG`, `STEPEVENTS`, `ENTRYPOINTDLG` |
| **Merge** | Several dialogs become one modern surface | `BACKGROUNDPICDLG` + `BGSETPIC` + `WALLPICDLG` + `WALLSETPIC` → art picker; `QBUTTONS` + `QLISTBUTTONS` + `QYESNO` → question editor; `CHOOSEMONSTER` + `CHOOSEMONSTERS` + `CHOOSECOMBATMONSTER` → record picker |
| **Rebuild** | Needed, but the MFC layout is wrong for the workflow | `COMBAT`, `COMBATTREASURE`, `SHOP`, `TAVERN`, `TRAININGHALL`, `IMPORTFRUADATA`, `CHARACTEREDITOR` |
| **Retire** | Obsolete, internal or unreachable | `DIALOG1`, `BUTTONS`, `DBUTILS`, `FILEOPENPREVIEW`, `TESTPARTY`, `DESIGNLIST` (replaced by the picker) |

The triage output is a committed CSV with `dialog,workflow,bucket,reason,owner`. ED-01 is done when
every row has a bucket.

## Appendix C — Release checklist (1.0)

- [ ] All P0 gaps closed or explicitly waived with a decision.
- [ ] Test suite green on Windows, macOS (Intel/ARM), Linux; corpus tests actually ran.
- [ ] Player scene suite reviewed on all three OS at 100%/200%.
- [ ] Editor scene suite reviewed; new → edit → validate → save → reference open → playtest.
- [ ] Video/audio tested with a design that uses them; no-FFmpeg fallback tested.
- [ ] Outdoor combat tested; save/load tested inside and outside combat.
- [ ] Signed/notarized macOS app; signed Windows installer/zip; Linux package.
- [ ] `THIRD-PARTY-NOTICES` and GPL source offer present.
- [ ] README, PLAN, MIGRATION, DIVERGENCES, CONTRIBUTING and ADRs current.
- [ ] Old plan archived; redirects working.
- [ ] Release notes published; checksums and known issues listed.

## Appendix D — Definitions

- **Reference:** the C++ `UAFWin`/`UAFWinEd` build in `src/`, used as the oracle.
- **Corpus:** the designs used by tests: committed `DefaultDesign` plus the gitignored
  `reference/` designs (`SomethingWild`, `Case`, `HEIRS`, `TUTORIAL`, `SL4-FATH`, `RUNELORD`).
- **Corpus-visible:** an event type or file shape that at least one shipped design actually uses.
- **Fallthrough:** the runner's “not implemented” path, which a corpus playthrough must never hit
  for corpus-visible content.
- **Fixpoint:** saving a previously saved design produces byte-identical output on the second save.
- **Round trip:** read a file, write it back, read it again; assert no field was lost and the
  decoded model matches.
- **Vision gate:** a screenshot/frame review that a human or vision model performs, not only a hash.
- **Divergence:** a deliberate difference from the reference, listed with the reference line and
  the reason.

---

*End of plan. Keep it short, keep it measured, and look at the frames.*
