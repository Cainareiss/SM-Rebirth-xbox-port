using Rebirth.Json;

namespace Game.Randomizer;

/// <summary>
/// What a way through a room, or leaving a room by a door, requires and takes, as the randomizer's logic writes it
/// (<c>randomizer/logic.json</c>), judged as Map Rando judges its own (<c>apply_requirement</c> of its <c>traverse.rs</c>).
/// </summary>
/// <remarks>
/// <para>A word: "free", "never", an item of equipment ("item:morph_ball"), a technique ("tech:canWallJump"), a strat the
/// difficulty allows by name ("notable:Room|Strat"), a flag of the world raised ("flag:f_DefeatedKraid"), an obstacle of the
/// room cleared or not ("obstacle:A", "!obstacle:A"), a door of the room opened, by its node ("door:2"), the room left by one
/// and come into again ("reset:2"), or a fight with a boss ("fight:draygon").</para>
/// <para>Or an object. Every one of a list in its order ("and"), or any of one ("or"). Of a thing, by its name and so much:
/// room to carry it ("capacity"), having it ("available"), lacking no more ("missing"), spending it ("use"), being run down
/// to it ("drain"), being filled up to it ("refill"). Updates in heat ("heat", "heat_without_gravity", "heat_without_suits",
/// and "heat_plain", as long at any difficulty), lava ("lava", "lava_without_gravity"), acid ("acid",
/// "acid_without_gravity") and a Metroid's grip ("metroids"), and in heat or lava among enemies whose drops give energy
/// ("heat_with_drops", "lava_with_drops"). Damage before any suit's share ("damage"). So many enemies of so much health
/// shot, with what a missile, a super missile and a power bomb take of it ("shoot"). The fight with Ridley ("ridley": with
/// power bombs, in G-mode, where he is stuck). The reserves run into ("reserve_trigger": least, most, how hot). Tiles run to
/// charge a shinespark ("shine_charge"), to run at full speed ("blue_speed") and to roll at it ("speed_ball"), each with
/// whether it is in heat; the updates a charge is held ("shine_frames"); those of a spark and how many of them may be cut
/// short ("shinespark"). Updates of a round of farming ("cycle", "cycle_plain").</para>
/// </remarks>
public abstract record Requirement
{
    /// <summary>Whether the player <paramref name="here"/> meets it with <paramref name="supplies"/>, which are left with what it takes taken.</summary>
    internal abstract bool Pay(ref Supplies supplies, in Situation here);

    /// <summary>The ways of <paramref name="ways"/> that come through it, the best of them.</summary>
    internal virtual Ways Through(in Ways ways, in Situation here)
    {
        var through = new Ways();
        for (int at = 0; at < ways.Count; at++)
        {
            Supplies supplies = ways[at];
            if (Pay(ref supplies, here))
                _ = through.Add(supplies, here.Most, here.Backwards);
        }

        return through;
    }

