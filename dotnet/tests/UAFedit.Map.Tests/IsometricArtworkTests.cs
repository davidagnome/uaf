using UAF.Common;
using UAF.Serialization;
using UAFcore;
using UAFedit.Map;
using static UAFedit.Map.Tests.IsometricTestData;

namespace UAFedit.Map.Tests;

/// <summary>Artwork culling, wall heights, layer resolution and wall-sheet caching.</summary>
public class IsometricArtworkTests
{
    private static readonly MapCellGeometry Geometry = MapCellGeometry.Default;

    [Theory]
    [InlineData(MapViewRotation.Deg0, Facing.North, Facing.West)]
    [InlineData(MapViewRotation.Deg90, Facing.South, Facing.West)]
    [InlineData(MapViewRotation.Deg180, Facing.South, Facing.East)]
    [InlineData(MapViewRotation.Deg270, Facing.North, Facing.East)]
    public void Rotation_chooses_the_two_front_facings(
        MapViewRotation rotation, Facing one, Facing two)
    {
        var projection = new IsometricMapGeometry(Geometry);
        var front = Enum.GetValues<Facing>()
            .Where(f => projection.IsFrontFacing(2, 3, f, rotation))
            .OrderBy(f => f)
            .ToArray();

        Assert.Equal(new[] { one, two }.OrderBy(f => f).ToArray(), front);
    }

    [Fact]
    public void Artwork_wall_height_is_taller_than_schematic_and_preserves_vertical_rise()
    {
        var projection = new IsometricMapGeometry(Geometry);
        Assert.Equal(8, projection.WallHeightFor(MapRenderStyle.Wireframe));
        Assert.Equal(Geometry.SquareHeight * IsometricMapGeometry.ArtworkWallHeightRatio,
                     projection.WallHeightFor(MapRenderStyle.Artwork));
        Assert.True(projection.ArtworkWallHeight > projection.WallHeight);

        var artwork = projection.WallQuad(
            2, 1, Facing.North, MapViewRotation.Deg90,
            height: projection.ArtworkWallHeight);
        Assert.Equal(artwork[0].Y - projection.ArtworkWallHeight, artwork[3].Y, 9);
        Assert.Equal(artwork[1].Y - projection.ArtworkWallHeight, artwork[2].Y, 9);
    }

    [Fact]
    public void Wall_faces_expose_per_side_layers_and_front_back_classification()
    {
        var cell = MapCell(north: 1, east: 1, south: 1, west: 1);
        var layers = new LevelWallLayers(1, 2, 3);
        var projection = new IsometricMapGeometry(Geometry);
        var faces = new IsometricMapPainter(Geometry, MapPalette.Default)
            .WallFaces(cell, 4, 2, layers).ToList();

        Assert.Equal(4, faces.Count);
        Assert.All(faces, face => Assert.Equal(new LevelWallLayers(1, 2, 3), face.Layers));
        Assert.All(faces, face => Assert.Equal(4, face.Column));
        Assert.All(faces, face => Assert.Equal(2, face.Row));

        foreach (var face in faces)
        {
            Assert.Equal(
                projection.IsFrontFacing(4, 2, face.Facing, MapViewRotation.Deg0),
                face.IsFrontFacing);
        }
    }

    [Fact]
    public void Artwork_hit_testing_uses_the_tall_wall_face()
    {
        var model = Model(3, 3, (x, y) => x == 1 && y == 1
            ? Cell(north: 1)
            : Cell());
        var projection = new IsometricMapGeometry(Geometry);
        var quad = projection.WallQuad(
            1, 1, Facing.North, MapViewRotation.Deg0,
            height: projection.ArtworkWallHeight);

        var layout = new IsometricMapLayout(model, Geometry)
        {
            Zoom = 2,
            Tile = false,
        };

        // A point near the top of the tall face is outside the low schematic face but inside the
        // artwork face.
        var world = new MapVertex(
            quad.Average(p => p.X),
            (quad[2].Y + quad[3].Y) / 2.0 + (projection.ArtworkWallHeight * 0.2));
        var screen = layout.Screen(world);

        var artworkHit = (layout with { RenderStyle = MapRenderStyle.Artwork })
            .HitTest(screen.X, screen.Y);
        Assert.NotNull(artworkHit);
        Assert.Equal((1, 1, Facing.North),
                     (artworkHit.Value.X, artworkHit.Value.Y, artworkHit.Value.Side));
    }

