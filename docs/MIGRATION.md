# Migrating designs to the .NET port

This document is for people with existing Dungeon Craft designs (`.dsn` folders) who want to open
them with the new C# port — the game `UAFcoreApp` and the editor `UAFedit`. It assumes you already
have a design that the original Windows tools could open.

## Your design is a folder

A Dungeon Craft design is a directory, not a single file. It contains `Data/` (the databases and
level files: `game.dat`, `items.dat`, `monsters.dat`, `spells.dat`, `Level###.lvl`, and the tagged
databases `ability.dat`, `baseclass.dat`, `classes.dat`, `races.dat`, `spellgroups.dat`,
`traits.dat`, `specialAbilities.dat`), a `Resources/` folder for art and sounds, and a `config.txt`
with the layout and palette settings.

**Copy the folder, do not move it.** The port reads the same files the Windows tools do, but it
writes designs back at the current format version. Keeping the original untouched is the difference
between a mistake and a lost design.

## Reading and writing formats

The port reads the design versions the Windows tools accept (roughly 0.500 through 5.29) for the
record shapes it implements. Saving writes the current format: the design header is 5.26, record
files that embed `PIC_DATA` are 5.24, and tagged databases use their current tags (`AbilityV2`,
`BaseclassV1`, `ClassV1`, `RaceV3`, `SpGrpV3`, `TraitV1`). This matches the original editor's own
behavior: it restamps what it loads and upgrades old records when saving. A design you merely
*open* is not touched; a design you *save* is upgraded.

Some legacy shapes are knowingly refused on read or write rather than guessed at:

- **Old tagged databases:** `baseclass.dat` below `Bcd5` (including `Bcd1`), `classes.dat` `CL1`–`CL4`,
  and `races.dat` `RaceV1` (or older) are refused; the modern template is `Bcd5`/`CL5`/`RaceV3`.
  The reference editor itself refuses `Bcd1` and asks for a re-import of `baseclass.txt`.
- **Legacy special abilities and dice:** pre-0.921 `SPECIAL_ABILITIES` blocks and `DP0`/`DP1` dice
  expressions cannot be written because their conversion (`Specab.cpp:1196`,
  `EncodeOldDicePlusText`) is not ported; a `SPECIAL_ABILITIES` name/type overload in
  `traits.dat`/`spellgroups.dat` is refused on read.
- **Old numeric references and minimal records:** some pre-0.998101 numeric item/spell/race/class
  references, and pre-0.640/0.661 character or monster shapes without an icon or money sack, are
  refused when the missing conversion (`PIC_DATA::SetDefaults`, legacy id resolution) is needed.
- **Very old reader branches:** `GLOBAL_STATS` below 0.661, spell-special branches from
  0.6991–0.842, `MONEY_SACK` below 0.911, packed spell parameters, and `spellLimitsType` below
  0.780 are refused rather than approximated.

The modern template and the supported corpus designs used by the round-trip tests read and save;
see [STATUS.md](STATUS.md) and the open `SR-*` items in [PLAN.md](PLAN.md) for the remaining
conversion gaps.

## Filenames are case-insensitive

Designs were authored on Windows and assume Windows path semantics: a record may name
`WYA_UD_Medieval.png` while the file is actually `wya_ud_medieval.png`. Windows does not care; a
case-sensitive filesystem (Linux, or a case-sensitive APFS volume) does. The port resolves every
constructed filename case-insensitively, so a design loads as-is on any platform. If you *write*
new art from a non-Windows machine, match the case the design already references to avoid ambiguity.

## Running the game

```text
UAFcoreApp path/to/Design.dsn
UAFcoreApp
```

`UAFcoreApp` with a design path opens the design, loads its config and art, and plays it. Launched
with no design path, it opens the native design-folder picker; cancelling exits without error.
`--help` prints usage and `--version` prints the build version. `--dump <raw-path> --steps <n>`
renders one 640×480 frame and exits without a window, writing raw RGBA bytes to `<raw-path>` and the
dimensions to `<raw-path>.dim`; `tools/dev-screenshots.py` converts that to PNG for review. This is
also how the port is smoke-tested on machines with no display.

## Using the editor

`UAFedit` is the Avalonia editor. `UAFedit path/to/Design.dsn` opens that design; launched without a
path it opens an empty editor where `File > Open Design…` or `File > New Design…` starts a design.
It edits levels, events, the item/monster/spell databases and special abilities, and saves — and a
design it saves is read back by the original `UAFWinEd.exe`. `File > New` copies the bundled modern
template into a folder you choose, so the template itself is never overwritten. `File > Playtest`
launches the player on the open design.

## Importing a DOS FRUA design

The importer library `UAF.Import.Frua` reads original Gold-Box-era FRUA designs (the
`GAME001.DAT`, `GEO###.DAT`, `MONST###.DAT`, `STRG###.DAT` format) and converts them into a Dungeon
Craft design directory. There is no editor wizard, batch step or user-facing CLI for importing yet;
the library is wired and tested through the test suite and `tools/frua-import-oracle.sh` compares
it with the reference importer. Import targets an existing template design (which supplies the
rules databases FRUA has no equivalent for). The importer matches the reference on level geometry,
events, and the design header where the reference is correct, and deliberately keeps monster/NPC
identities and trained classes that the reference drops.

## What is not there yet

- **Video cutscenes** (`PlayMovie` events) are dispatched and skipped rather than played — they need
  an FFmpeg binding that has not been written (PL-12, MD-01).
- **Outdoor combat maps** are not generated yet, so wilderness encounters use the indoor map (PL-14).
- **FRUA art and sound** are not extracted: imported art slots are placeholders and sounds are
  dropped, matching the reference importer (IM-02, IM-03). XMI music and PSD art are not decoded.
- **Turn undead** has no automatic table fallback; it relies on the design's `TURN_ATTEMPT` script,
  whose production wiring is still open (PL-08).
- **Partial script/event hooks:** spell-resolution scripts (PL-17), shared-cell event chains
  (PL-13), level drain (PL-09), and some inventory/training hooks (PL-22) remain incomplete.
- The obsolete `InnEvent` and `GPDLEvent` types have no serialized shape; all 42 serializable event
  types have reader/writer/dispatch paths.

None of these stops a design loading; they degrade to a skipped or simpler path. See
[PLAN.md](PLAN.md) for the full open list and [DIVERGENCES.md](DIVERGENCES.md) for deliberate
differences.
