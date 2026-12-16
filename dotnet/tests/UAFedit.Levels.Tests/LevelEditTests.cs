using UAF.Serialization;
using UAFcore;
using UAFedit.Map;

namespace UAFedit.Levels.Tests;

/// <summary>
/// The first map editing tool: paint a wall and blockage, undo and redo.
/// </summary>
/// <remarks>
/// A temp copy of the template is used rather than the template itself because the template's
/// level file is <c>Level000.lvl</c>, which the level catalog deliberately does not list — a level
/// number is its file number plus one, so <c>Level000</c> names index -1. File &gt; New renames it;
/// this is the same path.
/// </remarks>
public class LevelEditTests : IDisposable
{
    private readonly string scratch =
        Path.Combine(Path.GetTempPath(), $"uaf-level-edit-{Guid.NewGuid():N}");

    public void Dispose()
    {
        if (Directory.Exists(scratch))
        {
            Directory.Delete(scratch, recursive: true);
        }

        GC.SuppressFinalize(this);
    }

    private LoadedDesign OpenTemplate()
    {
        DesignTemplate.CreateAt(scratch);
        return LoadedDesign.Open(scratch, role: ArchiveRole.Editor);
    }

    private static LevelPanelViewModel Panel(LoadedDesign design)
    {
        var catalog = LevelCatalog.Build(design);
        Assert.NotEmpty(catalog.Entries);
        return new LevelPanelViewModel(design, catalog.Entries[0]);
    }

    [Fact]
    public void Painting_a_wall_changes_only_that_side_and_is_undoable()
    {
        using var design = OpenTemplate();
        var panel = Panel(design);
        var original = panel.Model!.Level;

        panel.SelectedCell = new MapPoint(1, 1);
        panel.SelectedSide = Facing.North;
        panel.SelectedWallIndex = 5;

        panel.PaintWallCommand.Execute(null);

        Assert.True(panel.IsDirty);
        Assert.NotNull(panel.EditedLevel);
        int index = (1 * original.Width) + 1;
        int before = original.Cells[index].WallAt((int)Facing.North);
        Assert.Equal(5, panel.EditedLevel!.Cells[index].WallAt((int)Facing.North));

        // The input level is immutable; the edit is a new record.
        Assert.Equal(before, original.Cells[index].WallAt((int)Facing.North));

        panel.UndoCommand.Execute(null);

        Assert.False(panel.IsDirty);
        Assert.Null(panel.EditedLevel);
        Assert.Equal(before, panel.Model!.Level.Cells[index].WallAt((int)Facing.North));
    }

    [Fact]
    public void Painting_a_blockage_round_trips_through_redo()
    {
        using var design = OpenTemplate();
        var panel = Panel(design);

        panel.SelectedCell = new MapPoint(2, 2);
        panel.SelectedSide = Facing.East;
        panel.SelectedBlockage = BlockageType.Locked;

        panel.PaintBlockageCommand.Execute(null);
        panel.UndoCommand.Execute(null);

        Assert.False(panel.IsDirty);
        Assert.True(panel.CanRedo);

        panel.RedoCommand.Execute(null);

        Assert.True(panel.IsDirty);
        int index = (2 * panel.Model!.Width) + 2;
        Assert.Equal(BlockageType.Locked,
                     (BlockageType)panel.EditedLevel!.Cells[index]
                         .BlockageAt((int)Facing.East)!.Value);
    }

    [Fact]
    public void The_wall_slot_table_drives_the_paint_tool_both_ways()
    {
        using var design = OpenTemplate();
        var panel = Panel(design);

        panel.SelectedCell = new MapPoint(1, 1);
        panel.SelectedSide = Facing.East;

        // Picking a slot in the Wall Slots tab is the reference's currWallSlot; it must reach
        // the map toolbar, which is what actually paints.
        panel.WallSlots!.SelectedIndex = 6;
        panel.WallSlots.Blockage = BlockageType.Locked;
        Assert.Equal(6, panel.SelectedWallIndex);
        Assert.Equal(BlockageType.Locked, panel.SelectedBlockage);

        panel.PaintWallCommand.Execute(null);
        panel.PaintBlockageCommand.Execute(null);

        int index = (1 * panel.Model!.Width) + 1;
        Assert.Equal(6, panel.EditedLevel!.Cells[index].WallAt((int)Facing.East));
        Assert.Equal(BlockageType.Locked,
                     (BlockageType)panel.EditedLevel.Cells[index]
                         .BlockageAt((int)Facing.East)!.Value);

        // And the toolbar is still the same state: changing it updates the table.
        panel.SelectedWallIndex = 9;
        panel.SelectedBlockage = BlockageType.LockedKey2;
        Assert.Equal(9, panel.WallSlots.SelectedIndex);
        Assert.Equal(BlockageType.LockedKey2, panel.WallSlots.Blockage);
    }

