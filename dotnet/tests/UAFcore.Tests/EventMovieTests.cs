using UAF.Common;
using UAF.Media;
using UAF.Serialization;
using UAFcore;

namespace UAFcore.Tests;

/// <summary>
/// <c>PLAY_MOVIE_DATA</c>'s delegation and its no-decoder fallback.
/// </summary>
/// <remarks>
/// The movie itself is a host concern; this event only has to hand over the filename and chain.
/// The no-host path is the important one — it is what a build without FFmpeg must do.
/// </remarks>
public class EventMovieTests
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

    private static PlayMovieEvent Movie(string file, int mode = 0)
    {
        var basis = new GameEventBase(
            new EventControl(0, 0, 0, (int)ChainTrigger.Always, (int)EventTriggerType.Always,
                             "", 0, 0, 0, "", "", "", [], "", 0, 0, 0, "", 0, 0),
            NoPic, NoPic, (int)EventType.PlayMovieEvent, 1, 0, 0, 77, 0,
            "", "", "", []);

        return new PlayMovieEvent(basis, file, mode);
    }

    [Fact]
    public void A_movie_with_no_host_is_skipped_and_chains()
    {
        var runner = new EventRunner { IsValidEvent = _ => true };

        var step = runner.Begin(Movie("intro.avi"), Font(), Box, Anchors);

        Assert.Equal(EventStepKind.Chain, step.Kind);
        Assert.Equal(77u, step.ChainTo);
    }

    [Fact]
    public void A_movie_filename_and_mode_reach_the_host()
    {
        string? file = null;
        int mode = -1;
        var runner = new EventRunner
        {
            IsValidEvent = _ => true,
            PlayMovie = (name, m) => { file = name; mode = m; },
        };

        var step = runner.Begin(Movie("intro.avi", mode: 2), Font(), Box, Anchors);

        Assert.Equal("intro.avi", file);
        Assert.Equal(2, mode);
        Assert.Equal(EventStepKind.Chain, step.Kind);
        Assert.Equal(77u, step.ChainTo);
    }

    [Fact]
    public void An_empty_filename_is_skipped()
    {
        bool called = false;
        var runner = new EventRunner
        {
            IsValidEvent = _ => true,
            PlayMovie = (_, _) => called = true,
        };

        var step = runner.Begin(Movie(""), Font(), Box, Anchors);

        Assert.False(called);
        Assert.Equal(EventStepKind.Chain, step.Kind);
        Assert.Equal(77u, step.ChainTo);
    }
}