    /// <summary>It, with what is <paramref name="known"/> settled.</summary>
    internal virtual Requirement Knowing(in Known known) => this;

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
            "capacity" or "available" or "missing" or "use" or "drain" or "refill" => ReadAmount(reader, kind),
            "heat" => new Exposure(Hazard.Heat, Number(reader)),
            "heat_plain" => new Exposure(Hazard.HeatPlain, Number(reader)),
            "heat_without_gravity" => new Exposure(Hazard.HeatWithoutGravity, Number(reader)),
            "heat_without_suits" => new Exposure(Hazard.HeatWithoutSuits, Number(reader)),
            "lava" => new Exposure(Hazard.Lava, Number(reader)),
            "lava_without_gravity" => new Exposure(Hazard.LavaWithoutGravity, Number(reader)),
            "acid" => new Exposure(Hazard.Acid, Number(reader)),
            "acid_without_gravity" => new Exposure(Hazard.AcidWithoutGravity, Number(reader)),
            "metroids" => new Exposure(Hazard.Metroids, Number(reader)),
            "heat_with_drops" => ReadExposureWithDrops(reader, Hazard.Heat),
            "lava_with_drops" => ReadExposureWithDrops(reader, Hazard.Lava),
            "damage" => new TakesDamage(Number(reader)),
            "shoot" => ReadShot(reader),
            "ridley" => ReadRidley(reader),
            "reserve_trigger" => ReadTrigger(reader),
            "shine_charge" => ReadRun(reader, RunFor.Shinecharge),
            "blue_speed" => ReadRun(reader, RunFor.FullSpeed),
            "speed_ball" => ReadRun(reader, RunFor.Ball),
            "shine_frames" => new HoldsCharge(Number(reader)),
            "shinespark" => ReadSpark(reader),
            "cycle" => new TakesTime(Number(reader), Plain: false),
            "cycle_plain" => new TakesTime(Number(reader), Plain: true),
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
            "door" or "reset" => new DoorOpened((nodeOf ?? throw reader.Fail($"asks for a door of no room, \"{word}\""))(what), Reset: kind == "reset", null),
            "fight" => new Fights(what),
            _ => throw reader.Fail($"is a requirement of no known kind, \"{word}\""),
        };
    }

    private static int Bit(JsonReader reader, string obstacle, IReadOnlyList<string> obstacles)
    {
        int bit = obstacles.ToList().IndexOf(obstacle);
        return bit >= 0 ? bit : throw reader.Fail($"names an obstacle the room has not, \"{obstacle}\"");
    }

    private static Requirement[] ReadList(JsonReader reader, IReadOnlyList<string> obstacles, Func<string, int>? nodeOf)
    {
        var parts = new List<Requirement>();
        reader.BeginArray();
        while (reader.NextItem())
            parts.Add(Read(reader, obstacles, nodeOf));
        return [.. parts];
    }

    private static int Number(JsonReader reader) => (int)reader.ReadInteger(0, int.MaxValue);

    /// <summary>Goes on to the next value of a list that must have one.</summary>
    private static JsonReader Next(JsonReader reader) => reader.NextItem() ? reader : throw reader.Fail("gives too few values");

    private static T End<T>(JsonReader reader, T read) => reader.NextItem() ? throw reader.Fail("gives too many values") : read;

    private static Amount ReadAmount(JsonReader reader, string kind)
    {
        reader.BeginArray();
        string thing = Next(reader).ReadString();
        return End(reader, new Amount(Enum.Parse<Asks>(kind, ignoreCase: true), thing, Number(Next(reader))));
    }

    private static ExposureWithDrops ReadExposureWithDrops(JsonReader reader, Hazard hazard)
    {
        reader.BeginArray();
        int updates = Number(Next(reader));
        return End(reader, new ExposureWithDrops(hazard, updates, Drop.ReadList(Next(reader))));
    }

    private static Shoots ReadShot(JsonReader reader)
    {
        reader.BeginArray();
        return End(reader, new Shoots(Number(Next(reader)), Number(Next(reader)), Number(Next(reader)), Number(Next(reader)), Number(Next(reader))));
    }

    private static FightsRidley ReadRidley(JsonReader reader)
    {
        reader.BeginArray();
        return End(reader, new FightsRidley(Next(reader).ReadBoolean(), Next(reader).ReadBoolean(), Next(reader).ReadString()));
    }

    private static RunsIntoReserves ReadTrigger(JsonReader reader)
    {
        reader.BeginArray();
        return End(reader, new RunsIntoReserves(Number(Next(reader)), Number(Next(reader)), Number(Next(reader))));
    }

    private static RunsUp ReadRun(JsonReader reader, RunFor run)
    {
        reader.BeginArray();
        return End(reader, new RunsUp(run, Next(reader).ReadDouble(), Next(reader).ReadBoolean()));
    }

    private static Sparks ReadSpark(JsonReader reader)
    {
        reader.BeginArray();
        return End(reader, new Sparks(Number(Next(reader)), Number(Next(reader))));
    }
}

/// <summary>What is known of a requirement before any way is walked: the difficulty, and the room with what of it is cleared.</summary>
/// <param name="Skill">What the difficulty counts on of the player.</param>
/// <param name="Room">The room.</param>
/// <param name="Cleared">The room's obstacles cleared, a bit each, and the flags raised on this way through it (<see cref="LogicRoom.BitOf"/>).</param>
internal readonly record struct Known(RandomizerSkill Skill, LogicRoom Room, long Cleared);

