# Contributing

This is the .NET 10 port of Dungeon Craft. The C++ reference in `src/` is the oracle, not a second
implementation to maintain.

## Build and test

Prerequisites: the .NET 10 SDK. SDL3, SDL3_image and SDL3_ttf arrive as NuGet runtime packages, so
no system SDL install is needed.

```bash
dotnet restore dotnet/UAF.slnx
dotnet build dotnet/UAF.slnx -c Release
dotnet test dotnet/UAF.slnx -c Release
```

Run the game and editor:

```bash
dotnet run --project dotnet/src/UAFcore.App -c Release -- path/to/Design.dsn
dotnet run --project dotnet/src/UAFedit -c Release -- path/to/Design.dsn
```

`dotnet/src/UAFedit` also accepts no path; File > New copies the committed modern template.

## Reference data and oracle

`reference/` is gitignored. Tests that need it return early when it is absent, so a local green run
may not have exercised the real corpus. `tools/corpus-report.py` prints what is present; CI puts
the same report in its job summary.

The oracle rig needs a built `UAFWinEd.exe` with the oracle flags and CrossOver (or a Windows host).
See `dotnet/tests/UAFedit.Oracle.Tests/ReferenceEditor.cs`. If the rig is unavailable those tests
return early rather than failing.

## Where things live

| Path | Responsibility |
|---|---|
| `dotnet/src/UAF.Serialization` | File formats, records, readers and writers; no UI or engine types |
| `dotnet/src/UAF.Rules` | Pure rules: dice, combat math, encumbrance, levelling |
| `dotnet/src/UAF.Scripting` | GPDL compiler, virtual machine and Forth |
| `dotnet/src/UAFcore` | Engine, events, combat, save projection |
| `dotnet/src/UAFcore.App` | SDL3 host and command-line entry point |
| `dotnet/src/UAFedit` | Avalonia editor |
| `dotnet/src/UAF.Import.Frua` | Fixed-format FRUA importer |
| `dotnet/tests` | xUnit tests by layer |
| `src` | C++ reference implementation, used as the oracle |
| `docs/STATUS.md` | Measured current state and verification limits |
| `docs/PLAN.md` | Forward plan, open work, milestones and criteria |
| `docs/HISTORY.md` | Short milestone timeline |
| `docs/status-matrix.md` | Generated event/file/dialog coverage |

## Rules for changes

1. **Read the loading branch from its start.** The reference's storing and loading branches are not
   symmetric. A field that reads correctly can still misalign the next record.
2. **Refuse rather than guess.** A writer that cannot represent a shape must throw before touching
   the destination; `DesignSaver` stages every file and moves it into place atomically.
3. **Do not hand-edit generated data.** `docs/status-matrix.md` comes from
   `tools/status-matrix.py`; `DesignVersion.Generated.cs` and the GPDL tables have their own
   checkers.
4. **Tests are the proof.** Every fix in a format path should have a fixture or an oracle diff; a
   passing test whose fixture shares the reader's misreading proves nothing.
5. **Do not commit `reference/` or `Artwork/`.** They are gitignored for licensing and size.
6. **Run the relevant tests before handoff.** For editor work, the headless editor test also
   renders a frame and catches binding/layout failures.

## Plan and status

Read `docs/STATUS.md` for measured state and `docs/PLAN.md` for open work and acceptance
criteria. Work that is not on the plan can still be useful, but record it as a decision or a TODO
rather than silently expanding the 1.0 scope. `docs/status-matrix.md` is generated at HEAD before a
status refresh.
