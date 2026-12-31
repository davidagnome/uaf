using System.Collections.Concurrent;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Media.Imaging;
using Avalonia.VisualTree;
using UAF.Serialization;
using UAFedit.Map;
using UAFedit.ViewModels;
using UAFedit.Views;
using UAFcore;

namespace UAFedit.Tests;

/// <summary>
/// The shell window itself, built on the headless platform.
/// </summary>
/// <remarks>
/// <para>
/// <b>Compiled bindings are checked at build time; nothing else here is.</b>
/// <c>AvaloniaUseCompiledBindingsByDefault</c> makes a wrong binding path a compile error, which
/// covers the paths — but not that the templates instantiate, that the tree's selection reaches
/// the view model, or that the menu's commands are wired. Those need a real window, and the
/// headless platform gives one with no display attached.
/// </para>
/// <para>
/// <b>All of it runs on one dedicated thread.</b> Avalonia's dispatcher belongs to whichever
/// thread set the platform up, and xunit does not promise to run two tests on the same one, so the
/// platform is initialised, used and abandoned inside a single thread rather than shared. It also
/// means this runs once per process, which is all <c>SetupWithoutStarting</c> allows.
/// </para>
/// </remarks>
public class ShellWindowTests
{
    private static readonly BlockingCollection<Action> Work = [];

    /// <summary>
    /// The one thread that owns Avalonia, started on first use and never restarted.
    /// </summary>
    /// <remarks>
    /// <c>SetupWithoutStarting</c> may be called once in a process — a second call throws "Setup
    /// was already called" — so the platform cannot be stood up per test, and the dispatcher it
    /// installs belongs to this thread alone.
    /// </remarks>
    private static readonly Lazy<Thread> Ui = new(() =>
    {
        var thread = new Thread(() =>
        {
            AppBuilder.Configure<App>()
                      .UseHeadless(new AvaloniaHeadlessPlatformOptions
                      {
                          UseHeadlessDrawing = false,
                      })
                      .UseSkia()
                      .SetupWithoutStarting();

            foreach (var item in Work.GetConsumingEnumerable())
            {
                item();
            }
        })
        { IsBackground = true, Name = "avalonia-headless" };

        thread.Start();
        return thread;
    });

    /// <summary>Builds a window on the UI thread, runs a body against it, and closes it.</summary>
    private static void OnUiThread(Action<MainWindow> body)
    {
        _ = Ui.Value;

        Exception? failure = null;
        using var done = new ManualResetEventSlim();

        Work.Add(() =>
        {
            MainWindow? window = null;
            try
            {
                window = new MainWindow();
                window.Show();
                body(window);
            }
            catch (Exception e)
            {
                failure = e;
            }
            finally
            {
                window?.Close();      // which disposes the view model, and the design with it
                done.Set();
            }
        });

        done.Wait();

        if (failure is not null)
        {
            throw new InvalidOperationException("the shell window failed to build", failure);
        }
    }

    /// <summary>
    /// Renders the editor shell for a vision review.
    /// </summary>
    /// <remarks>
    /// Set <c>UAF_SCREENSHOT_DIR</c> to write a PNG; without it the window is still rendered, so the
    /// test catches a binding or layout failure on a normal run. The image is not a golden — it is
    /// the input to the visual check that a hash cannot perform.
    /// </remarks>
    [Fact]
    public void The_editor_can_be_captured_for_vision_review()
    {
        string scratch = Path.Combine(Path.GetTempPath(), $"uaf-editor-shot-{Guid.NewGuid():N}");
        DesignTemplate.CreateAt(scratch);

        try
        {
            OnUiThread(window =>
            {
                var model = (MainWindowViewModel)window.DataContext!;
                Assert.True(model.Open(scratch));
                model.SelectedPane = EditorPane.Levels;
                window.Width = 1200;
                window.Height = 800;
                window.UpdateLayout();

                var bitmap = window.CaptureRenderedFrame();
                if (bitmap is null)
                {
                    AvaloniaHeadlessPlatform.ForceRenderTimerTick(1);
                    bitmap = window.GetLastRenderedFrame();
                }

                Assert.NotNull(bitmap);

                if (Environment.GetEnvironmentVariable("UAF_SCREENSHOT_DIR") is { Length: > 0 } dir)
                {
                    Directory.CreateDirectory(dir);
                    string path = Path.Combine(dir, "editor-levels.png");
                    using (var file = File.Create(path))
                    {
                        bitmap!.Save(file);
                    }

                    Assert.True(new FileInfo(path).Length > 10_000,
                                $"the editor capture is only {new FileInfo(path).Length} bytes");
                }
            });
        }
        finally
        {
            if (Directory.Exists(scratch))
            {
                Directory.Delete(scratch, recursive: true);
            }
        }
    }

