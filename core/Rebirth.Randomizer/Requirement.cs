using Rebirth.Json;

namespace Game.Randomizer;

/// <summary>
/// What a way through a room, or leaving a room by a door, requires, as the randomizer's logic writes it
/// (<c>randomizer/logic.json</c>): "free", "never", an item of equipment ("item:morph_ball"), a technique
/// ("tech:canWallJump"), a strat the settings allow by name ("notable:Room|Strat"), a flag of the world reached
/// ("flag:f_DefeatedKraid"), an obstacle of the room cleared or not ("obstacle:A", "!obstacle:A"), a door of the room
/// the player can have stand open, by its node ("door:2"), or an object: all
/// of a list ("and"), any of one ("or"), a capacity of an amount ("capacity": [amount, at least]), energy to take a
/// strat's damage ("energy": damage) or a runway long enough to charge the speed booster on ("runway": tiles).
/// </summary>
public abstract record Requirement
{
    /// <summary>Whether it is met where <paramref name="here"/> says.</summary>
    public abstract bool Holds(in Situation here);

    /// <summary>
    /// The requirement <paramref name="reader"/> is at, of a room whose obstacles are <paramref name="obstacles"/>, each
    /// a bit of the room's cleared obstacles by its place in the list, and whose nodes <paramref name="nodeOf"/> numbers.
    /// </summary>
    /// <param name="reader">The reader.</param>
    /// <param name="obstacles">The room's obstacles.</param>
    /// <param name="nodeOf">The number of a node of the room by its name; null for a requirement of no room.</param>
    /// <exception cref="JsonReadException">It is none of the requirements above.</exception>
    public static Requirement Read(JsonReader reader, IReadOnlyList<string> obstacles, Func<string, int>? nodeOf = null)
    {
        ArgumentNullException.ThrowIfNull(reader);
        ArgumentNullException.ThrowIfNull(obstacles);
        if (reader.AtString())
            return Word(reader, reader.ReadString(), obstacles, nodeOf);
        reader.BeginObject();
        if (!reader.NextProperty(out string kind))
            throw reader.Fail("is an empty requirement");
        Requirement read = kind switch
        {
            "and" => new AllOf(ReadList(reader, obstacles, nodeOf)),
            "or" => new AnyOf(ReadList(reader, obstacles, nodeOf)),
            "capacity" => ReadCapacity(reader),
            "energy" => new HasEnergy((int)reader.ReadInteger(0, int.MaxValue)),
            "runway" => new RunwayAtLeast((int)reader.ReadInteger(0, int.MaxValue)),
            _ => throw reader.Fail($"is a requirement of no known kind, \"{kind}\""),
        };
        if (reader.NextProperty(out string more))
            throw reader.Fail($"says more than one requirement, \"{more}\" besides \"{kind}\"");
        return read;
    }

    private static Requirement Word(JsonReader reader, string word, IReadOnlyList<string> obstacles, Func<string, int>? nodeOf)
    {
        int colon = word.IndexOf(':', StringComparison.Ordinal);
        string kind = colon < 0 ? word : word[..colon];
        string what = colon < 0 ? "" : word[(colon + 1)..];
        return kind switch
        {
            "free" => Free.Instance,
            "never" => Never.Instance,
            "item" => new HasEquipment(what),
            "tech" => new KnowsTechnique(what),
            "notable" => new NotableAllowed(what),
            "flag" => new FlagReached(what),
            "obstacle" or "!obstacle" => new ObstacleCleared(Bit(reader, what, obstacles), kind == "obstacle"),
            "door" => new DoorStandsOpen((nodeOf ?? throw reader.Fail($"asks for a door of no room, \"{word}\""))(what)),
            _ => throw reader.Fail($"is a requirement of no known kind, \"{word}\""),
        };
    }

    private static int Bit(JsonReader reader, string obstacle, IReadOnlyList<string> obstacles)
    {
        int bit = obstacles.ToList().IndexOf(obstacle);
        return bit >= 0 && bit < 31 ? bit : throw reader.Fail($"names an obstacle the room has not, \"{obstacle}\"");
    }

    private static Requirement[] ReadList(JsonReader reader, IReadOnlyList<string> obstacles, Func<string, int>? nodeOf)
    {
        var parts = new List<Requirement>();
        reader.BeginArray();
        while (reader.NextItem())
            parts.Add(Read(reader, obstacles, nodeOf));
        return [.. parts];
    }

    private static HasCapacity ReadCapacity(JsonReader reader)
    {
        reader.BeginArray();
        if (!reader.NextItem())
            throw reader.Fail("names no amount");
        string amount = reader.ReadString();
        if (!reader.NextItem())
            throw reader.Fail("gives no capacity");
        int atLeast = (int)reader.ReadInteger(0, int.MaxValue);
        if (reader.NextItem())
            throw reader.Fail("gives more than an amount and a capacity");
        return new HasCapacity(amount, atLeast);
    }
}

