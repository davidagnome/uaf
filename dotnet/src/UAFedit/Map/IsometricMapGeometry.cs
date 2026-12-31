using UAFcore;

namespace UAFedit.Map;

/// <summary>A point in projected world space, before pan and zoom are applied.</summary>
public readonly record struct MapVertex(double X, double Y);

/// <summary>
/// The pure geometry of the flat isometric map: diamonds, edges, wall faces and strips.
/// </summary>
/// <remarks>
/// <para>
/// The projection is an orthographic 2:1 isometric transform of the cell grid. Grid vertices are
/// projected with <c>(u-v, u+v)</c> and the world y axis points down the screen. A cell's diamond
/// has half-width <see cref="HalfWidth"/> (the configured cell width) and half-height
/// <see cref="HalfHeight"/> (half the configured cell height), so its full width is twice its
/// height at the default square geometry.
/// </para>
/// <para>
/// Logical north is <c>v-1</c>, east <c>u+1</c>, south <c>v+1</c>, west <c>u-1</c>. At zero
/// rotation those point up-right, down-right, down-left and up-left respectively; the four edges
/// of a cell are labelled in logical compass order and all coordinates stay in the cell grid when
/// the view is rotated. Rotation turns the logical grid before the fixed 2:1 projection (not the
/// projected screen point), so every quarter turn keeps the same diamond proportions. Wall faces
/// rise vertically in screen space, so rotation only rotates their base edge, not their height.
/// </para>
/// <para>
/// Each cell's wall faces are inset toward its own centre by <see cref="WallInset"/> of the
/// centre-to-edge scale. That makes the two faces of a shared boundary visibly separate when two
/// adjacent cells carry different wall slots, instead of one face painting over the other.
/// </para>
/// </remarks>
public sealed class IsometricMapGeometry(MapCellGeometry geometry)
{
    /// <summary>Fraction by which a cell's wall face is drawn inside its floor diamond.</summary>
    public const double WallInset = 0.12;

    /// <summary>Low schematic wall height as a fraction of the configured cell height.</summary>
    public const double WallHeightRatio = 0.5;

    /// <summary>
    /// Taller artwork wall height as a fraction of cell height. The default wall sheet's E slot is
    /// about 112x134; multiplying by the projected edge length keeps the art approximately
    /// undistorted instead of squashing a portrait wall face into a low strip.
    /// </summary>
    public const double ArtworkWallHeightRatio = 1.34;

    /// <summary>Half-width of a door gap, as a fraction of the wall's edge length.</summary>
    public const double DoorGapHalfWidth = 0.16;

    /// <summary>Outer scale of the floor strips used for blockages and backgrounds.</summary>
    public const double StripOuterScale = 0.86;

    /// <summary>Inner scale of the floor strips used for blockages and backgrounds.</summary>
    public const double StripInnerScale = 0.70;

    /// <summary>Scale of the centre marker diamond relative to the cell diamond.</summary>
    public const double CenterScale = 0.34;

    public MapCellGeometry Geometry { get; } = geometry ?? throw new ArgumentNullException(nameof(geometry));

    /// <summary>Half the projected diamond width, in unzoomed world units.</summary>
    public double HalfWidth => Geometry.SquareWidth;

    /// <summary>Half the projected diamond height, in unzoomed world units.</summary>
    public double HalfHeight => Geometry.SquareHeight / 2.0;

    /// <summary>Full diamond width, in unzoomed world units.</summary>
    public double DiamondWidth => HalfWidth * 2.0;

    /// <summary>Full diamond height, in unzoomed world units.</summary>
    public double DiamondHeight => HalfHeight * 2.0;

    /// <summary>Low schematic wall face height, in unzoomed world units.</summary>
    public double WallHeight => Geometry.SquareHeight * WallHeightRatio;

    /// <summary>Taller artwork wall height, in unzoomed world units.</summary>
    public double ArtworkWallHeight => Geometry.SquareHeight * ArtworkWallHeightRatio;

    /// <summary>The wall face height for a render style.</summary>
    public double WallHeightFor(MapRenderStyle style) =>
        style == MapRenderStyle.Artwork ? ArtworkWallHeight : WallHeight;