    /// <summary>
    /// Renders the isometric map through the real Skia headless path.
    /// </summary>
    /// <remarks>
    /// Set <c>UAF_SCREENSHOT_DIR</c> to write a PNG for visual review. The test asserts a frame was
    /// produced and makes sure the isometric renderer, including its polygon and text drawing,
    /// completes without a binding or drawing exception.
    /// </remarks>
    [Fact]
    public void The_editor_can_render_the_isometric_map_for_review()
    {
        string scratch = Path.Combine(Path.GetTempPath(), $"uaf-iso-shot-{Guid.NewGuid():N}");
        DesignTemplate.CreateAt(scratch);

        try
        {
            OnUiThread(window =>
            {
                var model = (MainWindowViewModel)window.DataContext!;
                Assert.True(model.Open(scratch));
                model.SelectedPane = EditorPane.Levels;
                var panel = model.LevelsPane!.Panel!;
                panel.Projection = MapProjection.Isometric;
                panel.SelectedCell = new MapPoint(1, 1);
                panel.SelectedSide = UAFcore.Facing.North;
                window.Width = 1200;
                window.Height = 800;
                window.UpdateLayout();

                var bitmap = window.CaptureRenderedFrame();
                if (bitmap is null)
                {
                    AvaloniaHeadlessPlatform.ForceRenderTimerTick(1);
                    bitmap = window.GetLastRenderedFrame();
                }

                Assert.NotNull(bitmap);

                if (Environment.GetEnvironmentVariable("UAF_SCREENSHOT_DIR") is { Length: > 0 } dir)
                {
                    Directory.CreateDirectory(dir);
                    string path = Path.Combine(dir, "editor-levels-isometric.png");
                    using (var file = File.Create(path))
                    {
                        bitmap!.Save(file);
                    }

                    Assert.True(new FileInfo(path).Length > 10_000,
                                $"the isometric capture is only {new FileInfo(path).Length} bytes");
                }
            });
        }
        finally
        {
            if (Directory.Exists(scratch))
            {
                Directory.Delete(scratch, recursive: true);
            }
        }
    }

