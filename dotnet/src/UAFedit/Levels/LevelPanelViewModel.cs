using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using UAF.Serialization;
using UAFcore;
using UAFedit.Map;

namespace UAFedit.Levels;

/// <summary>
/// One level, open: the map, the tables that go with it, and the state the map view binds to.
/// </summary>
/// <remarks>
/// <para>
/// The Avalonia stand-in for <c>CUAFWinEdView</c> (<c>UAFWinEdView.cpp</c>) minus its tools. The
/// drawing is <see cref="LevelMapView"/>'s and the data is <see cref="LevelMapModel"/>'s; what this
/// adds is the wiring the original keeps in file-scope globals — <c>currLevel</c>, <c>currX</c>,
/// <c>currY</c>, <c>currFacing</c>, <c>currZone</c>, <c>currWallSlot</c>, <c>currBlockage</c>,
/// <c>currEntryPoint</c> — as properties of one level's panel, so two levels can be open without
/// them fighting.
/// </para>
/// <para>
/// <b>Built from a catalog entry rather than an index.</b> The map needs the grid, which is read by
/// position in <see cref="LoadedDesign.LevelFiles"/>, and the entry points, which are read by level
/// number minus one — <see cref="LevelCatalogEntry"/> is what knows both. Passing an index and using
/// it for both is the bug this whole namespace is arranged to avoid.
/// </para>
/// </remarks>
public sealed partial class LevelPanelViewModel : ObservableObject
{
    /// <summary>Fired when the panel wants the map scrolled to a square.</summary>
    /// <remarks>
    /// Scrolling needs the viewport's size, which only the control has
    /// (<see cref="LevelMapView.ScrollToShow"/>). An event keeps the view model free of it; the
    /// alternative — a viewport size pushed down into the view model — puts layout in the wrong
    /// place and is wrong for one frame after every resize.
    /// </remarks>
    public event EventHandler<MapPoint>? ScrollRequested;

    private readonly Stack<LevelFile> undo = [];
    private readonly Stack<LevelFile> redo = [];
    private LevelFile? originalLevel;
    private LevelFile? currentLevel;
    private LevelMapModel? model;

    /// <summary>Opens a level for editing. <paramref name="entry"/> must carry a readable file.</summary>
    public LevelPanelViewModel(LoadedDesign design, LevelCatalogEntry entry,
                               MapArtCache? artCache = null)
    {
        ArgumentNullException.ThrowIfNull(design);
        ArgumentNullException.ThrowIfNull(entry);

        Entry = entry;
        Palette = MapPalette.FromConfig(design.Config);
        Geometry = MapCellGeometry.FromConfig(design.Config);
        ArtCache = artCache ?? new MapArtCache(design);

        var level = design.Level(entry.Position);

        if (level is not null)
        {
            // Taken from the file just read rather than from the entry, which carries it only when
            // the catalog was built with readFiles on. The panel always opens the file, so it
            // always knows -- and a level list built cheaply should still be able to warn here.
            StoredNumber = level.Level + 1;

            // The design's start square belongs on the map only when it is on THIS level, and
            // startLevel is a stats index -- the same zero-based number the entry carries.
            var start = design.Globals.StartLevel == entry.StatsIndex
                ? ((int)design.Globals.StartX, (int)design.Globals.StartY)
                : ((int, int)?)null;

            model = new LevelMapModel(level, entry.Stats, start)
            {
                UseWallIndex = HasGlobalFlag(design, "UseWallIndex"),
                UseDoorAndOverlayIndex = HasGlobalFlag(design, "UseDoorAndOverlayIndex"),
            };

            WallSlots = CreateWallSlots(model!);
            Zones = new ZonesViewModel(model!, Palette);
            StepEvents = new StepEventsViewModel(level.StepEvents, OnStepEventsChanged);
            originalLevel = level;
            currentLevel = level;
        }

        EntryPoints = new EntryPointsViewModel(entry.Stats);
    }

    /// <summary>The map's display modes, for a picker to bind to.</summary>
    public static IReadOnlyList<MapDisplayMode> DisplayModes { get; } =
        Enum.GetValues<MapDisplayMode>();

    /// <summary>The available map projections.</summary>
    public static IReadOnlyList<MapProjection> Projections { get; } =
        Enum.GetValues<MapProjection>();

