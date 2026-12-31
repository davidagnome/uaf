using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Data;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Media.Immutable;
using UAF.Serialization;
using UAFcore;
using SurfaceRect = UAF.Media.SurfaceRect;

namespace UAFedit.Map;

/// <summary>
/// The editor's level map: a scrollable, zoomable grid of cells with their walls, doors and
/// blockages, shown either top-down or as a flat isometric schematic.
/// </summary>
/// <remarks>
/// <para>
/// The Avalonia replacement for <c>CDlgPartialMapPicture</c> hosted in <c>CUAFWinEdView</c>
/// (<c>UAFWinEd/DlgPicture.cpp</c>, <c>UAFWinEd/UAFWinEdView.cpp</c>). Deliberately thin: what to
/// draw and where comes from the map layout and painter classes, which are ordinary classes a test
/// can drive without a window. This file owns the parts that genuinely need one — brushes, pointer
/// and key handling, and the redraw.
/// </para>
/// <para>
/// The top-down path is the original orthogonal map and is kept unchanged. The isometric path is a
/// view-only projection over the same cells: it can be rotated in quarter turns, shows all four
/// logical wall faces, and edits through the same <see cref="SelectedCell"/> and
/// <see cref="SelectedSide"/> state.
/// </para>
/// <para>
/// <b>It scrolls itself rather than sitting in a <c>ScrollViewer</c>.</b> The map is a torus and has
/// no extent to scroll within; a scroll viewer would need a content size, and any size it was given
/// would be a lie. So <see cref="ScrollX"/> and <see cref="ScrollY"/> are properties of the view,
/// the wheel and the keyboard drive them, and <see cref="MeasureOverride"/> takes whatever room it
/// is offered.
/// </para>
/// <para>
/// The original's editing modes — placing walls, dragging blockages, the undo stack
/// (<c>UAFWinEdView.cpp:2431</c>) — are not here. This is the view; a tool layer above it can turn
/// <see cref="SelectedCell"/> and <see cref="SelectedSide"/> into edits.
/// </para>
/// </remarks>
public class LevelMapView : Control
{
    private readonly Dictionary<int, ImmutableSolidColorBrush> brushes = [];
    private readonly Dictionary<uint, ImmutableSolidColorBrush> colorBrushes = [];

    private bool panning;
    private Point panOrigin;
    private double panScrollX;
    private double panScrollY;
    private MapHit? hoverHit;

    static LevelMapView()
    {
        AffectsRender<LevelMapView>(
            ModelProperty, ModeProperty, PaletteProperty, GeometryProperty,
            ZoomProperty, ScrollXProperty, ScrollYProperty, TileProperty,
            SelectedCellProperty, SelectedSideProperty, ProjectionProperty, RotationProperty,
            RenderStyleProperty, ArtCacheProperty);
    }

    public LevelMapView()
    {
        // The cells are 16 pixels of hand-placed 2-pixel dashes. Antialiasing them turns the grid
        // dots into grey smudges at any zoom that is not a whole number.
        RenderOptions.SetEdgeMode(this, EdgeMode.Aliased);
        ClipToBounds = true;
        Focusable = true;
    }

    /// <summary>The level being shown. Null draws nothing.</summary>
    public static readonly StyledProperty<LevelMapModel?> ModelProperty =
        AvaloniaProperty.Register<LevelMapView, LevelMapModel?>(nameof(Model));

    /// <inheritdoc cref="ModelProperty"/>
    public LevelMapModel? Model
    {
        get => GetValue(ModelProperty);
        set => SetValue(ModelProperty, value);
    }

    /// <summary>Whether the map is drawn top-down or isometrically.</summary>
    public static readonly StyledProperty<MapProjection> ProjectionProperty =
        AvaloniaProperty.Register<LevelMapView, MapProjection>(
            nameof(Projection), MapProjection.TopDown);

    /// <inheritdoc cref="ProjectionProperty"/>
    public MapProjection Projection
    {
        get => GetValue(ProjectionProperty);
        set => SetValue(ProjectionProperty, value);
    }

    /// <summary>The isometric view's rotation in 90-degree steps.</summary>
    public static readonly StyledProperty<MapViewRotation> RotationProperty =
        AvaloniaProperty.Register<LevelMapView, MapViewRotation>(
            nameof(Rotation), MapViewRotation.Deg0);

    /// <inheritdoc cref="RotationProperty"/>
    public MapViewRotation Rotation
    {
        get => GetValue(RotationProperty);
        set => SetValue(RotationProperty, value);
    }

    /// <summary>Whether isometric walls use the schematic or textured artwork renderer.</summary>
    public static readonly StyledProperty<MapRenderStyle> RenderStyleProperty =
        AvaloniaProperty.Register<LevelMapView, MapRenderStyle>(
            nameof(RenderStyle), MapRenderStyle.Wireframe);

    /// <inheritdoc cref="RenderStyleProperty"/>
    public MapRenderStyle RenderStyle
    {
        get => GetValue(RenderStyleProperty);
        set => SetValue(RenderStyleProperty, value);
    }

    /// <summary>The design's wall/door/overlay art cache, used in Artwork style.</summary>
    public static readonly StyledProperty<MapArtCache?> ArtCacheProperty =
        AvaloniaProperty.Register<LevelMapView, MapArtCache?>(nameof(ArtCache));

    /// <inheritdoc cref="ArtCacheProperty"/>
    public MapArtCache? ArtCache
    {
        get => GetValue(ArtCacheProperty);
        set => SetValue(ArtCacheProperty, value);
    }

    /// <summary>What the centre of each cell shows.</summary>
    public static readonly StyledProperty<MapDisplayMode> ModeProperty =
        AvaloniaProperty.Register<LevelMapView, MapDisplayMode>(nameof(Mode));

    /// <inheritdoc cref="ModeProperty"/>
    public MapDisplayMode Mode
    {
        get => GetValue(ModeProperty);
        set => SetValue(ModeProperty, value);
    }

