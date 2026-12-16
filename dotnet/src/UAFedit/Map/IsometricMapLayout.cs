using UAFcore;

namespace UAFedit.Map;

/// <summary>One cell copy visible in the isometric viewport.</summary>
/// <param name="Column">The unrolled geometry column, which may lie outside the level when tiled.</param>
/// <param name="Row">The unrolled geometry row.</param>
/// <param name="X">The wrapped level coordinate whose data is drawn.</param>
/// <param name="Y">The wrapped level coordinate.</param>
/// <param name="CenterX">Screen x of the diamond centre.</param>
/// <param name="CenterY">Screen y of the diamond centre.</param>
public readonly record struct IsometricVisibleCell(
    int Column, int Row, int X, int Y, double CenterX, double CenterY);

/// <summary>
/// Viewport, hit-testing and pan/zoom arithmetic for the isometric map.
/// </summary>
/// <remarks>
/// The projection itself lives in <see cref="IsometricMapGeometry"/>; this type adds the view's
/// camera. <see cref="ScrollX"/> and <see cref="ScrollY"/> are the camera's top-left corner in
/// unzoomed projected world units, so a screen point is
/// <c>(world - scroll) * zoom</c>. That differs from <see cref="LevelMapLayout"/>'s cell-unit
/// scroll, which is kept untouched for the top-down view.
/// </remarks>
public sealed record IsometricMapLayout(LevelMapModel? Model, MapCellGeometry Geometry)
{
    public const int LineSize = 1;
    public const int PageSize = LevelMapLayout.PageSize;

    private readonly double zoom = 1.0;

    /// <summary>Screen scale, clamped to the same range as the top-down view.</summary>
    public double Zoom
    {
        get => zoom;
        init => zoom = Math.Clamp(double.IsFinite(value) ? value : 1.0,
                                  LevelMapLayout.MinZoom, LevelMapLayout.MaxZoom);
    }

    /// <summary>Camera top-left x in unzoomed projected world units.</summary>
    public double ScrollX { get; init; }

    /// <summary>Camera top-left y in unzoomed projected world units.</summary>
    public double ScrollY { get; init; }

    /// <summary>The view rotation in 90-degree steps.</summary>
    public MapViewRotation Rotation { get; init; } = MapViewRotation.Deg0;

    /// <summary>Which wall height the active render style uses.</summary>
    public MapRenderStyle RenderStyle { get; init; } = MapRenderStyle.Wireframe;

    /// <summary>Whether the level repeats past its edges.</summary>
    public bool Tile { get; init; } = true;

    public int Width => Model?.Width ?? 0;

    public int Height => Model?.Height ?? 0;

    public IsometricMapGeometry Projection => new(Geometry);

    /// <summary>One wheel/key step in unzoomed world units.</summary>
    public double PanStep => Geometry.SquareWidth;

    /// <summary>Unzoomed world bounds of the whole level, including wall height at the top.</summary>
    public (double MinX, double MinY, double MaxX, double MaxY) WorldBounds()
    {
        if (Width <= 0 || Height <= 0)
        {
            return (0, 0, 0, 0);
        }

        var projection = Projection;
        double minX = double.PositiveInfinity, minY = double.PositiveInfinity;
        double maxX = double.NegativeInfinity, maxY = double.NegativeInfinity;

        foreach (var (u, v) in new (int U, int V)[]
                 {
                     (0, 0), (Width, 0), (Width, Height), (0, Height),
                 })
        {
            var p = projection.GridVertex(u, v, Rotation);
            minX = Math.Min(minX, p.X);
            maxX = Math.Max(maxX, p.X);
            minY = Math.Min(minY, p.Y);
            maxY = Math.Max(maxY, p.Y);
        }

        minY -= projection.WallHeight;
        return (minX, minY, maxX, maxY);
    }

    public double ContentWidth
    {
        get
        {
            var bounds = WorldBounds();
            return (bounds.MaxX - bounds.MinX) * Zoom;
        }
    }

    public double ContentHeight
    {
        get
        {
            var bounds = WorldBounds();
            return (bounds.MaxY - bounds.MinY) * Zoom;
        }
    }

    /// <summary>Projects an unzoomed world point to screen coordinates.</summary>
    public MapVertex Screen(double worldX, double worldY) =>
        new((worldX - ScrollX) * Zoom, (worldY - ScrollY) * Zoom);

    /// <inheritdoc cref="Screen(double, double)"/>
    public MapVertex Screen(MapVertex world) => Screen(world.X, world.Y);

    /// <summary>Converts a screen point back to unzoomed world coordinates.</summary>
    public MapVertex ScreenToWorld(double screenX, double screenY) =>
        new(ScrollX + (screenX / Zoom), ScrollY + (screenY / Zoom));

    /// <summary>The screen point of a cell's diamond centre.</summary>
    public MapVertex CellCenterScreen(int x, int y) =>
        Screen(Projection.CellCenter(x, y, Rotation));

    /// <summary>Whether a logical coordinate is inside the level's declared extent.</summary>
    public bool Contains(int x, int y) => x >= 0 && y >= 0 && x < Width && y < Height;

