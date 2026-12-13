using UAF.Serialization;
using UAFcore;

namespace UAFcore.Tests;

/// <summary>
/// The <c>^</c> text expander (<c>PreProcessText</c>, <c>UAFWin/FormattedText.cpp:823</c>).
/// </summary>
/// <remarks>
/// The cases below are transcribed from the live branch rather than from its header comment:
/// <c>^a</c>–<c>^z</c> read the global ASL, and only <c>^10</c>–<c>^12</c> are parsed as
/// two-digit party slots.
/// </remarks>
public class TextTokensTests
{
    private static readonly PicRecord NoPic = new(0, "", 0, 0, 0, 0, 0, 0, 0, 0, 0, 0);

    private static readonly ItemList NoItems = new([], new ReadyItems([]));

    private static CharacterRecord Member(string name) =>
        new(0, 0, 0, "human", (int)Gender.Male, "fighter", 0, 0, 0, "", 0, name, "",
            0, 0, 0, 0, 0, 10, 10, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
            0, 0, 0, new AbilityScores(0, 0, 0, 0, 0, 0, 0),
            0, 0, 0, 0, 0, 0, [new BaseclassStats("fighter", 0, 0, 0, 0)], [], [], 0, 0, 0,
            null, 0, null, 0, 0, 0, 0, 0, "", 0, "", new SpellBook(0, []), 0, 0, [], [],
            NoPic, NoItems, new SpecabBlock([], [], []), []);

    private static Party Roster(params string[] names)
    {
        var party = new Party();
        foreach (string name in names)
        {
            party.Add(new Character(Member(name), UAF.Rules.MoneyRules.Default));
        }

        return party;
    }

    private static AttributeList Asl(params (string Key, string Value)[] entries)
    {
        var asl = new AttributeList();
        foreach (var (key, value) in entries)
        {
            asl.Insert(key, value);
        }

        return asl;
    }

    private static string Expand(string text, Party party, int days = 1, int hours = 0,
                                 int minutes = 0, AttributeList? asl = null) =>
        TextTokens.Expand(text, party, days, hours, minutes, asl ?? new AttributeList());

    [Fact]
    public void Party_member_tokens_are_one_based_and_two_digit_slots_clamp()
    {
        var party = Roster("Alia", "Borin");

        // ^9 is not a slot at all: the reference's single-digit branch stops at ^8, so the final
        // else inserts the active name and leaves the 9 as literal text. ^10 clamps to the last
        // member, as the two-digit branch does.
        Assert.Equal("Alia|Alia|Borin|Alia9|Borin|Alia",
                     Expand("^|^1|^2|^9|^10|^", party));
    }

    [Fact]
    public void The_bare_token_uses_the_active_member()
    {
        var party = Roster("Alia", "Borin");
        party.ActiveCharacter = 1;

        Assert.Equal("Borin", Expand("^", party));
        Assert.Equal("Alia", Expand("^1", party));
        Assert.Equal("Borin", Expand("^2", party));
    }

    [Fact]
    public void Only_ten_through_twelve_are_two_digit_party_slots()
    {
        var party = Roster([.. Enumerable.Range(1, 12).Select(i => $"M{i}")]);

        // ^13 is not a two-digit slot: ^1 resolves to M1 and the trailing 3 is literal.
        Assert.Equal("M10|M12|M13", Expand("^10|^12|^13", party));
    }

    [Fact]
    public void Day_hour_and_minute_tokens_use_the_clock()
    {
        var party = Roster("Alia");

        Assert.Equal("Day 3 07:42", Expand("Day ^D ^H:^M", party, days: 3, hours: 7, minutes: 42));
    }

    [Fact]
    public void Lowercase_tokens_read_the_global_asl_and_missing_keys_are_empty()
    {
        var party = Roster("Alia");
        var asl = Asl(("a", "Alpha"));

        Assert.Equal("Alpha|AliaA", Expand("^a|^b^A", party, asl: asl));
    }

    [Fact]
    public void Ordinary_text_is_returned_unchanged()
    {
        var party = Roster("Alia");

        Assert.Equal("no tokens here", Expand("no tokens here", party));
    }
}
