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

Writes `dev-screenshots/<design>-start.png` and `<design>-event.png` for the committed template and
any local corpus designs. Each is 640×480 from `UAFcoreApp --dump --steps <n>`: `--steps 0` is the
untouched start frame, the default walks until an event.

`--steps` is also what keeps the smoke test useful: a frame with no event is a viewport; the event
frame is the event executor.

## Editor frames

The editor is rendered through Avalonia's headless Skia backend:

```bash
UAF_SCREENSHOT_DIR="$PWD/dev-screenshots" \
  dotnet test dotnet/tests/UAFedit.Tests/UAFedit.Tests.csproj -c Release \
  --filter 'FullyQualifiedName~The_editor_can_be_captured_for_vision_review'
```

Writes `dev-screenshots/editor-levels.png` at 1200×800. The test also renders without the env var,
so a binding or layout failure is caught on a normal run; the file is only the review artefact.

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

## Reference captures

There is still no automated comparison against the C++ build's screenshots. That is QA-02: capture
reference frames from a Windows build under CrossOver, store their hashes/artefacts outside the
repository where licensing requires, and compare the same scenes. Until then these captures are a
*review* input, not an oracle.
