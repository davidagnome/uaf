using Avalonia;

namespace UAFedit.Map;

/// <summary>Affine mapping from a rectangular wall texture to an isometric wall quad.</summary>
public static class IsometricArtMapping
{
    /// <summary>
    /// Builds the matrix that maps texture coordinates (0..width, 0..height) to a wall quad.
    /// </summary>
    /// <param name="baseStart">Bottom-left screen point of the wall.</param>
    /// <param name="baseEnd">Bottom-right screen point of the wall.</param>
    /// <param name="topStart">Top-left screen point of the wall.</param>
    /// <param name="textureWidth">Texture width in pixels.</param>
    /// <param name="textureHeight">Texture height in pixels.</param>
    public static Matrix WallTextureMatrix(
        MapVertex baseStart, MapVertex baseEnd, MapVertex topStart,
        double textureWidth, double textureHeight)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(textureWidth);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(textureHeight);

        double edgeX = baseEnd.X - baseStart.X;
        double edgeY = baseEnd.Y - baseStart.Y;
        double height = baseStart.Y - topStart.Y;

        // Avalonia points are row vectors: x' = x*M11 + y*M21 + M31,
        // y' = x*M12 + y*M22 + M32. Texture top maps to the wall top and bottom to its base.
        return new Matrix(
            edgeX / textureWidth,
            edgeY / textureWidth,
            0,
            height / textureHeight,
            baseStart.X,
            topStart.Y);
    }
}