    /// <summary>
    /// A grid vertex in projected world space. Fractional <paramref name="u"/> and
    /// <paramref name="v"/> are allowed for centres and edge midpoints.
    /// </summary>
    public MapVertex GridVertex(double u, double v, MapViewRotation rotation)
    {
        // Rotate the logical grid before projecting, not the already-projected screen point.
        // Rotating screen coordinates swaps the 2:1 diamond's width and height at 90°/270°.
        var (ru, rv) = MapViewRotationExtensions.Rotate(u, v, rotation.QuarterTurns());
        return new MapVertex((ru - rv) * HalfWidth, (ru + rv) * HalfHeight);
    }

    /// <summary>The projected centre of a cell.</summary>
    public MapVertex CellCenter(int x, int y, MapViewRotation rotation) =>
        GridVertex(x + 0.5, y + 0.5, rotation);

    /// <summary>
    /// The four corners of a cell's floor diamond in logical NW, NE, SE, SW order.
    /// </summary>
    public MapVertex[] Diamond(int x, int y, MapViewRotation rotation) =>
    [
        GridVertex(x, y, rotation),
        GridVertex(x + 1, y, rotation),
        GridVertex(x + 1, y + 1, rotation),
        GridVertex(x, y + 1, rotation),
    ];

    /// <summary>Rotates a point clockwise by the view's quarter turns.</summary>
    public static MapVertex Rotate(MapVertex point, MapViewRotation rotation)
    {
        var (x, y) = MapViewRotationExtensions.Rotate(point.X, point.Y, rotation.QuarterTurns());
        return new MapVertex(x, y);
    }

    /// <summary>Inverse-rotates a grid point back to the unrotated grid coordinates.</summary>
    public static MapVertex Unrotate(MapVertex point, MapViewRotation rotation)
    {
        var (x, y) = MapViewRotationExtensions.Unrotate(point.X, point.Y, rotation.QuarterTurns());
        return new MapVertex(x, y);
    }

    /// <summary>
    /// The two projected endpoints of one logical side, in logical compass order.
    /// </summary>
    public (MapVertex Start, MapVertex End) Edge(int x, int y, Facing facing,
                                                   MapViewRotation rotation) =>
        ((int)facing & 3) switch
        {
            0 => (GridVertex(x, y, rotation), GridVertex(x + 1, y, rotation)),
            1 => (GridVertex(x + 1, y, rotation), GridVertex(x + 1, y + 1, rotation)),
            2 => (GridVertex(x + 1, y + 1, rotation), GridVertex(x, y + 1, rotation)),
            _ => (GridVertex(x, y + 1, rotation), GridVertex(x, y, rotation)),
        };

    /// <summary>The midpoint of a logical side.</summary>
    public MapVertex EdgeMidpoint(int x, int y, Facing facing, MapViewRotation rotation)
    {
        var (start, end) = Edge(x, y, facing, rotation);
        return new MapVertex((start.X + end.X) / 2.0, (start.Y + end.Y) / 2.0);
    }

    /// <summary>
    /// The wall face for one side. <paramref name="start"/> and <paramref name="end"/> are
    /// fractions along the inset base edge, allowing door panels to be drawn as two pieces.
    /// </summary>
    public MapVertex[] WallQuad(int x, int y, Facing facing, MapViewRotation rotation,
                                double start = 0.0, double end = 1.0, double? height = null)
    {
        var (s, e) = InsetEdge(x, y, facing, rotation, 1.0 - WallInset);
        var p0 = Lerp(s, e, start);
        var p1 = Lerp(s, e, end);
        double wallHeight = height ?? WallHeight;

        return
        [
            p0,
            p1,
            new MapVertex(p1.X, p1.Y - wallHeight),
            new MapVertex(p0.X, p0.Y - wallHeight),
        ];
    }

    /// <summary>The one or two wall quads that draw a side, splitting the middle for a door.</summary>
    public IReadOnlyList<MapVertex[]> WallPanels(int x, int y, Facing facing,
                                                 MapViewRotation rotation, bool doorGap,
                                                 double? height = null)
    {
        if (!doorGap)
        {
            return [WallQuad(x, y, facing, rotation, height: height)];
        }

        double firstEnd = 0.5 - DoorGapHalfWidth;
        double secondStart = 0.5 + DoorGapHalfWidth;
        return
        [
            WallQuad(x, y, facing, rotation, 0.0, firstEnd, height),
            WallQuad(x, y, facing, rotation, secondStart, 1.0, height),
        ];
    }

