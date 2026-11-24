using UAF.Serialization;

namespace UAFcore;

/// <summary>
/// The sparse <c>CELL_LEVEL_CONTENTS</c> table (<c>GlobalData.h:639</c>), as a value.
/// </summary>
/// <remarks>
/// <para>
/// <b>The table is sparse in three dimensions.</b> A level holds only columns that have something,
/// a column only rows that have something, and a row only the items lying there. The reference
/// mutates its own structure; this port keeps the record immutable and returns a new one, because
/// a level's contents are written into a savegame and a half-updated table would persist a drop
/// that never happened.
/// </para>
/// <para>
/// <b>Dropping appends; it does not merge into an existing row's item.</b> The reference's
/// <c>CELL_LEVEL_CONTENTS::Add</c> puts the whole <c>CELL_ITEM</c> in the cell, so two swords
/// dropped on the same square are two entries, not a bundle of two.
/// </para>
/// </remarks>
public static class CellContents
{
    /// <summary>Adds one item to a cell, returning the new table.</summary>
    public static CellLevelContents Add(CellLevelContents contents, int column, int row,
                                        CellItem item)
    {
        ArgumentNullException.ThrowIfNull(contents);
        ArgumentNullException.ThrowIfNull(item);

        var columns = contents.Columns.ToList();
        int at = columns.FindIndex(c => c.Column == column);

        if (at < 0)
        {
            columns.Add(new CellColumnContents(column, [new CellRowContents(row, [item])]));
        }
        else
        {
            var rows = columns[at].Rows.ToList();
            int rowAt = rows.FindIndex(r => r.Row == row);

            if (rowAt < 0)
            {
                rows.Add(new CellRowContents(row, [item]));
            }
            else
            {
                rows[rowAt] = rows[rowAt] with { Items = [.. rows[rowAt].Items, item] };
            }

            columns[at] = columns[at] with { Rows = rows };
        }

        // Sorted for a stable save and a stable test; the reference's own map order is not
        // observable outside a byte diff.
        columns.Sort((a, b) => a.Column.CompareTo(b.Column));

        return contents with { Columns = columns };
    }

    /// <summary>The items lying in one cell, or an empty list.</summary>
    public static IReadOnlyList<CellItem> ItemsAt(CellLevelContents contents, int column, int row)
    {
        ArgumentNullException.ThrowIfNull(contents);

        return contents.Columns.FirstOrDefault(c => c.Column == column)?
                       .Rows.FirstOrDefault(r => r.Row == row)?.Items ?? [];
    }
}