    [Fact]
    public void Selecting_slot_zero_forces_the_blockage_open_on_the_paint_tool()
    {
        using var design = OpenTemplate();
        var panel = Panel(design);

        panel.SelectedWallIndex = 4;
        panel.SelectedBlockage = BlockageType.Locked;

        panel.WallSlots!.SelectedIndex = 0;

        Assert.Equal(0, panel.SelectedWallIndex);
        Assert.Equal(BlockageType.Open, panel.SelectedBlockage);
        Assert.Equal(BlockageType.Open, panel.WallSlots.Blockage);
    }

    [Fact]
    public void A_door_slot_paints_a_wall_that_draws_a_door()
    {
        using var design = OpenTemplate();
        var panel = Panel(design);

        var door = Assert.Single(panel.WallSlots!.Slots.Where(s => s.HasDoor).Take(1));
        panel.SelectedCell = new MapPoint(2, 1);
        panel.SelectedSide = Facing.North;
        panel.WallSlots.Selected = door;

        panel.PaintWallCommand.Execute(null);

        var cell = panel.Model!.At(2, 1);
        Assert.Equal(door.Index, cell.Side(Facing.North).WallIndex);
        Assert.True(cell.HasDoorGap(Facing.North, panel.Model.WallSets));
    }

    [Fact]
    public void Zone_and_backdrop_paints_update_the_cell_and_undo()
    {
        using var design = OpenTemplate();
        var panel = Panel(design);

        panel.SelectedCell = new MapPoint(3, 3);
        panel.SelectedZone = 7;
        panel.SelectedSide = Facing.West;
        panel.SelectedBackground = 4;

        panel.PaintZoneCommand.Execute(null);
        panel.PaintBackgroundCommand.Execute(null);

        int index = (3 * panel.Model!.Width) + 3;
        Assert.Equal(7, panel.EditedLevel!.Cells[index].Zone);
        Assert.Equal(4, panel.EditedLevel.Cells[index].WestBg);

        panel.UndoCommand.Execute(null);
        panel.UndoCommand.Execute(null);

        Assert.False(panel.IsDirty);
    }

    [Fact]
    public void A_step_event_edit_updates_the_level_snapshot()
    {
        using var design = OpenTemplate();
        var panel = Panel(design);
        var table = panel.StepEvents!;
        if (table.Steps.Count == 0)
        {
            return;
        }

        var row = table.Steps[0];
        row.StepCount = 2;
        row.EventId = 42;
        row.ZoneMask = 3;
        row.Name = "trap";

        Assert.True(panel.IsDirty);
        var stored = panel.EditedLevel!.StepEvents[0];
        Assert.Equal(2, stored.StepCount);
        Assert.Equal(42u, stored.Event);
        Assert.Equal(3, stored.ZoneMask);
        Assert.Equal("trap", stored.Name);
    }

    /// <summary>
    /// Editing does not depend on which projection is showing: the same selected cell and side
    /// paint the same level record and undo cleanly in isometric mode.
    /// </summary>
    [Fact]
    public void Editing_in_isometric_mode_uses_the_same_selected_cell_and_side()
    {
        using var design = OpenTemplate();
        var panel = Panel(design);

        panel.Projection = MapProjection.Isometric;
        panel.Rotation = MapViewRotation.Deg90;
        panel.SelectedCell = new MapPoint(1, 1);
        panel.SelectedSide = Facing.North;
        panel.SelectedWallIndex = 5;

        Assert.False(panel.IsDirty);
        panel.PaintWallCommand.Execute(null);
        Assert.True(panel.IsDirty);

        int index = (1 * panel.Model!.Width) + 1;
        Assert.Equal(5, panel.EditedLevel!.Cells[index].WallAt((int)Facing.North));
        Assert.Equal(new MapPoint(1, 1), panel.SelectedCell);
        Assert.Equal(Facing.North, panel.SelectedSide);

        panel.UndoCommand.Execute(null);
        Assert.False(panel.IsDirty);
        Assert.Null(panel.EditedLevel);
    }

