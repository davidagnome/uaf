using UAF.Common;
using UAF.Media;
using UAF.Serialization;
using UAFcore;

namespace UAFcore.Tests;

/// <summary>
/// The tavern's drink and listen screens, and the obsolete <c>TAVERN_TALES</c> collector.
/// </summary>
public class EventTavernTests
{
    private const uint Key = 0xFF000000;

    private static readonly TextBoxMetrics Box = new(18, 328, 400, 96, 6);

    private static readonly MenuAnchors Anchors =
        new((16, 460), (200, 200), (20, 328), (16, 460));

    private static readonly PicRecord NoPic = new(0, "", 0, 0, 0, 0, 0, 0, 0, 0, 0, 0);

    private static BitmapFont Font()
    {
        var extents = new (int, int)[FontAtlas.CharacterCount];
        Array.Fill(extents, (10, 16));

        var glyphs = FontAtlas.Layout(extents, FontAtlas.DefaultSheetWidth, out int sheetHeight);
        var sheet = new Surface(FontAtlas.DefaultSheetWidth, sheetHeight, SurfaceKind.Font);
        sheet.Fill(Key);
        sheet.ColorKey = Key;

        return new BitmapFont(new FontAtlas(sheet, glyphs));
    }

    private static GameEventBase Basis(int type, string text = "") =>
        new(new EventControl(0, 0, 0, 0, (int)EventTriggerType.Always, "", 0, 0, 0, "", "", "",
                             [], "", 0, 0, 0, "", 0, 0),
            NoPic, NoPic, type, 1, 0, 0, 0, 0, text, "", "", []);

    private static TavernEvent Tavern(
        int allowFights = 1, int allowDrinks = 1, uint drinkChain = 0,
        int drinkPointTrigger = 0, int taleOrder = 0, int eachTaleOnceOnly = 0,
        IReadOnlyList<Tale>? tales = null, IReadOnlyList<Drink>? drinks = null) =>
        new(Basis((int)EventType.TavernEvent, "THE TAVERN"),
            0, 0, 0, allowFights, allowDrinks, 0, drinkChain,
            drinkPointTrigger, taleOrder, eachTaleOnceOnly,
            tales ?? [new Tale("first tale", 0), new Tale("second tale", 0)],
            drinks ?? [new Drink("ALE", 3), new Drink("", 0), new Drink("", 0),
                       new Drink("", 0), new Drink("", 0)]);

    private static EventRunner Started(TavernEvent tavern)
    {
        var runner = new EventRunner
        {
            IsValidEvent = _ => true,
            RollPercent = sides => sides,        // deterministic "last valid" pick
        };

        runner.Begin(tavern, Font(), Box, Anchors);
        return runner;
    }

    private static string Shown(EventRunner runner) =>
        string.Concat(runner.Text.Lines.Select(line => BitmapFont.Decode(line.Text)));

    private static EventStep Choose(EventRunner runner) =>
        runner.Handle(InputEvent.KeyDown(VirtualKey.Return));

    [Fact]
    public void Listen_tells_the_taverns_tales_in_order_and_wraps()
    {
        var runner = Started(Tavern());
        runner.Menu.SetCurrentItem(2);           // LISTEN

        Choose(runner);
        Assert.Contains("first tale", Shown(runner), StringComparison.Ordinal);

        Choose(runner);
        Assert.Contains("second tale", Shown(runner), StringComparison.Ordinal);

        Choose(runner);
        Assert.Contains("first tale", Shown(runner), StringComparison.Ordinal);
    }

    [Fact]
    public void Once_only_stops_after_each_tale_has_been_told()
    {
        var runner = Started(Tavern(eachTaleOnceOnly: 1));
        runner.Menu.SetCurrentItem(2);

        Choose(runner);
        Assert.Contains("first tale", Shown(runner), StringComparison.Ordinal);

        Choose(runner);
        Assert.Contains("second tale", Shown(runner), StringComparison.Ordinal);

        Choose(runner);
        Assert.Equal(string.Empty, Shown(runner));
    }

    [Fact]
    public void A_tavern_tales_event_feeds_a_later_tavern()
    {
        var runner = new EventRunner { IsValidEvent = _ => true };
        var tales = new TavernTalesEvent(
            Basis((int)EventType.TavernTales), 0,
            [new TavernTale("collected rumour", 0, [])], []);

        runner.Begin(tales, Font(), Box, Anchors);
        runner.Begin(Tavern(tales: []), Font(), Box, Anchors);
        runner.Menu.SetCurrentItem(2);

        Choose(runner);

        Assert.Contains("collected rumour", Shown(runner), StringComparison.Ordinal);
    }

    [Fact]
    public void Drinking_a_drink_shows_it_and_can_trigger_the_drink_chain()
    {
        var runner = Started(Tavern(drinkChain: 99, drinkPointTrigger: 5));
        runner.Menu.SetCurrentItem(1);           // DRINK
        Choose(runner);

        Assert.Contains("What is your pleasure?", Shown(runner), StringComparison.Ordinal);

        Choose(runner);                          // ALE: 3 points
        Assert.Contains("You drink some ALE.", Shown(runner), StringComparison.Ordinal);

        var step = Choose(runner);               // ALE again: 6 points, chain
        Assert.Equal(EventStepKind.Chain, step.Kind);
        Assert.Equal(99u, step.ChainTo);
    }

    [Fact]
    public void Disabled_fights_and_drinks_do_not_open_their_screens()
    {
        var runner = Started(Tavern(allowFights: 0, allowDrinks: 0));

        Assert.False(runner.Menu.Items[0].Enabled);
        Assert.False(runner.Menu.Items[1].Enabled);
        Assert.True(runner.Menu.Items[2].Enabled);   // LISTEN has no flag
    }
}
