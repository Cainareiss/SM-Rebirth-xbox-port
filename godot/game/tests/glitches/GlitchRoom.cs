using Engine.World;
using Godot;

namespace Game.Tests.Glitches;

/// <summary>
/// A room no scene has, as Classic's verifications built theirs for a glitch: rows of its blocks, "#" solid and "."
/// open, with how its screens let the view in and the view's own settings as a room of the game sets them.
/// </summary>
/// <param name="Name">The room's name, which names its layout.</param>
/// <param name="Rows">Its blocks, a row of characters to each row of blocks.</param>
public sealed record GlitchRoom(string Name, IReadOnlyList<string> Rows)
{
    /// <summary>What a glitch check's play names its room by.</summary>
    public const string ScenePath = "glitch:room";

    /// <summary>The set of graphics its layout names; its own tiles show nothing.</summary>
    public string Graphics { get; init; } = "lower_crateria";

    /// <summary>The area it stands in, for the map it marks.</summary>
    public string Area { get; init; } = "crateria";

    /// <summary>Where, within the view, the view keeps the player.</summary>
    public Vector2I PlayerInView { get; init; } = new(128, 128);

    /// <summary>How far above the player the view keeps them while they rise.</summary>
    public int ViewAboveWhileRising { get; init; } = 112;

    /// <summary>How far above the player the view keeps them otherwise.</summary>
    public int ViewAboveOtherwise { get; init; } = 112;

    /// <summary>How each screen lets the view in, row by row (<see cref="RoomVersion.Screens"/>); every screen open when empty.</summary>
    public int[] Screens { get; init; } = [];

    /// <summary>Its liquid, by the data file of its type, standing still with its surface at a room's pixel row; none when null.</summary>
    public (string TypeFile, int Surface)? Liquid { get; init; }

    /// <summary>Whether its liquid is held back from her, as behind glass (<see cref="Engine.World.Liquid.HeldBack"/>).</summary>
    public bool LiquidHeldBack { get; init; }

    /// <summary>
    /// Named patches of its layout, each rows of tiles put in place at a column and row when applied
    /// (<see cref="Engine.World.Terrain.ApplyPatch"/>), as a layout writes a patch.
    /// </summary>
    public IReadOnlyDictionary<string, (int Column, int Row, IReadOnlyList<string> Rows)> Patches { get; init; } =
        new Dictionary<string, (int Column, int Row, IReadOnlyList<string> Rows)>();

    /// <summary>
    /// What stands in it beside its blocks and liquid: made afresh each time the room is entered, as a room's scene
    /// makes its own.
    /// </summary>
    public Func<IEnumerable<Node>> Furnishing { get; init; } = () => [];

    /// <summary>Tiles of its own beside "#" and ".", by the character its rows write them with, as a layout writes a tile.</summary>
    public IReadOnlyDictionary<char, Dictionary<string, object>> Tiles { get; init; } = new Dictionary<char, Dictionary<string, object>>();

    /// <summary>
    /// A slope's tile as the extractor writes one from the cartridge's shape (EngineLayouts.Tile): under each column as
    /// many solid pixels as the shape's height there leaves of the block, the shape mirrored for one that slopes the
    /// other way, held up by its middle, and the share of a move along it in 256ths.
    /// </summary>
    /// <param name="heights">The shape's height under each of its sixteen columns, as the cartridge's catalog gives it.</param>
    /// <param name="share">The share of a grounded move that crosses it, in 256ths.</param>
    /// <param name="mirrored">Whether the shape is mirrored across.</param>
    public static Dictionary<string, object> Slope(IReadOnlyList<int> heights, int share, bool mirrored) => new()
    {
        ["kind"] = "slope",
        ["solid"] = Enumerable.Range(0, 16).Select(column => 16 - Math.Max(heights[mirrored ? 15 - column : column], 0)).ToArray(),
        ["holds"] = "middle",
        ["share"] = share,
    };

    /// <summary>A room <paramref name="columns"/> blocks wide and <paramref name="rows"/> high, open, with <paramref name="solid"/> solid.</summary>
    public static GlitchRoom Open(string name, int columns, int rows, Func<int, int, bool> solid)
    {
        ArgumentNullException.ThrowIfNull(solid);
        var lines = new string[rows];
        for (int row = 0; row < rows; row++)
            lines[row] = string.Concat(Enumerable.Range(0, columns).Select(column => solid(column, row) ? '#' : '.'));
        return new GlitchRoom(name, lines);
    }

    /// <summary>Makes the room, its layout at <paramref name="layoutFile"/> within the assets.</summary>
    internal Room Build(string layoutFile)
    {
        var room = new Room
        {
            Name = Name,
            SceneFilePath = ScenePath,
            Area = Area,
            MapCell = Vector2I.Zero,
            Versions = [new RoomVersion { LayoutFile = layoutFile, KeepsMusic = true, Screens = Screens }],
            PlayerInView = PlayerInView,
            ViewAboveWhileRising = ViewAboveWhileRising,
            ViewAboveOtherwise = ViewAboveOtherwise,
        };
        room.AddChild(new Terrain { Name = "Terrain", LayoutFile = layoutFile });
        if (Liquid is { } liquid)
            room.AddChild(new Liquid { Name = "Liquid", TypeFile = liquid.TypeFile, LowSurface = liquid.Surface, HighSurface = liquid.Surface, HeldBack = LiquidHeldBack });
        foreach (Node thing in Furnishing())
            room.AddChild(thing);
        return room;
    }
}