    /// <summary>The available isometric wall render styles.</summary>
    public static IReadOnlyList<MapRenderStyle> RenderStyles { get; } =
        Enum.GetValues<MapRenderStyle>();

    /// <summary>The per-design wall/door/overlay artwork cache.</summary>
    public MapArtCache ArtCache { get; }

    /// <summary>Which level this is, with all three of its numbers.</summary>
    public LevelCatalogEntry Entry { get; }

    /// <summary>
    /// The map, or null when the level file could not be read whole.
    /// </summary>
    /// <remarks>
    /// <see cref="LoadedDesign.Level"/> gives up on an event type this port has no reader for, and
    /// the wall and zone tables sit after the event list — so there is no partial map to draw. The
    /// entry points still work, because they come from <c>game.dat</c>.
    /// </remarks>
    public LevelMapModel? Model => model;

    public MapPalette Palette { get; }

    public MapCellGeometry Geometry { get; }

    /// <summary>The level's eight entry points. Present even when the map is not.</summary>
    public EntryPointsViewModel EntryPoints { get; }

    /// <summary>The level's wall-set table, or null when the file could not be read.</summary>
    public WallSlotsViewModel? WallSlots { get; private set; }

    /// <summary>The level's zone table, or null when the file could not be read.</summary>
    public ZonesViewModel? Zones { get; private set; }

    /// <summary>The level's step-event table, or null when the file could not be read.</summary>
    public StepEventsViewModel? StepEvents { get; private set; }

    /// <summary>Whether there is a map to draw.</summary>
    public bool HasMap => Model is not null;

    /// <summary>
    /// The heading: the level's number, its name, and where its file sits.
    /// </summary>
    /// <remarks>
    /// The position is shown alongside the number on purpose. They are equal on a design numbered
    /// without holes and differ on one with them, and a user who has to reason about which is which
    /// — because a teleport event names one and a stack trace names the other — cannot do it from a
    /// UI that shows only one.
    /// </remarks>
    public string Title =>
        $"Level {Entry.Number} — {(Entry.Name.Length > 0 ? Entry.Name : "(unnamed)")}";

    /// <inheritdoc cref="LevelCatalogEntry.StoredNumber"/>
    public int? StoredNumber { get; }

    /// <inheritdoc cref="LevelCatalogEntry.AgreesWithFileName"/>
    public bool AgreesWithFileName => StoredNumber is null || StoredNumber == Entry.Number;

    /// <inheritdoc cref="Title"/>
    public string Subtitle =>
        $"{Entry.FileName} · file {Entry.Position + 1} of the design · stats[{Entry.StatsIndex}]"
        + (AgreesWithFileName
            ? string.Empty
            : $" · file records itself as level {StoredNumber}");

    /// <summary>What the map's cell centres show.</summary>
    [ObservableProperty]
    private MapDisplayMode mode = MapDisplayMode.Walls;

    /// <summary>Whether the map is drawn top-down or isometrically.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsIsometric))]
    [NotifyPropertyChangedFor(nameof(CompassLabel))]
    private MapProjection projection = MapProjection.TopDown;

    /// <summary>The isometric view's quarter-turn rotation.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CompassLabel))]
    private MapViewRotation rotation = MapViewRotation.Deg0;

    /// <summary>Whether isometric wall faces use the schematic or textured artwork renderer.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsArtwork))]
    [NotifyPropertyChangedFor(nameof(ArtworkStatus))]
    private MapRenderStyle renderStyle = MapRenderStyle.Wireframe;

    /// <summary>Whether the isometric rotation controls are meaningful.</summary>
    public bool IsIsometric => Projection == MapProjection.Isometric;

    /// <summary>Whether Artwork style is selected.</summary>
    public bool IsArtwork => RenderStyle == MapRenderStyle.Artwork;

    /// <summary>
    /// A short status for the Artwork style, including how many faces/layers fall back to
    /// wireframe. Empty in Wireframe mode.
    /// </summary>
    public string ArtworkStatus =>
        RenderStyle == MapRenderStyle.Artwork && EffectiveModel is { } model
            ? ArtCache.StatusFor(model).Summary
            : string.Empty;

    /// <summary>A short compass legend for the map toolbar.</summary>
    public string CompassLabel => Projection == MapProjection.Isometric
        ? Rotation.CompassLabel()
        : "N ↑ · E → · S ↓ · W ←";