    [Fact]
    public void Blockage_marks_are_separate_from_wall_faces()
    {
        var cell = MapCell(north: 1, northBlock: BlockageType.Locked);
        var painter = new IsometricMapPainter(Geometry, MapPalette.Default)
        {
            Mode = MapDisplayMode.Walls,
        };

        Assert.Single(painter.BlockageMarks(cell, 0, 0));
        Assert.Empty(new IsometricMapPainter(Geometry, MapPalette.Default)
        {
            Mode = MapDisplayMode.Zones,
        }.BlockageMarks(cell, 0, 0));
    }

    [Fact]
    public void Layers_resolve_door_and_overlay_overrides_independently()
    {
        var values = new byte[CellOverride.Size];
        Array.Fill(values, (byte)255);
        // Override kind 0 = wall, 1 = door, 3 = overlay. Stored values shift down by one unless the
        // corresponding use-index flag is set.
        values[(0 * CellOverride.Facings) + (int)Facing.North] = 2; // wall index 1
        values[(1 * CellOverride.Facings) + (int)Facing.North] = 5; // door index 4
        values[(3 * CellOverride.Facings) + (int)Facing.North] = 6; // overlay index 5
        var overrides = new WallOverrides(
            [new WallOverrideEntry(0, new RowOverrides(1, [new CellOverride(values)]))]);
        var stats = new LevelStats(
            4, 4, 1, 0, 0, "test",
            [.. Enumerable.Range(0, 8).Select(i => new EntryPoint(0, i))],
            "", "", null, overrides, null, []);

        var level = Level(4, 4, (_, _) => Cell(north: 1));
        var model = new LevelMapModel(level, stats) { ShowOverrides = true };

        var layers = model.LayersAt(0, 0, Facing.North);
        Assert.Equal(new LevelWallLayers(1, 4, 5), layers);
    }

    [Fact]
    public void Wall_sheet_cache_selects_slot_e_crops_and_keys_the_top_left_colour()
    {
        string scratch = Path.Combine(Path.GetTempPath(), $"uaf-art-cache-{Guid.NewGuid():N}");
        DesignTemplate.CreateAt(scratch);

        try
        {
            string resources = Path.Combine(scratch, "Resources");
            Directory.CreateDirectory(resources);

            // Template default E_WALL_RECT = 262,146,374,280 on a 640x480-style sheet.
            const int eLeft = 262, eTop = 146, eWidth = 112, eHeight = 134;
            var sheet = TestArtPng.Build(640, 480, (x, y) =>
            {
                bool inCrop = x >= eLeft && x < eLeft + eWidth &&
                              y >= eTop && y < eTop + eHeight;
                if (!inCrop)
                {
                    return (0, 255, 0);
                }

                int localX = x - eLeft;
                int localY = y - eTop;
                if (localX < 8 && localY < 8)
                {
                    return (0, 255, 0);                    // keyed patch inside crop
                }

                if (localX is >= 20 and < 30 && localY is >= 20 and < 30)
                {
                    return (200, 100, 50);
                }

                return (10, 20, 30);
            });
            File.WriteAllBytes(Path.Combine(resources, "wall_test.png"), sheet);
            File.WriteAllBytes(Path.Combine(resources, "legacy.bmp"), [0x42, 0x4D, 0, 0]);

            using var design = LoadedDesign.Open(scratch, role: ArchiveRole.Editor);
            var cache = new MapArtCache(design);

            var texture = cache.GetTexture("wall_test.png", WallLayer.Wall);
            Assert.NotNull(texture);
            Assert.Equal(eWidth, texture!.Width);
            Assert.Equal(eHeight, texture.Height);
            Assert.Same(texture, cache.GetTexture("wall_test.png", WallLayer.Wall));

            Assert.Equal(0u, texture.PixelAt(0, 0)); // keyed top-left inside the crop
            Assert.Equal(0xFFC86432u, texture.PixelAt(20, 20)); // opaque red block
            Assert.Equal(0xFF0A141Eu, texture.PixelAt(70, 70)); // opaque blue background

            Assert.Null(cache.GetTexture("missing.png"));
            Assert.NotNull(cache.FailureReason("missing.png"));
            Assert.Null(cache.GetTexture("legacy.bmp"));
            Assert.Contains("not decoded", cache.FailureReason("legacy.bmp")!);

            cache.Clear();
            Assert.NotSame(texture, cache.GetTexture("wall_test.png", WallLayer.Wall));
        }
        finally
        {
            if (Directory.Exists(scratch))
            {
                Directory.Delete(scratch, recursive: true);
            }
        }
    }

