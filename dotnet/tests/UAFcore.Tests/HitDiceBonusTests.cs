using UAF.Serialization;
using UAFcore;

namespace UAFcore.Tests;

/// <summary>
/// The constitution bonus from a class's <c>HIT_DICE_LEVEL_BONUS</c> rows.
/// </summary>
public class HitDiceBonusTests
{
    private static HitDiceLevelBonus Row(string baseclass, string ability, params (int Score, int Bonus)[] entries)
    {
        var values = new byte[BaseclassRecordReader.HighestCharacterPrime];
        foreach (var (score, bonus) in entries)
        {
            values[score - 1] = (byte)bonus;
        }

        return new HitDiceLevelBonus(baseclass, ability, values);
    }

    [Fact]
    public void The_row_is_indexed_by_constitution()
    {
        var rows = new[]
        {
            Row("fighter", HitDiceBonus.Constitution, (3, 255), (15, 1), (18, 2)),
        };

        Assert.Equal(255, HitDiceBonus.Of(rows, "fighter", 3));
        Assert.Equal(1, HitDiceBonus.Of(rows, "fighter", 15));
        Assert.Equal(2, HitDiceBonus.Of(rows, "fighter", 18));
        Assert.Equal(0, HitDiceBonus.Of(rows, "fighter", 12));
    }

    [Fact]
    public void Only_the_named_baseclass_and_ability_are_consulted()
    {
        var rows = new[]
        {
            Row("fighter", HitDiceBonus.Constitution, (16, 2)),
            Row("mage", HitDiceBonus.Constitution, (16, 9)),
            Row("fighter", "Strength", (16, 7)),
        };

        Assert.Equal(2, HitDiceBonus.Of(rows, "fighter", 16));
        Assert.Equal(9, HitDiceBonus.Of(rows, "mage", 16));
    }

    [Fact]
    public void An_out_of_range_score_clamps_to_the_table()
    {
        var rows = new[]
        {
            Row("fighter", HitDiceBonus.Constitution, (1, 1), (25, 2)),
        };

        Assert.Equal(1, HitDiceBonus.Of(rows, "fighter", 0));
        Assert.Equal(2, HitDiceBonus.Of(rows, "fighter", 99));
    }
}
