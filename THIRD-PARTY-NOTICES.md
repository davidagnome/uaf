# Third-party notices

Dungeon Craft is distributed under the GNU General Public License, version 2. The full text is in
[`LICENSE`](LICENSE).

The self-contained builds include the .NET runtime and the libraries below. The source for this
project is this repository; the GPL v2 source offer applies to the project code, not to these
components.

## Runtime and UI

| Component | Licence | Use |
|---|---|---|
| .NET 10 runtime | MIT | Self-contained application runtime |
| Avalonia 12 | MIT | Editor UI |
| CommunityToolkit.Mvvm | MIT | View-model notifications and commands |

## Media

| Component | Licence | Use |
|---|---|---|
| SDL3 | zlib | Window, input, audio device |
| SDL3_image | zlib | BMP, PCX, JPG and TGA decoding |
| SDL3_ttf | zlib (FreeType inside) | Font rasterisation |
| `ppy.SDL3-CS`, `ppy.SDL3_image-CS`, `ppy.SDL3_ttf-CS` | MIT | Managed bindings |
| MeltySynth | MIT | MIDI synthesis |
| NLayer | MIT | MP3 decoding |

## Test-only packages

| Component | Licence |
|---|---|
| xUnit | Apache License 2.0 |
| Microsoft.NET.Test.Sdk | MIT |
| coverlet.collector | MIT |
| Avalonia.Headless | MIT |

## FFmpeg

FFmpeg is **not bundled in the current builds**. The movie path is an optional adapter planned for
`docs/PLAN.md` MD-01. If an FFmpeg assembly is distributed later, its build configuration decides
the licence (LGPL 2.1-or-later for a compatible build, GPL for a GPL-enabled build), and the
release must carry the corresponding licence text and source offer.

## Design data

Design files, including the committed `DefaultDesign` templates, are project data covered by the
repository's GPL v2 terms. The reference corpus under `reference/` is gitignored and is not part of
a release artifact.
