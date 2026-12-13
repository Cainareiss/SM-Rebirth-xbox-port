using Engine.Content;
using Engine.World;
using Rebirth.Json;

namespace Game.Randomizer;

/// <summary>
/// The escape's timings of a world of MAP, beside the settings (<see cref="RandomizerSettings.EscapeFile"/>): Map Rando's,
/// made into this game's rooms and exits by <c>tools/randomizer/convert_escape.py</c>, each room named as the maps name
/// theirs (<see cref="PoolMap.SceneOf"/>). A world's escape is timed as Map
/// Rando times it: the shortest way, by the rooms' timings and the world's doors, from Mother Brain's room's left door
/// to the ship, each timing scaled by the settings' multiplier but for its share that is not, rounded up to five
/// seconds (to a second where the multiplier is under 1.1), and no more than 5995 seconds.
/// </summary>
[JsonSerializable]
[JsonNaming(JsonCase.Snake)]
public sealed partial class EscapeTimes
{
    /// <summary>The end named for the ship, which is no exit: the Landing Site's.</summary>
    public const string ShipEnd = "ship";

    /// <summary>Where the escape begins: Mother Brain's room's left door.</summary>
    public EscapeEnd Start { get; set; } = new();

    /// <summary>Where it ends: the ship, in the Landing Site.</summary>
    public EscapeEnd Ship { get; set; } = new();

    /// <summary>Each room's timings.</summary>
    public List<EscapeRoom> Rooms { get; set; } = [];

    private Dictionary<string, List<EscapeWay>>? _byRoom;

    /// <summary>The timings <paramref name="content"/> gives, its mods laid over it.</summary>
    /// <exception cref="ContentException">No mod gives them, or they cannot be read.</exception>
    public static EscapeTimes In(ContentLibrary content)
    {
        ArgumentNullException.ThrowIfNull(content);
        var times = new EscapeTimes();
        content.ReadData(RandomizerSettings.EscapeFile, times.Deserialize);
        if (times.Rooms.Count == 0)
            throw new ContentException(RandomizerSettings.EscapeFile, "gives no rooms' timings of the escape.", null);
        return times;
    }

    /// <summary>
    /// How long the escape of the world whose exits lead as <paramref name="leadsTo"/> says lasts, in hundredths of a
    /// second, judged by <paramref name="settings"/>; null where the ship cannot be reached from Mother Brain's room.
    /// </summary>
    /// <exception cref="ContentException">A timing asks for a condition this game does not know.</exception>
    public int? Hundredths(Func<ExitRef, ExitRef?> leadsTo, RandomizerSettings settings)
    {
        ArgumentNullException.ThrowIfNull(leadsTo);
        ArgumentNullException.ThrowIfNull(settings);
        _byRoom ??= Rooms.ToDictionary(room => PoolMap.SceneOf(room.Room), room => room.Ways, StringComparer.Ordinal);
        var start = new ExitRef(PoolMap.SceneOf(Start.Room), Start.Exit);
        var ship = new ExitRef(PoolMap.SceneOf(Ship.Room), ShipEnd);
        var best = new Dictionary<ExitRef, double> { [start] = 0 };
        var waiting = new PriorityQueue<ExitRef, double>();
        waiting.Enqueue(start, 0);
        while (waiting.TryDequeue(out ExitRef at, out double so))
        {
            if (at == ship)
                return (int)Math.Round(Rounded(so, settings.EscapeTimerMultiplier) * 100);
            if (so > best[at])
                continue;
            // Through the door, as the world joins it, at no cost; then across its room to each other door of it.
            if (leadsTo(at) is { } through)
                Reach(through, so);
            if (_byRoom.TryGetValue(at.Room, out List<EscapeWay>? ways))
            {
                foreach (EscapeWay way in ways)
                {
                    if (way.From == at.Exit && way.Requires.All(requirement => Holds(requirement, settings)))
                        Reach(new ExitRef(at.Room, way.To), so + (way.Unscaled + (1 - way.Unscaled) * settings.EscapeTimerMultiplier) * way.Seconds);
                }
            }
        }

        return null;

        void Reach(ExitRef to, double cost)
        {
            if (best.TryGetValue(to, out double known) && known <= cost)
                return;
            best[to] = cost;
            waiting.Enqueue(to, cost);
        }
    }

    /// <summary>The seconds Map Rando gives an escape of <paramref name="seconds"/> at <paramref name="multiplier"/>.</summary>
    private static double Rounded(double seconds, double multiplier) =>
        Math.Min(multiplier < 1.1 ? Math.Ceiling(seconds) : Math.Ceiling(seconds / 5) * 5, 5995);

    /// <summary>Whether Map Rando's condition of a timing, <paramref name="requirement"/>, holds in this game, judged by <paramref name="settings"/>.</summary>
    private static bool Holds(string requirement, RandomizerSettings settings) => requirement switch
    {
        // This game's escape does not clear its rooms of enemies, and has no Mother Brain fight to skip.
        "enemies_cleared" or "can_use_power_bombs" => false,
        "can_mid_air_morph" => settings.Knows("canMidAirMorph"),
        "can_acid_dive" => settings.Knows("canSuitlessLavaDive"),
        "can_kago" => settings.Knows("canKago"),
        "can_moonfall" => settings.Knows("canMoonfall"),
        "can_off_camera_shot" => settings.Knows("canOffScreenSuperShot"),
        "can_reverse_gate" => settings.Knows("canHyperGateShot"),
        "can_hero_shot" => settings.Knows("canHeroShot"),
        "can_one_tap_shortcharge" => settings.Runway <= 25,
        _ => throw new ContentException(RandomizerSettings.EscapeFile, $"asks for the condition \"{requirement}\", which this game does not know.", null),
    };
}

/// <summary>An end of the escape (<see cref="EscapeTimes"/>): a room, and an exit of it or the ship.</summary>
[JsonSerializable]
[JsonNaming(JsonCase.Snake)]
public sealed partial class EscapeEnd
{
    /// <summary>The room's name, as a map names it (<see cref="PoolMap.SceneOf"/>).</summary>
    public string Room { get; set; } = "";

    /// <summary>The exit's name, or <see cref="EscapeTimes.ShipEnd"/>.</summary>
    public string Exit { get; set; } = "";
}

/// <summary>A room's timings of the escape (<see cref="EscapeTimes"/>).</summary>
[JsonSerializable]
[JsonNaming(JsonCase.Snake)]
public sealed partial class EscapeRoom
{
    /// <summary>The room's name, as a map names it (<see cref="PoolMap.SceneOf"/>).</summary>
    public string Room { get; set; } = "";

    /// <summary>Its timings, from a door of it to another.</summary>
    public List<EscapeWay> Ways { get; set; } = [];
}

/// <summary>One timing of a room of the escape (<see cref="EscapeTimes"/>): from a door of it to another.</summary>
[JsonSerializable]
[JsonNaming(JsonCase.Snake)]
public sealed partial class EscapeWay
{
    /// <summary>The exit it starts at, or <see cref="EscapeTimes.ShipEnd"/>.</summary>
    public string From { get; set; } = "";

    /// <summary>The exit it ends at, or <see cref="EscapeTimes.ShipEnd"/>.</summary>
    public string To { get; set; } = "";

    /// <summary>Its time, in seconds of play.</summary>
    public double Seconds { get; set; }

    /// <summary>The share of its time the escape's multiplier does not scale.</summary>
    public double Unscaled { get; set; }

    /// <summary>Map Rando's conditions it holds only under; none for always.</summary>
    public List<string> Requires { get; set; } = [];
}
