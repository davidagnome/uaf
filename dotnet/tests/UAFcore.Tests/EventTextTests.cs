using UAF.Common;
using UAF.Media;
using UAF.Serialization;
using UAFcore;

namespace UAFcore.Tests;

/// <summary>
/// Text-event presentation, including the host's <c>^</c> expander hook.
/// </summary>
public class EventTextTests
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

    private static TextEvent Text(string text)
    {
        var basis = new GameEventBase(
            new EventControl(0, 0, 0, 0, (int)EventTriggerType.Always, "", 0, 0, 0, "", "", "",
                             [], "", 0, 0, 0, "", 0, 0),
            NoPic, NoPic, (int)EventType.TextStatement, 1, 0, 0, 0, 0,
            text, "", "", []);

        return new TextEvent(basis, 1, 0, 0, 0, "");
    }

    private static string Shown(EventRunner runner) =>
        string.Concat(runner.Text.Lines.Select(line => BitmapFont.Decode(line.Text)));

    [Fact]
    public void The_host_expander_runs_before_the_text_is_wrapped()
    {
        var runner = new EventRunner { IsValidEvent = _ => true };
        runner.ExpandText = text => text.Replace("^1", "ALIA", StringComparison.Ordinal);

        runner.Begin(Text("HELLO ^1"), Font(), Box, Anchors);

        Assert.Contains("HELLO ALIA", Shown(runner), StringComparison.Ordinal);
    }

    [Fact]
    public void A_host_without_an_expander_leaves_the_text_alone()
    {
        var runner = new EventRunner { IsValidEvent = _ => true };

        runner.Begin(Text("HELLO ^1"), Font(), Box, Anchors);

        Assert.Contains("HELLO ^1", Shown(runner), StringComparison.Ordinal);
    }
}
