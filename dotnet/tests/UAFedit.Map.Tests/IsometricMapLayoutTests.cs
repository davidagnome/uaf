using UAF.Serialization;
using UAFcore;
using UAFedit.Map;
using static UAFedit.Map.Tests.IsometricTestData;

namespace UAFedit.Map.Tests;

/// <summary>Viewport, hit-testing, pan, zoom and tiling for the isometric projection.</summary>
public class IsometricMapLayoutTests
{
    private static IsometricMapLayout Layout(int width = 4, int height = 3,
                                             LevelMapModel? model = null) =>
        new(model ?? Model(width, height), MapCellGeometry.Default);

    [Fact]
    public void Visible_cells_wrap_on_a_tiled_level_and_never_wrap_when_untiled()
    {
        var tiled = Layout(width: 2, height: 2) with { Zoom = 1, Tile = true };
        var visible = tiled.Visible(200, 160).ToList();

        Assert.NotEmpty(visible);
        Assert.Contains(visible, v => v.Column >= 2 && v.X == v.Column % 2);
        Assert.Contains(visible, v => v.Row >= 2 && v.Y == v.Row % 2);

        var bounded = Layout(width: 2, height: 2) with { Zoom = 1, Tile = false };
        var boundedVisible = bounded.Visible(200, 160).ToList();
        Assert.NotEmpty(boundedVisible);
        Assert.All(boundedVisible,
            v => Assert.True(v.Column is >= 0 and < 2 && v.Row is >= 0 and < 2));
    }

    [Fact]
    public void Visible_cells_use_the_unrolled_coordinate_for_tiled_copies()
    {
        var model = Model(2, 2);
        var layout = new IsometricMapLayout(model, MapCellGeometry.Default)
        {
            Zoom = 1,
            Tile = true,
        };

        var copy = layout.Visible(200, 160).First(v => v.Column == 2 && v.Row == 0);
        var expected = layout.Screen(layout.Projection.CellCenter(2, 0, MapViewRotation.Deg0));

        Assert.Equal(0, copy.X);
        Assert.Equal(0, copy.Y);
        Assert.Equal(expected.X, copy.CenterX, 9);
        Assert.Equal(expected.Y, copy.CenterY, 9);
    }

    [Fact]
    public void Clicking_each_part_of_a_cell_selects_the_expected_logical_side_for_every_rotation()
    {
        var model = Model(6, 6);
        var cases = new (double U, double V, Facing Side)[]
        {
            (0.5, 0.05, Facing.North),
            (0.95, 0.5, Facing.East),
            (0.5, 0.95, Facing.South),
            (0.05, 0.5, Facing.West),
        };

        foreach (var rotation in Enum.GetValues<MapViewRotation>())
        {
            var layout = new IsometricMapLayout(model, MapCellGeometry.Default)
            {
                Rotation = rotation,
                Zoom = 2,
                ScrollX = -40,
                ScrollY = -25,
            };
            for (int y = 0; y < 3; y++)
            {
                for (int x = 0; x < 3; x++)
                {
                    var center = layout.CellCenterScreen(x, y);
                    var centerHit = layout.HitTest(center.X, center.Y);
                    Assert.NotNull(centerHit);
                    Assert.Equal((x, y), (centerHit.Value.X, centerHit.Value.Y));

                    foreach (var (u, v, side) in cases)
                    {
                        var world = layout.Projection.GridVertex(x + u, y + v, rotation);
                        var screen = layout.Screen(world);
                        var hit = layout.HitTest(screen.X, screen.Y);

                        Assert.NotNull(hit);
                        Assert.Equal((x, y), (hit.Value.X, hit.Value.Y));
                        Assert.Equal(side, hit.Value.Side);
                    }
                }
            }
        }
    }

    [Fact]
    public void Clicking_a_wall_face_selects_that_side_for_every_facing_and_rotation()
    {
        foreach (var facing in Enum.GetValues<Facing>())
        {
            var model = Model(5, 5, (x, y) => x == 2 && y == 2
                ? Cell(
                    north: facing == Facing.North ? (byte)1 : (byte)0,
                    east: facing == Facing.East ? (byte)1 : (byte)0,
                    south: facing == Facing.South ? (byte)1 : (byte)0,
                    west: facing == Facing.West ? (byte)1 : (byte)0)
                : Cell());

            foreach (var rotation in Enum.GetValues<MapViewRotation>())
            {
                var layout = new IsometricMapLayout(model, MapCellGeometry.Default)
                {
                    Rotation = rotation,
                    Zoom = 2,
                    Tile = false,
                };
                var quad = layout.Projection.WallQuad(2, 2, facing, rotation);
                var center = new MapVertex(
                    quad.Average(p => p.X), quad.Average(p => p.Y));
                var screen = layout.Screen(center);
                var hit = layout.HitTest(screen.X, screen.Y);

                Assert.NotNull(hit);
                Assert.Equal((2, 2), (hit.Value.X, hit.Value.Y));
                Assert.Equal(facing, hit.Value.Side);
            }
        }
    }

