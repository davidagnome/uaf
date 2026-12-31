using UAFcore;
using UAFedit.Map;
using static UAFedit.Map.Tests.IsometricTestData;

namespace UAFedit.Map.Tests;

/// <summary>Pure geometry of the isometric projection, walls and facing helpers.</summary>
public class IsometricMapGeometryTests
{
    private static readonly IsometricMapGeometry Geometry = new(MapCellGeometry.Default);

    [Fact]
    public void A_cell_is_a_2_to_1_diamond_with_low_walls()
    {
        Assert.Equal(16, Geometry.HalfWidth);
        Assert.Equal(8, Geometry.HalfHeight);
        Assert.Equal(32, Geometry.DiamondWidth);
        Assert.Equal(16, Geometry.DiamondHeight);
        Assert.Equal(8, Geometry.WallHeight);

        var diamond = Geometry.Diamond(0, 0, MapViewRotation.Deg0);
        Assert.Equal(new MapVertex(0, 0), diamond[0]);     // top / logical NW corner
        Assert.Equal(new MapVertex(16, 8), diamond[1]);    // right / NE
        Assert.Equal(new MapVertex(0, 16), diamond[2]);    // bottom / SE
        Assert.Equal(new MapVertex(-16, 8), diamond[3]);   // left / SW
        Assert.Equal(new MapVertex(0, 8), Geometry.CellCenter(0, 0, MapViewRotation.Deg0));
    }

    [Fact]
    public void Every_rotation_keeps_the_same_2_to_1_diamond_shape()
    {
        foreach (var rotation in Enum.GetValues<MapViewRotation>())
        {
            var diamond = Geometry.Diamond(2, 3, rotation);
            double width = diamond.Max(p => p.X) - diamond.Min(p => p.X);
            double height = diamond.Max(p => p.Y) - diamond.Min(p => p.Y);

            Assert.Equal(Geometry.DiamondWidth, width, 9);
            Assert.Equal(Geometry.DiamondHeight, height, 9);

            for (int i = 0; i < diamond.Length; i++)
            {
                var a = diamond[i];
                var b = diamond[(i + 1) % diamond.Length];
                Assert.Equal(Geometry.HalfWidth, Math.Abs(b.X - a.X), 9);
                Assert.Equal(Geometry.HalfHeight, Math.Abs(b.Y - a.Y), 9);
            }
        }
    }

    [Fact]
    public void Logical_grid_axes_follow_the_compass_at_every_rotation()
    {
        var expected = new Dictionary<MapViewRotation,
            ((int X, int Y) N, (int X, int Y) E, (int X, int Y) S, (int X, int Y) W)>
        {
            [MapViewRotation.Deg0] = ((1, -1), (1, 1), (-1, 1), (-1, -1)),
            [MapViewRotation.Deg90] = ((1, 1), (-1, 1), (-1, -1), (1, -1)),
            [MapViewRotation.Deg180] = ((-1, 1), (-1, -1), (1, -1), (1, 1)),
            [MapViewRotation.Deg270] = ((-1, -1), (1, -1), (1, 1), (-1, 1)),
        };

        foreach (var rotation in Enum.GetValues<MapViewRotation>())
        {
            var center = Geometry.CellCenter(2, 2, rotation);
            foreach (var (actual, sign) in new[]
                     {
                         (Geometry.CellCenter(2, 1, rotation), expected[rotation].N),
                         (Geometry.CellCenter(3, 2, rotation), expected[rotation].E),
                         (Geometry.CellCenter(2, 3, rotation), expected[rotation].S),
                         (Geometry.CellCenter(1, 2, rotation), expected[rotation].W),
                     })
            {
                Assert.Equal(sign.X * Geometry.HalfWidth, actual.X - center.X, 9);
                Assert.Equal(sign.Y * Geometry.HalfHeight, actual.Y - center.Y, 9);
            }
        }
    }

    [Fact]
    public void The_four_logical_edges_point_to_the_expected_diamond_sides()
    {
        var center = Geometry.CellCenter(3, 4, MapViewRotation.Deg0);

        Assert.Equal(center, Geometry.CellCenter(3, 4, MapViewRotation.Deg0));
        var north = Geometry.EdgeMidpoint(3, 4, Facing.North, MapViewRotation.Deg0);
        var east = Geometry.EdgeMidpoint(3, 4, Facing.East, MapViewRotation.Deg0);
        var south = Geometry.EdgeMidpoint(3, 4, Facing.South, MapViewRotation.Deg0);
        var west = Geometry.EdgeMidpoint(3, 4, Facing.West, MapViewRotation.Deg0);

        Assert.True(north.X > center.X && north.Y < center.Y);
        Assert.True(east.X > center.X && east.Y > center.Y);
        Assert.True(south.X < center.X && south.Y > center.Y);
        Assert.True(west.X < center.X && west.Y < center.Y);
    }

