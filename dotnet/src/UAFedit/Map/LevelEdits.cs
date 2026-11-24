using UAF.Serialization;
using UAFcore;

namespace UAFedit.Map;

/// <summary>
/// Pure edits to a <see cref="LevelFile"/>.
/// </summary>
/// <remarks>
/// <b>The level records are immutable, so a tool returns a new level.</b> That is what makes undo a
/// stack of snapshots rather than an inverse operation: a painted wall is one record swap, and the
/// previous level is still valid. The original mutates its arrays in place and has a separate undo
/// stack of its own.
/// </remarks>
public static class LevelEdits
{
    /// <summary>Paints one side's wall index.</summary>
    /// <param name="wallIndex">The wall-set slot; 0 is no wall.</param>
    public static LevelFile PaintWall(LevelFile level, int x, int y, Facing side, int wallIndex)
    {
        ArgumentNullException.ThrowIfNull(level);
        int index = Index(level, x, y);

        var cells = level.Cells.ToList();
        var cell = cells[index];
        var walls = cell.Walls.ToArray();
        walls[AreaMapCell.SlotOf((int)side)] = (byte)Math.Clamp(wallIndex, 0, byte.MaxValue);

        cells[index] = cell with { Walls = walls };
        return level with { Cells = cells };
    }

    /// <summary>Paints one side's blockage.</summary>
    public static LevelFile PaintBlockage(LevelFile level, int x, int y, Facing side,
                                          BlockageType blockage)
    {
        ArgumentNullException.ThrowIfNull(level);
        int index = Index(level, x, y);

        var cells = level.Cells.ToList();
        var cell = cells[index];
        var values = cell.Blockage.ToArray();
        values[AreaMapCell.SlotOf((int)side)] = (byte)blockage;

        cells[index] = cell with { Blockage = values };
        return level with { Cells = cells };
    }

    /// <summary>Paints a cell's zone index.</summary>
    public static LevelFile PaintZone(LevelFile level, int x, int y, int zone)
    {
        ArgumentNullException.ThrowIfNull(level);
        int index = Index(level, x, y);

        var cells = level.Cells.ToList();
        cells[index] = cells[index] with { Zone = (byte)Math.Clamp(zone, 0, byte.MaxValue) };
        return level with { Cells = cells };
    }

    /// <summary>Paints one side's backdrop slot.</summary>
    /// <remarks>
    /// Backgrounds are stored in compass order, unlike walls and blockages — see
    /// <see cref="AreaMapCell"/> — so this switch is deliberately not the slot permutation.
    /// </remarks>
    public static LevelFile PaintBackground(LevelFile level, int x, int y, Facing side,
                                            int background)
    {
        ArgumentNullException.ThrowIfNull(level);
        int index = Index(level, x, y);

        var cells = level.Cells.ToList();
        var cell = cells[index];
        byte value = (byte)Math.Clamp(background, 0, byte.MaxValue);

        cells[index] = side switch
        {
            Facing.North => cell with { NorthBg = value },
            Facing.East => cell with { EastBg = value },
            Facing.South => cell with { SouthBg = value },
            _ => cell with { WestBg = value },
        };

        return level with { Cells = cells };
    }

    private static int Index(LevelFile level, int x, int y)
    {
        if (x < 0 || x >= level.Width || y < 0 || y >= level.Height)
        {
            throw new ArgumentOutOfRangeException(
                nameof(x), $"({x}, {y}) is outside the {level.Width}x{level.Height} level.");
        }

        return (y * level.Width) + x;
    }
}