    /// <summary>Turns the isometric view one quarter turn counter-clockwise.</summary>
    [RelayCommand]
    private void RotateLeft()
    {
        if (!IsIsometric)
        {
            return;
        }

        Rotation = Rotation.RotateLeft();
    }

    /// <summary>Turns the isometric view one quarter turn clockwise.</summary>
    [RelayCommand]
    private void RotateRight()
    {
        if (!IsIsometric)
        {
            return;
        }

        Rotation = Rotation.RotateRight();
    }

    /// <summary>Screen pixels per geometry pixel. Two, as the map view defaults.</summary>
    [ObservableProperty]
    private double zoom = 2.0;

    [ObservableProperty]
    private double scrollX;

    [ObservableProperty]
    private double scrollY;

    /// <summary>Whether the level repeats past its edges. On, because a level really is a torus.</summary>
    [ObservableProperty]
    private bool tile = true;

    /// <summary>Whether the 5.x per-cell override tables are applied.</summary>
    /// <remarks>
    /// Off by default, matching the editor rather than the engine — see
    /// <see cref="LevelMapModel"/>. The switch has no effect on a level whose stats carry no
    /// override table, which is every level of every design read so far.
    /// </remarks>
    [ObservableProperty]
    private bool showOverrides;

    /// <summary><c>currX</c> / <c>currY</c>: the square the tools would act on.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(SelectionDescription))]
    private MapPoint? selectedCell;

    /// <summary><c>currFacing</c>: the side of it the wall tools would act on.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(SelectionDescription))]
    private Facing selectedSide = Facing.East;

    /// <summary>Whether the level's stats carry a per-cell override table at all.</summary>
    public bool HasOverrides => Entry.Stats?.Overrides is not null;

    /// <summary>The four compass directions, for the side picker.</summary>
    public static IReadOnlyList<Facing> Facings { get; } = Enum.GetValues<Facing>();

    /// <summary>The blockage values, for the blockage picker.</summary>
    public static IReadOnlyList<BlockageType> BlockageTypes { get; } =
        Enum.GetValues<BlockageType>();

    /// <summary>The wall-set slot the paint tool writes.</summary>
    [ObservableProperty]
    private int selectedWallIndex = 1;

    /// <summary>The blockage the paint tool writes.</summary>
    [ObservableProperty]
    private BlockageType selectedBlockage = BlockageType.Open;

    /// <summary>The zone index the paint tool writes.</summary>
    [ObservableProperty]
    private int selectedZone = 1;

    /// <summary>The backdrop slot the paint tool writes.</summary>
    [ObservableProperty]
    private int selectedBackground = 1;

    /// <summary>Builds the wall-slot table with the current paint state.</summary>
    private WallSlotsViewModel CreateWallSlots(LevelMapModel map)
    {
        var slots = new WallSlotsViewModel(map, Palette, SelectedWallIndex, SelectedBlockage);
        slots.PaintStateChanged += OnWallSlotsPaintStateChanged;
        return slots;
    }

    /// <summary>Mirrors the wall-slot table's selection into the map toolbar.</summary>
    private void OnWallSlotsPaintStateChanged(object? sender, EventArgs e)
    {
        if (WallSlots is not { } slots)
        {
            return;
        }

        if (SelectedWallIndex != slots.SelectedIndex)
        {
            SelectedWallIndex = slots.SelectedIndex;
        }

        if (SelectedBlockage != slots.Blockage)
        {
            SelectedBlockage = slots.Blockage;
        }
    }

    partial void OnSelectedWallIndexChanged(int value)
    {
        if (WallSlots is { } slots && slots.SelectedIndex != value)
        {
            slots.SelectedIndex = value;
        }
    }

    partial void OnSelectedBlockageChanged(BlockageType value)
    {
        if (WallSlots is { } slots && slots.Blockage != value)
        {
            slots.Blockage = value;
        }
    }

    /// <summary>Whether the open level has edits that are not on disk.</summary>
    public bool IsDirty => currentLevel is not null && !ReferenceEquals(currentLevel, originalLevel);

    /// <summary>The edited level, or null when nothing has changed.</summary>
    public LevelFile? EditedLevel => IsDirty ? currentLevel : null;

    public bool CanUndo => undo.Count > 0;

    public bool CanRedo => redo.Count > 0;

