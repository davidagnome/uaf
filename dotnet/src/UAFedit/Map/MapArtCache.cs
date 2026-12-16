using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using UAF.Media;
using UAF.Serialization;
using UAFcore;

namespace UAFedit.Map;

/// <summary>A keyed, cropped wall/door/overlay image ready for isometric drawing.</summary>
/// <remarks>
/// Pixels are packed 0xAARRGGBB like <see cref="Surface"/>, with the sheet's top-left colour key
/// converted to alpha 0. The Avalonia bitmap is created lazily so pure cache tests never need a
/// rendering platform.
/// </remarks>
public sealed class MapArtTexture
{
    private WriteableBitmap? bitmap;

    public MapArtTexture(int width, int height, uint[] pixels, string fileName, WallLayer layer)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(width);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(height);
        ArgumentNullException.ThrowIfNull(pixels);
        if (pixels.Length != width * height)
        {
            throw new ArgumentException("pixel count does not match dimensions", nameof(pixels));
        }

        Width = width;
        Height = height;
        Pixels = pixels;
        FileName = fileName;
        Layer = layer;
    }

    public int Width { get; }

    public int Height { get; }

    public uint[] Pixels { get; }

    public string FileName { get; }

    public WallLayer Layer { get; }

    public uint PixelAt(int x, int y) => Pixels[(y * Width) + x];

    /// <summary>The Avalonia bitmap, built on first use and cached.</summary>
    public WriteableBitmap Bitmap => bitmap ??= CreateBitmap();

    private WriteableBitmap CreateBitmap()
    {
        var result = new WriteableBitmap(
            new PixelSize(Width, Height), new Vector(96, 96),
            PixelFormat.Bgra8888, AlphaFormat.Premul);

        using var locked = result.Lock();
        var bytes = MemoryMarshal.AsBytes(Pixels.AsSpan()).ToArray();
        int rowBytes = Width * sizeof(uint);
        for (int y = 0; y < Height; y++)
        {
            Marshal.Copy(bytes, y * rowBytes,
                         IntPtr.Add(locked.Address, y * locked.RowBytes), rowBytes);
        }

        return result;
    }
}

/// <summary>Summary of how many wall faces/layers in a level lack usable artwork.</summary>
public readonly record struct MapArtStatus(int WallFaces, int MissingFaces, int MissingLayers)
{
    public bool HasMissing => MissingFaces > 0 || MissingLayers > 0;

    public string Summary
    {
        get
        {
            if (!HasMissing)
            {
                return "Artwork";
            }

            var parts = new List<string>();
            if (MissingFaces > 0)
            {
                parts.Add($"{MissingFaces} face{(MissingFaces == 1 ? string.Empty : "s")}");
            }

            if (MissingLayers > 0)
            {
                parts.Add($"{MissingLayers} layer{(MissingLayers == 1 ? string.Empty : "s")}");
            }

            return $"Artwork · {string.Join(" and ", parts)} fall back to wireframe";
        }
    }
}

/// <summary>
/// Loads and caches cropped wall/door/overlay artwork for the isometric map.
/// </summary>
/// <remarks>
/// <para>
/// The design's wall files are first-person wall sheets, not isometric tiles. The matching
/// <see cref="WallFormat"/> gives each sheet's source rectangles; the artwork view maps the
/// <c>DrawSlot.E</c> (front wall face) rectangle onto each wall quad. The sheet's top-left colour
/// key is converted to transparent alpha, mirroring <c>BlitTransparent</c>.
/// </para>
/// <para>
/// Files are resolved through <see cref="LoadedDesign.Art"/> so the editor keeps its PNG-only,
/// SDL-free decoder path. Missing files, unsupported formats and invalid rectangles are cached as
/// null and reported through <see cref="FailureReason"/>.
/// </para>
/// </remarks>
public sealed class MapArtCache
{
    private readonly LoadedDesign design;
    private readonly IReadOnlyList<WallFormat> formats;
    private readonly Dictionary<(string File, WallLayer Layer), MapArtTexture?> textures = [];
    private readonly Dictionary<(string File, WallLayer Layer), string> failures = [];

    public MapArtCache(LoadedDesign design)
    {
        this.design = design ?? throw new ArgumentNullException(nameof(design));
        formats = WallFormatReader.ReadAll(design.Config);
    }

    /// <summary>Gets a cropped, keyed texture, or null when the file/format is unusable.</summary>
    public MapArtTexture? GetTexture(string? fileName, WallLayer layer = WallLayer.Wall)
    {
        if (string.IsNullOrWhiteSpace(fileName))
        {
            return null;
        }

        string file = fileName.Trim();
        var key = (file, layer);
        if (textures.TryGetValue(key, out var cached))
        {
            return cached;
        }

        var texture = Load(file, layer, out string? failure);
        textures[key] = texture;
        if (failure is not null)
        {
            failures[key] = failure;
        }

        return texture;
    }