    /// <summary>
    /// Every cell copy that can touch the viewport, including the wall-height margin above it.
    /// </summary>
    /// <remarks>
    /// The viewport's four world corners are inverse-projected to continuous grid coordinates and
    /// bounded with a one-cell margin. That avoids special-casing a diamond viewport and naturally
    /// handles all four rotations.
    /// </remarks>
    public IEnumerable<IsometricVisibleCell> Visible(double viewportWidth, double viewportHeight)
    {
        if (Model is null || Width <= 0 || Height <= 0 ||
            viewportWidth <= 0 || viewportHeight <= 0)
        {
            yield break;
        }

        var projection = Projection;
        double worldLeft = ScrollX;
        double worldTop = ScrollY - projection.WallHeight;
        double worldRight = ScrollX + (viewportWidth / Zoom);
        double worldBottom = ScrollY + (viewportHeight / Zoom) + projection.WallHeight;

        double minU = double.PositiveInfinity, maxU = double.NegativeInfinity;
        double minV = double.PositiveInfinity, maxV = double.NegativeInfinity;

        foreach (var (wx, wy) in new (double, double)[]
                 {
                     (worldLeft, worldTop), (worldRight, worldTop),
                     (worldRight, worldBottom), (worldLeft, worldBottom),
                 })
        {
            var (u, v) = projection.InverseProject(wx, wy, Rotation);
            minU = Math.Min(minU, u);
            maxU = Math.Max(maxU, u);
            minV = Math.Min(minV, v);
            maxV = Math.Max(maxV, v);
        }

        int firstColumn = (int)Math.Floor(minU) - 1;
        int lastColumn = (int)Math.Ceiling(maxU) + 1;
        int firstRow = (int)Math.Floor(minV) - 1;
        int lastRow = (int)Math.Ceiling(maxV) + 1;

        for (int row = firstRow; row <= lastRow; row++)
        {
            for (int column = firstColumn; column <= lastColumn; column++)
            {
                if (!Tile && (column < 0 || column >= Width || row < 0 || row >= Height))
                {
                    continue;
                }

                int x = ViewMap.Wrap(column, Width);
                int y = ViewMap.Wrap(row, Height);
                var center = Screen(projection.CellCenter(column, row, Rotation));
                yield return new IsometricVisibleCell(column, row, x, y, center.X, center.Y);
            }
        }
    }

    /// <summary>The screen-space depth key of a side's wall face: larger y is nearer the viewer.</summary>
    public (double Y, double X) Depth(int column, int row, Facing facing)
    {
        var midpoint = Projection.EdgeMidpoint(column, row, facing, Rotation);
        return (midpoint.Y, midpoint.X);
    }

    /// <summary>Clamps a camera position for an untiled map; tiled maps are unbounded.</summary>
    public (double X, double Y) ClampScroll(double x, double y,
                                            double viewportWidth, double viewportHeight)
    {
        if (Tile)
        {
            return (Finite(x), Finite(y));
        }

        var bounds = WorldBounds();
        double viewWorldWidth = viewportWidth / Zoom;
        double viewWorldHeight = viewportHeight / Zoom;

        double minX = bounds.MinX;
        double maxX = Math.Max(minX, bounds.MaxX - viewWorldWidth);
        double minY = bounds.MinY;
        double maxY = Math.Max(minY, bounds.MaxY - viewWorldHeight);

        return (Math.Clamp(Finite(x), minX, maxX), Math.Clamp(Finite(y), minY, maxY));

        static double Finite(double value) => double.IsFinite(value) ? value : 0;
    }

    /// <summary>Moves the camera the least amount that shows a cell's whole diamond.</summary>
    public IsometricMapLayout ScrollToShow(int x, int y, double viewportWidth,
                                           double viewportHeight)
    {
        if (Width <= 0 || Height <= 0 || viewportWidth <= 0 || viewportHeight <= 0)
        {
            return this;
        }

        var projection = Projection;
        var diamond = projection.Diamond(x, y, Rotation);
        double minX = diamond.Min(p => p.X), maxX = diamond.Max(p => p.X);
        double minY = diamond.Min(p => p.Y), maxY = diamond.Max(p => p.Y);
        double worldWidth = viewportWidth / Zoom;
        double worldHeight = viewportHeight / Zoom;

        double sx = ScrollX;
        if (minX < sx)
        {
            sx = minX;
        }
        else if (maxX > sx + worldWidth)
        {
            sx = maxX - worldWidth;
        }

        double sy = ScrollY;
        if (minY < sy)
        {
            sy = minY;
        }
        else if (maxY > sy + worldHeight)
        {
            sy = maxY - worldHeight;
        }

        var (clampedX, clampedY) = ClampScroll(sx, sy, viewportWidth, viewportHeight);
        return this with { ScrollX = clampedX, ScrollY = clampedY };
    }