    /// <summary>Paints the selected side's wall with <see cref="SelectedWallIndex"/>.</summary>
    [RelayCommand]
    private void PaintWall()
    {
        if (currentLevel is not { } level || SelectedCell is not { } point)
        {
            return;
        }

        SetLevel(LevelEdits.PaintWall(level, point.X, point.Y, SelectedSide, SelectedWallIndex),
                 recordUndo: true);
    }

    /// <summary>Paints the selected side's blockage with <see cref="SelectedBlockage"/>.</summary>
    [RelayCommand]
    private void PaintBlockage()
    {
        if (currentLevel is not { } level || SelectedCell is not { } point)
        {
            return;
        }

        SetLevel(LevelEdits.PaintBlockage(level, point.X, point.Y, SelectedSide, SelectedBlockage),
                 recordUndo: true);
    }

    /// <summary>Paints the selected square's zone with <see cref="SelectedZone"/>.</summary>
    [RelayCommand]
    private void PaintZone()
    {
        if (currentLevel is not { } level || SelectedCell is not { } point)
        {
            return;
        }

        SetLevel(LevelEdits.PaintZone(level, point.X, point.Y, SelectedZone), recordUndo: true);
    }

    /// <summary>Paints the selected side's backdrop with <see cref="SelectedBackground"/>.</summary>
    [RelayCommand]
    private void PaintBackground()
    {
        if (currentLevel is not { } level || SelectedCell is not { } point)
        {
            return;
        }

        SetLevel(LevelEdits.PaintBackground(level, point.X, point.Y, SelectedSide,
                                            SelectedBackground),
                 recordUndo: true);
    }

    private void OnStepEventsChanged()
    {
        if (currentLevel is not { } level || StepEvents is null)
        {
            return;
        }

        SetLevel(level with { StepEvents = StepEvents.ToModels() }, recordUndo: true,
                 reloadStepEvents: false);
    }

    /// <summary>Reverts the last map edit.</summary>
    [RelayCommand]
    private void Undo()
    {
        if (currentLevel is null || undo.Count == 0)
        {
            return;
        }

        redo.Push(currentLevel);
        SetLevel(undo.Pop(), recordUndo: false, clearRedo: false);
    }

    /// <summary>Re-applies the last undone map edit.</summary>
    [RelayCommand]
    private void Redo()
    {
        if (currentLevel is null || redo.Count == 0)
        {
            return;
        }

        undo.Push(currentLevel);
        SetLevel(redo.Pop(), recordUndo: false, clearRedo: false);
    }

    /// <summary>Marks the current level as saved.</summary>
    public void AcceptChanges()
    {
        originalLevel = currentLevel;
        undo.Clear();
        redo.Clear();
        NotifyEditState();
    }

    private void SetLevel(LevelFile level, bool recordUndo, bool clearRedo = true,
                          bool reloadStepEvents = true)
    {
        if (currentLevel is null)
        {
            return;
        }

        if (recordUndo)
        {
            undo.Push(currentLevel);
        }

        if (clearRedo)
        {
            redo.Clear();
        }

        currentLevel = level;
        overridden = null;
        model = new LevelMapModel(level, Entry.Stats, model?.StartLocation)
        {
            UseWallIndex = model?.UseWallIndex ?? false,
            UseDoorAndOverlayIndex = model?.UseDoorAndOverlayIndex ?? false,
        };

        if (WallSlots is { } previous)
        {
            previous.PaintStateChanged -= OnWallSlotsPaintStateChanged;
        }

        WallSlots = CreateWallSlots(model!);
        Zones = new ZonesViewModel(model!, Palette);
        if (reloadStepEvents)
        {
            StepEvents?.Load(level.StepEvents);
        }

        OnPropertyChanged(nameof(Model));
        OnPropertyChanged(nameof(EffectiveModel));
        OnPropertyChanged(nameof(HasMap));
        OnPropertyChanged(nameof(WallSlots));
        OnPropertyChanged(nameof(Zones));
        OnPropertyChanged(nameof(StepEvents));
        OnPropertyChanged(nameof(SelectionDescription));
        OnPropertyChanged(nameof(ArtworkStatus));
        NotifyEditState();
    }

    private void NotifyEditState()
    {
        OnPropertyChanged(nameof(IsDirty));
        OnPropertyChanged(nameof(EditedLevel));
        OnPropertyChanged(nameof(CanUndo));
        OnPropertyChanged(nameof(CanRedo));
    }

