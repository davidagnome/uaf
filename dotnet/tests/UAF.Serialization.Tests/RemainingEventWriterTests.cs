using UAF.Serialization;

namespace UAF.Serialization.Tests;

/// <summary>
/// Round-trips the five event types no shipped design contains.
/// </summary>
/// <remarks>
/// There is no corpus to check these against, so the test is the inverse of the reader plus exact
/// exhaustion — the same shape the other writers use. A body of unknown length cannot be stepped
/// over, so a one-field mistake here would corrupt every later event in a level, not just this
/// one.
/// </remarks>
public class RemainingEventWriterTests
{
    private static GameEventBase Base(EventType type) => new(
        new EventControl(0, 0, 0, 0, 0, string.Empty, 0, 0, 0, string.Empty, string.Empty,
                         string.Empty, [], string.Empty, 0, 0, 0, string.Empty, 0, 0),
        new PicRecord(0, string.Empty, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0),
        new PicRecord(0, string.Empty, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0),
        (int)type, 1, 0, 0, ChainEventHappen: 77, ChainEventNotHappen: 0,
        "text", string.Empty, string.Empty, []);

    private static T RoundTrip<T>(EventType type, T body) where T : class, IGameEvent
    {
        Assert.True(EventBodyWriter.CanWrite(type));

        var stream = new MemoryStream();
        EventBodyWriter.Write(ArchiveWriteCursor.For(new MfcArchiveWriter(stream)), type, body);
        stream.Position = 0;

        var read = EventBodyReader.TryRead(ArchiveCursor.For(new MfcArchiveReader(stream)),
                                           type, GameEventWriter.WrittenVersion,
                                           ArchiveRole.Editor);
        Assert.NotNull(read);
        Assert.Equal(stream.Length, stream.Position);
        return Assert.IsType<T>(read);
    }

    [Fact]
    public void Flow_control_round_trips()
    {
        var body = new FlowControlEvent(
            Base(EventType.FlowControl), Version: 3,
            EntryMarker: "ENTRY", ExitMarker: "EXIT", DestinationMarker: "DEST",
            GlobalVariableName: "my_var", Value: "7", DestinationId: 42,
            ValueModification: 1, ActionCondition: 2, Action: 3, Flags: 4);

        var read = RoundTrip(EventType.FlowControl, body);

        Assert.Equal(body.Version, read.Version);
        Assert.Equal(body.EntryMarker, read.EntryMarker);
        Assert.Equal(body.ExitMarker, read.ExitMarker);
        Assert.Equal(body.DestinationMarker, read.DestinationMarker);
        Assert.Equal(body.GlobalVariableName, read.GlobalVariableName);
        Assert.Equal(body.Value, read.Value);
        Assert.Equal(body.DestinationId, read.DestinationId);
        Assert.Equal(body.ValueModification, read.ValueModification);
        Assert.Equal(body.ActionCondition, read.ActionCondition);
        Assert.Equal(body.Action, read.Action);
        Assert.Equal(body.Flags, read.Flags);
    }

    [Fact]
    public void Heal_party_round_trips()
    {
        var body = new HealPartyEvent(Base(EventType.HealParty),
            HealHitPoints: 1, HealDrain: 1, HealCurse: 0, Chance: 80,
            Who: 2, HowMuchHp: 9, LiteralOrPercent: 1);

        var read = RoundTrip(EventType.HealParty, body);

        Assert.Equal(body.HealHitPoints, read.HealHitPoints);
        Assert.Equal(body.HealDrain, read.HealDrain);
        Assert.Equal(body.HealCurse, read.HealCurse);
        Assert.Equal(body.Chance, read.Chance);
        Assert.Equal(body.Who, read.Who);
        Assert.Equal(body.HowMuchHp, read.HowMuchHp);
        Assert.Equal(body.LiteralOrPercent, read.LiteralOrPercent);
    }

    [Fact]
    public void Journal_round_trips()
    {
        var body = new JournalEvent(Base(EventType.JournalEvent), Entry: 17);

        var read = RoundTrip(EventType.JournalEvent, body);

        Assert.Equal(17, read.Entry);
    }

    [Fact]
    public void Play_movie_round_trips()
    {
        var body = new PlayMovieEvent(Base(EventType.PlayMovieEvent),
                                      FileName: "intro.avi", Mode: 2);

        var read = RoundTrip(EventType.PlayMovieEvent, body);

        Assert.Equal("intro.avi", read.FileName);
        Assert.Equal(2, read.Mode);
    }

    [Fact]
    public void Take_party_items_round_trips()
    {
        var body = new TakePartyItemsEvent(Base(EventType.TakePartyItems),
            StoreItems: 1, MustHitReturn: 0, TakeItems: 3, TakeAffects: 1,
            ItemSelectFlags: 0, PlatinumSelectFlags: 1, GemsSelectFlags: 0,
            JewelrySelectFlags: 0, Platinum: 4, Gems: 0, Jewelry: 0,
            ItemPercent: 50, MoneyType: 1, WhichVault: 2,
            Items: new ItemList([], ReadyItems.Empty));

        var read = RoundTrip(EventType.TakePartyItems, body);

        Assert.Equal(3, read.TakeItems);
        Assert.Equal(4, read.Platinum);
        Assert.Equal(2, read.WhichVault);
        Assert.Empty(read.Items.Items);
    }
}
