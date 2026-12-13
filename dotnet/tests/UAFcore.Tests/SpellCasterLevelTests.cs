using UAF.Data;
using UAF.Scripting;
using UAF.Serialization;
using UAFcore;

namespace UAFcore.Tests;

/// <summary>
/// The <c>SPELL_CASTER_LEVEL</c> hook over a spell's special abilities.
/// </summary>
public class SpellCasterLevelTests
{
    private static readonly PicRecord NoPic = new(0, "", 0, 0, 0, 0, 0, 0, 0, 0, 0, 0);

    private static readonly ItemList NoItems = new([], new ReadyItems([]));

    private static SpellRecord Spell(params string[] abilities) =>
        new(-1, "Magic Missile", "", "", [], 1, 1, 1, 0, 1, 0, 0,
            1, 1, 1, 0, 0, 0, 3, 1, 4, 0, 5, 0,
            [], [], null, [], [], "", [], null,
            new SpecabBlock([.. abilities.Select(a => new SpecabPair(a, ""))], [], []), []);

    private static Character Caster() =>
        new(new CharacterRecord(
                0, 0, 0, "human", (int)Gender.Male, "fighter", 0, 0, 0, "", 0, "Aramil", "",
                0, 0, 0, 0, 0, 10, 10, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
                0, 0, 0, new AbilityScores(0, 0, 0, 0, 0, 0, 0),
                0, 0, 0, 0, 0, 0, [new BaseclassStats("fighter", 0, 0, 0, 0)], [], [], 0, 0, 0,
                null, 0, null, 0, 0, 0, 0, 0, "", 0, "", new SpellBook(0, []), 0, 0, [], [],
                NoPic, NoItems, new SpecabBlock([], [], []), []),
            UAF.Rules.MoneyRules.Default);

    private static GlobalScripts Scripts(string? answer) =>
        new(answer is null
            ? []
            : [new SpecialAbility("Caster",
                                  [new SpecialAbilityEntry("SpellCasterLevel",
                                                           $"$RETURN \"{answer}\";",
                                                           SpecialAbilityEntryKind.Script)])]);

    [Fact]
    public void A_script_answer_sets_the_casting_level()
    {
        var host = new GpdlUnhostedEnvironment();

        int level = SpellCasterLevel.Find(Spell("Caster"), Caster(), Scripts("7"), host);

        Assert.Equal(7, level);
    }

    [Fact]
    public void No_answer_means_the_casters_own_level()
    {
        var host = new GpdlUnhostedEnvironment();

        Assert.Equal(SpellCasterLevel.CasterOwnLevel,
                     SpellCasterLevel.Find(Spell(), Caster(), Scripts(null), host));
        Assert.Equal(SpellCasterLevel.CasterOwnLevel,
                     SpellCasterLevel.Find(Spell("Caster"), Caster(), Scripts("high"), host));
    }
}
