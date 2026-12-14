using SuperMetroid.AssetExtraction.Video;
using SuperMetroid.Core.Progression;
using SuperMetroid.Core.Spatial;

namespace SuperMetroid.AssetExtraction.Frontend.Map;

/// <summary>
/// VARIA's map (#3032), the Godot game's: MFreak's Map Overhaul as VARIA applies it to the game's own map, from
/// theonlydude/RandomMetroidSolver at 5ce97e1 (MIT, its licence beside the files in <c>Varia/</c>). Its tiles draw each
/// room's walls with a gap where a way leads on, an S on a save station and an R on a refill station. The files are
/// VARIA's own: <c>patches/vanilla/src/map/&lt;area&gt;.bin</c>, each area's map as 64 by 32 tiles;
/// <c>&lt;area&gt;_data.bin</c>, which of its tiles the area's map station reveals; and from
/// <c>patches/common/src/map/</c>, <c>pause.gfx</c>, the pause screen's map tiles, and <c>minimap.gfx</c>, the same
/// tiles as the HUD's map draws them. Its door icons are not taken: a coloured door is struck through its wall's gap,
/// as Metroid: Zero Mission draws doors (#4522). VARIA marks an item on its tile and takes the mark away when the item is taken;
/// here every mark is taken away, and the map marks items with markers of its own (#3041).
/// </summary>
internal static partial class VariaMap
{
    /// <summary>The tile of the map that shows nothing.</summary>
    private const int EmptyTile = 0x1F;

    /// <summary>How many tiles across and down one of an area map's two pages is, the left then the right.</summary>
    internal const int PageTiles = 32;

    /// <summary>How many bytes one tile is, in the pause screen's sixteen colours and the HUD's four.</summary>
    internal const int PauseTileBytes = 32, MinimapTileBytes = 16;

    /// <summary>
    /// The most pixels an update VARIA's smooth map controls move the pause map each way (<c>!MapScrollSpeedCap</c>
    /// in <c>map.asm</c>), and every how many updates the speed each way changes (on every second, by
    /// <c>MapScrollMain</c> in <c>PauseScreenRoutines.asm</c>).
    /// </summary>
    internal const int ScrollTopSpeed = 2, ScrollSpeedEvery = 2;

    /// <summary>A tile's eight by eight pixels.</summary>
    internal const int TilePixels = 8;

    /// <summary>
    /// Where a tile leaves a way's gap in a wall along its edge: its middle two pixels, the fourth and fifth (#4933). Every
    /// gap of every tile of the six areas' maps lies so.
    /// </summary>
    internal const int DoorwayFrom = 3, DoorwayPixels = 2;

    /// <summary>The index of the colour VARIA draws its item marks in, in the pause screen's tiles and in the HUD's.</summary>
    internal const int PauseMarkColour = 3, MinimapMarkColour = 2;

    /// <summary>
    /// VARIA's Item Tilechange List (<c>patches/common/src/map/config/ItembitTilechangeList.asm</c>), by item: the
    /// tile it changes when taken, as <c>iiaa apyy yyyx xxxx</c>; nought for none. Each takes one item's mark away.
    /// </summary>
    private static readonly ushort[] ItemTileChanges =
    [
        0x8441, 0x84C6, 0x0427, 0x8466, 0x84A4, 0x8071, 0x8274, 0x40F9, 0x80EC, 0x808B, 0x808B, 0x8158, 0x8110, 0x890C, 0x8958, 0x88AB,
        0x888A, 0x88AD, 0x88AE, 0x88AE, 0x0000, 0x8911, 0x8971, 0x0991, 0x892F, 0x8996, 0x4979, 0x8977, 0x8D60, 0x097F, 0x8966, 0x8965,
        0x0000, 0x89C8, 0x899C, 0x8935, 0x893D, 0x893D, 0x4A17, 0x8D23, 0x8D83, 0x8D82, 0x4E46, 0x0E8B, 0x0E6F, 0x0000, 0x0000, 0x0000,
        0x4E99, 0x10B0, 0x5065, 0x10A2, 0x9173, 0x50E7, 0x90EB, 0x90C8, 0x90C9, 0x9169, 0x920E, 0x9208, 0x5223, 0x9072, 0x9072, 0x9075,
        0x90D7, 0x1464, 0x5465, 0x90BA, 0x50BD, 0x0000, 0x9212, 0x1213, 0x0000, 0x917C, 0x94C3, 0x94E5, 0x95E0, 0x90DD, 0x1256, 0x5234,
        0x9585, 0x0000, 0x0000, 0x0000, 0x0000, 0x0000, 0x0000, 0x0000, 0x0000, 0x0000, 0x0000, 0x0000, 0x0000, 0x0000, 0x0000, 0x0000,
        0x0000, 0x0000, 0x0000, 0x0000, 0x0000, 0x0000, 0x0000, 0x0000, 0x0000, 0x0000, 0x0000, 0x0000, 0x0000, 0x0000, 0x0000, 0x0000,
        0x0000, 0x0000, 0x0000, 0x0000, 0x0000, 0x0000, 0x0000, 0x0000, 0x0000, 0x0000, 0x0000, 0x0000, 0x0000, 0x0000, 0x0000, 0x0000,
        0x9A2C, 0x998F, 0x99CD, 0x9975, 0x99D2, 0x9A4F, 0x9A55, 0x19CA, 0xA1AA, 0xA18B, 0xA1B2, 0x21D3, 0xA0EC, 0xA0EC, 0xA0F4, 0x607C,
        0xA1F4, 0xA1F4, 0xA1F7, 0xA218, 0xA158, 0xA159, 0x6621, 0x250A, 0xA13D, 0x0000, 0x6566,
    ];

