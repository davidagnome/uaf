# Release checklist

The 1.0 release checklist, with the commands this repository actually uses. Scope and exit
criteria are in [PLAN.md](PLAN.md); measured state is in [STATUS.md](STATUS.md). A tag is only cut
when every box is checked or explicitly waived.

## Before the tag

- [ ] `dotnet test dotnet/UAF.slnx -c Release` is green on Windows, macOS (Intel/ARM) and Linux.
- [ ] `tools/corpus-report.py --require` passes on the release machine; the corpus tests really ran.
- [ ] `mkdocs build --strict` passes.
- [ ] `tools/release.sh` completes and `out/release/SHA256SUMS` verifies.
- [ ] The player scene suite and editor scene suite have been reviewed at 100% and 200%.
- [ ] No event reachable by a shipped design shows `not implemented`.
- [ ] Save → load → save is a fixpoint on every corpus design in the release build.
- [ ] The reference editor loads a design saved by `UAFedit` without a new warning.
- [ ] New-design flow: File > New → edit → save → reopen → playtest.
- [ ] Video, sound, outdoor combat and save/load have been exercised with a design that uses them.
- [ ] Missing soundfont/FFmpeg produces a clean degradation, not a crash.
- [ ] `THIRD-PARTY-NOTICES.md` matches the shipped dependencies; the GPL source offer is present.
- [ ] `README.md`, `docs/STATUS.md`, `docs/PLAN.md`, `docs/HISTORY.md`, `docs/MIGRATION.md`, `docs/DIVERGENCES.md` and the ADRs are current.
- [ ] No P0 or P1 gap is open without a written waiver.

## Tag

```bash
git tag -a vX.Y.Z -m "Dungeon Craft X.Y.Z"
git push origin vX.Y.Z
```

The `Release` workflow builds all four RIDs, writes and verifies `SHA256SUMS`, and attaches the
artifacts and checksum file to the GitHub release. The tag version is passed to `dotnet publish`
as `-p:Version`, and `UAFcoreApp --version` prints the stamped assembly version. No tagged
`Release` workflow run is recorded yet; current local build and CI details are in
[STATUS.md](STATUS.md).

## After the tag

- [ ] Download the release assets on a clean machine of each OS.
- [ ] Run the game and editor from the downloaded package, not the build tree.
- [ ] Confirm the checksums and the published release notes.
- [ ] Announce the release and archive the checklist for the next train.

## Signing status

macOS notarization and Windows signing require credentials that are not in this repository. Until
RE-02/RE-03 are supplied, macOS `.app` bundles are ad-hoc signed locally by `tools/release.sh`
(verified with `codesign --verify --deep --strict`) but are not notarized; Windows artifacts are
unsigned. The macOS zip is built with `ditto` so the nested ad-hoc signatures survive extraction;
verify an unpacked bundle with `codesign --verify --deep --strict`. The Linux AppImage step only
runs when `appimagetool` is on PATH; locally it was skipped and only the `.tar.gz` was produced.
The repository `README.md` records the Gatekeeper/SmartScreen workaround, and release notes must
repeat it.