    /// <summary>Centres the viewport on a cell, clamped for an untiled map.</summary>
    public IsometricMapLayout CenterOn(int x, int y, double viewportWidth, double viewportHeight)
    {
        if (Width <= 0 || Height <= 0 || viewportWidth <= 0 || viewportHeight <= 0)
        {
            return this;
        }

        var center = Projection.CellCenter(x, y, Rotation);
        double sx = center.X - (viewportWidth / (2.0 * Zoom));
        double sy = center.Y - (viewportHeight / (2.0 * Zoom));
        var (clampedX, clampedY) = ClampScroll(sx, sy, viewportWidth, viewportHeight);
        return this with { ScrollX = clampedX, ScrollY = clampedY };
    }

    /// <summary>Changes zoom while keeping the world point under the pointer fixed.</summary>
    public IsometricMapLayout ZoomAt(double requestedZoom, double screenX, double screenY,
                                    double viewportWidth, double viewportHeight)
    {
        double newZoom = Math.Clamp(double.IsFinite(requestedZoom) ? requestedZoom : Zoom,
                                    LevelMapLayout.MinZoom, LevelMapLayout.MaxZoom);
        var world = ScreenToWorld(screenX, screenY);

        var candidate = this with { Zoom = newZoom };
        double sx = world.X - (screenX / newZoom);
        double sy = world.Y - (screenY / newZoom);
        var (clampedX, clampedY) = candidate.ClampScroll(sx, sy, viewportWidth, viewportHeight);

        return candidate with { ScrollX = clampedX, ScrollY = clampedY };
    }

    /// <summary>Which cell and side a screen point hits, or null when it is outside an untiled map.</summary>
    public MapHit? HitTest(double screenX, double screenY)
    {
        if (Model is not { } model || Width <= 0 || Height <= 0)
        {
            return null;
        }

        var projection = Projection;
        var world = ScreenToWorld(screenX, screenY);
        var (u, v) = projection.InverseProject(world.X, world.Y, Rotation);
        int column = (int)Math.Floor(u);
        int row = (int)Math.Floor(v);

        // Wall faces rise above their base, so a click can inverse-project into a neighbouring
        // cell. Check a small neighbourhood and take the front-most face under the point.
        (int Column, int Row, int X, int Y, Facing Side, double DepthY, double DepthX)? best = null;

        for (int candidateRow = row - 2; candidateRow <= row + 2; candidateRow++)
        {
            for (int candidateColumn = column - 2; candidateColumn <= column + 2; candidateColumn++)
            {
                if (!Tile && (candidateColumn < 0 || candidateColumn >= Width ||
                              candidateRow < 0 || candidateRow >= Height))
                {
                    continue;
                }

                int x = ViewMap.Wrap(candidateColumn, Width);
                int y = ViewMap.Wrap(candidateRow, Height);
                var cell = model.At(x, y);

                foreach (var facing in LevelMapPainter.DrawOrder)
                {
                    if (cell.Side(facing).WallIndex <= MapPalette.NoWall)
                    {
                        continue;
                    }

                    var quad = projection.WallQuad(
                        candidateColumn, candidateRow, facing, Rotation,
                        height: projection.WallHeightFor(RenderStyle));
                    if (!PointInConvexPolygon(quad, world.X, world.Y))
                    {
                        continue;
                    }

                    var depth = Depth(candidateColumn, candidateRow, facing);
                    if (best is null ||
                        depth.Y > best.Value.DepthY ||
                        (Math.Abs(depth.Y - best.Value.DepthY) < 1e-9 &&
                         depth.X > best.Value.DepthX))
                    {
                        best = (candidateColumn, candidateRow, x, y, facing, depth.Y, depth.X);
                    }
                }
            }
        }

        if (best is { } wall)
        {
            return new MapHit(
                wall.X, wall.Y, wall.Side,
                (int)((u - column) * Geometry.SquareWidth),
                (int)((v - row) * Geometry.SquareHeight));
        }

        if (!Tile && (column < 0 || column >= Width || row < 0 || row >= Height))
        {
            return null;
        }

        double fractionU = u - column;
        double fractionV = v - row;
        int wrappedX = ViewMap.Wrap(column, Math.Max(Width, 1));
        int wrappedY = ViewMap.Wrap(row, Math.Max(Height, 1));

        return new MapHit(
            wrappedX, wrappedY,
            IsometricMapGeometry.NearestSide(fractionU, fractionV),
            (int)(fractionU * Geometry.SquareWidth),
            (int)(fractionV * Geometry.SquareHeight));
    }

    /// <summary>Whether a point lies in or on a convex polygon.</summary>
    public static bool PointInConvexPolygon(IReadOnlyList<MapVertex> polygon, double x, double y)
    {
        if (polygon.Count < 3)
        {
            return false;
        }

        bool positive = false;
        bool negative = false;

        for (int i = 0; i < polygon.Count; i++)
        {
            var a = polygon[i];
            var b = polygon[(i + 1) % polygon.Count];
            double cross = ((b.X - a.X) * (y - a.Y)) - ((b.Y - a.Y) * (x - a.X));

            if (cross > 1e-9)
            {
                positive = true;
            }
            else if (cross < -1e-9)
            {
                negative = true;
            }

            if (positive && negative)
            {
                return false;
            }
        }

        return true;
    }
}