    /// <summary>The areas of VARIA's change list, by the three bits it names them with.</summary>
    private static readonly AreaId[] ChangeListAreas = [AreaId.Crateria, AreaId.Brinstar, AreaId.Norfair, AreaId.WreckedShip, AreaId.Maridia, AreaId.Tourian];

    /// <summary>
    /// The pause screen's map colours (<c>patches/common/src/map/pause_palettes.asm</c>, <c>$B6:F060</c> and
    /// <c>$B6:F040</c>): an explored tile's, and a tile the map station revealed that has not been explored, VARIA's
    /// lighter grey. VARIA draws parts of an area in colours of its randomizer's areas; here every tile is in these.
    /// </summary>
    internal static readonly ushort[] ExploredColours =
        [0x0000, 0x48FB, 0x7FFF, 0x7392, 0x0000, 0x4A52, 0x318C, 0x5EF7, 0x1CE7, 0x2870, 0x1CE7, 0x4A52, 0x4408, 0x7FFF, 0x5EF7, 0x318C];

    internal static readonly ushort[] UnexploredColours =
        [0x2003, 0x318C, 0x6B5A, 0x4E73, 0x0000, 0x7FFF, 0x0156, 0x001F, 0x2413, 0x559D, 0x0000, 0x02DF, 0x4408, 0x7FFF, 0x5EF7, 0x318C];

    /// <summary>VARIA's circle, which marks a major item: here, the mark of items still to be taken.</summary>
    private static readonly string[] RemainingMark = ["........", "........", "...##...", "..#..#..", "..#..#..", "...##...", "........", "........"];

    /// <summary>VARIA's dot, which marks a minor item: here, the mark of items all taken.</summary>
    private static readonly string[] FoundMark = ["........", "........", "........", "...##...", "...##...", "........", "........", "........"];

    internal static readonly Lazy<byte[]> PauseCharacters = new(() => Resource("pause.gfx"));
    internal static readonly Lazy<byte[]> MinimapCharacters = new(() => Resource("minimap.gfx"));

    /// <summary>The HUD's map tiles, VARIA's, with the two marks after them as tiles of their own, <see cref="MarkTile"/>.</summary>
    internal static byte[] MinimapCharactersWithMarks()
    {
        byte[] tiles = MinimapCharacters.Value;
        var all = new byte[tiles.Length + 2 * MinimapTileBytes];
        tiles.CopyTo(all, 0);
        foreach (VariaMapMark mark in Enum.GetValues<VariaMapMark>())
        {
            bool[,] pixels = MarkPixels(mark);
            int start = MarkTile(mark) * MinimapTileBytes;
            for (int y = 0; y < TilePixels; y++)
            for (int x = 0; x < TilePixels; x++)
            {
                if (!pixels[x, y])
                    continue;
                for (int plane = 0; plane < 2; plane++)
                {
                    if ((MinimapMarkColour >> plane & 1) != 0)
                        all[start + y * 2 + plane] |= (byte)(0x80 >> x);
                }
            }
        }

        return all;
    }

    /// <summary>The HUD tile <paramref name="mark"/> is, after VARIA's own.</summary>
    internal static int MarkTile(VariaMapMark mark) => MinimapCharacters.Value.Length / MinimapTileBytes + (int)mark;

    /// <summary>Every tile any area's map shows, each once.</summary>
    internal static IReadOnlyList<VariaMapTile> Tiles() =>
        [.. AreaIds.All.SelectMany(area => Cells(area).Values).Distinct().OrderBy(tile => tile.Number).ThenBy(tile => tile.Name, StringComparer.Ordinal)];

