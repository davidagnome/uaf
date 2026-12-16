using UAF.Serialization;
using UAFcore;
using UAFedit.Map;
using static UAFedit.Map.Tests.IsometricTestData;

namespace UAFedit.Map.Tests;

/// <summary>What the isometric painter draws for each display mode and wall shape.</summary>
public class IsometricMapPainterTests
{
    private static IReadOnlyList<WallSetSlot> WallSets =>
        [Slot(wall: string.Empty), Slot(), Slot(door: "door.pcx")];

    private static IsometricMapPainter Painter(MapDisplayMode mode = MapDisplayMode.Walls,
                                               MapViewRotation rotation = MapViewRotation.Deg0) =>
        new(MapCellGeometry.Default, MapPalette.Default) { Mode = mode, Rotation = rotation };

    [Fact]
    public void Floor_fill_and_mode_markers_match_the_top_down_colours()
    {
        var walls = Painter(MapDisplayMode.Walls).FloorMarks(MapCell()).ToList();
        Assert.Single(walls);
        Assert.Equal(IsoMarkKind.Floor, walls[0].Kind);
        Assert.Equal(MapPalette.Default.Backdrop(LevelMapPainter.EmptyCellColor), walls[0].Color);

        var zones = Painter(MapDisplayMode.Zones).FloorMarks(MapCell(zone: 7)).ToList();
        Assert.Equal(2, zones.Count);
        Assert.Equal(MapPalette.Default.Backdrop(LevelMapPainter.ModalCellColor), zones[0].Color);
        Assert.Equal(MapPalette.Default.Zone(7), zones[1].Color);

        var events = Painter(MapDisplayMode.Events).FloorMarks(MapCell(hasEvent: true)).ToList();
        Assert.Equal(2, events.Count);
        Assert.Equal(MapPalette.Default.Backdrop(LevelMapPainter.MarkerColor), events[1].Color);

        Assert.Single(Painter(MapDisplayMode.Events).FloorMarks(MapCell()).ToList());

        var start = Painter(MapDisplayMode.StartLocation)
            .FloorMarks(MapCell(start: true)).ToList();
        Assert.Equal(2, start.Count);
        Assert.Equal(MapPalette.Default.Backdrop(LevelMapPainter.MarkerColor), start[1].Color);

        var entry = Painter(MapDisplayMode.EntryPoints)
            .FloorMarks(MapCell(entryPoint: 2)).ToList();
        Assert.Equal(2, entry.Count);
        Assert.Equal(MapPalette.Default.EntryPoint(2), entry[1].Color);
    }

    [Fact]
    public void Backgrounds_are_floor_strips_for_each_nonzero_side()
    {
        var cell = MapCell(northBg: 1, eastBg: 2, southBg: 0, westBg: 4);
        var marks = Painter(MapDisplayMode.Backgrounds).FloorMarks(cell).ToList();

        Assert.Equal(4, marks.Count); // floor plus three non-zero sides
        Assert.Equal(IsoMarkKind.Background, marks[1].Kind);
        Assert.Equal(IsoMarkKind.Background, marks[2].Kind);
        Assert.Equal(IsoMarkKind.Background, marks[3].Kind);
        Assert.Equal(
            [MapPalette.Default.Backdrop(1), MapPalette.Default.Backdrop(2),
             MapPalette.Default.Backdrop(4)],
            marks.Skip(1).Select(m => m.Color));
    }

    [Fact]
    public void All_four_wall_faces_are_drawn_with_different_orientation_shading()
    {
        var painter = Painter();
        var cell = MapCell(north: 1, east: 1, south: 1, west: 1);
        var marks = painter.WallMarks(cell, WallSets).ToList();

        Assert.Equal(4, marks.Count);
        Assert.Equal(
            [Facing.North, Facing.South, Facing.East, Facing.West],
            marks.Select(m => m.Side));
        Assert.Equal(4, marks.Select(m => m.Color).Distinct().Count());
        Assert.All(marks, mark => Assert.Equal(4, mark.Points.Length));

        foreach (var mark in marks)
        {
            var baseMin = mark.Points[0].Y + mark.Points[1].Y;
            var topMax = mark.Points[2].Y + mark.Points[3].Y;
            Assert.True(topMax < baseMin);
        }
    }

    [Fact]
    public void Wall_slot_zero_draws_no_face_but_blockage_still_draws_in_walls_mode()
    {
        var painter = Painter();
        var cell = MapCell(northBlock: BlockageType.Locked);

        var marks = painter.WallMarks(cell, WallSets).ToList();
        Assert.Single(marks);
        Assert.Equal(IsoMarkKind.Blockage, marks[0].Kind);
        Assert.Equal(MapPalette.Default.Obstruction(BlockageType.Locked), marks[0].Color);
        Assert.Equal(Facing.North, marks[0].Side);

        Assert.Empty(Painter(MapDisplayMode.Events).WallMarks(cell, WallSets));
    }

    [Fact]
    public void A_door_splits_the_wall_face_and_open_blockage_does_not_draw()
    {
        var solid = Painter().WallMarks(MapCell(north: 1), WallSets).ToList();
        var door = Painter().WallMarks(MapCell(north: 2), WallSets).ToList();

        Assert.Single(solid);
        Assert.Equal(2, door.Count);
        Assert.All(door, mark => Assert.Equal(IsoMarkKind.Wall, mark.Kind));
    }

    [Fact]
    public void Walls_remain_visible_in_every_display_mode()
    {
        foreach (var mode in Enum.GetValues<MapDisplayMode>())
        {
            var marks = Painter(mode).WallMarks(MapCell(north: 1), WallSets).ToList();
            Assert.Contains(marks, mark => mark.Kind == IsoMarkKind.Wall && mark.Side == Facing.North);
        }
    }

    [Fact]
    public void Tiled_copies_are_drawn_at_their_unrolled_geometry_column_and_row()
    {
        var cell = MapCell(x: 0, y: 0, north: 1);
        var projection = new IsometricMapGeometry(MapCellGeometry.Default);
        var watchedFloor = Painter().FloorMarks(cell).First();
        Assert.Equal(projection.Diamond(0, 0, MapViewRotation.Deg0), watchedFloor.Points);

        var copyFloor = Painter().FloorMarks(cell, 5, 2).First();
        Assert.Equal(projection.Diamond(5, 2, MapViewRotation.Deg0), copyFloor.Points);
        Assert.NotEqual(watchedFloor.Points, copyFloor.Points);
    }

    [Fact]
    public void Rotation_keeps_wall_faces_vertical()
    {
        var cell = MapCell(north: 1, east: 1, south: 1, west: 1);
        foreach (var rotation in Enum.GetValues<MapViewRotation>())
        {
            var marks = Painter(rotation: rotation).WallMarks(cell, WallSets).ToList();
            Assert.Equal(4, marks.Count);
            foreach (var mark in marks)
            {
                double wallHeight = IsometricMapGeometry.WallHeightRatio *
                                    MapCellGeometry.Default.SquareHeight;
                Assert.Equal(mark.Points[0].Y - wallHeight, mark.Points[3].Y, 9);
                Assert.Equal(mark.Points[1].Y - wallHeight, mark.Points[2].Y, 9);
            }
        }
    }
}