    /// <summary>The design's editor colours. Defaults to the built-in sixteen.</summary>
    public static readonly StyledProperty<MapPalette> PaletteProperty =
        AvaloniaProperty.Register<LevelMapView, MapPalette>(nameof(Palette), MapPalette.Default);

    /// <inheritdoc cref="PaletteProperty"/>
    public MapPalette Palette
    {
        get => GetValue(PaletteProperty);
        set => SetValue(PaletteProperty, value);
    }

    /// <summary>The design's cell layout. Defaults to the built-in 16-pixel square.</summary>
    public static readonly StyledProperty<MapCellGeometry> GeometryProperty =
        AvaloniaProperty.Register<LevelMapView, MapCellGeometry>(
            nameof(Geometry), MapCellGeometry.Default);

    /// <inheritdoc cref="GeometryProperty"/>
    public MapCellGeometry Geometry
    {
        get => GetValue(GeometryProperty);
        set => SetValue(GeometryProperty, value);
    }

    /// <summary>Screen pixels per geometry pixel, clamped to the layout's range.</summary>
    public static readonly StyledProperty<double> ZoomProperty =
        AvaloniaProperty.Register<LevelMapView, double>(
            nameof(Zoom), 2.0, defaultBindingMode: BindingMode.TwoWay);

    /// <inheritdoc cref="ZoomProperty"/>
    public double Zoom
    {
        get => GetValue(ZoomProperty);
        set => SetValue(ZoomProperty, Math.Clamp(value, LevelMapLayout.MinZoom,
                                                 LevelMapLayout.MaxZoom));
    }

    /// <summary>Leftmost visible column, in cells.</summary>
    public static readonly StyledProperty<double> ScrollXProperty =
        AvaloniaProperty.Register<LevelMapView, double>(
            nameof(ScrollX), defaultBindingMode: BindingMode.TwoWay);

    /// <inheritdoc cref="ScrollXProperty"/>
    public double ScrollX
    {
        get => GetValue(ScrollXProperty);
        set => SetValue(ScrollXProperty, value);
    }

    /// <summary>Topmost visible row, in cells.</summary>
    public static readonly StyledProperty<double> ScrollYProperty =
        AvaloniaProperty.Register<LevelMapView, double>(
            nameof(ScrollY), defaultBindingMode: BindingMode.TwoWay);

    /// <inheritdoc cref="ScrollYProperty"/>
    public double ScrollY
    {
        get => GetValue(ScrollYProperty);
        set => SetValue(ScrollYProperty, value);
    }

    /// <summary>Whether the level repeats past its edges (<see cref="LevelMapLayout.Tile"/>).</summary>
    public static readonly StyledProperty<bool> TileProperty =
        AvaloniaProperty.Register<LevelMapView, bool>(nameof(Tile), true);

    /// <inheritdoc cref="TileProperty"/>
    public bool Tile
    {
        get => GetValue(TileProperty);
        set => SetValue(TileProperty, value);
    }

    /// <summary>The selected square, or null. Two-way by default — this is the view's output.</summary>
    public static readonly StyledProperty<MapPoint?> SelectedCellProperty =
        AvaloniaProperty.Register<LevelMapView, MapPoint?>(
            nameof(SelectedCell), defaultBindingMode: BindingMode.TwoWay);

    /// <inheritdoc cref="SelectedCellProperty"/>
    public MapPoint? SelectedCell
    {
        get => GetValue(SelectedCellProperty);
        set => SetValue(SelectedCellProperty, value);
    }

    /// <summary>
    /// Which side of the selected square a click landed on.
    /// </summary>
    /// <remarks>
    /// Separate from <see cref="SelectedCell"/> because the editor's wall tools need the side and
    /// its event tools do not, and because a click that does not move the selection can still
    /// change the side.
    /// </remarks>
    public static readonly StyledProperty<Facing> SelectedSideProperty =
        AvaloniaProperty.Register<LevelMapView, Facing>(
            nameof(SelectedSide), defaultBindingMode: BindingMode.TwoWay);

    /// <inheritdoc cref="SelectedSideProperty"/>
    public Facing SelectedSide
    {
        get => GetValue(SelectedSideProperty);
        set => SetValue(SelectedSideProperty, value);
    }

    /// <summary>
    /// Whether a click picks the side nearest the point rather than keeping the current one.
    /// </summary>
    /// <remarks>
    /// <c>m_KwikKlik</c> (<c>UAFWinEd.cpp:62</c>), on by default there and here. With it off the
    /// original returns <c>currFacing</c> from <c>MousePointToWall</c> and the click position picks
    /// only the square.
    /// </remarks>
    public static readonly StyledProperty<bool> KwikKlikProperty =
        AvaloniaProperty.Register<LevelMapView, bool>(nameof(KwikKlik), true);

    /// <inheritdoc cref="KwikKlikProperty"/>
    public bool KwikKlik
    {
        get => GetValue(KwikKlikProperty);
        set => SetValue(KwikKlikProperty, value);
    }

    /// <summary>The layout the view is currently drawing through.</summary>
    /// <remarks>
    /// Rebuilt on every access rather than cached, because every input to it is a styled property
    /// and a cache would need invalidating from eight places to save building a record.
    /// </remarks>
    public LevelMapLayout Layout =>
        Model is { } model
            ? new LevelMapLayout(model.Width, model.Height, Geometry)
            {
                Zoom = Zoom,
                ScrollX = ScrollX,
                ScrollY = ScrollY,
                Tile = Tile,
            }
            : new LevelMapLayout(0, 0, Geometry) { Zoom = Zoom, Tile = Tile };

    /// <summary>The painter the top-down view is currently drawing through.</summary>
    public LevelMapPainter Painter => new(Geometry, Palette) { Mode = Mode };