    /// <summary>
    /// The cells of <paramref name="area"/>'s map that show something, each with its tile, every item's mark taken away.
    /// </summary>
    /// <exception cref="InvalidDataException">A tile is in colours this does not draw, or keeps an item's mark.</exception>
    internal static IReadOnlyDictionary<Position16<MapTiles>, VariaMapTile> Cells(AreaId area)
    {
        byte[] map = Resource(FileOf(area) + ".bin");
        if (map.Length != 2 * PageTiles * PageTiles * 2)
            throw new InvalidDataException($"VARIA's map of {area} is {map.Length} bytes, not two pages of {PageTiles} by {PageTiles} tiles.");
        var tiles = new Dictionary<Position16<MapTiles>, int>();
        for (int page = 0; page < 2; page++)
        for (int row = 0; row < PageTiles; row++)
        for (int column = 0; column < PageTiles; column++)
        {
            int at = (page * PageTiles * PageTiles + row * PageTiles + column) * 2;
            int entry = map[at] | map[at + 1] << 8;
            tiles[new Position16<MapTiles>(page * PageTiles + column, row)] = entry;
        }

        // Each item VARIA marks moves its tile on by its change once taken: with every one taken, no mark is left.
        var marked = new HashSet<int>();
        foreach ((Position16<MapTiles> place, int change) in Changes(area))
        {
            marked.Add(tiles[place] & 0x3FF);
            tiles[place] += change;
        }

        var cells = new Dictionary<Position16<MapTiles>, VariaMapTile>();
        foreach ((Position16<MapTiles> place, int entry) in tiles)
        {
            int number = entry & 0x3FF, palette = entry >> 10 & 7;
            if (number == EmptyTile)
                continue;
            if (palette < 3 || (entry & 0x2000) != 0)
                throw new InvalidDataException($"VARIA's map of {area} draws its tile at {place} in palette {palette}{((entry & 0x2000) != 0 ? ", in front" : "")}, which is not one of its map's.");
            if (marked.Contains(number))
                throw new InvalidDataException($"VARIA's map of {area} keeps an item's mark at {place}: tile {number:X2} is one its list takes away from another.");
            cells[place] = new VariaMapTile(number, (entry & 0x4000) != 0, (entry & 0x8000) != 0);
        }

        return cells;
    }

    /// <summary>How deep into its cell a half of a door on the maps lies: the cell's pixel of wall and one of its room.</summary>
    internal const int DoorHalfDeep = 2;

    /// <summary>How long a half of a door on the maps is along its wall: the gap, and the white that closes each end.</summary>
    internal const int DoorHalfLong = GapLength + 2;

    /// <summary>Where along its cell's wall a half of a door on the maps begins: a pixel before the gap.</summary>
    internal const int DoorHalfStart = GapStart - 1;

    /// <summary>Where along a wall of VARIA's tiles the gap for a way through begins, and how long it is, in pixels.</summary>
    private const int GapStart = 3, GapLength = 2;

    /// <summary>The pixels of <paramref name="mark"/>, where VARIA draws it within a tile.</summary>
    internal static bool[,] MarkPixels(VariaMapMark mark)
    {
        string[] rows = mark == VariaMapMark.Remaining ? RemainingMark : FoundMark;
        var pixels = new bool[TilePixels, TilePixels];
        for (int y = 0; y < TilePixels; y++)
        for (int x = 0; x < TilePixels; x++)
            pixels[x, y] = rows[y][x] == '#';
        return pixels;
    }

    /// <summary>The changes VARIA's list makes to <paramref name="area"/>'s tiles, one for each item it marks there.</summary>
    private static IEnumerable<(Position16<MapTiles> Place, int Change)> Changes(AreaId area)
    {
        foreach (ushort change in ItemTileChanges.Where(change => change != 0))
        {
            int region = change >> 11 & 7;
            if (region >= ChangeListAreas.Length)
                throw new InvalidDataException($"VARIA's change {change:X4} names area {region}, which its list does not have.");
            if (ChangeListAreas[region] != area)
                continue;
            int column = (change & 0x1F) + (change >> 10 & 1) * PageTiles, row = change >> 5 & 0x1F;
            yield return (new Position16<MapTiles>(column, row), (change >> 14) switch { 0 => -1, 1 => -2, 2 => 1, _ => 2 });
        }
    }

    /// <summary>The name VARIA's files give <paramref name="area"/>.</summary>
    internal static string FileOf(AreaId area) => area switch
    {
        AreaId.Crateria => "crateria",
        AreaId.Brinstar => "brinstar",
        AreaId.Norfair => "norfair",
        AreaId.WreckedShip => "wrecked_ship",
        AreaId.Maridia => "maridia",
        AreaId.Tourian => "tourian",
        AreaId.Ceres => "ceres",
        _ => throw new ArgumentOutOfRangeException(nameof(area), area, "VARIA has no map of this area."),
    };

    /// <summary>One of VARIA's files, which the extractor carries in itself.</summary>
    internal static byte[] Resource(string name)
    {
        using Stream stream = typeof(VariaMap).Assembly.GetManifestResourceStream("Varia." + name)
            ?? throw new InvalidDataException($"The extractor carries no VARIA file {name}.");
        using var copy = new MemoryStream();
        stream.CopyTo(copy);
        return copy.ToArray();
    }
}

/// <summary>A tile of VARIA's map as a cell shows it: its number among the map's tiles, and whether it is turned over.</summary>
internal readonly partial record struct VariaMapTile(int Number, bool FlipHorizontally, bool FlipVertically)
{
    /// <summary>The tile's name, as an area's file names the pictures of its cells.</summary>
    public string Name => $"tile_{Number:x2}{(FlipHorizontally ? "_across" : "")}{(FlipVertically ? "_down" : "")}";
}

/// <summary>The marks a map cell holding items shows (#3041): Metroid Fusion's circle for items still to be taken, and its dot once every one is.</summary>
internal enum VariaMapMark
{
    /// <summary>An item of the cell is still to be taken.</summary>
    Remaining,

    /// <summary>Every item of the cell has been taken.</summary>
    Found,
}
