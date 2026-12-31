using UAFcore;

namespace UAFedit.Map;

/// <summary>How the level map is projected onto the editor surface.</summary>
public enum MapProjection
{
    /// <summary>The original orthogonal map: cells are square and scroll in cell units.</summary>
    TopDown = 0,

    /// <summary>A flat 2:1 isometric schematic with vertical wall faces.</summary>
    Isometric = 1,
}

/// <summary>How the isometric map's wall faces are drawn.</summary>
public enum MapRenderStyle
{
    /// <summary>The existing palette-coloured schematic with low walls.</summary>
    Wireframe = 0,

    /// <summary>Wall/door/overlay textures on front-facing walls, with culled faces in wireframe.</summary>
    Artwork = 1,
}

/// <summary>The isometric view's rotation in 90-degree steps.</summary>
public enum MapViewRotation
{
    /// <summary>North is up-right on screen.</summary>
    Deg0 = 0,

    /// <summary>The map has been turned 90 degrees clockwise.</summary>
    Deg90 = 1,

    /// <summary>The map has been turned 180 degrees.</summary>
    Deg180 = 2,

    /// <summary>The map has been turned 270 degrees clockwise.</summary>
    Deg270 = 3,
}

/// <summary>Helpers for the isometric quarter-turn rotation.</summary>
public static class MapViewRotationExtensions
{
    /// <summary>The rotation as a number of clockwise quarter turns, 0 to 3.</summary>
    public static int QuarterTurns(this MapViewRotation rotation) => (int)rotation & 3;

    /// <summary>Turns the view one quarter turn counter-clockwise.</summary>
    public static MapViewRotation RotateLeft(this MapViewRotation rotation) =>
        (MapViewRotation)(((int)rotation + 3) & 3);

    /// <summary>Turns the view one quarter turn clockwise.</summary>
    public static MapViewRotation RotateRight(this MapViewRotation rotation) =>
        (MapViewRotation)(((int)rotation + 1) & 3);

    /// <summary>The rotation in degrees, for the compass label.</summary>
    public static int Degrees(this MapViewRotation rotation) => rotation.QuarterTurns() * 90;

    /// <summary>
    /// Where logical north/east/south/west point on screen at this rotation.
    /// </summary>
    /// <remarks>
    /// The strings are compass arrows, not screen-space directions of the grid axes. At zero
    /// rotation logical north is the up-right diagonal of the 2:1 diamond, and each clockwise
    /// quarter turn rotates all four arrows clockwise with the map.
    /// </remarks>
    public static IReadOnlyList<string> CompassArrows(this MapViewRotation rotation) =>
        rotation.QuarterTurns() switch
        {
            0 => ["↗", "↘", "↙", "↖"],
            1 => ["↘", "↙", "↖", "↗"],
            2 => ["↙", "↖", "↗", "↘"],
            _ => ["↖", "↗", "↘", "↙"],
        };

    /// <summary>A short compass legend for the toolbar.</summary>
    public static string CompassLabel(this MapViewRotation rotation)
    {
        var arrows = rotation.CompassArrows();
        return $"N {arrows[0]} · E {arrows[1]} · S {arrows[2]} · W {arrows[3]} · {rotation.Degrees()}°";
    }

    /// <summary>
    /// Rotates a logical grid point clockwise by quarter turns before isometric projection.
    /// </summary>
    public static (double X, double Y) Rotate(double x, double y, int quarterTurns) =>
        (quarterTurns & 3) switch
        {
            0 => (x, y),
            1 => (-y, x),
            2 => (-x, -y),
            _ => (y, -x),
        };

    /// <summary>The inverse of <see cref="Rotate"/> on logical grid points.</summary>
    public static (double X, double Y) Unrotate(double x, double y, int quarterTurns) =>
        Rotate(x, y, -quarterTurns);
}