    /// <summary>The viewport for the isometric view.</summary>
    public IsometricMapLayout IsometricLayout =>
        new(Model, Geometry)
        {
            Rotation = Rotation,
            RenderStyle = RenderStyle,
            Zoom = Zoom,
            ScrollX = ScrollX,
            ScrollY = ScrollY,
            Tile = Tile,
        };

    /// <summary>The painter the isometric view is currently drawing through.</summary>
    public IsometricMapPainter IsometricPainter =>
        new(Geometry, Palette) { Mode = Mode, Rotation = Rotation, RenderStyle = RenderStyle };

    /// <summary>The hovered cell/side in isometric mode, or null.</summary>
    public MapHit? HoverHit => hoverHit;

    /// <summary>Scrolls so a square is visible, moving as little as possible.</summary>
    public void ScrollToShow(int x, int y)
    {
        if (Projection == MapProjection.Isometric)
        {
            var moved = IsometricLayout.ScrollToShow(x, y, Bounds.Width, Bounds.Height);
            ScrollX = moved.ScrollX;
            ScrollY = moved.ScrollY;
            return;
        }

        var topDown = Layout.ScrollToShow(x, y, Bounds.Width, Bounds.Height);
        ScrollX = topDown.ScrollX;
        ScrollY = topDown.ScrollY;
    }

    /// <summary>Centres the viewport on a cell without changing the selection.</summary>
    private void CenterOn(MapPoint point)
    {
        if (Projection == MapProjection.Isometric)
        {
            var moved = IsometricLayout.CenterOn(point.X, point.Y, Bounds.Width, Bounds.Height);
            ScrollX = moved.ScrollX;
            ScrollY = moved.ScrollY;
            return;
        }

        var layout = Layout;
        if (layout.Width <= 0 || layout.Height <= 0 || Bounds.Width <= 0 || Bounds.Height <= 0)
        {
            return;
        }

        double sx = point.X + 0.5 - (Bounds.Width / (2.0 * layout.CellWidth));
        double sy = point.Y + 0.5 - (Bounds.Height / (2.0 * layout.CellHeight));
        var (x, y) = layout.ClampScroll(sx, sy, Bounds.Width, Bounds.Height);
        ScrollX = x;
        ScrollY = y;
    }