    /// <summary>
    /// Everything the selected square holds, as one line.
    /// </summary>
    /// <remarks>
    /// The original's equivalent is spread across the status bar, the wall dialog's radio group and
    /// the map's own colours. One line is more useful in a port whose map has no art behind it.
    /// </remarks>
    public string SelectionDescription
    {
        get
        {
            if (Model is not { } model || SelectedCell is not { } point)
            {
                return string.Empty;
            }

            var cell = model.At(point.X, point.Y);
            var side = cell.Side(SelectedSide);

            var parts = new List<string>
            {
                $"({cell.X}, {cell.Y}) {SelectedSide}",
                side.WallIndex > MapPalette.NoWall
                    ? $"wall {side.WallIndex}"
                      + (cell.HasDoorGap(SelectedSide, model.WallSets) ? " (door)" : string.Empty)
                    : "no wall",
                $"blockage {side.Blockage}",
                $"backdrop {side.Background}",
                $"zone {cell.Zone}",
            };

            if (cell.HasEvent)
            {
                parts.Add("event");
            }

            if (cell.IsEntryPoint)
            {
                parts.Add($"entry point {cell.EntryPointIndex + 1}");
            }

            if (cell.IsStartLocation)
            {
                parts.Add("party start");
            }

            return string.Join(" · ", parts);
        }
    }

    /// <summary>Scrolls the map to the entry point the entry-point editor has selected.</summary>
    [RelayCommand]
    public void ShowSelectedEntryPoint()
    {
        var point = EntryPoints.Selected;
        var target = new MapPoint(point.X, point.Y);

        SelectedCell = target;
        Mode = MapDisplayMode.EntryPoints;
        ScrollRequested?.Invoke(this, target);
    }

    /// <summary>Scrolls the map to the design's start square, when it is on this level.</summary>
    [RelayCommand]
    public void ShowStartLocation()
    {
        if (Model?.StartLocation is not { } start)
        {
            return;
        }

        var target = new MapPoint(start.X, start.Y);
        SelectedCell = target;
        Mode = MapDisplayMode.StartLocation;
        ScrollRequested?.Invoke(this, target);
    }

    /// <summary>Brings the selected square back into view without moving it.</summary>
    [RelayCommand]
    public void ShowSelectedCell()
    {
        if (SelectedCell is { } point)
        {
            ScrollRequested?.Invoke(this, point);
        }
    }

    /// <summary>Whether the design sets a global ASL flag.</summary>
    /// <remarks>
    /// <b>Presence, not value</b> — <c>useWallIndex = (global_asl.Find("UseWallIndex") == NULL) ? 0
    /// : 1</c> (<c>Level.cpp:3098</c>). A design that set the key to "0" would still have the flag
    /// on.
    /// </remarks>
    private static bool HasGlobalFlag(LoadedDesign design, string key) =>
        design.Globals.Attributes.Any(
            a => string.Equals(a.Key, key, StringComparison.Ordinal));

    private LevelMapModel? overridden;

    partial void OnShowOverridesChanged(bool value)
    {
        OnPropertyChanged(nameof(EffectiveModel));
        OnPropertyChanged(nameof(ArtworkStatus));
    }

    /// <summary>
    /// The model the map draws, honouring <see cref="ShowOverrides"/>.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <see cref="LevelMapModel.ShowOverrides"/> is <c>init</c>-only, so the flag is applied by
    /// rebuilding. That is cheap — the model holds a reference to the already-read level and
    /// computes per cell — and it keeps the map layer immutable, which is what makes it testable.
    /// </para>
    /// <para>
    /// The rebuilt model is kept rather than made fresh on each read. The map rebinds whenever this
    /// changes identity, so an <c>init</c>-only property behind a computed getter is exactly the
    /// shape that redraws the whole level on every unrelated notification.
    /// </para>
    /// </remarks>
    public LevelMapModel? EffectiveModel
    {
        get
        {
            if (Model is null || !ShowOverrides)
            {
                return Model;
            }

            return overridden ??= new LevelMapModel(Model.Level, Entry.Stats, Model.StartLocation)
            {
                ShowOverrides = true,
                UseWallIndex = Model.UseWallIndex,
                UseDoorAndOverlayIndex = Model.UseDoorAndOverlayIndex,
            };
        }
    }
}