    [Fact]
    public void The_levels_menu_reports_the_edited_level()
    {
        using var design = OpenTemplate();
        var levels = new LevelsViewModel(design);
        levels.SelectedLevel = levels.Levels[0];
        Assert.False(levels.HasUnsavedLevels);

        var panel = levels.Panel!;
        panel.SelectedCell = new MapPoint(0, 0);
        panel.SelectedSide = Facing.South;
        panel.PaintWallCommand.Execute(null);

        Assert.True(levels.HasUnsavedLevels);
        var edited = Assert.Single(levels.EditedLevels);
        Assert.Equal(panel.Entry.Position, edited.Position);
    }

    [Fact]
    public void A_painted_wall_survives_the_editor_save_and_a_fresh_read()
    {
        DesignTemplate.CreateAt(scratch);

        using (var editor = new UAFedit.ViewModels.MainWindowViewModel())
        {
            Assert.True(editor.Open(scratch));
            editor.SelectedPane = UAFedit.ViewModels.EditorPane.Levels;

            var panel = editor.LevelsPane!.Panel!;
            panel.SelectedCell = new MapPoint(1, 1);
            panel.SelectedSide = Facing.North;
            panel.SelectedWallIndex = 5;
            panel.PaintWallCommand.Execute(null);

            string result = editor.Save();
            Assert.Contains("Level001.lvl", result, StringComparison.Ordinal);
        }

        using var design = LoadedDesign.Open(scratch, role: ArchiveRole.Editor);
        var level = design.Level(0)!;
        Assert.Equal(5, level.Cells[(1 * level.Width) + 1].WallAt((int)Facing.North));
    }

    [Fact]
    public void Duplicating_a_level_writes_a_new_file_and_game_dat_row()
    {
        using var design = OpenTemplate();
        var levels = new LevelsViewModel(design);
        levels.SelectedLevel = levels.Levels[0];

        string result = levels.DuplicateSelected();

        Assert.Contains("Level002.lvl", result, StringComparison.Ordinal);
        Assert.True(File.Exists(Path.Combine(scratch, "Data", "Level002.lvl")));

        using var reopened = LoadedDesign.Open(scratch, role: ArchiveRole.Editor);
        Assert.True(reopened.Globals.Levels is { } table
                    && table.Levels.ContainsKey(1));
        var copied = reopened.Level(1);
        Assert.NotNull(copied);
        Assert.Equal(1, copied.Level);
    }

    [Fact]
    public void Deleting_a_duplicated_level_removes_the_file_and_the_stats_row()
    {
        using (var design = OpenTemplate())
        {
            var levels = new LevelsViewModel(design);
            levels.SelectedLevel = levels.Levels[0];
            Assert.Contains("Level002.lvl", levels.DuplicateSelected(), StringComparison.Ordinal);
        }

        string path = Path.Combine(scratch, "Data", "Level002.lvl");
        Assert.True(File.Exists(path));

        using (var design = LoadedDesign.Open(scratch, role: ArchiveRole.Editor))
        {
            var levels = new LevelsViewModel(design);
            levels.SelectedLevel = levels.Levels.First(l => l.Number == 2);
            Assert.Contains("Deleted Level002.lvl", levels.DeleteSelected(), StringComparison.Ordinal);
        }

        Assert.False(File.Exists(path));

        using var reopened = LoadedDesign.Open(scratch, role: ArchiveRole.Editor);
        Assert.DoesNotContain(reopened.LevelFiles,
                              f => Path.GetFileName(f).Equals("Level002.lvl",
                                                             StringComparison.OrdinalIgnoreCase));
        Assert.False(reopened.Globals.Levels!.Levels.ContainsKey(1));
    }

    [Fact]
    public void Deleting_the_last_level_is_refused()
    {
        using var design = OpenTemplate();
        var levels = new LevelsViewModel(design);
        levels.SelectedLevel = levels.Levels[0];

        Assert.Contains("at least one level", levels.DeleteSelected(), StringComparison.Ordinal);
        Assert.Single(design.LevelFiles);
    }
}
