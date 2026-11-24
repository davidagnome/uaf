namespace UAF.Serialization;

/// <summary>
/// Writers for the two party-effect events an import produces.
/// </summary>
/// <remarks>
/// <b>Each is the exact mirror of its reader</b> — <c>PartyEffectEventReaders.ReadDamage</c> and
/// <c>MoreEventReaders.ReadVault</c>. An event body carries no length prefix, so a field written
/// at the wrong width or in the wrong order does not corrupt one event; it desynchronises every
/// event after it in the level.
/// </remarks>
public static class PartyEffectEventWriters
{
    /// <summary>Writes a <c>DAMAGE_EVENT_DATA</c> (<c>GameEvent.cpp:13585</c>).</summary>
    /// <remarks>Eleven <c>int</c>s after the base, with no version gates among them.</remarks>
    public static void WriteDamage(IArchiveWriteCursor ar, DamageEvent damage)
    {
        ArgumentNullException.ThrowIfNull(ar);
        ArgumentNullException.ThrowIfNull(damage);

        GameEventWriter.Write(ar, damage.Base);

        ar.WriteInt32(damage.NbrAttacks);
        ar.WriteInt32(damage.ChancePerAttack);
        ar.WriteInt32(damage.DmgDice);
        ar.WriteInt32(damage.DmgDiceQty);
        ar.WriteInt32(damage.DmgBonus);
        ar.WriteInt32(damage.SaveBonus);
        ar.WriteInt32(damage.AttackThac0);
        ar.WriteInt32(damage.EventSave);
        ar.WriteInt32(damage.SpellSave);
        ar.WriteInt32(damage.Who);
        ar.WriteInt32(damage.Distance);
    }

    /// <summary>Writes a <c>VAULT_EVENT_DATA</c>.</summary>
    /// <remarks>
    /// <b><c>whichVault</c> is a <c>BYTE</c> and arrives at 0.910.</b> The reader gates it and
    /// yields zero below that version; the writer emits it unconditionally because
    /// <see cref="LevelFileWriter.WrittenVersion"/> is well past 0.910 — a file is only ever
    /// written at the modern version, never at the one it was read from.
    /// </remarks>
    public static void WriteVault(IArchiveWriteCursor ar, VaultEvent vault)
    {
        ArgumentNullException.ThrowIfNull(ar);
        ArgumentNullException.ThrowIfNull(vault);

        GameEventWriter.Write(ar, vault.Base);

        ar.WriteInt32(vault.ForceBackup);
        ar.WriteByte(vault.WhichVault);
    }

    /// <summary>Writes a <c>HEAL_PARTY_DATA</c>.</summary>
    /// <remarks>
    /// <b><c>chance</c> and <c>literalOrPercent</c> are <c>BYTE</c>s</b> among 4-byte fields. The
    /// two trailing fields arrived at 0.882 and are written unconditionally at the modern version.
    /// </remarks>
    public static void WriteHealParty(IArchiveWriteCursor ar, HealPartyEvent heal)
    {
        ArgumentNullException.ThrowIfNull(ar);
        ArgumentNullException.ThrowIfNull(heal);

        GameEventWriter.Write(ar, heal.Base);

        ar.WriteInt32(heal.HealHitPoints);
        ar.WriteInt32(heal.HealDrain);
        ar.WriteInt32(heal.HealCurse);
        ar.WriteByte(heal.Chance);
        ar.WriteInt32(heal.Who);
        ar.WriteInt32(heal.HowMuchHp);
        ar.WriteByte(heal.LiteralOrPercent);
    }

    /// <summary>Writes a <c>TAKE_PARTY_ITEMS_DATA</c>.</summary>
    /// <remarks>
    /// <b><c>takeItems</c> is a <c>BYTE</c> between two <c>BOOL</c>s, and <c>whichVault</c> is a
    /// <c>BYTE</c> before the item list.</b> The list is outside the storing branch and is written
    /// at every version.
    /// </remarks>
    public static void WriteTakePartyItems(IArchiveWriteCursor ar, TakePartyItemsEvent take)
    {
        ArgumentNullException.ThrowIfNull(ar);
        ArgumentNullException.ThrowIfNull(take);

        GameEventWriter.Write(ar, take.Base);

        ar.WriteInt32(take.StoreItems);
        ar.WriteInt32(take.MustHitReturn);
        ar.WriteByte(take.TakeItems);
        ar.WriteInt32(take.TakeAffects);
        ar.WriteInt32(take.ItemSelectFlags);
        ar.WriteInt32(take.PlatinumSelectFlags);
        ar.WriteInt32(take.GemsSelectFlags);
        ar.WriteInt32(take.JewelrySelectFlags);
        ar.WriteInt32(take.Platinum);
        ar.WriteInt32(take.Gems);
        ar.WriteInt32(take.Jewelry);
        ar.WriteInt32(take.ItemPercent);
        ar.WriteInt32(take.MoneyType);
        ar.WriteByte(take.WhichVault);
        MonsterLeafWriters.WriteItemList(ar, take.Items);
    }
}