/// <summary>What a requirement is judged by: what the player holds, the flags raised, what is counted on of them, the room and the world it is in, and which way it is walked.</summary>
/// <param name="Holdings">What the player holds.</param>
/// <param name="Most">The most they can carry of each thing a way spends.</param>
/// <param name="Flags">The flags of the world raised.</param>
/// <param name="Opened">The doors opened for good.</param>
/// <param name="Skill">What the difficulty counts on of the player.</param>
/// <param name="Room">The room; null where what is asked is of no room.</param>
/// <param name="World">The world the room is in.</param>
/// <param name="Backwards">Whether the way is walked backwards from its end (<see cref="Supplies"/>).</param>
internal readonly record struct Situation(
    Holdings Holdings, Limits Most, IReadOnlySet<string> Flags, IReadOnlySet<string> Opened, RandomizerSkill Skill, LogicRoom? Room, LogicWorld World, bool Backwards)
{
    private bool Varia { get; } = Holdings.Owns("varia_suit");

    private bool Gravity { get; } = Holdings.Owns("gravity_suit");

    /// <summary>Whether heat hurts them, whom neither suit protects.</summary>
    public bool InHeat => !Varia && !Gravity;

    /// <summary>By how much the suits worn lessen most damage, as on the cartridge: to a quarter in the Gravity Suit, to half in the Varia Suit.</summary>
    public int SuitFactor => Gravity ? 4 : Varia ? 2 : 1;

    /// <summary>The energy so many updates take at so much each, the difficulty's share counted.</summary>
    public int Energy(int updates, float each) => (int)MathF.Ceiling(updates * (float)Skill.EnergyShare * each);
}

/// <summary>Nothing is required.</summary>
public sealed record Free : Requirement
{
    /// <summary>The one.</summary>
    public static Free Instance { get; } = new();

    internal override bool Pay(ref Supplies supplies, in Situation here) => true;

    internal override Ways Through(in Ways ways, in Situation here) => ways;
}

/// <summary>What can never be met.</summary>
public sealed record Never : Requirement
{
    /// <summary>The one.</summary>
    public static Never Instance { get; } = new();

    internal override bool Pay(ref Supplies supplies, in Situation here) => false;
}

/// <summary>The player has a piece of equipment.</summary>
public sealed record HasEquipment(string Equipment) : Requirement
{
    internal override bool Pay(ref Supplies supplies, in Situation here) => here.Holdings.Owns(Equipment);

    internal override Ways Through(in Ways ways, in Situation here) => here.Holdings.Owns(Equipment) ? ways : new Ways();
}

/// <summary>The difficulty counts on the player knowing a technique.</summary>
public sealed record KnowsTechnique(string Technique) : Requirement
{
    internal override bool Pay(ref Supplies supplies, in Situation here) => here.Skill.Knows(Technique);

    internal override Requirement Knowing(in Known known) => known.Skill.Knows(Technique) ? Free.Instance : Never.Instance;
}

/// <summary>The difficulty counts on the player doing a strat it names.</summary>
public sealed record NotableAllowed(string Notable) : Requirement
{
    internal override bool Pay(ref Supplies supplies, in Situation here) => here.Skill.Allows(Notable);

    internal override Requirement Knowing(in Known known) => known.Skill.Allows(Notable) ? Free.Instance : Never.Instance;
}

/// <summary>A flag of the world has been raised, a boss beaten or a statue used: for good, or on this way through the room.</summary>
public sealed record FlagReached(string Flag) : Requirement
{
    internal override bool Pay(ref Supplies supplies, in Situation here) => here.Flags.Contains(Flag);

    internal override Ways Through(in Ways ways, in Situation here) => here.Flags.Contains(Flag) ? ways : new Ways();

    internal override Requirement Knowing(in Known known) =>
        known.Room.BitOf(Flag) is { } bit && ((known.Cleared >> bit) & 1) != 0 ? Free.Instance : this;
}

/// <summary>An obstacle of the room has been cleared, or has not.</summary>
public sealed record ObstacleCleared(int Bit, bool Cleared) : Requirement
{
    internal override bool Pay(ref Supplies supplies, in Situation here) => throw new InvalidOperationException("An obstacle is asked for with nothing known of the room.");

    internal override Requirement Knowing(in Known known) => ((known.Cleared >> Bit) & 1) != 0 == Cleared ? Free.Instance : Never.Instance;
}

/// <summary>
/// A door of the room stands open: the player opens it, paying what its cap takes (<see cref="LogicWorld.ToOpen"/>); for a
/// reset, to go out by it and come in again, which has the room as it was.
/// </summary>
/// <param name="Node">The door's node.</param>
/// <param name="Reset">Whether the room is left and come into again.</param>
/// <param name="Lock">The door's own lock, with what is known of the room settled; null for none.</param>
public sealed record DoorOpened(int Node, bool Reset, Requirement? Lock) : Requirement
{
    /// <summary>How many updates going out and in again takes, how many more through the Toilet, and how many opening the door again takes in a heated room beyond.</summary>
    private const int ResetUpdates = 400, ToiletUpdates = 600, HeatedUpdates = 40;

