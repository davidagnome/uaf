using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using UAF.Serialization;
using UAFcore;
using UAFedit.Map;

namespace UAFedit.Levels;

/// <summary>
/// The Level menu: the design's levels, and whichever one is open.
/// </summary>
/// <remarks>
/// <para>
/// <c>ID_VIEW_LEVELDATA</c> (<c>MainFrm.cpp:1638</c>) puts up <c>CSelectLevel</c>, a modal list of
/// all 255 slots; picking one loads it into the file-scope <c>levelData</c> and sets
/// <c>globalData.currLevel</c>. Here the list and the level are on screen together, because there
/// is no reason for a chooser to be modal and every reason for it not to be — the original's own
/// comment says its dialog "is not supposed to exit until a valid 'used' level is chosen"
/// (<c>MainFrm.cpp:1645</c>) and wraps the whole thing in a <c>while (!ok)</c>.
/// </para>
/// <para>
/// <b>The list is of files, not of the 255 slots.</b> The original lists every slot whether or not
/// a file exists, because it can create one; this editor reads and does not yet write, so a row for
/// a level that is not there would be a row that does nothing. Stats rows with no file are surfaced
/// separately as <see cref="Orphans"/> — that is the same information, and it is the case the
/// original pops an error box about.
/// </para>
/// </remarks>
public sealed partial class LevelsViewModel : ObservableObject
{
    private readonly LoadedDesign design;
    private readonly MapArtCache artCache;

    /// <summary>Opens the Level menu over a design.</summary>
    /// <param name="readFiles">
    /// Whether the list reads every <c>.lvl</c> for its true extent and counts. See
    /// <see cref="LevelCatalog.Build"/>; off makes the list cheap and leaves the file-derived
    /// columns blank.
    /// </param>
    public LevelsViewModel(LoadedDesign design, bool readFiles = true)
    {
        ArgumentNullException.ThrowIfNull(design);

        this.design = design;
        artCache = new MapArtCache(design);
        Catalog = LevelCatalog.Build(design, readFiles);
        Levels = [.. Catalog.Entries];
        Orphans = [.. Catalog.Orphans];

        // The design's own start level, when it has one on disk. The original opens on
        // globalData.currLevel, which is the same thing on a freshly loaded design.
        SelectedLevel = Catalog.ByNumber(design.Globals.StartLevel + 1) ?? Levels.FirstOrDefault();
    }

    /// <summary>The pairing of files to stats rows, which is the whole point of the namespace.</summary>
    public LevelCatalog Catalog { get; }

    /// <summary>Every level file the design ships, in directory order.</summary>
    public ObservableCollection<LevelCatalogEntry> Levels { get; }

    /// <summary>
    /// Stats rows with no <c>.lvl</c> behind them.
    /// </summary>
    /// <remarks>
    /// The original clears their <c>used</c> flag on sight and reports them as
    /// "The LVL files for the following levels are missing" (<c>SelectLevel.cpp:256</c>). Nothing
    /// here modifies the design, so they are simply listed.
    /// </remarks>
    public ObservableCollection<LevelCatalogOrphan> Orphans { get; }

    /// <summary>The level whose panel is open.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Panel))]
    [NotifyPropertyChangedFor(nameof(Status))]
    private LevelCatalogEntry? selectedLevel;

    private LevelPanelViewModel? panel;
    private readonly Dictionary<int, LevelPanelViewModel> panels = [];
    private MapProjection sessionProjection = MapProjection.TopDown;
    private MapViewRotation sessionRotation = MapViewRotation.Deg0;
    private MapRenderStyle sessionRenderStyle = MapRenderStyle.Wireframe;

    /// <summary>The wall/door/overlay artwork cache shared by this design's level panels.</summary>
    public MapArtCache ArtCache => artCache;

    /// <summary>
    /// The open level, built on demand and kept per file position.
    /// </summary>
    /// <remarks>
    /// <b>Edits survive switching away and back.</b> Each panel owns its own undo stack and level
    /// snapshot; discarding it on selection change would throw away the author's work. The
    /// dictionary is keyed by file position, which is the identity the save path uses.
    /// <para>
    /// Projection and rotation are session-wide view preferences: opening or returning to a level
    /// carries the last chosen projection/rotation instead of resetting each panel to top-down.
    /// </para>
    /// </remarks>
    public LevelPanelViewModel? Panel
    {
        get
        {
            if (SelectedLevel is not { } entry)
            {
                return null;
            }

            if (!panels.TryGetValue(entry.Position, out panel))
            {
                panel = new LevelPanelViewModel(design, entry, artCache)
                {
                    Projection = sessionProjection,
                    Rotation = sessionRotation,
                    RenderStyle = sessionRenderStyle,
                };
                panel.PropertyChanged += OnPanelChanged;
                panels[entry.Position] = panel;
            }
            else
            {
                panel.Projection = sessionProjection;
                panel.Rotation = sessionRotation;
                panel.RenderStyle = sessionRenderStyle;
            }

            return panel;
        }
    }

