using Rebirth.Json;

namespace Game.Randomizer;

/// <summary>
/// The randomizer's settings, the data file <see cref="File"/> laid over the game by the Randomizer mod. The game's own
/// assets hold none, so the randomizer is there only while a mod gives it: the file is the feature's switch, and its
/// values are what a new file is randomized by.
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
    public bool Items { get; set; }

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

    /// <summary>The difficulty a new file is randomized at: as the file gives it, the one the page of features begins on (#5011).</summary>
    public RandomizerDifficulty Difficulty { get; set; }

    /// <summary>What each difficulty counts on of the player, every one of them given.</summary>
    public Dictionary<RandomizerDifficulty, RandomizerSkill> Difficulties { get; set; } = [];

    /// <summary>What <see cref="Difficulty"/> counts on of the player.</summary>
    public RandomizerSkill Skill => Difficulties[Difficulty];

    /// <summary>How many pairs of doors a world of MAP is dealt of each colour, by its name: red, green and yellow (<see cref="DoorRules.Deal"/>).</summary>
    public Dictionary<string, int> Doors { get; set; } = [];

    /// <summary>How the items are placed.</summary>
    public ItemPlacement Placement { get; set; } = new();

    /// <summary>The capacity of each amount the player begins with, by the amount's name.</summary>
    public Dictionary<string, int> Starting { get; set; } = [];

    /// <summary>The most layouts tried while the doors are shuffled, before the randomizer says it could make none.</summary>
    public int Attempts { get; set; } = 1;

    /// <summary>The most processor time the randomizer takes, in seconds, before it says it could make no game.</summary>
    public double Seconds { get; set; }

    /// <summary><see cref="Doors"/>, by the colour.</summary>
    /// <exception cref="InvalidDataException">It names a colour no door is dealt.</exception>
    public IReadOnlyDictionary<DoorColour, int> DoorCounts() => Doors.ToDictionary(count => DoorColours.Named(count.Key), count => count.Value);

    /// <summary>The settings the text of <see cref="File"/> <paramref name="text"/> gives.</summary>
    /// <exception cref="JsonReadException">It cannot be read.</exception>
    /// <exception cref="InvalidDataException">It gives no attempts or seconds, does not say how items are placed, or a difficulty is missing or has no share of energy or escape's multiplier.</exception>
    public static RandomizerSettings Read(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        var settings = new RandomizerSettings();
        settings.Deserialize(text);
        if (settings.Attempts < 1 || settings.Seconds <= 0)
            throw new InvalidDataException("It gives no attempts or no seconds for the randomizer to work with.");
        ItemPlacement placement = settings.Placement;
        if (placement.Rate <= 0 || placement.AmmunitionCounted <= 0 || placement.Last.Length == 0 || placement.InOrder.Count != 2 || placement.Traded.Count != 2)
            throw new InvalidDataException("It does not say how the items are placed: a rate, the share of ammunition counted, the last item, and the two pairs of them.");
        foreach (RandomizerDifficulty difficulty in Enum.GetValues<RandomizerDifficulty>())
        {
            if (!settings.Difficulties.TryGetValue(difficulty, out RandomizerSkill? skill))
                throw new InvalidDataException($"It does not give the difficulty {difficulty}.");
            if (skill.EnergyShare <= 0 || skill.EscapeTimerMultiplier <= 0)
                throw new InvalidDataException($"Its difficulty {difficulty} gives no share of energy or no escape's multiplier.");
        }

        return settings;
    }
}
