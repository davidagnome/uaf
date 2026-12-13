using System.Diagnostics;
using UAF.Common;
using UAF.Media;
using UAF.Media.Sdl;
using UAFcore;

CrashLog.Install(AppContext.BaseDirectory);

// The first executable in this port. Everything it does is a thin wiring of pieces that are
// individually tested: LoadedDesign reads the design, Game holds the state and draws into a
// managed Surface, and only this file knows SDL exists.

string? version = typeof(UAFcore.Game).Assembly.GetName().Version?.ToString(3);
version ??= "unknown";

if (args.Contains("--version", StringComparer.Ordinal))
{
    Console.WriteLine(version);
    return 0;
}

if (args.Length == 0)
{
    Console.Error.WriteLine("usage: UAFcore <design-directory> [--dump <path>] [--steps <n>] [--benchmark]");
    Console.Error.WriteLine();
    Console.Error.WriteLine($"  Dungeon Craft {version}");
    Console.Error.WriteLine();
    Console.Error.WriteLine("  The directory containing Data/ and Resources/, e.g.");
    Console.Error.WriteLine("  reference/SomethingWild.dsn");
    return 2;
}

// --dump <path> renders one frame and exits without opening a window. It exists so the executable
// itself can be smoke-tested on a machine with no display, rather than only its library pieces.
string? dumpPath = null;
int dumpAt = Array.IndexOf(args, "--dump");
if (dumpAt >= 0 && dumpAt + 1 < args.Length)
{
    dumpPath = args[dumpAt + 1];
}

// How far to walk before dumping. Zero is the untouched start frame; the default keeps the
// original smoke-test behaviour of finding an event.
int dumpSteps = 200;
int stepsAt = Array.IndexOf(args, "--steps");
if (stepsAt >= 0 && stepsAt + 1 < args.Length
    && int.TryParse(args[stepsAt + 1], out int requestedSteps))
{
    dumpSteps = Math.Max(0, requestedSteps);
}

bool benchmark = args.Contains("--benchmark", StringComparer.Ordinal);

// The design directory is the one argument that is not a flag. When it is missing — a double-click
// on the .app, or `UAFcoreApp` with no arguments — ask for it with the native folder picker, which
// is what the original engine's DESIGN_SELECT_MENU_DATA did (XBrowseForFolder).
string root = args.Length > 0 && !args[0].StartsWith("--", StringComparison.Ordinal)
    ? args[0]
    : PickDesign();

if (root.Length == 0 || !Directory.Exists(root))
{
    Console.Error.WriteLine($"no such directory: {root}");
    return 2;
}

using var rasterizer = new SdlFontRasterizer();
if (!rasterizer.IsAvailable)
{
    // Text is optional by construction; the design still loads and draws without it.
    Console.Error.WriteLine($"warning: no text ({rasterizer.UnavailableReason})");
}

using var design = LoadedDesign.Open(root, new SdlImageDecoder(), rasterizer);
var game = new Game(design);

Console.WriteLine($"{design.Name}, version {design.Globals.Version.Value:0.00}");
Console.WriteLine($"  {design.Globals.Characters.Count} characters, " +
                  $"{design.LevelFiles.Count} levels, " +
                  $"font {design.Globals.Font}");
Console.WriteLine("  arrows move and turn, escape quits");

if (benchmark)
{
    return RunBenchmark(game, design);
}

if (dumpPath is not null)
{
    // Walk a few steps first, so the dump exercises the state machine rather than only the
    // initial draw.
    // Walk until an event fires, so the dump shows the executor doing something rather than an
    // empty corridor.
    for (int i = 0; i < dumpSteps && game.CurrentEvent is null; i++)
    {
        game.Update(InputEvent.KeyDown(i % 3 == 2 ? VirtualKey.Right : VirtualKey.Up));
    }

    var frame = game.Render();
    var raw = new byte[frame.Pixels.Length * 4];
    for (int i = 0; i < frame.Pixels.Length; i++)
    {
        uint pixel = frame.Pixels[i];
        raw[i * 4] = (byte)(pixel >> 16);
        raw[(i * 4) + 1] = (byte)(pixel >> 8);
        raw[(i * 4) + 2] = (byte)pixel;
        raw[(i * 4) + 3] = 0xFF;
    }

    File.WriteAllBytes(dumpPath, raw);
    File.WriteAllText(dumpPath + ".dim", $"{frame.Width}x{frame.Height}");
    Console.WriteLine($"wrote {frame.Width}x{frame.Height} frame to {dumpPath}");
    return 0;
}