    /// <summary>
    /// Renders the isometric map at 90° and 270° through the real Skia headless path.
    /// </summary>
    /// <remarks>
    /// A quarter turn must keep the same wide 2:1 diamonds as 0°/180°, not swap the projected
    /// axes into tall diamonds. Set <c>UAF_SCREENSHOT_DIR</c> to write review PNGs.
    /// </remarks>
    [Fact]
    public void The_editor_can_render_rotated_isometric_maps_for_review()
    {
        string scratch = Path.Combine(Path.GetTempPath(), $"uaf-iso-rot-shot-{Guid.NewGuid():N}");
        DesignTemplate.CreateAt(scratch);

        try
        {
            OnUiThread(window =>
            {
                var model = (MainWindowViewModel)window.DataContext!;
                Assert.True(model.Open(scratch));
                model.SelectedPane = EditorPane.Levels;
                var panel = model.LevelsPane!.Panel!;
                panel.Projection = MapProjection.Isometric;
                panel.Tile = false;
                panel.SelectedCell = new MapPoint(1, 1);
                panel.SelectedSide = UAFcore.Facing.North;
                window.Width = 1200;
                window.Height = 800;

                foreach (var rotation in new[] { MapViewRotation.Deg90, MapViewRotation.Deg270 })
                {
                    panel.Rotation = rotation;
                    window.UpdateLayout();

                    var map = Assert.Single(
                        window.GetVisualDescendants().OfType<LevelMapView>());
                    map.ScrollToShow(1, 1);
                    window.UpdateLayout();
                    Assert.NotEmpty(map.IsometricLayout.Visible(
                        map.Bounds.Width, map.Bounds.Height));

                    var bitmap = window.CaptureRenderedFrame();
                    if (bitmap is null)
                    {
                        AvaloniaHeadlessPlatform.ForceRenderTimerTick(1);
                        bitmap = window.GetLastRenderedFrame();
                    }

                    Assert.NotNull(bitmap);

                    if (Environment.GetEnvironmentVariable("UAF_SCREENSHOT_DIR") is { Length: > 0 } dir)
                    {
                        Directory.CreateDirectory(dir);
                        string path = Path.Combine(
                            dir, $"editor-levels-isometric-{rotation.Degrees()}.png");
                        using (var file = File.Create(path))
                        {
                            bitmap!.Save(file);
                        }

                        Assert.True(new FileInfo(path).Length > 10_000,
                                    $"the rotated isometric capture is only " +
                                    $"{new FileInfo(path).Length} bytes");
                    }
                }
            });
        }
        finally
        {
            if (Directory.Exists(scratch))
            {
                Directory.Delete(scratch, recursive: true);
            }
        }
    }