    /// <summary>Clears hover state and redraws when projection or rotation changes.</summary>
    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);

        if (change.Property == ModelProperty)
        {
            hoverHit = null;
            InvalidateVisual();
            return;
        }

        if (change.Property != ProjectionProperty && change.Property != RotationProperty)
        {
            return;
        }

        hoverHit = null;
        if (Projection == MapProjection.Isometric)
        {
            MapPoint? target = SelectedCell;
            if (target is null && Model is { Width: > 0, Height: > 0 } model)
            {
                target = new MapPoint(model.Width / 2, model.Height / 2);
            }

            if (target is { } point)
            {
                CenterOn(point);
            }
            else
            {
                ScrollX = 0;
                ScrollY = 0;
            }
        }
        else if (change.Property == ProjectionProperty)
        {
            if (SelectedCell is { } selected)
            {
                CenterOn(selected);
            }
            else
            {
                ScrollX = 0;
                ScrollY = 0;
            }
        }

        InvalidateVisual();
    }

    /// <summary>
    /// Takes whatever room it is offered.
    /// </summary>
    /// <remarks>
    /// A map has no natural size — it is a window onto a torus. When the parent offers infinity
    /// (a <c>StackPanel</c>, say) the level's own extent is the only sensible answer, so that is
    /// what is given.
    /// </remarks>
    protected override Size MeasureOverride(Size availableSize)
    {
        if (Projection == MapProjection.Isometric)
        {
            var isometric = IsometricLayout;
            double isometricWidth = double.IsInfinity(availableSize.Width)
                ? isometric.ContentWidth
                : availableSize.Width;
            double isometricHeight = double.IsInfinity(availableSize.Height)
                ? isometric.ContentHeight
                : availableSize.Height;
            return new Size(isometricWidth, isometricHeight);
        }

        var layout = Layout;

        double width = double.IsInfinity(availableSize.Width)
            ? layout.ContentWidth
            : availableSize.Width;

        double height = double.IsInfinity(availableSize.Height)
            ? layout.ContentHeight
            : availableSize.Height;

        return new Size(width, height);
    }

    public override void Render(DrawingContext context)
    {
        base.Render(context);

        var bounds = new Rect(Bounds.Size);

        // The area outside the level, when tiling is off, is the same black an empty cell is --
        // the original clears its whole surface to it (DlgPicture.cpp:914).
        context.FillRectangle(Brush(Palette.Backdrop(LevelMapPainter.EmptyCellColor)), bounds);

        if (Model is not { } model || model.Width <= 0 || model.Height <= 0)
        {
            return;
        }

        if (Projection == MapProjection.Isometric)
        {
            RenderIsometric(context, bounds, model);
            return;
        }

        var layout = Layout;
        var painter = Painter;
        double zoom = layout.Zoom;
        var wallSets = model.WallSets;

        foreach (var visible in layout.Visible(bounds.Width, bounds.Height))
        {
            var cell = model.At(visible.X, visible.Y);

            foreach (var mark in painter.Marks(cell, wallSets))
            {
                var rect = Place(mark.Rect, visible.Left, visible.Top, zoom);
                if (rect.Width > 0 && rect.Height > 0)
                {
                    context.FillRectangle(Brush(mark.Color), rect);
                }
            }
        }

        DrawSelection(context, layout, painter);
    }

    /// <summary>Draws the isometric projection: floors, depth-sorted walls, overlays and compass.</summary>
    private void RenderIsometric(DrawingContext context, Rect bounds, LevelMapModel model)
    {
        var layout = IsometricLayout;
        var painter = IsometricPainter;
        var visible = layout.Visible(bounds.Width, bounds.Height).ToList();
        if (visible.Count == 0)
        {
            return;
        }

        var gridPen = new Pen(Brush(Color.FromArgb(55, 220, 220, 220)), 1);
        var floorGeometry = new List<(IsoPolygon Mark, Point[] Points)>();
        foreach (var item in visible)
        {
            var cell = model.At(item.X, item.Y);
            foreach (var mark in painter.FloorMarks(cell, item.Column, item.Row))
            {
                floorGeometry.Add((mark, ToScreenPoints(layout, mark.Points)));
            }
        }

        foreach (var (mark, points) in floorGeometry)
        {
            context.DrawGeometry(Brush(mark.Color),
                                 mark.Kind == IsoMarkKind.Floor ? gridPen : null,
                                 PolygonGeometry(points));
        }

        if (RenderStyle == MapRenderStyle.Artwork)
        {
            RenderArtworkWalls(context, layout, painter, model, visible);
        }
        else
        {
            RenderWireframeWalls(context, layout, painter, model, visible);
        }

        if (hoverHit is { } hover)
        {
            DrawFacingOverlay(context, layout, model, visible, hover, selected: false);
        }

        if (SelectedCell is { } selected)
        {
            DrawFacingOverlay(
                context, layout, model, visible,
                new MapHit(selected.X, selected.Y, SelectedSide, 0, 0),
                selected: true);
        }
    }

    private void RenderWireframeWalls(DrawingContext context, IsometricMapLayout layout,
                                      IsometricMapPainter painter, LevelMapModel model,
                                      IReadOnlyList<IsometricVisibleCell> visible)
    {
        var wallMarks = new List<(IsoPolygon Mark, double DepthY, double DepthX, int Order)>();
        int order = 0;
        foreach (var item in visible)
        {
            var cell = model.At(item.X, item.Y);
            foreach (var mark in painter.WallMarks(cell, item.Column, item.Row, model.WallSets))
            {
                var depth = layout.Depth(item.Column, item.Row, mark.Side);
                wallMarks.Add((mark, depth.Y, depth.X, order++));
            }
        }

        wallMarks.Sort((a, b) =>
        {
            int result = a.DepthY.CompareTo(b.DepthY);
            if (result != 0)
            {
                return result;
            }

            result = a.DepthX.CompareTo(b.DepthX);
            if (result != 0)
            {
                return result;
            }

            result = KindOrder(a.Mark.Kind).CompareTo(KindOrder(b.Mark.Kind));
            return result != 0 ? result : a.Order.CompareTo(b.Order);
        });

        var wallPen = new Pen(Brush(Color.FromArgb(200, 235, 235, 235)),
                              Math.Max(1.0, layout.Zoom / 4.0));
        foreach (var item in wallMarks)
        {
            var points = ToScreenPoints(layout, item.Mark.Points);
            context.DrawGeometry(
                Brush(item.Mark.Color),
                item.Mark.Kind == IsoMarkKind.Wall ? wallPen : null,
                PolygonGeometry(points));
        }
    }

    private readonly record struct ArtworkDrawItem(
        IsometricWallFace? Face,
        IsoPolygon? Mark,
        double DepthY,
        double DepthX,
        int Order);

    private void RenderArtworkWalls(DrawingContext context, IsometricMapLayout layout,
                                     IsometricMapPainter painter, LevelMapModel model,
                                     IReadOnlyList<IsometricVisibleCell> visible)
    {
        var items = new List<ArtworkDrawItem>();
        int order = 0;

        foreach (var item in visible)
        {
            var cell = model.At(item.X, item.Y);
            foreach (var face in painter.WallFaces(
                         cell, item.Column, item.Row,
                         facing => model.LayersAt(item.X, item.Y, facing)))
            {
                var depth = layout.Depth(item.Column, item.Row, face.Facing);
                items.Add(new ArtworkDrawItem(face, null, depth.Y, depth.X, order++));
            }

            foreach (var block in painter.BlockageMarks(cell, item.Column, item.Row))
            {
                var depth = layout.Depth(item.Column, item.Row, block.Side);
                items.Add(new ArtworkDrawItem(null, block, depth.Y, depth.X, order++));
            }
        }

        items.Sort((a, b) =>
        {
            int result = a.DepthY.CompareTo(b.DepthY);
            if (result != 0)
            {
                return result;
            }

            result = a.DepthX.CompareTo(b.DepthX);
            if (result != 0)
            {
                return result;
            }

            result = (a.Face is not null ? 0 : 1).CompareTo(b.Face is not null ? 0 : 1);
            return result != 0 ? result : a.Order.CompareTo(b.Order);
        });

        var outlinePen = new Pen(Brush(Color.FromArgb(210, 235, 235, 235)),
                                 Math.Max(1.0, layout.Zoom / 4.0));
        double artworkHeight = layout.Projection.WallHeightFor(MapRenderStyle.Artwork);

        foreach (var item in items)
        {
            if (item.Face is { } face)
            {
                DrawArtworkFace(context, layout, model, face, artworkHeight, outlinePen);
            }
            else if (item.Mark is { } mark)
            {
                context.DrawGeometry(
                    Brush(mark.Color), null,
                    PolygonGeometry(ToScreenPoints(layout, mark.Points)));
            }
        }
    }

    private void DrawArtworkFace(DrawingContext context, IsometricMapLayout layout,
                                  LevelMapModel model, IsometricWallFace face,
                                  double artworkHeight, IPen outlinePen)
    {
        var projection = layout.Projection;
        var wallSlot = WallSlotAt(model, face.Layers.WallIndex);
        var doorSlot = WallSlotAt(model, face.Layers.DoorIndex);
        var overlaySlot = WallSlotAt(model, face.Layers.OverlayIndex);

        string? wallFile = wallSlot?.WallFile;
        string? doorFile = doorSlot?.DoorFile;
        string? overlayFile = overlaySlot?.OverlayFile;

        var wallTexture = ArtCache?.GetTexture(wallFile, WallLayer.Wall);
        var doorTexture = string.IsNullOrWhiteSpace(doorFile)
            ? null
            : ArtCache?.GetTexture(doorFile, WallLayer.Door);
        var overlayTexture = string.IsNullOrWhiteSpace(overlayFile)
            ? null
            : ArtCache?.GetTexture(overlayFile, WallLayer.Overlay);

        var fullQuad = projection.WallQuad(
            face.Column, face.Row, face.Facing, layout.Rotation,
            height: artworkHeight);

        if (!face.IsFrontFacing)
        {
            bool doorGap = !string.IsNullOrWhiteSpace(doorFile);
            var panels = projection.WallPanels(
                face.Column, face.Row, face.Facing, layout.Rotation,
                doorGap, artworkHeight);
            var color = IsometricMapPainter.Shade(
                Palette.Wall(face.Layers.WallIndex), face.Facing);
            var pen = new Pen(Brush(color), Math.Max(1.0, layout.Zoom * 0.5));
            foreach (var panel in panels)
            {
                context.DrawGeometry(
                    null, pen,
                    PolygonGeometry(ToScreenPoints(layout, panel)));
            }

            return;
        }

        if (wallTexture is not null)
        {
            DrawTexturedQuad(context, layout, fullQuad, wallTexture);
        }
        else
        {
            bool doorGap = !string.IsNullOrWhiteSpace(doorFile) && doorTexture is null;
            var panels = projection.WallPanels(
                face.Column, face.Row, face.Facing, layout.Rotation,
                doorGap, artworkHeight);
            var color = IsometricMapPainter.Shade(
                Palette.Wall(face.Layers.WallIndex), face.Facing);
            foreach (var panel in panels)
            {
                context.DrawGeometry(
                    Brush(color), outlinePen,
                    PolygonGeometry(ToScreenPoints(layout, panel)));
            }
        }

        if (doorTexture is null && overlayTexture is null)
        {
            return;
        }

        void DrawDoor()
        {
            if (doorTexture is not null)
            {
                DrawTexturedQuad(context, layout, fullQuad, doorTexture);
            }
        }

        void DrawOverlay()
        {
            if (overlayTexture is not null)
            {
                DrawTexturedQuad(context, layout, fullQuad, overlayTexture,
                                 OverlayOpacity(wallSlot));
            }
        }

        if (wallSlot is { DoorFirst: not 0 })
        {
            DrawDoor();
            DrawOverlay();
        }
        else
        {
            DrawOverlay();
            DrawDoor();
        }
    }

    private static double OverlayOpacity(WallSetSlot? wallSlot)
    {
        if (wallSlot is not { BlendOverlay: not 0 })
        {
            return 1.0;
        }

        int destinationWeight = Math.Clamp(wallSlot.BlendAmount, 0, 256);
        return Math.Clamp((256.0 - destinationWeight) / 256.0, 0.0, 1.0);
    }

    private static WallSetSlot? WallSlotAt(LevelMapModel model, int index) =>
        index > MapPalette.NoWall && index < model.WallSets.Count
            ? model.WallSets[index]
            : null;

    /// <summary>
    /// Maps a cropped wall texture onto an isometric wall quad with nearest-neighbour sampling.
    /// </summary>
    /// <remarks>
    /// The quad is a parallelogram: the source texture's top edge maps to the wall top and its
    /// bottom edge to the base. Avalonia's matrix maps the local texture rectangle to those four
    /// screen points; the result is an affine transform with no per-pixel work in managed code.
    /// </remarks>
    private void DrawTexturedQuad(DrawingContext context, IsometricMapLayout layout,
                                  MapVertex[] quad, MapArtTexture texture,
                                  double opacity = 1.0)
    {
        if (texture.Width <= 0 || texture.Height <= 0 || quad.Length < 4)
        {
            return;
        }

        var baseStart = layout.Screen(quad[0]);
        var baseEnd = layout.Screen(quad[1]);
        var topStart = layout.Screen(quad[3]);
        double height = baseStart.Y - topStart.Y;
        if (height <= 0)
        {
            return;
        }

        var matrix = IsometricArtMapping.WallTextureMatrix(
            baseStart, baseEnd, topStart, texture.Width, texture.Height);

        var sourceRect = new Rect(0, 0, texture.Width, texture.Height);
        var options = new RenderOptions
        {
            BitmapInterpolationMode = BitmapInterpolationMode.None,
        };

        using (context.PushRenderOptions(options))
        using (context.PushTransform(matrix))
        {
            if (opacity < 0.999)
            {
                using (context.PushOpacity(opacity))
                {
                    context.DrawImage(texture.Bitmap, sourceRect, sourceRect);
                }
            }
            else
            {
                context.DrawImage(texture.Bitmap, sourceRect, sourceRect);
            }
        }
    }

    private static int KindOrder(IsoMarkKind kind) =>
        kind == IsoMarkKind.Wall ? 0 : 1;

    /// <summary>
    /// Outlines a cell and highlights one logical wall facing, with labels on the selected cell.
    /// </summary>
    /// <remarks>
    /// Drawn after all walls so the selected cell remains inspectable even when neighbouring wall
    /// faces overlap it. On a tiled small level every visible copy of the cell gets the overlay.
    /// </remarks>
    private void DrawFacingOverlay(DrawingContext context, IsometricMapLayout layout,
                                   LevelMapModel model,
                                   IReadOnlyList<IsometricVisibleCell> visible,
                                   MapHit hit, bool selected)
    {
        var projection = layout.Projection;
        double zoom = layout.Zoom;
        var markerBrush = Brush(Color.FromArgb(selected ? (byte)255 : (byte)145, 255, 255, 255));
        var highlightBrush = Brush(Color.FromArgb(selected ? (byte)35 : (byte)20, 255, 255, 255));
        double thickness = selected ? Math.Max(2.0, zoom * 0.7) : Math.Max(1.0, zoom * 0.4);
        var outlinePen = new Pen(markerBrush, thickness);
        var facePen = new Pen(markerBrush, Math.Max(1.0, thickness * 0.6));

        foreach (var item in visible)
        {
            if (item.X != hit.X || item.Y != hit.Y)
            {
                continue;
            }

            var diamond = ToScreenPoints(
                layout, projection.Diamond(item.Column, item.Row, layout.Rotation));
            context.DrawGeometry(null, outlinePen, PolygonGeometry(diamond));

            var cell = model.At(item.X, item.Y);
            if (cell.Side(hit.Side).WallIndex > MapPalette.NoWall)
            {
                var panels = projection.WallPanels(
                    item.Column, item.Row, hit.Side, layout.Rotation,
                    cell.HasDoorGap(hit.Side, model.WallSets),
                    projection.WallHeightFor(layout.RenderStyle));
                foreach (var panel in panels)
                {
                    context.DrawGeometry(highlightBrush, facePen,
                                         PolygonGeometry(ToScreenPoints(layout, panel)));
                }
            }

            var edge = projection.Edge(item.Column, item.Row, hit.Side, layout.Rotation);
            var edgeStart = layout.Screen(edge.Start);
            var edgeEnd = layout.Screen(edge.End);
            var start = new Point(edgeStart.X, edgeStart.Y);
            var end = new Point(edgeEnd.X, edgeEnd.Y);
            context.DrawLine(new Pen(markerBrush, thickness), start, end);

            var centerVertex = layout.CellCenterScreen(item.Column, item.Row);
            var center = new Point(centerVertex.X, centerVertex.Y);
            var mid = new Point((start.X + end.X) / 2.0, (start.Y + end.Y) / 2.0);
            double dx = mid.X - center.X;
            double dy = mid.Y - center.Y;
            double length = Math.Sqrt((dx * dx) + (dy * dy));
            if (length > 0)
            {
                dx /= length;
                dy /= length;
            }

            double arrow = selected ? Math.Max(6.0, zoom * 2.6) : Math.Max(5.0, zoom * 2.0);
            var baseCenter = new Point(mid.X - (dx * arrow), mid.Y - (dy * arrow));
            double half = arrow * 0.55;
            var left = new Point(baseCenter.X - (dy * half), baseCenter.Y + (dx * half));
            var right = new Point(baseCenter.X + (dy * half), baseCenter.Y - (dx * half));
            context.DrawGeometry(markerBrush, null, PolygonGeometry([mid, left, right]));

            if (!selected)
            {
                continue;
            }

            double fontSize = Math.Clamp(10.0 + zoom, 10.0, 18.0);
            foreach (var facing in LevelMapPainter.DrawOrder)
            {
                var sideEdge = projection.Edge(item.Column, item.Row, facing, layout.Rotation);
                var sideStart = layout.Screen(sideEdge.Start);
                var sideEnd = layout.Screen(sideEdge.End);
                var sideMid = new Point((sideStart.X + sideEnd.X) / 2.0,
                                        (sideStart.Y + sideEnd.Y) / 2.0);
                double sx = sideMid.X - center.X;
                double sy = sideMid.Y - center.Y;
                double sideLength = Math.Sqrt((sx * sx) + (sy * sy));
                if (sideLength > 0)
                {
                    sx /= sideLength;
                    sy /= sideLength;
                }

                double offset = Math.Max(7.0, zoom * 2.6);
                var labelCenter = new Point(sideMid.X + (sx * offset),
                                            sideMid.Y + (sy * offset));
                DrawLabel(context, LabelOf(facing), labelCenter, fontSize, markerBrush);
            }
        }
    }

    private static string LabelOf(Facing facing) => ((int)facing & 3) switch
    {
        0 => "N",
        1 => "E",
        2 => "S",
        _ => "W",
    };

    private static void DrawLabel(DrawingContext context, string text, Point center,
                                  double fontSize, IBrush brush)
    {
        var shadow = new ImmutableSolidColorBrush(Color.FromArgb(190, 0, 0, 0));
        var shadowText = new FormattedText(
            text, CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
            Typeface.Default, fontSize, shadow);
        var formatted = new FormattedText(
            text, CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
            Typeface.Default, fontSize, brush);

        var topLeft = new Point(center.X - (formatted.Width / 2.0),
                                center.Y - (formatted.Height / 2.0));
        context.DrawText(shadowText, new Point(topLeft.X + 1.2, topLeft.Y + 1.2));
        context.DrawText(formatted, topLeft);
    }

    private static Point[] ToScreenPoints(IsometricMapLayout layout,
                                          IEnumerable<MapVertex> points) =>
        [.. points.Select(point =>
        {
            var screen = layout.Screen(point);
            return new Point(screen.X, screen.Y);
        })];

    private static StreamGeometry PolygonGeometry(IReadOnlyList<Point> points)
    {
        var geometry = new StreamGeometry();
        if (points.Count == 0)
        {
            return geometry;
        }

        using var stream = geometry.Open();
        stream.BeginFigure(points[0], isFilled: true);
        for (int i = 1; i < points.Count; i++)
        {
            stream.LineTo(points[i]);
        }

        stream.EndFigure(isClosed: true);
        return geometry;
    }

    /// <summary>
    /// Outlines the selected square and marks the side the tools would edit.
    /// </summary>
    /// <remarks>
    /// The original blits a directional arrow from the editor's map art. This draws the same
    /// rectangle (<see cref="LevelMapPainter.SelectionMark"/>) as a triangle, and adds an outline
    /// the original has no equivalent of — it never needed one, because the arrow was the only
    /// thing on the map that was not a coloured box.
    /// </remarks>
    private void DrawSelection(DrawingContext context, LevelMapLayout layout,
                               LevelMapPainter painter)
    {
        if (SelectedCell is not { } selected)
        {
            return;
        }

        var brush = Brush(Palette.Backdrop(LevelMapPainter.MarkerColor));
        double zoom = layout.Zoom;

        // Every copy of the square the torus puts on screen, not just the first: with tiling on a
        // narrow level shows the selected cell several times and highlighting one of them would
        // look like a bug.
        foreach (var visible in layout.Visible(Bounds.Width, Bounds.Height))
        {
            if (visible.X != selected.X || visible.Y != selected.Y)
            {
                continue;
            }

            var cell = new Rect(visible.Left, visible.Top,
                                layout.CellWidth, layout.CellHeight);

            context.DrawRectangle(null, new Pen(brush, Math.Max(1, zoom / 2)), cell.Deflate(0.5));

            var arrow = Place(painter.SelectionMark().Rect, visible.Left, visible.Top, zoom);
            context.DrawGeometry(brush, null, ArrowGeometry(arrow, SelectedSide));
        }
    }

    /// <summary>A triangle filling <paramref name="rect"/> and pointing at <paramref name="side"/>.</summary>
    private static StreamGeometry ArrowGeometry(Rect rect, Facing side)
    {
        var geometry = new StreamGeometry();
        using (var context = geometry.Open())
        {
            var (tip, left, right) = ((int)side & 3) switch
            {
                0 => (new Point(rect.Center.X, rect.Top),
                      new Point(rect.Left, rect.Bottom),
                      new Point(rect.Right, rect.Bottom)),
                1 => (new Point(rect.Right, rect.Center.Y),
                      new Point(rect.Left, rect.Top),
                      new Point(rect.Left, rect.Bottom)),
                2 => (new Point(rect.Center.X, rect.Bottom),
                      new Point(rect.Right, rect.Top),
                      new Point(rect.Left, rect.Top)),
                _ => (new Point(rect.Left, rect.Center.Y),
                      new Point(rect.Right, rect.Bottom),
                      new Point(rect.Right, rect.Top)),
            };

            context.BeginFigure(tip, isFilled: true);
            context.LineTo(left);
            context.LineTo(right);
            context.EndFigure(isClosed: true);
        }

        return geometry;
    }

    /// <summary>Places a geometry-space rectangle on screen at a cell's origin.</summary>
    private static Rect Place(SurfaceRect rect, double left, double top, double zoom) =>
        new(left + (rect.Left * zoom), top + (rect.Top * zoom),
            rect.Width * zoom, rect.Height * zoom);

    private ImmutableSolidColorBrush Brush(MapColor color)
    {
        if (brushes.TryGetValue(color.Packed, out var cached))
        {
            return cached;
        }

        var brush = new ImmutableSolidColorBrush(Color.FromRgb(color.R, color.G, color.B));
        brushes[color.Packed] = brush;
        return brush;
    }

    private ImmutableSolidColorBrush Brush(Color color)
    {
        uint key = ((uint)color.A << 24) | ((uint)color.R << 16) |
                   ((uint)color.G << 8) | color.B;
        if (colorBrushes.TryGetValue(key, out var cached))
        {
            return cached;
        }

        var brush = new ImmutableSolidColorBrush(color);
        colorBrushes[key] = brush;
        return brush;
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);

        if (Model is null)
        {
            return;
        }

        var point = e.GetCurrentPoint(this);
        var position = point.Position;

        if (point.Properties.IsMiddleButtonPressed ||
            (point.Properties.IsLeftButtonPressed && e.KeyModifiers.HasFlag(KeyModifiers.Alt)))
        {
            panning = true;
            panOrigin = position;
            panScrollX = ScrollX;
            panScrollY = ScrollY;
            e.Pointer.Capture(this);
            e.Handled = true;
            return;
        }

        if (!point.Properties.IsLeftButtonPressed)
        {
            return;
        }

        Focus();
        if (Projection == MapProjection.Isometric)
        {
            if (IsometricLayout.HitTest(position.X, position.Y) is { } isometricHit)
            {
                Select(isometricHit);
            }
        }
        else
        {
            Select(Layout.HitTest(position.X, position.Y));
        }

        e.Handled = true;
    }

    /// <summary>Applies a hit, honouring <see cref="KwikKlik"/>.</summary>
    private void Select(MapHit hit)
    {
        SelectedCell = new MapPoint(hit.X, hit.Y);

        if (KwikKlik)
        {
            SelectedSide = hit.Side;
        }
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);

        var position = e.GetPosition(this);

        if (!panning)
        {
            if (Projection == MapProjection.Isometric && Model is not null)
            {
                var hit = IsometricLayout.HitTest(position.X, position.Y);
                if (!Nullable.Equals(hit, hoverHit))
                {
                    hoverHit = hit;
                    InvalidateVisual();
                }
            }
            else if (hoverHit is not null)
            {
                hoverHit = null;
                InvalidateVisual();
            }

            return;
        }

        if (Projection == MapProjection.Isometric)
        {
            var layout = IsometricLayout;
            var (x, y) = layout.ClampScroll(
                panScrollX - ((position.X - panOrigin.X) / layout.Zoom),
                panScrollY - ((position.Y - panOrigin.Y) / layout.Zoom),
                Bounds.Width, Bounds.Height);
            ScrollX = x;
            ScrollY = y;
        }
        else
        {
            var layout = Layout;
            var (x, y) = layout.ClampScroll(
                panScrollX - ((position.X - panOrigin.X) / layout.CellWidth),
                panScrollY - ((position.Y - panOrigin.Y) / layout.CellHeight),
                Bounds.Width, Bounds.Height);
            ScrollX = x;
            ScrollY = y;
        }

        e.Handled = true;
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);

        if (panning)
        {
            panning = false;
            e.Pointer.Capture(null);
            e.Handled = true;
        }
    }

    protected override void OnPointerExited(PointerEventArgs e)
    {
        base.OnPointerExited(e);

        if (hoverHit is not null)
        {
            hoverHit = null;
            InvalidateVisual();
        }
    }

    /// <summary>
    /// Wheel scrolls, control-wheel zooms about the pointer.
    /// </summary>
    /// <remarks>
    /// Zooming about the pointer rather than the centre means the square under the cursor stays
    /// still, which is the only way a 200×200 level is navigable. The scroll position is solved for
    /// afterwards rather than adjusted, because <see cref="Zoom"/> is clamped and an adjustment
    /// computed from the requested zoom would drift at the limits.
    /// </remarks>
    protected override void OnPointerWheelChanged(PointerWheelEventArgs e)
    {
        base.OnPointerWheelChanged(e);

        if (Projection == MapProjection.Isometric)
        {
            var isoLayout = IsometricLayout;
            if (e.KeyModifiers.HasFlag(KeyModifiers.Control) ||
                e.KeyModifiers.HasFlag(KeyModifiers.Meta))
            {
                var position = e.GetPosition(this);
                var zoomed = isoLayout.ZoomAt(
                    Zoom * Math.Pow(1.2, e.Delta.Y),
                    position.X, position.Y, Bounds.Width, Bounds.Height);
                Zoom = zoomed.Zoom;
                ScrollX = zoomed.ScrollX;
                ScrollY = zoomed.ScrollY;
            }
            else
            {
                double step = isoLayout.PanStep;
                var (x, y) = isoLayout.ClampScroll(
                    isoLayout.ScrollX - (e.Delta.X * step),
                    isoLayout.ScrollY - (e.Delta.Y * step),
                    Bounds.Width, Bounds.Height);
                ScrollX = x;
                ScrollY = y;
            }

            e.Handled = true;
            return;
        }

        var layout = Layout;

        if (e.KeyModifiers.HasFlag(KeyModifiers.Control) ||
            e.KeyModifiers.HasFlag(KeyModifiers.Meta))
        {
            var position = e.GetPosition(this);
            double anchorX = layout.ScrollX + (position.X / layout.CellWidth);
            double anchorY = layout.ScrollY + (position.Y / layout.CellHeight);

            Zoom *= Math.Pow(1.2, e.Delta.Y);

            var zoomed = Layout;
            var (x, y) = zoomed.ClampScroll(anchorX - (position.X / zoomed.CellWidth),
                                            anchorY - (position.Y / zoomed.CellHeight),
                                            Bounds.Width, Bounds.Height);
            ScrollX = x;
            ScrollY = y;
        }
        else
        {
            var (x, y) = layout.ClampScroll(
                layout.ScrollX - (e.Delta.X * LevelMapLayout.LineSize),
                layout.ScrollY - (e.Delta.Y * LevelMapLayout.LineSize),
                Bounds.Width, Bounds.Height);
            ScrollX = x;
            ScrollY = y;
        }

        e.Handled = true;
    }

    /// <summary>
    /// Arrows move the selection, page keys scroll, +/- zoom.
    /// </summary>
    /// <remarks>
    /// The arrows move the <i>selection</i> and drag the view after it, which is what the original
    /// does with the party marker (<c>CUAFWinEdView::MoveTo</c>, <c>UAFWinEdView.cpp:2194</c>) —
    /// there is no way to scroll the map without moving the cursor there, and the scrollbars are
    /// the only alternative.
    /// </remarks>
    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);

        if (Model is not { } model)
        {
            return;
        }

        var layout = Layout;

        switch (e.Key)
        {
            case Key.Left or Key.Right or Key.Up or Key.Down:
                {
                    var (dx, dy) = e.Key switch
                    {
                        Key.Left => (-1, 0),
                        Key.Right => (1, 0),
                        Key.Up => (0, -1),
                        _ => (0, 1),
                    };

                    var from = SelectedCell ?? new MapPoint(0, 0);
                    var (x, y) = model.Wrap(from.X + dx, from.Y + dy);
                    SelectedCell = new MapPoint(x, y);
                    ScrollToShow(x, y);
                    e.Handled = true;
                    break;
                }

            case Key.PageUp or Key.PageDown:
                {
                    if (Projection == MapProjection.Isometric)
                    {
                        var isometric = IsometricLayout;
                        double step = (e.Key == Key.PageUp ? -1 : 1)
                                      * IsometricMapLayout.PageSize * isometric.PanStep;
                        var (x, y) = isometric.ClampScroll(
                            isometric.ScrollX, isometric.ScrollY + step,
                            Bounds.Width, Bounds.Height);
                        ScrollX = x;
                        ScrollY = y;
                    }
                    else
                    {
                        double delta = e.Key == Key.PageUp ? -LevelMapLayout.PageSize
                                                           : LevelMapLayout.PageSize;
                        var (x, y) = layout.ClampScroll(layout.ScrollX, layout.ScrollY + delta,
                                                        Bounds.Width, Bounds.Height);
                        ScrollX = x;
                        ScrollY = y;
                    }

                    e.Handled = true;
                    break;
                }

            case Key.OemPlus or Key.Add:
                if (Projection == MapProjection.Isometric)
                {
                    ApplyIsometricZoom(Zoom * 1.25);
                }
                else
                {
                    Zoom *= 1.25;
                }

                e.Handled = true;
                break;

            case Key.OemMinus or Key.Subtract:
                if (Projection == MapProjection.Isometric)
                {
                    ApplyIsometricZoom(Zoom / 1.25);
                }
                else
                {
                    Zoom /= 1.25;
                }

                e.Handled = true;
                break;
        }
    }

    private void ApplyIsometricZoom(double requestedZoom)
    {
        var zoomed = IsometricLayout.ZoomAt(
            requestedZoom, Bounds.Width / 2.0, Bounds.Height / 2.0,
            Bounds.Width, Bounds.Height);
        Zoom = zoomed.Zoom;
        ScrollX = zoomed.ScrollX;
        ScrollY = zoomed.ScrollY;
    }
}
