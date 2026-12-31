using UAF.Media;
using UAF.Media.Sdl;
using UAF.Serialization;
using UAFcore;

namespace UAFcore.Tests;

/// <summary>
/// Covers the player-facing menu parity work: combat ribbon placement and shortcuts, the real
/// Start -> party menu flow, and the exploration Adventure bar.
/// </summary>
public class MenuParityTests
{
    private const uint Key = 0xFF000000;

    private static readonly MenuAnchors Anchors =
        new((16, 460), (200, 200), (20, 328), (16, 460));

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

    private static string? DesignRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !Directory.Exists(Path.Combine(dir.FullName, "src", "Shared")))
        {
            dir = dir.Parent;
        }

        string? design = dir is null
            ? null
            : Path.Combine(dir.FullName, "reference", "SomethingWild.dsn");
        return design is not null && Directory.Exists(design) ? design : null;
    }

    private static LoadedDesign Open(string root) =>
        LoadedDesign.Open(root, new SdlImageDecoder(), new SdlFontRasterizer());

    private static string[] Labels(Menu menu) =>
        [.. menu.Items.Select(i => BitmapFont.Decode(i.Text))];

    [Fact]
    public void Combat_menus_use_the_combat_horizontal_anchor()
    {
        var anchors = new MenuAnchors((16, 460), (200, 200), (20, 328), (12, 444));
        var menu = new Menu();

        CombatMenu.Build(menu, new CombatOptions(), anchors: anchors);
        Assert.Equal((12, 444), (menu.StartX, menu.StartY));
        Assert.Equal(0, menu.Items[(int)CombatCommand.Move - 1].ShortcutIndex);
        Assert.Equal(1, menu.Items[(int)CombatCommand.Speed - 1].ShortcutIndex);

        CombatMenu.BuildAim(menu, anchors);
        Assert.Equal((12, 444), (menu.StartX, menu.StartY));
        CombatMenu.BuildAimManual(menu, anchors);
        Assert.Equal((12, 444), (menu.StartX, menu.StartY));
        CombatMenu.BuildCast(menu, anchors);
        Assert.Equal((12, 444), (menu.StartX, menu.StartY));
        CombatMenu.BuildUse(menu, anchors);
        Assert.Equal((12, 444), (menu.StartX, menu.StartY));
        CombatMenu.BuildSpeed(menu, anchors);
        Assert.Equal((12, 444), (menu.StartX, menu.StartY));
    }

    [Fact]
    public void Without_a_combat_anchor_the_combat_menu_falls_back_to_the_horizontal_one()
    {
        var anchors = new MenuAnchors((16, 460), (200, 200), (20, 328), null);
        var menu = new Menu();

        CombatMenu.Build(menu, new CombatOptions(), anchors: anchors);

        Assert.Equal((16, 460), (menu.StartX, menu.StartY));
    }

    [Fact]
    public void Start_new_game_opens_the_start_menu_with_an_empty_party()
    {
        string? root = DesignRoot();
        if (root is null)
        {
            return;
        }

        using var design = Open(root);
        var game = Game.StartNew(design);

        Assert.Empty(game.Party.Members);
        Assert.True(game.StartMenuOpen);
        Assert.True(game.Runner.StartMenuOpen);
        Assert.True(game.Runner.IsActive);
        Assert.Null(game.Runner.Current);
        Assert.Equal(["Create Character", "Add Character", "Load Saved Game", "Exit From Game"],
                     Labels(game.Runner.Menu));
        Assert.Equal(MenuOrientation.Vertical, game.Runner.Menu.Orientation);
        Assert.Equal(game.Anchors.Vertical, (game.Runner.Menu.StartX, game.Runner.Menu.StartY));
    }

    [Fact]
    public void Add_character_uses_the_design_roster_and_starts_the_party_menu()
    {
        string? root = DesignRoot();
        if (root is null)
        {
            return;
        }

        using var design = Open(root);
        var game = Game.StartNew(design);

        Assert.True(game.Update(InputEvent.Text('a')));
        Assert.True(game.Runner.RosterOpen);
        Assert.Equal(23, design.Globals.Characters.Count);
        Assert.True(game.Runner.Roster!.Count >= 23);
        Assert.All(design.Globals.Characters,
                   c => Assert.Contains(game.Runner.Roster.Entries, e => e.Name == c.Name));

        Assert.True(game.Update(InputEvent.KeyDown(VirtualKey.Return)));
        Assert.True(game.Runner.Roster!.Entries[0].InParty);
        Assert.True(game.Update(InputEvent.Text('x')));

        Assert.False(game.Runner.RosterOpen);
        Assert.True(game.Runner.PartyMenuOpen);
        Assert.False(game.StartMenuOpen);
        Assert.Single(game.Party.Members);
        Assert.Equal(12, game.Runner.Menu.Count);
        Assert.True(game.Runner.Menu.Items[10].Enabled);  // BEGIN ADVENTURING
    }

    [Fact]
    public void Begin_adventuring_closes_setup_and_shows_the_adventure_menu()
    {
        string? root = DesignRoot();
        if (root is null)
        {
            return;
        }

        using var design = Open(root);
        var game = Game.StartNew(design);

        game.Update(InputEvent.Text('a'));
        game.Update(InputEvent.KeyDown(VirtualKey.Return));
        game.Update(InputEvent.Text('x'));          // exits roster into the party menu

        Assert.True(game.Update(InputEvent.Text('b')));

        Assert.False(game.Runner.IsActive);
        Assert.False(game.Runner.PartyMenuOpen);
        Assert.False(game.StartMenuOpen);
        Assert.Equal(["AREA", "CAST", "VIEW", "ENCAMP", "SEARCH", "LOOK", "INVENTORY"],
                     Labels(game.AdventureMenu));
        Assert.Equal(MenuOrientation.Horizontal, game.AdventureMenu.Orientation);
        Assert.Equal(game.Anchors.Horizontal,
                     (game.AdventureMenu.StartX, game.AdventureMenu.StartY));
    }

    [Fact]
    public void Exit_from_game_at_the_start_menu_stops_the_run()
    {
        string? root = DesignRoot();
        if (root is null)
        {
            return;
        }

        using var design = Open(root);
        var game = Game.StartNew(design);

        Assert.True(game.Update(InputEvent.Text('x')));

        Assert.False(game.Running);
    }

    [Fact]
    public void Start_menu_create_character_saves_a_character_and_returns_to_start()
    {
        string? root = DesignRoot();
        if (root is null)
        {
            return;
        }

        string saves = Path.Combine(Path.GetTempPath(), $"uaf-create-{Guid.NewGuid():N}");
        try
        {
            using var design = Open(root);
            var game = Game.StartNew(design);
            game.SaveDirectory = saves;

            Assert.DoesNotContain(CreationChoices.Races(design.Races),
                                  r => r.Name == "$$Help");
            Assert.Equal(11, CreationChoices.Races(design.Races).Count);

            Assert.True(game.Update(InputEvent.Text('c')));
            Assert.NotNull(game.Runner.Creating);

            for (int guard = 0; guard < 60 && game.Runner.Creating is not null; guard++)
            {
                var runner = game.Runner;
                if (runner.ChoosingStats is not null)
                {
                    game.Update(InputEvent.KeyDown(VirtualKey.Right));
                    game.Update(InputEvent.KeyDown(VirtualKey.Return));
                }
                else if (runner.Typing is not null)
                {
                    foreach (char c in "ProbeHero")
                    {
                        game.Update(InputEvent.Text(c));
                    }
                    game.Update(InputEvent.KeyDown(VirtualKey.Return));
                }
                else if (runner.ArtChoices is not null)
                {
                    game.Update(InputEvent.Text('s'));
                }
                else if (runner.SpellChoices is not null)
                {
                    game.Update(InputEvent.KeyDown(VirtualKey.Return));
                }
                else if (runner.Creating.Step == CreationStep.AskToSave)
                {
                    game.Update(InputEvent.Text('y'));
                }
                else
                {
                    game.Update(InputEvent.KeyDown(VirtualKey.Return));
                }
            }

            Assert.Null(game.Runner.Creating);
            Assert.True(game.StartMenuOpen);
            Assert.Null(game.Runner.Unimplemented);
            Assert.True(File.Exists(Path.Combine(saves, "ProbeHero.chr")));
        }
        finally
        {
            if (Directory.Exists(saves))
            {
                Directory.Delete(saves, recursive: true);
            }
        }
    }

    [Fact]
    public void Start_menu_load_opens_slots_and_escape_returns_to_start()
    {
        string? root = DesignRoot();
        if (root is null)
        {
            return;
        }

        using var design = Open(root);
        var game = Game.StartNew(design);

        Assert.True(game.Update(InputEvent.Text('l')));
        Assert.True(game.Runner.SlotsOpen);
        Assert.False(game.Runner.SlotsForSaving);
        Assert.Equal(11, game.Runner.Menu.Count);

        Assert.True(game.Update(InputEvent.KeyDown(VirtualKey.Escape)));
        Assert.False(game.Runner.SlotsOpen);
        Assert.True(game.StartMenuOpen);
        Assert.Equal(4, game.Runner.Menu.Count);
    }

    [Fact]
    public void Adventure_view_closes_with_escape_and_look_advances_time()
    {
        string? root = DesignRoot();
        if (root is null)
        {
            return;
        }

        using var design = Open(root);
        var game = new Game(design);

        Assert.True(game.Update(InputEvent.Text('v')));
        Assert.NotNull(game.Runner.Stats);
        Assert.True(game.Update(InputEvent.KeyDown(VirtualKey.Escape)));
        Assert.Null(game.Runner.Stats);
        Assert.False(game.Runner.IsActive);

        int before = game.Minutes;
        Assert.True(game.Update(InputEvent.Text('l')));
        Assert.True(game.Minutes > before);
    }

    [Fact]
    public void Combat_ribbon_is_drawn_at_the_combat_anchor_and_accepts_shortcuts()
    {
        string? root = DesignRoot();
        if (root is null)
        {
            return;
        }

        using var design = Open(root);
        var level = design.Level(1);
        var encounter = level?.Events.OfType<CombatEvent>().FirstOrDefault();
        if (encounter is null)
        {
            return;
        }

        var game = new Game(design, levelIndex: 1) { Dice = _ => 10 };
        game.StartEvent(encounter);

        Assert.NotNull(game.Combat);
        var anchor = game.Anchors.Resolve(MenuAnchor.DefaultHorizontal, combat: true);
        Assert.Equal(anchor, (game.Combat!.Menu.StartX, game.Combat.Menu.StartY));

        for (int i = 0; i < 50 && game.InCombat && !game.Combat!.AwaitingPlayer; i++)
        {
            game.Update(InputEvent.KeyDown(VirtualKey.Down));
        }

        Assert.True(game.Combat is { AwaitingPlayer: true });
        Assert.Equal(anchor, (game.Combat!.Menu.StartX, game.Combat.Menu.StartY));
        Assert.True(game.Update(InputEvent.Text('e')));   // END
        game.Render();

        var first = game.Combat.Menu.Items.First(i => i.Enabled);
        Assert.Equal(anchor.Y, first.Bounds.Top);
        Assert.Equal(anchor.X, first.Bounds.Left);
    }

    [Fact]
    public void Adventure_menu_actions_and_arrows_work_together()
    {
        string? root = DesignRoot();
        if (root is null)
        {
            return;
        }

        using var design = Open(root);
        var game = new Game(design);
        game.Render();

        var facing = game.Facing;
        Assert.True(game.Update(InputEvent.KeyDown(VirtualKey.Left)));
        Assert.NotEqual(facing, game.Facing);

        bool search = game.Party.Searching;
        Assert.True(game.Update(InputEvent.Text('s')));
        Assert.Equal(!search, game.Party.Searching);

        Assert.True(game.Update(InputEvent.Text('a')));
        Assert.Contains("not implemented", game.Message);

        Assert.True(game.Update(InputEvent.Text('i')));
        Assert.True(game.Runner.InventoryOpen);
        Assert.True(game.Update(InputEvent.KeyDown(VirtualKey.Escape)));
        Assert.False(game.Runner.IsActive);

        Assert.True(game.Update(InputEvent.Text('v')));
        if (game.Party.Count > 0)
        {
            Assert.NotNull(game.Runner.Stats);
            Assert.True(game.Update(InputEvent.KeyDown(VirtualKey.Return)));
            Assert.False(game.Runner.IsActive);
        }

        Assert.True(game.Update(InputEvent.Text('e')));
        Assert.True(game.Runner.IsActive);
        Assert.Equal(12, game.Runner.Menu.Count);
        Assert.True(game.Update(InputEvent.KeyDown(VirtualKey.Escape)));
        Assert.False(game.Runner.IsActive);
    }
}