    /// <summary>
    /// Renders isometric Artwork style with synthetic keyed wall, door and overlay sheets.
    /// </summary>
    /// <remarks>
    /// Front-facing faces use the tall textured walls and culled backfaces draw outline-only
    /// wireframes. Set <c>UAF_SCREENSHOT_DIR</c> to write the review PNG.
    /// </remarks>
    [Fact]
    public void The_editor_can_render_isometric_artwork_for_review()
    {
        string scratch = Path.Combine(Path.GetTempPath(), $"uaf-art-shot-{Guid.NewGuid():N}");
        DesignTemplate.CreateAt(scratch);

        try
        {
            string resources = Path.Combine(scratch, "Resources");
            Directory.CreateDirectory(resources);

            const int eLeft = 262, eTop = 146, eWidth = 112, eHeight = 134;
            var wall = TestArtPng.Build(640, 480, (x, y) =>
            {
                bool inCrop = x >= eLeft && x < eLeft + eWidth &&
                              y >= eTop && y < eTop + eHeight;
                if (!inCrop)
                {
                    return (0, 255, 0);
                }

                int lx = x - eLeft;
                int ly = y - eTop;
                bool right = lx >= eWidth / 2;
                bool bottom = ly >= eHeight / 2;
                return (right, bottom) switch
                {
                    (false, false) => ((byte)220, (byte)40, (byte)40),
                    (true, false) => ((byte)40, (byte)80, (byte)220),
                    (false, true) => ((byte)220, (byte)200, (byte)30),
                    _ => ((byte)190, (byte)50, (byte)190),
                };
            });
            var door = TestArtPng.Build(640, 480, (x, y) =>
            {
                bool inCrop = x >= eLeft && x < eLeft + eWidth &&
                              y >= eTop && y < eTop + eHeight;
                if (!inCrop)
                {
                    return (0, 255, 0);
                }

                int lx = x - eLeft;
                int ly = y - eTop;
                return lx is >= 36 and < 76 && ly >= 8
                    ? ((byte)110, (byte)70, (byte)30)
                    : ((byte)0, (byte)255, (byte)0);
            });
            var overlay = TestArtPng.Build(640, 480, (x, y) =>
            {
                bool inCrop = x >= eLeft && x < eLeft + eWidth &&
                              y >= eTop && y < eTop + eHeight;
                if (!inCrop)
                {
                    return (0, 255, 0);
                }

                int lx = x - eLeft;
                int ly = y - eTop;
                return lx is >= 12 and < 28 && ly is >= 20 and < 44
                    ? ((byte)255, (byte)230, (byte)40)
                    : ((byte)0, (byte)255, (byte)0);
            });

            File.WriteAllBytes(Path.Combine(resources, "wall_test.png"), wall);
            File.WriteAllBytes(Path.Combine(resources, "door_test.png"), door);
            File.WriteAllBytes(Path.Combine(resources, "overlay_test.png"), overlay);

            using (var design = LoadedDesign.Open(scratch, role: ArchiveRole.Editor))
            {
                var level = design.Level(0)!;
                var slots = level.WallSets.ToList();
                while (slots.Count <= 1)
                {
                    slots.Add(new WallSetSlot("", "", "", "", "", 0, 0, 0, "", 0, 0));
                }

                slots[1] = new WallSetSlot(
                    WallFile: "wall_test.png",
                    DoorFile: "door_test.png",
                    OverlayFile: "overlay_test.png",
                    SoundFile: string.Empty,
                    AreaViewFile: string.Empty,
                    Used: 1,
                    DoorFirst: 0,
                    DrawAreaView: 0,
                    UnlockSpellId: string.Empty,
                    BlendOverlay: 0,
                    BlendAmount: 0);

                var edited = level with { WallSets = slots };
                foreach (var facing in LevelMapPainter.DrawOrder)
                {
                    edited = LevelEdits.PaintWall(edited, 1, 1, facing, 1);
                }

                DesignSaver.SaveLevel(scratch, "Level001.lvl", edited);
            }

            OnUiThread(window =>
            {
                var model = (MainWindowViewModel)window.DataContext!;
                Assert.True(model.Open(scratch));
                model.SelectedPane = EditorPane.Levels;
                var panel = model.LevelsPane!.Panel!;
                panel.Projection = MapProjection.Isometric;
                panel.RenderStyle = MapRenderStyle.Artwork;
                panel.Rotation = MapViewRotation.Deg0;
                panel.SelectedCell = new MapPoint(1, 1);
                panel.SelectedSide = UAFcore.Facing.North;
                window.Width = 1200;
                window.Height = 800;
                window.UpdateLayout();

                var map = Assert.Single(
                    window.GetVisualDescendants().OfType<LevelMapView>());
                map.ScrollToShow(1, 1);
                window.UpdateLayout();

                var bitmap = window.CaptureRenderedFrame();
                if (bitmap is null)
                {
                    AvaloniaHeadlessPlatform.ForceRenderTimerTick(1);
                    bitmap = window.GetLastRenderedFrame();
                }

                Assert.NotNull(bitmap);

                if (Environment.GetEnvironmentVariable("UAF_SCREENSHOT_DIR") is { Length: > 0 } dir)
                {
                    Directory.CreateDirectory(dir);
                    string path = Path.Combine(dir, "editor-levels-artwork.png");
                    using (var file = File.Create(path))
                    {
                        bitmap!.Save(file);
                    }

                    Assert.True(new FileInfo(path).Length > 10_000,
                                $"the artwork capture is only {new FileInfo(path).Length} bytes");
                }
            });
        }
        finally
        {
            if (Directory.Exists(scratch))
            {
                Directory.Delete(scratch, recursive: true);
            }
        }
    }

