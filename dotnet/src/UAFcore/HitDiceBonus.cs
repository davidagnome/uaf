using UAF.Serialization;

namespace UAFcore;

/// <summary>
/// The constitution bonus a new character's hit points receive (<c>DetermineHitDiceBonus</c>,
/// <c>Shared/Char.cpp:4096</c>).
/// </summary>
/// <remarks>
/// <para>
/// The bonus is not a fixed table in the engine: a class carries one
/// <c>HIT_DICE_LEVEL_BONUS</c> row per baseclass and ability, and each row is a 25-entry byte
/// array indexed by the adjusted ability score (<c>class.cpp:8073</c>). This looks up the
/// constitution row for the baseclass being rolled and sums the matching entries.
/// </para>
/// <para>
/// <b>The score is clamped to the table, not rejected.</b> The table is
/// <c>HIGHEST_CHARACTER_PRIME</c> entries long (25), and a score outside it would index off the
/// end. The reference's callers pass an adjusted score in range; clamping is the safe equivalent
/// for a character sheet carrying a value from an older design.
/// </para>
/// </remarks>
public static class HitDiceBonus
{
    /// <summary>The ability name the reference uses in the row.</summary>
    public const string Constitution = "Constitution";

    /// <summary>The constitution bonus for one baseclass.</summary>
    public static int Of(IEnumerable<HitDiceLevelBonus> bonuses, string baseclassId,
                         int constitution)
    {
        ArgumentNullException.ThrowIfNull(bonuses);
        ArgumentNullException.ThrowIfNull(baseclassId);

        int index = Math.Clamp(constitution, 1, BaseclassRecordReader.HighestCharacterPrime) - 1;
        int total = 0;

        foreach (var bonus in bonuses)
        {
            if (!string.Equals(bonus.BaseclassId, baseclassId, StringComparison.OrdinalIgnoreCase)
                || !string.Equals(bonus.Ability, Constitution, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            if ((uint)index < (uint)bonus.BonusValues.Length)
            {
                total += bonus.BonusValues[index];
            }
        }

        return total;
    }

    /// <summary>The constitution bonus for a class and one of its baseclasses.</summary>
    public static int Of(ClassRecord? classRecord, string baseclassId, int constitution) =>
        classRecord is null ? 0 : Of(classRecord.HitDiceLevelBonuses, baseclassId, constitution);
}
