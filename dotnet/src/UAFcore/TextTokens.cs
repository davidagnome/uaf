using System.Globalization;
using System.Text;
using UAF.Serialization;

namespace UAFcore;

/// <summary>
/// Expands the <c>^</c> tokens in a design's text (<c>PreProcessText</c>,
/// <c>UAFWin/FormattedText.cpp:823</c>).
/// </summary>
/// <remarks>
/// <para>
/// The reference calls this once, when an event's text is collected or displayed, and stores the
/// result — so <c>^D</c> freezes the day the text was shown rather than moving with the clock.
/// </para>
/// <para>
/// <b>The live lookup is the global ASL, not the temp ASL the header comment names.</b> The
/// function's comment says <c>^a</c>–<c>^z</c> are temp ASL values, but the live branch reads
/// <c>globalData.global_asl</c> (<c>:950</c>). <see cref="Expand"/> follows the live branch.
/// </para>
/// <para>
/// <b><c>^10</c>–<c>^12</c> are two-digit party slots; <c>^13</c> and above are not.</b> The
/// reference tests the second character for <c>'0'</c>–<c>'2'</c> after a leading <c>'1'</c>
/// (<c>:915</c>); anything else falls through to the single-digit branch and leaves the second
/// digit as literal text. That is easy to “fix” into a general two-digit parser and be wrong about
/// a party of thirteen.
/// </para>
/// </remarks>
public static class TextTokens
{
    /// <summary>
    /// Expands the tokens in <paramref name="text"/> against a party and the game clock.
    /// </summary>
    /// <param name="party">The party whose names the member tokens resolve.</param>
    /// <param name="days">The current game day (<c>party.days</c>).</param>
    /// <param name="hours">The current hour, 0–23.</param>
    /// <param name="minutes">The current minute, 0–59.</param>
    /// <param name="globalAsl">The design's global attribute store (<c>global_asl</c>).</param>
    public static string Expand(string text, Party party, int days, int hours, int minutes,
                                AttributeList globalAsl)
    {
        ArgumentNullException.ThrowIfNull(text);
        ArgumentNullException.ThrowIfNull(party);
        ArgumentNullException.ThrowIfNull(globalAsl);

        var output = new StringBuilder(text.Length + 16);

        for (int i = 0; i < text.Length; i++)
        {
            char current = text[i];
            if (current != '^')
            {
                output.Append(current);
                continue;
            }

            if (i + 1 >= text.Length)
            {
                output.Append(ActiveName(party));
                continue;
            }

            char next = text[i + 1];

            // The reference's order matters: the two-digit party slots are tested before the
            // single-digit ones, and only 10-12 are accepted as two-digit.
            if (next == '1' && i + 2 < text.Length && text[i + 2] is >= '0' and <= '2')
            {
                output.Append(MemberName(party, 10 + (text[i + 2] - '0') - 1));
                i += 2;
                continue;
            }

            if (next is >= '1' and <= '8')
            {
                output.Append(MemberName(party, next - '1'));
                i += 1;
                continue;
            }

            switch (next)
            {
                case 'D':
                    output.Append(days.ToString(CultureInfo.InvariantCulture));
                    i += 1;
                    continue;
                case 'H':
                    output.Append(hours.ToString("00", CultureInfo.InvariantCulture));
                    i += 1;
                    continue;
                case 'M':
                    output.Append(minutes.ToString("00", CultureInfo.InvariantCulture));
                    i += 1;
                    continue;
            }

            if (next is >= 'a' and <= 'z')
            {
                output.Append(globalAsl.Find(next.ToString()) ?? string.Empty);
                i += 1;
                continue;
            }

            // Any other character after ^ is not a token: the active member's name is inserted and
            // the character is left to the next pass, exactly as the reference's final else does.
            output.Append(ActiveName(party));
        }

        return output.ToString();
    }

    private static string ActiveName(Party party) => party.Active?.Name ?? string.Empty;

    /// <summary>
    /// A party member's name by zero-based index, clamped to the last member.
    /// </summary>
    /// <remarks>
    /// <c>if (dude &gt;= party.numCharacters) dude = party.numCharacters - 1;</c>
    /// (<c>FormattedText.cpp:958</c>). A party with no members yields nothing rather than
    /// indexing an empty roster.
    /// </remarks>
    private static string MemberName(Party party, int index)
    {
        if (party.Count == 0)
        {
            return string.Empty;
        }

        int clamped = Math.Clamp(index, 0, party.Count - 1);
        return party.Members[clamped].Name;
    }
}
