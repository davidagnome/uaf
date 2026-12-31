# Deliberate divergences from the reference

Every entry here is a difference the port knows about and has chosen, not a defect waiting to be
found. A new divergence gets a row with the reference location and the reason.

| Area | Difference | Reference | Why |
|---|---|---|---|
| Save games | The task/event stack is written empty, so a game saved inside an event resumes on the map | `PARTY::Serialize` records the stack | Saving is only reachable from the party menu; refusing to save inside an event would mean never saving |
| Save games | Party name, active inventory row, trade row/giver/quantity and difficulty go out as zero | Five `PARTY` scalars | The port has no live counterpart for them; none is read by the engine paths it runs |
| Legacy databases | `baseclass.dat` below `Bcd5` (including `Bcd1`), `classes.dat` CL1–CL4 and `races.dat` below `RaceV2` (including `RaceV1`) are refused rather than converted | Editor-only conversion branches | The reference engine refuses `Bcd1`; inventing bytes would be unverifiable. See [ADR 0004](adr/0004-bcd1-refused.md) |
| Text | The reference's byte-level `StripInvalidChars` is not reproduced | `PreProcessText` | The port keeps Unicode strings rather than signed bytes; token expansion is implemented |
| Video | A movie event skips when no video host is installed | `PlayMovie` returns false and chains | FFmpeg is optional by design; see [ADR 0001](adr/0001-ffmpeg-optional.md) |
| Media | XMI→MIDI conversion, PSD decoding and AVI video playback are not implemented | Original codecs | No managed decoder/adapter and no representative fixture; listed in the status matrix |
| UI | The editor is a workflow-based Avalonia UI, not the MFC dialogs | `UAFWinEd` dialogs | See [ADR 0002](adr/0002-workflow-editor.md) |
| UI | The map editor offers an optional flat isometric projection with 90° rotation; top-down remains the default | Orthogonal 2-D editor map only | View-only projection over the same cells; no format or game-renderer change |
| UI | Isometric Artwork style maps each wall/door/overlay sheet's E slot onto wall faces, culls back-facing textures to wireframe outlines, and falls back to wireframe for missing or unsupported (non-PNG) art | Editor has no 3-D art map; game viewport uses perspective wall slots | Editor-only visual aid; keeps the editor SDL-free and never changes saved data |
| FRUA import | Imported designs keep monster/NPC identities and trained classes that the reference importer drops | `UAImport.cpp` conversion | The source FRUA files carry the data; dropping it is a reference loss, and the oracle diff checks the direction of the difference. No importer UI/CLI exists yet (IM-01) |
| Events | `InnEvent` and `GPDLEvent` have no serialized shape | Obsolete/editor-only types | Neither can appear in a readable event list |
| Combat | Turn undead has no automatic table fallback and requires the design's `TURN_ATTEMPT` script answer; the production script wiring is still open (PL-08) | Fully scripted through `TURN_ATTEMPT` | The reference's AD&D turning table is dead code; see the plan's PL-08 |

If a shipped design disagrees with an entry, that is a new finding, not a licence to change the
reference.
