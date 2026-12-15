using Rebirth.Json;

namespace Game.Randomizer;

/// <summary>
/// The randomizer's settings, the data file <see cref="File"/> laid over the game by the Randomizer mod. The game's own
/// assets hold none, so the randomizer is there only while a mod gives it: the file is the feature's switch, and its
/// values are what a new file is randomized by. A mod's options lay other values over it (a harder set of techniques).
/// </summary>
[JsonSerializable]
[JsonNaming(JsonCase.Snake)]
public sealed partial class RandomizerSettings
{
    /// <summary>The data file, within the assets tree, that switches the randomizer on and holds its settings.</summary>
    public const string File = "randomizer/randomizer.json";

    /// <summary>The randomizer's logic, beside its settings.</summary>
    public const string LogicFile = "randomizer/logic.json";

    /// <summary>The maps MAP draws from, beside the settings (<see cref="MapPool"/>).</summary>
    public const string MapsFile = "randomizer/maps.json";

    /// <summary>The escape's timings of a world of MAP, beside the settings (<see cref="EscapeTimes"/>).</summary>
    public const string EscapeFile = "randomizer/escape.json";

    /// <summary>Whether the page of features begins with items randomized.</summary>
    public bool Items { get; set; } = true;

    /// <summary>Whether the page of features begins with the doors between areas shuffled; not with <see cref="Map"/> (<see cref="RoomsAtFirst"/>).</summary>
    public bool Areas { get; set; }

    /// <summary>Whether the page of features begins with the rooms laid out on a map drawn from the pool; not with <see cref="Areas"/>.</summary>
    public bool Map { get; set; }

    /// <summary>How the page of features begins laying out the rooms (#4930): on a map, with the doors between areas shuffled, or as authored.</summary>
    /// <exception cref="InvalidDataException">The settings begin with both, which are not both had (<see cref="RoomRandomizing"/>).</exception>
    public RoomRandomizing RoomsAtFirst() => (Map, Areas) switch
    {
        (true, true) => throw new InvalidDataException($"The randomizer's settings ({File}) begin with both MAP and AREAS, which are one choice."),
        (true, false) => RoomRandomizing.Map,
        (false, true) => RoomRandomizing.Areas,
        _ => RoomRandomizing.None,
    };

    /// <summary>The areas whose doors the shuffle of doors between areas keeps as they are, by the names rooms give them.</summary>
    public List<string> KeptAreas { get; set; } = [];

    /// <summary>The techniques the logic counts on the player knowing, by sm-json-data's names.</summary>
    public List<string> Techniques { get; set; } = [];

    /// <summary>The named strats of rooms the logic counts on the player doing, each "Room|Strat".</summary>
    public List<string> Notables { get; set; } = [];

    /// <summary>The fewest tiles of runway the logic counts on the speed booster charging on.</summary>
    public int Runway { get; set; } = 33;

    /// <summary>How many times over a strat's damage the logic asks the player to carry in energy.</summary>
    public double EnergyShare { get; set; } = 1;

    /// <summary>
    /// How many times over Map Rando's timings a world of MAP gives the player to escape in, but for the share of each
    /// timing it does not scale: Map Rando's skill preset's, as the techniques are (<see cref="EscapeTimes"/>).
    /// </summary>
    public double EscapeTimerMultiplier { get; set; }

    /// <summary>How many pairs of doors a world of MAP is dealt of each colour, by its name: red, green and yellow (<see cref="DoorRules.Deal"/>).</summary>
    public Dictionary<string, int> Doors { get; set; } = [];

    /// <summary>The capacity of each amount the player begins with, by the amount's name.</summary>
    public Dictionary<string, int> Starting { get; set; } = [];

    /// <summary>The most layouts tried while the doors are shuffled, before the randomizer says it could make none.</summary>
    public int Attempts { get; set; } = 1;

    /// <summary>The most processor time the randomizer takes, in seconds, before it says it could make no game.</summary>
    public double Seconds { get; set; }

    /// <summary><see cref="Doors"/>, by the colour.</summary>
    /// <exception cref="InvalidDataException">It names a colour no door is dealt.</exception>
    public IReadOnlyDictionary<DoorColour, int> DoorCounts() => Doors.ToDictionary(count => DoorColours.Named(count.Key), count => count.Value);

    private HashSet<string>? _techniques;
    private HashSet<string>? _notables;

    /// <summary>Whether the logic counts on the player knowing <paramref name="technique"/>.</summary>
    public bool Knows(string technique) => (_techniques ??= new HashSet<string>(Techniques, StringComparer.Ordinal)).Contains(technique);

    /// <summary>Whether the logic counts on the player doing the strat <paramref name="notable"/>.</summary>
    public bool Allows(string notable) => (_notables ??= new HashSet<string>(Notables, StringComparer.Ordinal)).Contains(notable);

    /// <summary>The settings the text of <see cref="File"/> <paramref name="text"/> gives.</summary>
    /// <exception cref="JsonReadException">It cannot be read.</exception>
    /// <exception cref="InvalidDataException">It gives no attempts, seconds, share of energy or escape's multiplier.</exception>
    public static RandomizerSettings Read(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        var settings = new RandomizerSettings();
        settings.Deserialize(text);
        if (settings.Attempts < 1 || settings.Seconds <= 0 || settings.EnergyShare <= 0 || settings.EscapeTimerMultiplier <= 0)
            throw new InvalidDataException("It gives no attempts, no seconds, no share of energy or no escape's multiplier for the randomizer to work with.");
        return settings;
    }
}
