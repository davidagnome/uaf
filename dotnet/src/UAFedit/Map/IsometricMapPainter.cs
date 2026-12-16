using UAF.Serialization;
using UAFcore;

namespace UAFedit.Map;

/// <summary>What an isometric polygon represents, so tests can talk about it without pixels.</summary>
public enum IsoMarkKind
{
    /// <summary>The cell's floor diamond.</summary>
    Floor,

    /// <summary>A vertical wall face.</summary>
    Wall,

    /// <summary>A blockage strip just inside a wall face.</summary>
    Blockage,

    /// <summary>A per-side backdrop strip on the floor.</summary>
    Background,

    /// <summary>A centre marker in the cell's inner diamond.</summary>
    Center,
}

/// <summary>One wall face that the artwork renderer can texture or cull.</summary>
/// <param name="Column">Unrolled geometry column.</param>
/// <param name="Row">Unrolled geometry row.</param>
/// <param name="Cell">The wrapped level cell whose data is drawn.</param>
/// <param name="Facing">The logical wall facing.</param>
/// <param name="Layers">The resolved wall/door/overlay slot indices for this side.</param>
/// <param name="IsFrontFacing">Whether the interior face points toward the camera.</param>
public readonly record struct IsometricWallFace(
    int Column,
    int Row,
    LevelMapCell Cell,
    Facing Facing,
    LevelWallLayers Layers,
    bool IsFrontFacing);

/// <summary>One projected polygon in unscaled world space.</summary>
/// <param name="Points">The polygon vertices, in drawing order.</param>
/// <param name="Color">The fill colour.</param>
/// <param name="Kind">What the polygon represents.</param>
/// <param name="Side">The logical wall facing, where applicable; north for non-side marks.</param>
public sealed record IsoPolygon(
    MapVertex[] Points,
    MapColor Color,
    IsoMarkKind Kind,
    Facing Side = Facing.North);

/// <summary>
/// Turns a cell into the polygons that draw it in the isometric view.
/// </summary>
/// <remarks>
/// This is the isometric counterpart of <see cref="LevelMapPainter"/>. It keeps all colours and
/// display-mode semantics of the top-down map, but returns polygons in world space instead of
/// axis-aligned rectangles. The caller sorts wall polygons by depth and applies pan and zoom; the
/// painter itself only decides what belongs to a cell and how it is coloured.
/// </remarks>
public sealed class IsometricMapPainter(MapCellGeometry geometry, MapPalette palette)
{
    private readonly IsometricMapGeometry projection = new(geometry);

    /// <summary>The geometry this painter draws through.</summary>
    public IsometricMapGeometry Projection => projection;

    /// <summary>The palette colours are taken from.</summary>
    public MapPalette Palette { get; } = palette ?? throw new ArgumentNullException(nameof(palette));

    /// <summary>What the centre of each cell shows.</summary>
    public MapDisplayMode Mode { get; init; } = MapDisplayMode.Walls;

    /// <summary>The view's quarter-turn rotation.</summary>
    public MapViewRotation Rotation { get; init; } = MapViewRotation.Deg0;

    /// <summary>Which wall height/render style the painter should use for wireframe marks.</summary>
    public MapRenderStyle RenderStyle { get; init; } = MapRenderStyle.Wireframe;

    /// <summary>
    /// Everything drawn on the floor layer: the floor diamond and any mode-specific marks.
    /// </summary>
    /// <param name="cell">The cell's data, at wrapped coordinates.</param>
    /// <param name="column">The unrolled geometry column (differs from cell.X on tiled copies).</param>
    /// <param name="row">The unrolled geometry row.</param>
    public IEnumerable<IsoPolygon> FloorMarks(LevelMapCell cell, int column, int row)
    {
        ArgumentNullException.ThrowIfNull(cell);

        int fill = Mode is MapDisplayMode.Zones or MapDisplayMode.EntryPoints
            ? LevelMapPainter.ModalCellColor
            : LevelMapPainter.EmptyCellColor;

        yield return new IsoPolygon(
            projection.Diamond(column, row, Rotation),
            Palette.Backdrop(fill),
            IsoMarkKind.Floor);

        switch (Mode)
        {
            case MapDisplayMode.Backgrounds:
                foreach (var facing in LevelMapPainter.DrawOrder)
                {
                    byte background = cell.Side(facing).Background;
                    if (background == 0)
                    {
                        continue;
                    }

                    yield return new IsoPolygon(
                        projection.EdgeStrip(column, row, facing, Rotation,
                                             IsometricMapGeometry.StripOuterScale,
                                             IsometricMapGeometry.StripInnerScale),
                        Palette.Backdrop(background),
                        IsoMarkKind.Background,
                        facing);
                }
                break;

            case MapDisplayMode.Events when cell.HasEvent:
                yield return Center(column, row, Palette.Backdrop(LevelMapPainter.MarkerColor));
                break;

            case MapDisplayMode.Zones:
                yield return Center(column, row, Palette.Zone(cell.Zone));
                break;

            case MapDisplayMode.StartLocation when cell.IsStartLocation:
                yield return Center(column, row, Palette.Backdrop(LevelMapPainter.MarkerColor));
                break;

            case MapDisplayMode.EntryPoints when cell.IsEntryPoint:
                yield return Center(column, row, Palette.EntryPoint(cell.EntryPointIndex));
                break;
        }
    }

