using Rebirth.Json;

namespace Game.Randomizer;

/// <summary>What a difficulty counts on of the player (<see cref="RandomizerSettings.Difficulties"/>), from one of Map Rando's skill presets.</summary>
[JsonSerializable]
[JsonNaming(JsonCase.Snake)]
public sealed partial class RandomizerSkill
{
    /// <summary>The techniques the logic counts on the player knowing, by sm-json-data's names.</summary>
    public List<string> Techniques { get; set; } = [];

    /// <summary>The named strats of rooms the logic counts on the player doing, each "Room|Strat".</summary>
    public List<string> Notables { get; set; } = [];

    /// <summary>The fewest tiles of runway the logic counts on the speed booster charging on.</summary>
    public int Runway { get; set; }

    /// <summary>How many times over a strat's damage the logic asks the player to carry in energy.</summary>
    public double EnergyShare { get; set; }

    /// <summary>
    /// How many times over Map Rando's timings a world of MAP gives the player to escape in, but for the share of each
    /// timing it does not scale (<see cref="EscapeTimes"/>).
    /// </summary>
    public double EscapeTimerMultiplier { get; set; }

    private HashSet<string>? _techniques;
    private HashSet<string>? _notables;

    /// <summary>Whether the logic counts on the player knowing <paramref name="technique"/>.</summary>
    public bool Knows(string technique) => (_techniques ??= new HashSet<string>(Techniques, StringComparer.Ordinal)).Contains(technique);

    /// <summary>Whether the logic counts on the player doing the strat <paramref name="notable"/>.</summary>
    public bool Allows(string notable) => (_notables ??= new HashSet<string>(Notables, StringComparer.Ordinal)).Contains(notable);
}