    [Fact]
    public void Artwork_status_counts_missing_wall_faces_and_layers()
    {
        string scratch = Path.Combine(Path.GetTempPath(), $"uaf-art-status-{Guid.NewGuid():N}");
        DesignTemplate.CreateAt(scratch);

        try
        {
            string resources = Path.Combine(scratch, "Resources");
            Directory.CreateDirectory(resources);
            File.WriteAllBytes(Path.Combine(resources, "wall_test.png"),
                TestArtPng.Build(640, 480, (_, _) => (0, 255, 0)));

            using var design = LoadedDesign.Open(scratch, role: ArchiveRole.Editor);
            var cache = new MapArtCache(design);
            var slots = new List<WallSetSlot>
            {
                Slot(wall: string.Empty),
                new("wall_test.png", "", "", "", "", 1, 0, 0, "", 0, 0),
                new("wall_test.png", "missing_door.png", "", "", "", 1, 0, 0, "", 0, 0),
            };
            var model = Model(2, 2, (x, y) => x == 0 && y == 0
                ? Cell(north: 1, east: 2)
                : Cell(), slots);

            var status = cache.StatusFor(model);
            Assert.Equal(2, status.WallFaces);
            Assert.Equal(0, status.MissingFaces);
            Assert.Equal(1, status.MissingLayers); // east's slot 2 has a missing door sheet
            Assert.True(status.HasMissing);
            Assert.Contains("fall back", status.Summary);
        }
        finally
        {
            if (Directory.Exists(scratch))
            {
                Directory.Delete(scratch, recursive: true);
            }
        }
    }

    [Fact]
    public void Wall_texture_matrix_maps_the_four_texture_corners_onto_the_quad()
    {
        var baseStart = new MapVertex(10, 50);
        var baseEnd = new MapVertex(42, 66);
        var topStart = new MapVertex(10, 26);

        var matrix = IsometricArtMapping.WallTextureMatrix(
            baseStart, baseEnd, topStart, textureWidth: 112, textureHeight: 134);

        var topLeft = new Avalonia.Point(0, 0).Transform(matrix);
        var topRight = new Avalonia.Point(112, 0).Transform(matrix);
        var bottomRight = new Avalonia.Point(112, 134).Transform(matrix);
        var bottomLeft = new Avalonia.Point(0, 134).Transform(matrix);

        AssertClose(topStart, topLeft);
        AssertClose(new MapVertex(baseEnd.X, baseEnd.Y - (baseStart.Y - topStart.Y)), topRight);
        AssertClose(baseEnd, bottomRight);
        AssertClose(baseStart, bottomLeft);
    }

    private static void AssertClose(MapVertex expected, Avalonia.Point actual)
    {
        Assert.Equal(expected.X, actual.X, 6);
        Assert.Equal(expected.Y, actual.Y, 6);
    }
}