    /// <summary>
    /// Whether a cell's wall face points toward the camera in the isometric view.
    /// </summary>
    /// <remarks>
    /// A cell side's wall face belongs to the cell interior. At any rotation, the two edges on the
    /// far/upper side of the cell's diamond have their interior faces turned toward the viewer;
    /// the two near/lower edges point away. Comparing the edge midpoint's projected Y coordinate
    /// with the cell centre's gives that classification without storing normals and rotates with
    /// the view.
    /// </remarks>
    public bool IsFrontFacing(int x, int y, Facing facing, MapViewRotation rotation)
    {
        var center = CellCenter(x, y, rotation);
        var midpoint = EdgeMidpoint(x, y, facing, rotation);
        return midpoint.Y < center.Y;
    }

    /// <summary>
    /// A strip just inside a cell edge, used for blockage and background bands on the floor.
    /// </summary>
    public MapVertex[] EdgeStrip(int x, int y, Facing facing, MapViewRotation rotation,
                                 double outerScale, double innerScale)
    {
        var (outerStart, outerEnd) = InsetEdge(x, y, facing, rotation, outerScale);
        var (innerStart, innerEnd) = InsetEdge(x, y, facing, rotation, innerScale);

        return
        [
            outerStart,
            outerEnd,
            innerEnd,
            innerStart,
        ];
    }

    /// <summary>A smaller diamond at the centre of a cell.</summary>
    public MapVertex[] CenterDiamond(int x, int y, MapViewRotation rotation,
                                     double scale = CenterScale)
    {
        var center = CellCenter(x, y, rotation);
        var diamond = Diamond(x, y, rotation);

        var result = new MapVertex[4];
        for (int i = 0; i < diamond.Length; i++)
        {
            result[i] = new MapVertex(
                center.X + ((diamond[i].X - center.X) * scale),
                center.Y + ((diamond[i].Y - center.Y) * scale));
        }

        return result;
    }

    /// <summary>
    /// The logical side of a cell closest to a fractional grid point inside it.
    /// </summary>
    /// <remarks>
    /// In grid coordinates the four sides are simply the four edges of the unit square. Dividing
    /// by the two nearest-edge distances gives the four triangles from the cell centre to the
    /// edges, which is the isometric analogue of the top-down <c>SideAt</c> diagonal split.
    /// Ties resolve north, east, south, west in that order.
    /// </remarks>
    public static Facing NearestSide(double fractionalU, double fractionalV)
    {
        double north = fractionalV;
        double east = 1.0 - fractionalU;
        double south = 1.0 - fractionalV;
        double west = fractionalU;

        if (north <= east && north <= south && north <= west)
        {
            return Facing.North;
        }

        if (east <= south && east <= west)
        {
            return Facing.East;
        }

        return south <= west ? Facing.South : Facing.West;
    }

    /// <summary>Maps a screen/world point back to continuous grid coordinates.</summary>
    public (double U, double V) InverseProject(double worldX, double worldY,
                                               MapViewRotation rotation)
    {
        double difference = worldX / HalfWidth;
        double sum = worldY / HalfHeight;
        double rotatedU = (difference + sum) / 2.0;
        double rotatedV = (sum - difference) / 2.0;
        return MapViewRotationExtensions.Unrotate(
            rotatedU, rotatedV, rotation.QuarterTurns());
    }

    private (MapVertex Start, MapVertex End) InsetEdge(int x, int y, Facing facing,
                                                       MapViewRotation rotation, double scale)
    {
        var center = CellCenter(x, y, rotation);
        var (start, end) = Edge(x, y, facing, rotation);

        return (
            new MapVertex(center.X + ((start.X - center.X) * scale),
                          center.Y + ((start.Y - center.Y) * scale)),
            new MapVertex(center.X + ((end.X - center.X) * scale),
                          center.Y + ((end.Y - center.Y) * scale)));
    }

    private static MapVertex Lerp(MapVertex a, MapVertex b, double t) =>
        new(a.X + ((b.X - a.X) * t), a.Y + ((b.Y - a.Y) * t));
}