    /// <summary>Whether any open level has unsaved edits.</summary>
    public bool HasUnsavedLevels => panels.Values.Any(p => p.EditedLevel is not null);

    /// <summary>The edited levels, keyed by their position in <c>LevelFiles</c>.</summary>
    public IReadOnlyList<(int Position, LevelFile Level)> EditedLevels =>
        [.. panels.Values
              .Where(p => p.EditedLevel is not null)
              .Select(p => (p.Entry.Position, p.EditedLevel!))];

    /// <summary>Marks every saved level clean.</summary>
    public void AcceptChanges()
    {
        foreach (var open in panels.Values)
        {
            open.AcceptChanges();
        }

        OnPropertyChanged(nameof(HasUnsavedLevels));
    }

    private void OnPanelChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(LevelPanelViewModel.IsDirty)
                           or nameof(LevelPanelViewModel.EditedLevel))
        {
            OnPropertyChanged(nameof(HasUnsavedLevels));
        }
        else if (e.PropertyName == nameof(LevelPanelViewModel.Projection) && sender is LevelPanelViewModel open)
        {
            sessionProjection = open.Projection;
        }
        else if (e.PropertyName == nameof(LevelPanelViewModel.Rotation) && sender is LevelPanelViewModel rotated)
        {
            sessionRotation = rotated.Rotation;
        }
        else if (e.PropertyName == nameof(LevelPanelViewModel.RenderStyle) && sender is LevelPanelViewModel styled)
        {
            sessionRenderStyle = styled.RenderStyle;
        }
    }

    partial void OnSelectedLevelChanged(LevelCatalogEntry? value) => pendingDelete = null;

    /// <summary>What the last create/duplicate command did, shown at the front of the footer.</summary>
    [ObservableProperty]
    private string actionStatus = string.Empty;

    private int? pendingDelete;

    /// <summary>What the list's footer says.</summary>
    public string Status
    {
        get
        {
            var parts = new List<string>
            {
                $"{Levels.Count} level file{(Levels.Count == 1 ? string.Empty : "s")}",
            };

            if (ActionStatus.Length > 0)
            {
                parts.Insert(0, ActionStatus);
            }

            // numLevels is recomputed from the used flags whenever the original's chooser closes
            // (SelectLevel.cpp), so a disagreement means the design was last written by something
            // else -- this port included.
            if (Catalog.DeclaredLevelCount != Levels.Count)
            {
                parts.Add($"table declares {Catalog.DeclaredLevelCount}");
            }

            if (Orphans.Count > 0)
            {
                parts.Add($"{Orphans.Count} level{(Orphans.Count == 1 ? string.Empty : "s")} "
                          + "in the table with no file");
            }

            int mismatched = Levels.Count(e => !e.AgreesWithFileName);
            if (mismatched > 0)
            {
                parts.Add($"{mismatched} file{(mismatched == 1 ? string.Empty : "s")} "
                          + "record a different level number than the name");
            }

            int unreadable = Levels.Count(e => !e.IsReadable);
            if (unreadable > 0)
            {
                parts.Add($"{unreadable} could not be read whole");
            }

            if (SelectedLevel is { } entry)
            {
                parts.Insert(0, $"Level {entry.Number} (position {entry.Position})");
            }

            return string.Join(" · ", parts);
        }
    }

    /// <summary>Selects a level by its number — the one-based number in its file name.</summary>
    [RelayCommand]
    public void SelectByNumber(int number)
    {
        if (Catalog.ByNumber(number) is { } entry)
        {
            SelectedLevel = entry;
        }
    }

    /// <summary>
    /// Copies the selected level into the first free level number and updates <c>game.dat</c>.
    /// </summary>
    /// <remarks>
    /// The new level keeps the source's grid, zones, wall sets, step events and events. Event ids
    /// are level-local, so they need no renumbering. The design is reopened after the write because
    /// this view model's <see cref="LoadedDesign"/> still holds the old level table; the callback
    /// is what the shell supplies to do that.
    /// </remarks>
    public string DuplicateSelected()
    {
        if (SelectedLevel is not { } source)
        {
            return "Select a level to duplicate.";
        }

        if (design.Level(source.Position) is not { } level)
        {
            return $"{source.FileName} could not be read whole.";
        }

        int number = FirstFreeLevelNumber();
        if (number <= 0)
        {
            return "No free level slot.";
        }

        string fileName = $"Level{number:000}.lvl";
        string path = Path.Combine(design.Root, "Data", fileName);

        try
        {
            var copied = level with { Level = number - 1 };
            DesignSaver.SaveLevel(design.Root, fileName, copied);

            var game = DesignGlobals.Read(design.Root);
            var info = game.Global.Levels ?? new LevelInfo(0, new Dictionary<uint, LevelStats>());
            var levels = new Dictionary<uint, LevelStats>(info.Levels);
            LevelStats? sourceStats = info.Levels.TryGetValue((uint)source.StatsIndex, out var stats)
                ? stats
                : null;

            string name = sourceStats is { Name.Length: > 0 }
                ? $"{sourceStats.Name} copy"
                : $"Level {number}";

            LevelStats added = sourceStats is { } original
                ? original with { Height = level.Height, Width = level.Width, Used = 1, Name = name }
                : new LevelStats(level.Height, level.Width, 1, 0, 0, name,
                                 [.. Enumerable.Range(0, 8).Select(i => new EntryPoint(0, i))],
                                 string.Empty, string.Empty, null, null, null, []);

            levels[(uint)(number - 1)] = added;
            int declared = Math.Max(info.NumberOfLevels, number);

            DesignGlobals.Write(design.Root, game with
            {
                Global = game.Global with
                {
                    Levels = new LevelInfo(declared, levels),
                },
            });
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException
                                    or InvalidDataException or NotSupportedException
                                    or InvalidOperationException or ArgumentException)
        {
            try { File.Delete(path); } catch (IOException) { }

            return $"Could not duplicate {source.FileName}: {e.Message}";
        }

        ActionStatus = $"Created {fileName}.";
        OnPropertyChanged(nameof(Status));
        ReloadRequested?.Invoke();
        return ActionStatus;
    }

    /// <summary>
    /// Deletes the selected level, after a second click on the Delete button.
    /// </summary>
    /// <remarks>
    /// The first click only arms the action. Deleting a level removes a file and a <c>game.dat</c>
    /// row, so a single stray click is not enough. The file is read before it is removed and put
    /// back if the <c>game.dat</c> write fails.
    /// </remarks>
    public string DeleteSelected()
    {
        if (SelectedLevel is not { } entry)
        {
            return "Select a level to delete.";
        }

        if (Catalog.Entries.Count <= 1)
        {
            return "A design needs at least one level.";
        }

        string path = entry.Path;
        byte[] bytes;

        try
        {
            bytes = File.ReadAllBytes(path);
            File.Delete(path);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return $"Could not delete {entry.FileName}: {e.Message}";
        }

        try
        {
            var game = DesignGlobals.Read(design.Root);
            if (game.Global.Levels is { } info
                && info.Levels.ContainsKey((uint)entry.StatsIndex))
            {
                var levels = new Dictionary<uint, LevelStats>(info.Levels);
                levels.Remove((uint)entry.StatsIndex);
                int declared = levels.Count == 0
                    ? 0
                    : (int)levels.Keys.Max() + 1;

                DesignGlobals.Write(design.Root, game with
                {
                    Global = game.Global with
                    {
                        Levels = new LevelInfo((int)declared, levels),
                    },
                });
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException
                                    or InvalidDataException or NotSupportedException
                                    or InvalidOperationException or ArgumentException)
        {
            try { File.WriteAllBytes(path, bytes); } catch (IOException) { }
            return $"Could not remove Level {entry.Number} from game.dat: {e.Message}";
        }

        ActionStatus = $"Deleted {entry.FileName}.";
        OnPropertyChanged(nameof(Status));
        ReloadRequested?.Invoke();
        return ActionStatus;
    }

    [RelayCommand]
    private void DeleteLevel()
    {
        if (SelectedLevel is not { } entry)
        {
            return;
        }

        if (pendingDelete != entry.Number)
        {
            pendingDelete = entry.Number;
            ActionStatus = $"Click Delete level again to remove {entry.FileName}.";
            OnPropertyChanged(nameof(Status));
            return;
        }

        pendingDelete = null;
        ActionStatus = DeleteSelected();
    }

    /// <summary>The first level number (one-based) with no file and no used stats row.</summary>
    private int FirstFreeLevelNumber()
    {
        var used = Catalog.Entries
            .Select(e => e.Number)
            .Concat(Catalog.Orphans.Where(o => o.ClaimsUsed).Select(o => o.Number))
            .ToHashSet();

        for (int number = 1; number <= 255; number++)
        {
            if (!used.Contains(number))
            {
                return number;
            }
        }

        return 0;
    }

    /// <summary>Called by the shell after a write that changes the design's level table.</summary>
    public Action? ReloadRequested { get; set; }

    [RelayCommand]
    private void DuplicateLevel() => ActionStatus = DuplicateSelected();
}
