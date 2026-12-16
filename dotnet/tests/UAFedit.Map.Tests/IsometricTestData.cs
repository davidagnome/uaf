using UAF.Common;
using UAF.Serialization;
using UAFcore;

namespace UAFedit.Map.Tests;

/// <summary>Small hand-built levels used by the pure isometric map tests.</summary>
internal static class IsometricTestData
{
    public static AreaMapCell Cell(
        byte north = 0, byte east = 0, byte south = 0, byte west = 0,
        BlockageType northBlock = BlockageType.Open, BlockageType eastBlock = BlockageType.Open,
        BlockageType southBlock = BlockageType.Open, BlockageType westBlock = BlockageType.Open,
        byte zone = 0, bool hasEvent = false,
        byte northBg = 0, byte eastBg = 0, byte southBg = 0, byte westBg = 0) =>
        new(Background: 0, ShowDistantBackground: false, DistantBackgroundInBands: false,
            NorthBg: northBg, EastBg: eastBg, SouthBg: southBg, WestBg: westBg,
            Zone: zone, EventExists: hasEvent,
            Walls: [north, south, east, west],
            Blockage:
            [
                (byte)northBlock, (byte)southBlock, (byte)eastBlock, (byte)westBlock,
            ]);

    public static LevelFile Level(byte width, byte height,
                                  Func<int, int, AreaMapCell>? cell = null,
                                  IReadOnlyList<WallSetSlot>? wallSets = null)
    {
        cell ??= (_, _) => Cell();
        var cells = new List<AreaMapCell>(width * height);
        for (int y = 0; y < height; y++)
        {
            for (int x = 0; x < width; x++)
            {
                cells.Add(cell(x, y));
            }
        }

        return new LevelFile(
            new DesignVersion(5.29), width, height, cells, Level: 1,
            EventCount: 0, Events: [], Entries: [],
            Zones: new ZoneData([], string.Empty), Attributes: [], StepEvents: [],
            WallSets: wallSets ?? [], BackgroundSets: [], BlockageKeys: []);
    }

    public static LevelMapModel Model(int width = 4, int height = 3,
                                      Func<int, int, AreaMapCell>? cell = null,
                                      IReadOnlyList<WallSetSlot>? wallSets = null) =>
        new(Level((byte)width, (byte)height, cell, wallSets));

    public static LevelMapCell MapCell(
        int x = 0, int y = 0,
        int north = 0, int east = 0, int south = 0, int west = 0,
        BlockageType northBlock = BlockageType.Open, BlockageType eastBlock = BlockageType.Open,
        BlockageType southBlock = BlockageType.Open, BlockageType westBlock = BlockageType.Open,
        byte zone = 0, bool hasEvent = false, bool start = false, int entryPoint = -1,
        byte northBg = 0, byte eastBg = 0, byte southBg = 0, byte westBg = 0) =>
        new(x, y,
            new LevelMapSide(north, northBlock, northBg),
            new LevelMapSide(east, eastBlock, eastBg),
            new LevelMapSide(south, southBlock, southBg),
            new LevelMapSide(west, westBlock, westBg),
            zone, hasEvent, entryPoint >= 0, entryPoint, start);

    public static WallSetSlot Slot(string wall = "wall.pcx", string door = "") =>
        new(WallFile: wall, DoorFile: door, OverlayFile: string.Empty, SoundFile: string.Empty,
            AreaViewFile: string.Empty, Used: 1, DoorFirst: 0, DrawAreaView: 0,
            UnlockSpellId: string.Empty, BlendOverlay: 0, BlendAmount: 0);
}
