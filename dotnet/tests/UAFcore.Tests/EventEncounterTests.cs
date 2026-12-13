using UAF.Common;
using UAF.Media;
using UAF.Serialization;
using UAFcore;

namespace UAFcore.Tests;

/// <summary>
/// <c>ENCOUNTER_DATA</c> on screen — the menu whose options change as the monsters approach.
/// </summary>
public class EventEncounterTests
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

    private static EncounterOption Option(string label, int present, int optionResult,
                                          uint chain, int allowedUpClose = 1,
                                          int onlyUpClose = 0) =>
        new(label, present, allowedUpClose, optionResult, chain, onlyUpClose);

    private static EncounterEvent Encounter(int distance, int monsterSpeed, int zeroRange,
                                            uint combat, uint talk, uint escape,
                                            params EncounterOption[] options)
    {
        var all = options.ToList();
        while (all.Count < EncounterEventReader.MaxButtons)
        {
            all.Add(new EncounterOption("", 0, 0, 0, 0, 0));
        }

        var basis = new GameEventBase(
            new EventControl(0, 0, 0, 0, (int)EventTriggerType.Always, "", 0, 0, 0, "", "", "",
                             [], "", 0, 0, 0, "", 0, 0),
            NoPic, NoPic, (int)EventType.EncounterEvent, 1, 0, 0, 0, 0,
            "MONSTERS APPROACH", "", "", []);

        return new EncounterEvent(basis, distance, monsterSpeed, zeroRange, combat, talk, escape,
                                  options.Length, all);
    }

    private static EventRunner Started(EncounterEvent encounter, int partySpeed = 0)
    {
        var runner = new EventRunner
        {
            IsValidEvent = _ => true,
            PartySpeed = () => partySpeed,
        };

        runner.Begin(encounter, Font(), Box, Anchors);
        return runner;
    }

    private static EventStep Choose(EventRunner runner) =>
        runner.Handle(InputEvent.KeyDown(VirtualKey.Return));

    [Fact]
    public void A_chain_option_chains_to_its_target()
    {
        var encounter = Encounter(distance: 1, monsterSpeed: 0, zeroRange: 0, combat: 0, talk: 0,
                                  escape: 0, Option("TALK", 1, 7, 42));

        var runner = Started(encounter);
        Assert.Contains("TALK", runner.Menu.Items.Select(i => BitmapFont.Decode(i.Text)));

        var step = Choose(runner);

        Assert.Equal(EventStepKind.Chain, step.Kind);
        Assert.Equal(42u, step.ChainTo);
    }

    [Fact]
    public void Approaching_takes_one_key_and_the_next_uses_the_zero_range_result()
    {
        var encounter = Encounter(distance: 1, monsterSpeed: 0, zeroRange: 5, combat: 0, talk: 77,
                                  escape: 0, Option("APPROACH", 1, 1, 0));

        var runner = Started(encounter);

        Assert.Equal(EventStepKind.Running, Choose(runner).Kind);   // Nearby -> UpClose
        var step = Choose(runner);                                  // zero-range Talk

        Assert.Equal(EventStepKind.Chain, step.Kind);
        Assert.Equal(77u, step.ChainTo);
    }

    [Fact]
    public void Close_range_options_are_not_offered_until_the_monsters_arrive()
    {
        var onlyUpClose = Option("TALK", 1, 7, 5, allowedUpClose: 1, onlyUpClose: 1);
        var atRange = Encounter(distance: 1, monsterSpeed: 0, zeroRange: 0, combat: 0, talk: 0,
                                escape: 0, onlyUpClose);
        var upClose = Encounter(distance: 0, monsterSpeed: 0, zeroRange: 0, combat: 0, talk: 0,
                                escape: 0, onlyUpClose);

        var far = Started(atRange);
        var near = Started(upClose);

        Assert.False(far.Menu.Items[0].Enabled);
        Assert.True(near.Menu.Items[0].Enabled);
    }

    [Fact]
    public void Escape_uses_the_party_speed_and_falls_back_to_combat()
    {
        var encounter = Encounter(distance: 0, monsterSpeed: 4, zeroRange: 0, combat: 20,
                                  talk: 0, escape: 10, Option("ESCAPE", 1, 6, 0));

        var fast = Started(encounter, partySpeed: 5);
        var slow = Started(encounter, partySpeed: 3);

        Assert.Equal(10u, Choose(fast).ChainTo);
        Assert.Equal(20u, Choose(slow).ChainTo);
    }

    [Fact]
    public void A_key_at_zero_range_applies_the_zero_range_combat_result()
    {
        var encounter = Encounter(distance: 0, monsterSpeed: 0, zeroRange: 2, combat: 20,
                                  talk: 0, escape: 0, Option("WAIT", 1, 0, 0));

        var runner = Started(encounter);

        // NoResult at zero range: the first keypress resolves the zero-range result.
        var step = Choose(runner);

        Assert.Equal(EventStepKind.Chain, step.Kind);
        Assert.Equal(20u, step.ChainTo);
    }
}