    /// <summary>Why a file failed to produce a texture, when it did.</summary>
    public string? FailureReason(string? fileName, WallLayer layer = WallLayer.Wall)
    {
        if (string.IsNullOrWhiteSpace(fileName))
        {
            return "empty filename";
        }

        var key = (fileName.Trim(), layer);
        return failures.TryGetValue(key, out var reason) ? reason : null;
    }

    /// <summary>Reports wall faces and layers that lack usable art for a level.</summary>
    public MapArtStatus StatusFor(LevelMapModel model)
    {
        ArgumentNullException.ThrowIfNull(model);

        int faces = 0;
        int missingFaces = 0;
        int missingLayers = 0;

        for (int y = 0; y < model.Height; y++)
        {
            for (int x = 0; x < model.Width; x++)
            {
                foreach (var facing in FacingValues)
                {
                    var layers = model.LayersAt(x, y, facing);
                    if (layers.WallIndex <= MapPalette.NoWall)
                    {
                        continue;
                    }

                    faces++;
                    var wall = Slot(model, layers.WallIndex);
                    var wallTexture = wall is { } w
                        ? GetTexture(w.WallFile, WallLayer.Wall)
                        : null;
                    if (wallTexture is null)
                    {
                        missingFaces++;
                    }

                    var door = Slot(model, layers.DoorIndex);
                    if (door is { } doorSlot &&
                        !string.IsNullOrWhiteSpace(doorSlot.DoorFile) &&
                        GetTexture(doorSlot.DoorFile, WallLayer.Door) is null)
                    {
                        missingLayers++;
                    }

                    var overlay = Slot(model, layers.OverlayIndex);
                    if (overlay is { } overlaySlot &&
                        !string.IsNullOrWhiteSpace(overlaySlot.OverlayFile) &&
                        GetTexture(overlaySlot.OverlayFile, WallLayer.Overlay) is null)
                    {
                        missingLayers++;
                    }
                }
            }
        }

        return new MapArtStatus(faces, missingFaces, missingLayers);
    }

    /// <summary>Clears cached bitmaps/textures, e.g. if the design is reloaded.</summary>
    public void Clear()
    {
        textures.Clear();
        failures.Clear();
    }

    private static readonly Facing[] FacingValues =
        [Facing.North, Facing.East, Facing.South, Facing.West];

    private static WallSetSlot? Slot(LevelMapModel model, int index) =>
        index > MapPalette.NoWall && index < model.WallSets.Count
            ? model.WallSets[index]
            : null;

    private MapArtTexture? Load(string fileName, WallLayer layer, out string? failure)
    {
        failure = null;
        if (formats.Count == 0)
        {
            failure = "the design config declares no wall formats";
            return null;
        }

        SurfaceKind kind = layer switch
        {
            WallLayer.Door => SurfaceKind.Door,
            WallLayer.Overlay => SurfaceKind.Overlay,
            _ => SurfaceKind.Wall,
        };

        var surface = design.Art(fileName, kind);
        if (surface is null)
        {
            failure = "file not found or image format is not decoded by the editor";
            return null;
        }

        var format = WallFormatReader.SelectFor(formats, surface.Width, surface.Height);
        if (format is null || format.SlotRects.Count < (int)DrawSlot.E)
        {
            failure = "no wall format with a slot E rectangle";
            return null;
        }

        var rect = format.SlotRects[(int)DrawSlot.E - 1];
        if (!rect.TryClipTo(surface.Bounds, out var source) ||
            source.Width <= 0 || source.Height <= 0)
        {
            failure = $"slot E rectangle is outside the {surface.Width}x{surface.Height} sheet";
            return null;
        }

        int width = source.Width;
        int height = source.Height;
        var pixels = new uint[width * height];
        bool keyed = surface.IsKeyed && surface.ColorKey.HasValue;
        uint key = (surface.ColorKey ?? 0) & 0x00FFFFFFu;

        for (int y = 0; y < height; y++)
        {
            for (int x = 0; x < width; x++)
            {
                uint pixel = surface[source.Left + x, source.Top + y];
                bool transparent = keyed && ((pixel & 0x00FFFFFFu) == key);
                pixels[(y * width) + x] = transparent ? 0u : (pixel | 0xFF000000u);
            }
        }

        return new MapArtTexture(width, height, pixels, fileName, layer);
    }
}