    /// <inheritdoc cref="FloorMarks(LevelMapCell, int, int)"/>
    public IEnumerable<IsoPolygon> FloorMarks(LevelMapCell cell) =>
        FloorMarks(cell, cell.X, cell.Y);

    /// <summary>
    /// Wall faces and, in Walls mode, blockage strips for one cell.
    /// </summary>
    public IEnumerable<IsoPolygon> WallMarks(LevelMapCell cell, int column, int row,
                                              IReadOnlyList<WallSetSlot> wallSets)
    {
        ArgumentNullException.ThrowIfNull(cell);
        ArgumentNullException.ThrowIfNull(wallSets);

        foreach (var facing in LevelMapPainter.DrawOrder)
        {
            var side = cell.Side(facing);

            if (side.WallIndex > MapPalette.NoWall)
            {
                var panels = projection.WallPanels(
                    column, row, facing, Rotation,
                    cell.HasDoorGap(facing, wallSets),
                    projection.WallHeightFor(RenderStyle));
                var color = Shade(Palette.Wall(side.WallIndex), facing);

                foreach (var panel in panels)
                {
                    yield return new IsoPolygon(panel, color, IsoMarkKind.Wall, facing);
                }
            }

            if (Mode == MapDisplayMode.Walls && side.Blockage != BlockageType.Open)
            {
                yield return new IsoPolygon(
                    projection.EdgeStrip(column, row, facing, Rotation,
                                         IsometricMapGeometry.StripOuterScale,
                                         IsometricMapGeometry.StripInnerScale),
                    Palette.Obstruction(side.Blockage),
                    IsoMarkKind.Blockage,
                    facing);
            }
        }
    }

    /// <inheritdoc cref="WallMarks(LevelMapCell, int, int, IReadOnlyList{WallSetSlot})"/>
    public IEnumerable<IsoPolygon> WallMarks(LevelMapCell cell, IReadOnlyList<WallSetSlot> wallSets) =>
        WallMarks(cell, cell.X, cell.Y, wallSets);

    /// <summary>
    /// Wall faces of one cell with their resolved layers and camera-facing classification.
    /// </summary>
    public IEnumerable<IsometricWallFace> WallFaces(
        LevelMapCell cell, int column, int row, Func<Facing, LevelWallLayers> layersForFacing)
    {
        ArgumentNullException.ThrowIfNull(cell);
        ArgumentNullException.ThrowIfNull(layersForFacing);

        foreach (var facing in LevelMapPainter.DrawOrder)
        {
            var layers = layersForFacing(facing);
            if (layers.WallIndex <= MapPalette.NoWall)
            {
                continue;
            }

            yield return new IsometricWallFace(
                column, row, cell, facing, layers,
                projection.IsFrontFacing(column, row, facing, Rotation));
        }
    }

    /// <summary>Test/simple overload applying the same layer indices to every side.</summary>
    public IEnumerable<IsometricWallFace> WallFaces(
        LevelMapCell cell, int column, int row, LevelWallLayers layers) =>
        WallFaces(cell, column, row, _ => layers);

    /// <summary>
    /// Blockage strips in Walls mode, without any wall faces. Used by the artwork renderer so
    /// editing markers stay visible over textures.
    /// </summary>
    public IEnumerable<IsoPolygon> BlockageMarks(LevelMapCell cell, int column, int row)
    {
        ArgumentNullException.ThrowIfNull(cell);

        if (Mode != MapDisplayMode.Walls)
        {
            yield break;
        }

        foreach (var facing in LevelMapPainter.DrawOrder)
        {
            var side = cell.Side(facing);
            if (side.Blockage == BlockageType.Open)
            {
                continue;
            }

            yield return new IsoPolygon(
                projection.EdgeStrip(column, row, facing, Rotation,
                                     IsometricMapGeometry.StripOuterScale,
                                     IsometricMapGeometry.StripInnerScale),
                Palette.Obstruction(side.Blockage),
                IsoMarkKind.Blockage,
                facing);
        }
    }

    /// <summary>Convenience enumeration of a cell's floor and wall marks in drawing order.</summary>
    public IEnumerable<IsoPolygon> Marks(LevelMapCell cell, IReadOnlyList<WallSetSlot> wallSets) =>
        FloorMarks(cell).Concat(WallMarks(cell, wallSets));

    /// <summary>
    /// A deterministic shade per logical facing so the four vertical faces are distinguishable.
    /// </summary>
    /// <remarks>
    /// The base wall colour still identifies the wall set; the factor is only orientation shading.
    /// Keeping the shade tied to the logical facing means a rotated view has a consistent
    /// lighting direction for each side rather than changing colour when the view turns.
    /// </remarks>
    public static MapColor Shade(MapColor color, Facing facing)
    {
        double factor = ((int)facing & 3) switch
        {
            0 => 0.80, // north
            1 => 0.64, // east
            2 => 0.96, // south
            _ => 0.72, // west
        };

        return new MapColor(Channel(color.R * factor), Channel(color.G * factor),
                            Channel(color.B * factor));

        static byte Channel(double value) => (byte)Math.Clamp(Math.Round(value), 0, 255);
    }

    private IsoPolygon Center(int column, int row, MapColor color) =>
        new(projection.CenterDiamond(column, row, Rotation), color, IsoMarkKind.Center);
}