string windowStatePath = Path.Combine(
    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
    "DungeonCraft", "window.json");
WindowState? savedWindow = WindowStateFile.Read(windowStatePath);
bool fullscreen = savedWindow?.Fullscreen == true;

using var presenter = new SdlPresenter(640, 480, $"UAFcore — {design.Name}", fullscreen);
if (!fullscreen && savedWindow is { Width: > 0, Height: > 0 })
{
    presenter.SetWindowSize(Math.Max(savedWindow.Width, 320), Math.Max(savedWindow.Height, 200));
    presenter.SetWindowPosition(savedWindow.X, savedWindow.Y);
}

var input = new SdlInputSource(640, 480);

presenter.Present(game.Render());

while (game.Running)
{
    input.Pump();

    bool dirty = false;
    while (input.TryPoll(out var next))
    {
        if (WindowInput.TogglesFullscreen(next))
        {
            fullscreen = !fullscreen;
            presenter.SetFullscreen(fullscreen);
            dirty = true;
            continue;
        }

        dirty |= game.Update(next);
    }

    // OnCycle runs whether or not anything was pressed -- it is what lets a rest pass time on
    // its own.
    dirty |= game.Cycle();

    // Running is checked as well as dirty: Escape changes state that is not drawn, so repainting
    // on the way out just presents a duplicate frame.
    if (dirty && game.Running)
    {
        presenter.Present(game.Render());
    }

    // The original ran an uncapped loop on a dedicated thread; this is a placeholder until the
    // engine has real timing to schedule against. The combat speed menu changes the delay for an
    // automatic fight, which is the one place the setting is observable.
    int delay = game.Combat is { AwaitingPlayer: false } fight
        ? Math.Max(2, 32 - (fight.Speed * 3))
        : 16;
    Thread.Sleep(delay);
}

Console.WriteLine($"{game.Steps} steps, ended at ({game.X}, {game.Y}) facing {game.Facing}");

try
{
    var (width, height) = presenter.WindowSize;
    var (x, y) = presenter.WindowPosition;
    WindowStateFile.Write(windowStatePath, new WindowState(width, height, x, y, fullscreen));
}
catch (Exception e) when (e is IOException or UnauthorizedAccessException)
{
    // Losing the window position is not worth turning a clean exit into a failure.
}

return 0;

/// <summary>
/// Renders a fixed number of frames and reports the cost, without opening a window.
/// </summary>
/// <remarks>
/// <b>This measures the product's drawing path, not SDL presentation.</b> Loading, update and
/// presentation are separate costs; the frame budget is the one the software blitter owns, and it
/// is the one a 4K window scales but does not change. The warm-up frames keep JIT and first-use
/// caches out of the average.
/// </remarks>
static int RunBenchmark(Game game, LoadedDesign design)
{
    const int Warmup = 10;
    const int Frames = 300;

    for (int i = 0; i < Warmup; i++)
    {
        game.Render();
    }

    long before = GC.GetAllocatedBytesForCurrentThread();
    long memory = GC.GetTotalMemory(forceFullCollection: false);
    var watch = Stopwatch.StartNew();

    for (int i = 0; i < Frames; i++)
    {
        game.Render();
    }

    watch.Stop();
    long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
    var sample = game.Render();

    double ms = watch.Elapsed.TotalMilliseconds / Frames;
    Console.WriteLine(
        $"benchmark: {design.Name} {sample.Width}x{sample.Height}, " +
        $"{Frames} frames, {ms:0.00} ms/frame, {1000 / ms:0.0} fps, " +
        $"{allocated / (double)Frames / 1024:0.0} KB/frame, {memory / 1024.0 / 1024.0:0.0} MB live");
    return 0;
}

/// <summary>
/// Asks for a design folder with the native picker, retrying while the chosen folder is not a
/// design. Returns empty when the user cancels.
/// </summary>
static string PickDesign()
{
    while (true)
    {
        string? picked = SdlFolderPicker.PickFolder();
        if (picked is null)
        {
            return string.Empty;
        }

        if (Directory.Exists(Path.Combine(picked, "Data", "game.dat")))
        {
            return picked;
        }

        // A folder without Data/game.dat is not a design; keep asking rather than failing below.
        Console.Error.WriteLine($"'{picked}' is not a design (no Data/game.dat)");
    }
}