    [Fact]
    public void Rotation_round_trips_and_all_four_compass_arrows_rotate()
    {
        var point = new MapVertex(13.5, -7.25);
        foreach (var rotation in Enum.GetValues<MapViewRotation>())
        {
            var rotated = IsometricMapGeometry.Rotate(point, rotation);
            var restored = IsometricMapGeometry.Unrotate(rotated, rotation);
            Assert.Equal(point.X, restored.X, 9);
            Assert.Equal(point.Y, restored.Y, 9);
        }

        Assert.Equal(["↗", "↘", "↙", "↖"], MapViewRotation.Deg0.CompassArrows());
        Assert.Equal(["↘", "↙", "↖", "↗"], MapViewRotation.Deg90.CompassArrows());
        Assert.Equal(["↙", "↖", "↗", "↘"], MapViewRotation.Deg180.CompassArrows());
        Assert.Equal(["↖", "↗", "↘", "↙"], MapViewRotation.Deg270.CompassArrows());
        Assert.Contains("90°", MapViewRotation.Deg90.CompassLabel());
        Assert.Equal(MapViewRotation.Deg270, MapViewRotation.Deg0.RotateLeft());
        Assert.Equal(MapViewRotation.Deg90, MapViewRotation.Deg0.RotateRight());
        Assert.Equal(90, MapViewRotation.Deg90.Degrees());
    }

    [Fact]
    public void Inverse_projection_round_trips_for_every_rotation()
    {
        foreach (var rotation in Enum.GetValues<MapViewRotation>())
        {
            foreach (var (u, v) in new[] { (0.25, 0.75), (3.0, -2.0), (12.5, 4.25) })
            {
                var world = Geometry.GridVertex(u, v, rotation);
                var (iu, iv) = Geometry.InverseProject(world.X, world.Y, rotation);
                Assert.Equal(u, iu, 9);
                Assert.Equal(v, iv, 9);
            }
        }
    }

    [Fact]
    public void Nearest_side_splits_the_cell_into_four_edge_triangles()
    {
        Assert.Equal(Facing.North, IsometricMapGeometry.NearestSide(0.5, 0.05));
        Assert.Equal(Facing.East, IsometricMapGeometry.NearestSide(0.95, 0.5));
        Assert.Equal(Facing.South, IsometricMapGeometry.NearestSide(0.5, 0.95));
        Assert.Equal(Facing.West, IsometricMapGeometry.NearestSide(0.05, 0.5));

        Assert.Equal(Facing.North, IsometricMapGeometry.NearestSide(0.5, 0.5));
        Assert.Equal(Facing.East, IsometricMapGeometry.NearestSide(0.9, 0.9));
        Assert.Equal(Facing.West, IsometricMapGeometry.NearestSide(0.1, 0.4));
        Assert.Equal(Facing.South, IsometricMapGeometry.NearestSide(0.5, 0.99));
    }

    [Fact]
    public void Wall_quad_is_inset_and_rises_vertically_under_every_rotation()
    {
        foreach (var rotation in Enum.GetValues<MapViewRotation>())
        {
            var fullEdge = Geometry.Edge(2, 1, Facing.North, rotation);
            var quad = Geometry.WallQuad(2, 1, Facing.North, rotation);

            Assert.Equal(4, quad.Length);
            Assert.Equal(quad[0].Y - Geometry.WallHeight, quad[3].Y, 9);
            Assert.Equal(quad[1].Y - Geometry.WallHeight, quad[2].Y, 9);
            Assert.NotEqual(fullEdge.Start, quad[0]);
            Assert.NotEqual(fullEdge.End, quad[1]);
        }
    }

    [Fact]
    public void A_door_splits_the_wall_into_two_panels_with_a_central_gap()
    {
        var solid = Geometry.WallPanels(1, 1, Facing.East, MapViewRotation.Deg0, doorGap: false);
        var door = Geometry.WallPanels(1, 1, Facing.East, MapViewRotation.Deg0, doorGap: true);

        Assert.Single(solid);
        Assert.Equal(2, door.Count);
        Assert.NotEqual(door[0][1], door[1][0]);
        Assert.True(door[0][1].X < door[1][0].X || door[0][1].Y < door[1][0].Y);
    }

    [Fact]
    public void Adjacent_cell_wall_faces_are_separate_inset_quads()
    {
        var here = Geometry.WallQuad(0, 0, Facing.East, MapViewRotation.Deg0);
        var neighbour = Geometry.WallQuad(1, 0, Facing.West, MapViewRotation.Deg0);

        Assert.NotEqual(here[0], neighbour[0]);
        Assert.NotEqual(here[1], neighbour[1]);
    }

    [Fact]
    public void Edge_strips_and_centre_diamonds_stay_within_the_floor_diamond()
    {
        var center = Geometry.CellCenter(4, 2, MapViewRotation.Deg90);
        var strip = Geometry.EdgeStrip(4, 2, Facing.South, MapViewRotation.Deg90,
                                       IsometricMapGeometry.StripOuterScale,
                                       IsometricMapGeometry.StripInnerScale);
        var marker = Geometry.CenterDiamond(4, 2, MapViewRotation.Deg90);

        Assert.Equal(4, strip.Length);
        Assert.Equal(4, marker.Length);
        double bound = Math.Max(Geometry.HalfWidth, Geometry.HalfHeight) *
                       IsometricMapGeometry.CenterScale;
        Assert.All(marker, point =>
        {
            Assert.True(Math.Abs(point.X - center.X) <= bound + 1e-9);
            Assert.True(Math.Abs(point.Y - center.Y) <= bound + 1e-9);
        });
    }
}