    internal override bool Pay(ref Supplies supplies, in Situation here)
    {
        LogicRoom room = here.Room ?? throw new InvalidOperationException("A door is asked for in no room.");
        var door = new ExitRef(room.Scene, room.Doors[Node]);
        if (here.World.LeadsTo(door) is not { } to)
            return false;
        Requirement opening = here.World.ToOpen(door, Lock, here.Opened);
        if (!Reset)
            return opening.Pay(ref supplies, here);

        bool toilet = to.Room == LogicWorld.Toilet;
        if (toilet)
        {
            if (here.World.AcrossToilet(to) is not { } across)
                return false;
            to = across;
        }

        if (here.World.ComesStraightBack(to) is not { } heated)
            return false;
        if (supplies.Cycle > 0)
            supplies.Cycle += ResetUpdates + (toilet ? ToiletUpdates : 0);
        var again = new Exposure(Hazard.Heat, heated ? HeatedUpdates : 0);
        return here.Backwards ? again.Pay(ref supplies, here) && opening.Pay(ref supplies, here) : opening.Pay(ref supplies, here) && again.Pay(ref supplies, here);
    }

    internal override Requirement Knowing(in Known known) =>
        known.Room.Doors.ContainsKey(Node) ? this with { Lock = known.Room.Locks.TryGetValue(Node, out Requirement? own) ? own.Knowing(known) : null } : Never.Instance;
}

/// <summary>Every one of its parts holds, each paid in its turn.</summary>
public sealed record AllOf(Requirement[] Parts) : Requirement
{
    internal override bool Pay(ref Supplies supplies, in Situation here)
    {
        for (int at = 0; at < Parts.Length; at++)
        {
            if (!Parts[here.Backwards ? ^(at + 1) : at].Pay(ref supplies, here))
                return false;
        }

        return true;
    }

    internal override Ways Through(in Ways ways, in Situation here)
    {
        Ways through = ways;
        for (int at = 0; at < Parts.Length && through.Count > 0; at++)
            through = Parts[here.Backwards ? ^(at + 1) : at].Through(through, here);
        return through;
    }

    internal override Requirement Knowing(in Known known)
    {
        var parts = new List<Requirement>();
        foreach (Requirement part in Parts)
        {
            switch (part.Knowing(known))
            {
                case Never never:
                    return never;
                case Free:
                    break;
                case AllOf more:
                    parts.AddRange(more.Parts);
                    break;
                case var settled:
                    parts.Add(settled);
                    break;
            }
        }

        return parts.Count switch { 0 => Free.Instance, 1 => parts[0], _ => new AllOf([.. parts]) };
    }
}

/// <summary>One of its parts holds.</summary>
public sealed record AnyOf(Requirement[] Parts) : Requirement
{
    internal override bool Pay(ref Supplies supplies, in Situation here)
    {
        (bool paid, long least, Supplies best) = (false, long.MaxValue, supplies);
        foreach (Requirement part in Parts)
        {
            Supplies after = supplies;
            if (!part.Pay(ref after, here))
                continue;
            long cost = after.Cost(here.Most, here.Backwards).ByEnergy;
            if (!paid || cost < least)
                (paid, least, best) = (true, cost, after);
        }

        supplies = best;
        return paid;
    }

    internal override Ways Through(in Ways ways, in Situation here)
    {
        var through = new Ways();
        foreach (Requirement part in Parts)
        {
            Ways by = part.Through(ways, here);
            for (int at = 0; at < by.Count; at++)
                _ = through.Add(by[at], here.Most, here.Backwards);
        }

        return through;
    }

    internal override Requirement Knowing(in Known known)
    {
        var parts = new List<Requirement>();
        foreach (Requirement part in Parts)
        {
            switch (part.Knowing(known))
            {
                case Free free:
                    return free;
                case Never:
                    break;
                case AnyOf more:
                    parts.AddRange(more.Parts);
                    break;
                case var settled:
                    parts.Add(settled);
                    break;
            }
        }

        return parts.Count switch { 0 => Never.Instance, 1 => parts[0], _ => new AnyOf([.. parts]) };
    }
}