    [Fact]
    public void An_untiled_map_rejects_clicks_outside_it_while_a_tiled_one_wraps()
    {
        var model = Model(3, 3);
        var untiled = new IsometricMapLayout(model, MapCellGeometry.Default)
        {
            Tile = false,
            Zoom = 2,
        };
        var farPoint = untiled.Screen(untiled.Projection.CellCenter(30, 30, MapViewRotation.Deg0));

        Assert.Null(untiled.HitTest(farPoint.X, farPoint.Y));

        var tiled = untiled with { Tile = true };
        var hit = tiled.HitTest(farPoint.X, farPoint.Y);
        Assert.NotNull(hit);
        Assert.InRange(hit.Value.X, 0, 2);
        Assert.InRange(hit.Value.Y, 0, 2);
    }

    [Fact]
    public void Scroll_to_show_brings_a_far_cell_into_the_visible_set()
    {
        foreach (var rotation in Enum.GetValues<MapViewRotation>())
        {
            var layout = new IsometricMapLayout(Model(40, 40), MapCellGeometry.Default)
            {
                Rotation = rotation,
                Zoom = 2,
                Tile = false,
            };

            var moved = layout.ScrollToShow(28, 31, 240, 180);
            var center = moved.CellCenterScreen(28, 31);
            Assert.InRange(center.X, 0, 240);
            Assert.InRange(center.Y, 0, 180);
            Assert.Contains(moved.Visible(240, 180), v => v.X == 28 && v.Y == 31);
        }
    }

    [Fact]
    public void Center_on_places_the_cell_in_the_middle_of_a_tiled_viewport_for_every_rotation()
    {
        foreach (var rotation in Enum.GetValues<MapViewRotation>())
        {
            var layout = new IsometricMapLayout(Model(40, 40), MapCellGeometry.Default)
            {
                Rotation = rotation,
                Zoom = 2,
                Tile = true,
            };

            var centered = layout.CenterOn(17, 9, 300, 200);
            var center = centered.CellCenterScreen(17, 9);

            Assert.Equal(150, center.X, 6);
            Assert.Equal(100, center.Y, 6);
        }
    }

    [Fact]
    public void Zoom_at_keeps_the_world_point_under_the_pointer_fixed()
    {
        var layout = new IsometricMapLayout(Model(40, 40), MapCellGeometry.Default)
        {
            Zoom = 2,
            ScrollX = 30,
            ScrollY = -12,
            Tile = true,
        };

        var before = layout.ScreenToWorld(120, 90);
        var zoomed = layout.ZoomAt(5, 120, 90, 300, 200);
        var after = zoomed.ScreenToWorld(120, 90);

        Assert.Equal(5, zoomed.Zoom);
        Assert.Equal(before.X, after.X, 6);
        Assert.Equal(before.Y, after.Y, 6);
    }

    [Fact]
    public void Depth_orders_the_back_walls_before_the_front_walls()
    {
        var layout = Layout(width: 4, height: 4);
        var north = layout.Depth(1, 1, Facing.North);
        var west = layout.Depth(1, 1, Facing.West);
        var east = layout.Depth(1, 1, Facing.East);
        var south = layout.Depth(1, 1, Facing.South);

        Assert.Equal(north.Y, west.Y);
        Assert.Equal(east.Y, south.Y);
        Assert.True(north.Y < east.Y);

        var behind = layout.Depth(0, 0, Facing.East);
        var ahead = layout.Depth(2, 2, Facing.West);
        Assert.True(behind.Y < ahead.Y);
    }

    [Fact]
    public void Point_in_convex_polygon_accepts_inside_and_boundary_and_rejects_outside()
    {
        var diamond = new IsometricMapGeometry(MapCellGeometry.Default)
            .Diamond(0, 0, MapViewRotation.Deg0);

        Assert.True(IsometricMapLayout.PointInConvexPolygon(diamond, 0, 8));
        Assert.True(IsometricMapLayout.PointInConvexPolygon(diamond, 16, 8));
        Assert.False(IsometricMapLayout.PointInConvexPolygon(diamond, 20, 8));
        Assert.False(IsometricMapLayout.PointInConvexPolygon(diamond, 0, -1));
    }
}
