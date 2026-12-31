# Dungeon Craft

This is the .NET 10 cross-platform port of Dungeon Craft and Forgotten Realms: Unlimited
Adventures. The original Windows C++ implementation remains in the repository as the oracle.

- **Game:** `UAFcoreApp`, on SDL3
- **Editor:** `UAFedit`, on Avalonia
- **Format layer:** `UAF.Serialization`, byte-compatible with the original design files

## Start here

- [Current status](STATUS.md)
- [Plan and remaining work](PLAN.md)
- [Milestone history](HISTORY.md)
- [Generated status matrix](status-matrix.md)
- [Design migration](MIGRATION.md)
- [File-format reference](SERIALIZATION.md)
- [Deliberate divergences](DIVERGENCES.md)
- [Contributing](CONTRIBUTING.md)
- [Releasing and signing](RELEASE.md)
- [Performance baseline](PERFORMANCE.md)
- [Screenshot review](SCREENSHOTS.md)
- [Architecture decisions](adr/README.md)
- [Archived plans](archive/README.md)

The upstream source and issue tracker live at <https://github.com/grannypron/uaf>; this
checkout's `origin` remote is <https://github.com/davidagnome/uaf>. Hosted CI and release status
are tracked in [STATUS.md](STATUS.md).
