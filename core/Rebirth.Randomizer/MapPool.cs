using Rebirth.Json;

namespace Game.Randomizer;

/// <summary>
/// The maps MAP draws from (#4886), beside the settings (<see cref="RandomizerSettings.MapsFile"/>): made ahead of time
/// by the map maker (<c>tools/map-maker</c>), as Map Rando makes its own, and given by the Randomizer mod. Each puts every
/// room of the world on the map of an area, any area, and says where every exit leads; a door it joins to none leads
/// nowhere, and the room walls it up.
/// </summary>
[JsonSerializable]
[JsonNaming(JsonCase.Snake)]
public sealed partial class MapPool
{
    /// <summary>
    /// The cells of the map each room takes on these maps that takes others than its scene gives it, by the room's name
    /// (<see cref="PoolMap.NameOf"/>): its rows from its top-left screen, parted by "/", each cell taken a "#" and each not
    /// a ".". Map Rando's rooms take their own screens; on the cartridge's maps some are given a passage or an elevator's
    /// shaft besides, or share a cell. A pool laid with the rooms' own cells gives none (#4956).
    /// </summary>
    public Dictionary<string, string> Shapes { get; set; } = [];

    /// <summary>The maps.</summary>
    public List<PoolMap> Maps { get; set; } = [];

    /// <summary>The maps the text of <see cref="RandomizerSettings.MapsFile"/> <paramref name="text"/> gives.</summary>
    /// <exception cref="JsonReadException">It cannot be read.</exception>
    /// <exception cref="InvalidDataException">It gives no maps.</exception>
    public static MapPool Read(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        var pool = new MapPool();
        pool.Deserialize(text);
        if (pool.Maps.Count == 0)
            throw new InvalidDataException("It gives no maps for MAP to draw from.");
        return pool;
    }
}

/// <summary>
/// One map of the pool (<see cref="MapPool"/>). Its rooms are named short, by their scenes' paths within
/// <see cref="RoomsFolder"/> without <see cref="SceneEnding"/> (<c>crateria/landing_site</c>), so that the pool the mod
/// carries is the smaller.
/// </summary>
[JsonSerializable]
[JsonNaming(JsonCase.Snake)]
public sealed partial class PoolMap
{
    /// <summary>The folder the rooms' scenes are in, which a map's names of rooms are within.</summary>
    public const string RoomsFolder = "res://game/rooms/";

    /// <summary>The ending of a room's scene, which a map's names of rooms leave out.</summary>
    public const string SceneEnding = ".tscn";

    /// <summary>Where every room lies, each as the game's <c>RoomPlace.Written</c> writes it, by the room's name.</summary>
    public Dictionary<string, string> Places { get; set; } = [];

    /// <summary>
    /// Where every exit that leads anywhere leads, each written as its room's name and the exit's, parted by "|"; an
    /// exit it does not name leads nowhere.
    /// </summary>
    public Dictionary<string, string> Leads { get; set; } = [];

    /// <summary>The scene of the room a map names <paramref name="room"/>.</summary>
    public static string SceneOf(string room) => RoomsFolder + room + SceneEnding;

    /// <summary>The name a map gives the room of the scene <paramref name="scene"/>.</summary>
    /// <exception cref="InvalidDataException">The scene is not one of <see cref="RoomsFolder"/>'s.</exception>
    public static string NameOf(string scene)
    {
        ArgumentNullException.ThrowIfNull(scene);
        if (!scene.StartsWith(RoomsFolder, StringComparison.Ordinal) || !scene.EndsWith(SceneEnding, StringComparison.Ordinal))
            throw new InvalidDataException($"{scene} is no room of the rooms' folder.");
        return scene[RoomsFolder.Length..^SceneEnding.Length];
    }

    /// <summary>The exit a map writes as <paramref name="written"/>.</summary>
    /// <exception cref="InvalidDataException">It is not written as an exit.</exception>
    internal static ExitRef ExitOf(string written)
    {
        int bar = written.IndexOf('|', StringComparison.Ordinal);
        if (bar <= 0 || bar == written.Length - 1)
            throw new InvalidDataException($"\"{written}\" is not a room's name and an exit's, parted by \"|\".");
        return new ExitRef(SceneOf(written[..bar]), written[(bar + 1)..]);
    }

    /// <summary>Where every exit of the world, whose exits are <paramref name="exits"/>, leads on this map, null for nowhere.</summary>
    /// <exception cref="InvalidDataException">An exit is not written as one.</exception>
    /// <exception cref="InvalidOperationException">The map names an exit the world has not.</exception>
    public Dictionary<ExitRef, ExitRef?> LeadsIn(IEnumerable<ExitRef> exits)
    {
        ArgumentNullException.ThrowIfNull(exits);
        Dictionary<ExitRef, ExitRef?> leads = exits.ToDictionary(exit => exit, _ => (ExitRef?)null);
        foreach ((string from, string to) in Leads)
        {
            ExitRef exit = ExitOf(from);
            if (!leads.ContainsKey(exit))
                throw new InvalidOperationException($"A map of {RandomizerSettings.MapsFile} names the exit {exit}, which the world has not.");
            leads[exit] = ExitOf(to);
        }

        return leads;
    }
}
