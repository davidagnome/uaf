# Screenshot review

The test suite has hash-based regression guards (`GoldenFrameTests`, `CombatGoldenFrameTests`),
but a hash cannot tell whether a frame is *right*. This is the visual layer: capture real frames,
look at them, and treat a visible defect as a failure even when the tests are green.

Screenshots are **local only**. `dev-screenshots/` is gitignored; do not commit captures unless a
particular frame is deliberately promoted into a golden fixture.

## Player frames

```bash
python3 tools/dev-screenshots.py
```

Writes `dev-screenshots/<design>-start.png` and `<design>-event.png` for the committed reference
template plus `SomethingWild`, `Case` and `Ambassador's_Letter` when those local corpus designs are
present. Each is converted from the 640×480 raw RGBA output of `UAFcoreApp --dump <raw> --steps <n>`
(plus its `.dim` file): `--steps 0` is the untouched start frame, the default walks until an event.

`--steps` is also what keeps the smoke test useful: a frame with no event is a viewport; the event
frame is the event executor.

## Editor frames

The editor is rendered through Avalonia's headless Skia backend:

```bash
UAF_SCREENSHOT_DIR="$PWD/dev-screenshots" \
  dotnet test dotnet/tests/UAFedit.Tests/UAFedit.Tests.csproj -c Release \
  --filter 'FullyQualifiedName~The_editor_can_be_captured_for_vision_review|FullyQualifiedName~The_editor_can_render_the_isometric_map_for_review|FullyQualifiedName~The_editor_can_render_rotated_isometric_maps_for_review|FullyQualifiedName~The_editor_can_render_isometric_artwork_for_review|FullyQualifiedName~SomethingWild_wall_art_can_be_rendered_for_review'
```

Writes `dev-screenshots/editor-levels.png`, `editor-levels-isometric.png`,
`editor-levels-isometric-90.png`, `editor-levels-isometric-270.png` and
`editor-levels-artwork.png` at 1200×800, plus `editor-levels-artwork-somethingwild.png` when the
`SomethingWild` corpus design is present. The tests also render without the env var, so a binding,
layout or isometric drawing failure is caught on a normal run; the files are only review artefacts.
The isometric and artwork captures were added 2026-12-15; none are committed as golden fixtures.

## First pass (2026-11-23)

Player captures covered `DefaultDesign`, `SomethingWild`, `Case` and
`Ambassador's_Letter`. `DefaultDesign` is the empty template — zero characters and no
`Resources/` — so its blank frame is expected, not a render failure. `SomethingWild` shows a
corridor and a treasure screen; `Case` shows a door view and a story event.

Two designs, `Case` and `Ambassador's_Letter`, have no `border_Viewport.png` in their own
`Resources/` even though their `config.txt` names it. Their frames are therefore only the page
chrome the design itself supplies. Whether the reference falls back to a shared install asset is
still unchecked; this is a reference-comparison item, not a confirmed port regression.

The first editor capture exposed a real clipping defect: `Entry point` ran past the 1100 px window
and `Redo` was reduced to a sliver. The toolbar was reflowed into four rows, `Undo`/`Redo`/`Start`/
`Entry point` moved to the fourth, and the `Ovl` column was widened. The recheck at 1200×800 passed
all five points.

## Review checklist

For every capture:

- **Blank or black** where the game/editor should draw art or controls.
- **Clipped text**, overlapping controls, text outside its box, or a window that stops at the
  viewport edge.
- **Wrong/missing font** — especially fallback glyphs or a font that is visibly not the design's.
- **Missing sprites or tiles** where the reference has content.
- **`not implemented`/debug text** in a screen a design actually presents.
- **A menu or toolbar that cannot be reached** at the captured size.
- **Start vs event frames** that do not differ where an event is expected.

Anything that looks like a defect is one until explained. "The tests pass" is not a rebuttal; the
point of this pass is to catch what the tests cannot.

## Comparing two captures

```bash
python3 tools/compare-screenshots.py port.png reference.png --out diff.png
```

It reports mean absolute channel difference and the fraction of visibly changed pixels, and fails
above the configured thresholds. The defaults are loose enough for different font rasterizers and
platform compositing; tighten them only when both captures came from the same machine and build.
The `--out` image makes the disagreement inspectable instead of a single number.

## Reference captures

There is still no automated comparison against the C++ build's screenshots. That is QA-02: capture
reference frames from a Windows build under CrossOver, store their hashes/artefacts outside the
repository where licensing requires, and compare the same scenes. Until then these captures are a
*review* input, not an oracle.
