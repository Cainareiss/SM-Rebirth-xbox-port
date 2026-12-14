using Engine.Content;
using Engine.World;
using Rebirth.Json;

namespace Game.Randomizer;

/// <summary>
/// The maps MAP draws from (#4886), beside the settings (<see cref="RandomizerSettings.MapsFile"/>): made ahead of time
/// by <c>tools/randomizer/make_maps.py</c>, as Map Rando makes its own, and given by the Randomizer mod. Each puts every
/// room of the world on the map of an area, any area, and says where every exit leads; a door it joins to none leads
/// nowhere, and the room walls it up.
/// </summary>
[JsonSerializable]
[JsonNaming(JsonCase.Snake)]
public sealed partial class MapPool
{
    /// <summary>The maps.</summary>
    public List<PoolMap> Maps { get; set; } = [];

    /// <summary>The maps <paramref name="content"/> gives, its mods laid over it.</summary>
    /// <exception cref="ContentException">No mod gives them, they cannot be read, or there are none.</exception>
    public static MapPool In(ContentLibrary content)
    {
        ArgumentNullException.ThrowIfNull(content);
        var pool = new MapPool();
        content.ReadData(RandomizerSettings.MapsFile, pool.Deserialize);
        if (pool.Maps.Count == 0)
            throw new ContentException(RandomizerSettings.MapsFile, "gives no maps for MAP to draw from.", null);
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

    /// <summary>Where every room lies, each as <see cref="RoomPlace.Written"/> writes it, by the room's name.</summary>
    public Dictionary<string, string> Places { get; set; } = [];

    /// <summary>
    /// Where every exit that leads anywhere leads, each written as its room's name and the exit's, parted by "|"; an
    /// exit it does not name leads nowhere.
    /// </summary>
    public Dictionary<string, string> Leads { get; set; } = [];

    /// <summary>The scene of the room a map names <paramref name="room"/>.</summary>
    public static string SceneOf(string room) => RoomsFolder + room + SceneEnding;

    /// <summary>The exit a map writes as <paramref name="written"/>.</summary>
    /// <exception cref="InvalidDataException">It is not written as an exit.</exception>
    private static ExitRef ExitOf(string written)
    {
        int bar = written.IndexOf('|', StringComparison.Ordinal);
        if (bar <= 0 || bar == written.Length - 1)
            throw new InvalidDataException($"\"{written}\" is not a room's name and an exit's, parted by \"|\".");
        return new ExitRef(SceneOf(written[..bar]), written[(bar + 1)..]);
    }

    /// <summary>Where every exit of <paramref name="index"/>'s world leads on this map, null for nowhere.</summary>
    /// <exception cref="InvalidDataException">An exit is not written as one.</exception>
    /// <exception cref="InvalidOperationException">The map names an exit the world has not.</exception>
    public Dictionary<ExitRef, ExitRef?> LeadsIn(WorldIndex index)
    {
        ArgumentNullException.ThrowIfNull(index);
        Dictionary<ExitRef, ExitRef?> leads = index.Exits.ToDictionary(exit => exit.Ref, _ => (ExitRef?)null);
        foreach ((string from, string to) in Leads)
        {
            ExitRef exit = ExitOf(from);
            if (!leads.ContainsKey(exit))
                throw new InvalidOperationException($"A map of {RandomizerSettings.MapsFile} names the exit {exit}, which the world has not.");
            leads[exit] = ExitOf(to);
        }

        return leads;
    }

    /// <summary>Where every room lies on this map, by its scene.</summary>
    /// <exception cref="InvalidDataException">A place is not written as one.</exception>
    public Dictionary<string, RoomPlace> PlacesOf() =>
        Places.ToDictionary(place => SceneOf(place.Key), place => RoomPlace.Read(place.Value), StringComparer.Ordinal);
}
