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

    /// <summary>The same in a heated room, in neither suit.</summary>
    public int HeatedRunway { get; set; }

    /// <summary>The fewest tiles of runway the logic counts on rolling at full speed after.</summary>
    public int BallRunway { get; set; }

    /// <summary>How many of the updates a shinespark's charge lasts the logic spares the player.</summary>
    public int ChargeSpared { get; set; }

    /// <summary>How many times over the energy that heat, lava, acid and the like take of a player who loses no time the logic counts on.</summary>
    public double EnergyShare { get; set; }

    /// <summary>How good the logic counts on the player being at the fight with each boss, from 0 to 1 (<see cref="BossFights"/>).</summary>
    public double Phantoon { get; set; }

    /// <inheritdoc cref="Phantoon"/>
    public double Draygon { get; set; }

    /// <inheritdoc cref="Phantoon"/>
    public double Ridley { get; set; }

    /// <inheritdoc cref="Phantoon"/>
    public double Botwoon { get; set; }

    /// <inheritdoc cref="Phantoon"/>
    public double MotherBrain { get; set; }

    /// <summary>
    /// How many times over Map Rando's timings a world of MAP gives the player to escape in, but for the share of each
    /// timing it does not scale (<see cref="EscapeTimes"/>).
    /// </summary>
    public double EscapeTimerMultiplier { get; set; }

    /// <summary>Whether the logic counts on the player running their reserves into their energy as they choose.</summary>
    internal bool ManagesReserves => Knows("canManageReserves");

    private HashSet<string>? _techniques;
    private HashSet<string>? _notables;

    /// <summary>Whether the logic counts on the player knowing <paramref name="technique"/>.</summary>
    public bool Knows(string technique) => (_techniques ??= new HashSet<string>(Techniques, StringComparer.Ordinal)).Contains(technique);

    /// <summary>Whether the logic counts on the player doing the strat <paramref name="notable"/>.</summary>
    public bool Allows(string notable) => (_notables ??= new HashSet<string>(Notables, StringComparer.Ordinal)).Contains(notable);
}
