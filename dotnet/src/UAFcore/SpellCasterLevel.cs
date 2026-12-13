using UAF.Scripting;
using UAF.Serialization;

namespace UAFcore;

/// <summary>
/// The <c>SPELL_CASTER_LEVEL</c> hook a spell's special abilities may answer
/// (<c>RunEvent.cpp:25990</c>).
/// </summary>
/// <remarks>
/// <para>
/// A non-combat cast normally uses the caster's own level. A design can override that per spell by
/// returning an integer from this hook; the reference seeds <c>casterLevel</c> to −1 and only
/// overwrites it when the answer parses. An empty answer or a non-numeric one therefore means
/// "use the caster's level", not "level 0".
/// </para>
/// <para>
/// The script runs with the character and the spell on its context, because the ability belongs to
/// the spell record and the caster is what a level override is usually relative to.
/// </para>
/// </remarks>
public static class SpellCasterLevel
{
    /// <summary>The hook name (<c>SPELL_CASTER_LEVEL</c>, <c>Specab.h:683</c>).</summary>
    public const string ScriptName = "SpellCasterLevel";

    /// <summary>The value meaning "use the caster's own level".</summary>
    public const int CasterOwnLevel = -1;

    /// <summary>
    /// Asks a spell's abilities for a casting level.
    /// </summary>
    /// <returns>The parsed level, or <see cref="CasterOwnLevel"/> when nothing usable answered.</returns>
    public static int Find(SpellRecord spell, Character caster, GlobalScripts scripts,
                           GpdlUnhostedEnvironment host)
    {
        ArgumentNullException.ThrowIfNull(spell);
        ArgumentNullException.ThrowIfNull(caster);
        ArgumentNullException.ThrowIfNull(scripts);
        ArgumentNullException.ThrowIfNull(host);

        host.SetHookParam(GpdlHookParameters.ResultSlot, string.Empty);

        using var frame = host.Context.Push();
        host.Context.Set(GpdlContext.Character, caster.CharacterId);
        host.Context.Set(GpdlContext.Spell, spell.Name);

        string answer = SpecabScripts.Run(spell.SpecialAbilities, ScriptName, scripts, host,
                                          ScriptCallbacks.RunAll);

        return int.TryParse(answer, out int level) ? level : CasterOwnLevel;
    }
}