/// <summary>What a requirement is judged by: what the player holds, the flags reached, the settings, the room's obstacles cleared, and the room and the world it is in.</summary>
/// <param name="Holdings">What the player holds.</param>
/// <param name="Flags">The flags of the world reached.</param>
/// <param name="Settings">The randomizer's settings: the techniques and strats it counts on.</param>
/// <param name="Obstacles">The room's obstacles cleared, a bit each.</param>
/// <param name="Room">The room; null where what is asked is of no room.</param>
/// <param name="World">The world the room is in.</param>
public readonly record struct Situation(
    Holdings Holdings, IReadOnlySet<string> Flags, RandomizerSettings Settings, int Obstacles, LogicRoom? Room, LogicWorld World);

/// <summary>Nothing is required.</summary>
public sealed record Free : Requirement
{
    /// <summary>The one.</summary>
    public static Free Instance { get; } = new();

    /// <inheritdoc/>
    public override bool Holds(in Situation here) => true;
}

/// <summary>What can never be met.</summary>
public sealed record Never : Requirement
{
    /// <summary>The one.</summary>
    public static Never Instance { get; } = new();

    /// <inheritdoc/>
    public override bool Holds(in Situation here) => false;
}

/// <summary>The player has a piece of equipment.</summary>
public sealed record HasEquipment(string Equipment) : Requirement
{
    /// <inheritdoc/>
    public override bool Holds(in Situation here) => here.Holdings.Owns(Equipment);
}

/// <summary>The settings count on the player knowing a technique.</summary>
public sealed record KnowsTechnique(string Technique) : Requirement
{
    /// <inheritdoc/>
    public override bool Holds(in Situation here) => here.Settings.Knows(Technique);
}

/// <summary>The settings count on the player doing a strat they name.</summary>
public sealed record NotableAllowed(string Notable) : Requirement
{
    /// <inheritdoc/>
    public override bool Holds(in Situation here) => here.Settings.Allows(Notable);
}

/// <summary>A flag of the world has been reached: a boss beaten, a statue used.</summary>
public sealed record FlagReached(string Flag) : Requirement
{
    /// <inheritdoc/>
    public override bool Holds(in Situation here) => here.Flags.Contains(Flag);
}

/// <summary>An obstacle of the room has been cleared, or has not.</summary>
public sealed record ObstacleCleared(int Bit, bool Cleared) : Requirement
{
    /// <inheritdoc/>
    public override bool Holds(in Situation here) => ((here.Obstacles >> Bit) & 1) == (Cleared ? 1 : 0);
}

/// <summary>The player can have a door of the room stand open (<see cref="LogicWorld.StandsOpen"/>), as a run begun in its doorway asks.</summary>
public sealed record DoorStandsOpen(int Node) : Requirement
{
    /// <inheritdoc/>
    public override bool Holds(in Situation here) =>
        here.World.StandsOpen(here.Room ?? throw new InvalidOperationException("A door is asked for in no room."), Node, here);
}

/// <summary>Every one of its parts holds.</summary>
public sealed record AllOf(Requirement[] Parts) : Requirement
{
    /// <inheritdoc/>
    public override bool Holds(in Situation here)
    {
        foreach (Requirement part in Parts)
        {
            if (!part.Holds(here))
                return false;
        }

        return true;
    }
}

/// <summary>One of its parts holds.</summary>
public sealed record AnyOf(Requirement[] Parts) : Requirement
{
    /// <inheritdoc/>
    public override bool Holds(in Situation here)
    {
        foreach (Requirement part in Parts)
        {
            if (part.Holds(here))
                return true;
        }

        return false;
    }
}

/// <summary>The player can carry at least so much of an amount.</summary>
public sealed record HasCapacity(string Amount, int AtLeast) : Requirement
{
    /// <inheritdoc/>
    public override bool Holds(in Situation here) => here.Holdings.Capacity(Amount) >= AtLeast;
}

/// <summary>The player carries more energy than a strat's damage, as many times over as the settings ask (<see cref="RandomizerSettings.EnergyShare"/>).</summary>
public sealed record HasEnergy(int Damage) : Requirement
{
    /// <inheritdoc/>
    public override bool Holds(in Situation here) => here.Holdings.TotalEnergy > Damage * here.Settings.EnergyShare;
}

/// <summary>A runway is long enough for the settings to count on the speed booster charging on it (<see cref="RandomizerSettings.Runway"/>).</summary>
public sealed record RunwayAtLeast(int Tiles) : Requirement
{
    /// <inheritdoc/>
    public override bool Holds(in Situation here) => Tiles >= here.Settings.Runway;
}