    /// <summary>
    /// Renders SomethingWild through Artwork style for a real wall-sheet review when the corpus
    /// is checked out. Returns early on checkouts without reference data.
    /// </summary>
    [Fact]
    public void SomethingWild_wall_art_can_be_rendered_for_review()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !Directory.Exists(Path.Combine(dir.FullName, "src", "Shared")))
        {
            dir = dir.Parent;
        }

        if (dir is null)
        {
            return;
        }

        string root = Path.Combine(dir.FullName, "reference", "SomethingWild.dsn");
        if (!Directory.Exists(root))
        {
            return;
        }

        OnUiThread(window =>
        {
            var model = (MainWindowViewModel)window.DataContext!;
            Assert.True(model.Open(root));
            model.SelectedPane = EditorPane.Levels;
            model.LevelsPane!.SelectByNumber(2);
            var panel = model.LevelsPane.Panel!;
            panel.Projection = MapProjection.Isometric;
            panel.RenderStyle = MapRenderStyle.Artwork;
            panel.Rotation = MapViewRotation.Deg0;
            window.Width = 1200;
            window.Height = 800;
            window.UpdateLayout();

            var map = Assert.Single(
                window.GetVisualDescendants().OfType<LevelMapView>());
            map.ScrollToShow(2, 2);
            window.UpdateLayout();

            var bitmap = window.CaptureRenderedFrame();
            if (bitmap is null)
            {
                AvaloniaHeadlessPlatform.ForceRenderTimerTick(1);
                bitmap = window.GetLastRenderedFrame();
            }

            Assert.NotNull(bitmap);

            if (Environment.GetEnvironmentVariable("UAF_SCREENSHOT_DIR") is { Length: > 0 } shots)
            {
                Directory.CreateDirectory(shots);
                string path = Path.Combine(shots, "editor-levels-artwork-somethingwild.png");
                using (var file = File.Create(path))
                {
                    bitmap!.Save(file);
                }

                Assert.True(new FileInfo(path).Length > 10_000);
            }
        });
    }

    /// <summary>The window loads, binds to the view model, and shows both panes.</summary>
    [Fact]
    public void The_window_builds_and_binds()
    {
        OnUiThread(window =>
        {
            var model = Assert.IsType<MainWindowViewModel>(window.DataContext);

            // The view supplies the two things the view model cannot have for itself.
            Assert.NotNull(model.ChooseFolder);
            Assert.NotNull(model.RequestExit);

            var menu = Assert.Single(window.GetVisualDescendants().OfType<Menu>());
            var file = Assert.Single(menu.Items.OfType<MenuItem>());
            Assert.Equal("_File", file.Header);
            Assert.Equal(6, file.Items.Count);       // New, Open, Save, Playtest, separator, Exit

            // Save is disabled until something is edited, so it cannot be pressed on a shell with
            // no design in it.
            var save = file.Items.OfType<MenuItem>().Single(i => Equals(i.Header, "_Save"));
            Assert.False(save.IsEnabled);

            // Nothing is open yet, so the tree has no roots to show.
            var tree = Assert.Single(window.GetVisualDescendants().OfType<TreeView>());
            Assert.Equal(0, tree.ItemCount);

            // Title comes from the view model, not the AXAML.
            Assert.Equal(model.Title, window.Title);
        });
    }

    /// <summary>
    /// Opening a design fills the tree, and selecting in the tree fills the right pane.
    /// </summary>
    /// <remarks>
    /// The one test that runs the whole loop the milestone is about: a real design in, records on
    /// screen. Returns early without the corpus, as everything touching <c>reference/</c> must.
    /// </remarks>
    [Fact]
    public void Opening_a_design_fills_both_panes()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !Directory.Exists(Path.Combine(dir.FullName, "src", "Shared")))
        {
            dir = dir.Parent;
        }

        string? root = dir is null
            ? null
            : Path.Combine(dir.FullName, "reference", "SomethingWild.dsn");

        if (root is null || !Directory.Exists(root))
        {
            return;
        }

        OnUiThread(window =>
        {
            var model = (MainWindowViewModel)window.DataContext!;
            Assert.True(model.Open(root));

            var tree = window.GetVisualDescendants().OfType<TreeView>().Single();
            var list = window.GetVisualDescendants().OfType<ListBox>().Single();

            // Layout has to run before the controls have containers for their items.
            window.UpdateLayout();

            Assert.Same(model.SelectedNode, tree.SelectedItem);
            Assert.Equal(model.Rows.Count, list.ItemCount);
            Assert.NotEqual(0, list.ItemCount);

            // Selecting in the tree is what drives the right pane, not the other way round.
            var monsters = model.Roots[0].Children.Single(c => c.Name == "Monsters");
            tree.SelectedItem = monsters;

            Assert.Same(monsters, model.SelectedNode);
            window.UpdateLayout();
            Assert.Equal(monsters.Table.Rows.Count, list.ItemCount);
        });
    }
}
