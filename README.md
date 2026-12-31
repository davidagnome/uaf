# Dungeon Craft

Updated emulator of Forgotten Realms: Unlimited Adventures (FRUA), a computer game released in 1993.

This is the official code repository of Dungeon Craft. It contains the original Windows C++ game
and editor, and the active .NET 10 cross-platform port:

* **`UAFcoreApp`** (engine library `UAFcore`) — the game, on SDL3.
* **`UAFedit`** — the design editor, on Avalonia.
* **`UAF.Serialization`** — the byte-compatible design file layer shared by both.

The port reads the design versions the original tools accept for the record shapes it implements
and writes the current format; known legacy-shape refusals are documented in
[`docs/MIGRATION.md`](docs/MIGRATION.md). Measured state is in [`docs/STATUS.md`](docs/STATUS.md),
the forward plan in [`docs/PLAN.md`](docs/PLAN.md), and the timeline in
[`docs/HISTORY.md`](docs/HISTORY.md).

Previously known as Unlimited Adventures Forever / UAForever (UAF).

## Playing and editing

Build or run the port from `dotnet/`:

```bash
dotnet run --project dotnet/src/UAFcore.App -c Release -- path/to/Design.dsn
dotnet run --project dotnet/src/UAFedit -c Release -- path/to/Design.dsn
```

Launching the player without a design path opens the native design folder picker.

Self-contained packages for Windows, macOS and Linux are produced by `tools/publish.sh` and
`tools/release.sh`. Design authors migrating an existing module should start with
[`docs/MIGRATION.md`](docs/MIGRATION.md).

## Release builds and signing

Local `tools/release.sh` builds write self-contained archives and `SHA256SUMS` to `out/release/`.
macOS `.app` bundles are ad-hoc signed and verified locally, but not Developer ID signed or
notarized; Windows artifacts are unsigned. Unpack macOS zips with Finder/Archive Utility (or
`ditto -x -k`) so the extended signatures survive, then right-click the app and choose Open if
Gatekeeper blocks it (or approve it in System Settings → Privacy & Security). On Windows, choose
More info → Run anyway at the SmartScreen prompt. Current build and CI state is recorded in
[`docs/STATUS.md`](docs/STATUS.md); signing work is tracked as RE-02/RE-03 in `docs/PLAN.md`.

## Folders

* `dotnet` — the .NET 10 cross-platform port (game, editor, serialization, rules, scripting, media)
* `src` — the legacy C++ reference implementation, used as the oracle
* `UAFWin` / `UAFWinEd` — latest compiled Windows binaries
* `oracle` — C++ JSON dumper and golden fixtures used to validate the port
* `tools` — publish, release and oracle helper scripts
* `docs` — [`STATUS.md`](docs/STATUS.md), [`PLAN.md`](docs/PLAN.md),
  [`HISTORY.md`](docs/HISTORY.md), [`status-matrix.md`](docs/status-matrix.md),
  [`PERFORMANCE.md`](docs/PERFORMANCE.md), [`SCREENSHOTS.md`](docs/SCREENSHOTS.md),
  [`SERIALIZATION.md`](docs/SERIALIZATION.md), [`MIGRATION.md`](docs/MIGRATION.md),
  [`CONTRIBUTING.md`](docs/CONTRIBUTING.md), [`DIVERGENCES.md`](docs/DIVERGENCES.md),
  [`RELEASE.md`](docs/RELEASE.md), the [`ADRs`](docs/adr/README.md) and the
  [`archive`](docs/archive/) of retired plans
* [`THIRD-PARTY-NOTICES.md`](THIRD-PARTY-NOTICES.md) — bundled dependency licences and the GPL
  source offer
* `WebGLBuild` — WebGL and the Unity game engine

## Links

* https://uaf.sourceforge.net/ — former official code repository; now links here
* https://sourceforge.net/projects/uaf/ — project homepage and news
* https://forums.goldbox.games/index.php — forum
* https://gitter.im/uaf-gitter/community — chat room
* https://grannypron.github.io/uaf/ — documentation site built with MkDocs; the `Docs` workflow
  is configured to deploy it from `docs/` (currently failing because GitHub Pages is not enabled
  on this repository; see `docs/STATUS.md`)
