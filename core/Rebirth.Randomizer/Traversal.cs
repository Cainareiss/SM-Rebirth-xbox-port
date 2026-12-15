namespace Game.Randomizer;

/// <summary>
/// Where the player can get to in a world, holding what they hold, and from where of it they can come back, as Map Rando's
/// randomizer finds it (<c>Traverser</c> of its <c>traverse.rs</c>). The world is walked twice: onwards from where play begins,
/// each place with what the player has left as they come there, and backwards to it, each place with what they must have left
/// there to get back (<see cref="Supplies"/>). A room's obstacles cleared are its own and are forgotten as it is left.
/// <para>
/// What a player gets is theirs only where the two meet (its "bireachable" places and flags): an item's place counts as
/// reached, a flag of the world as raised and a door as opened for good, only where what is left coming there is enough for a
/// way back. What ends the game needs no way back. Anything else the player can come to lies where they would be trapped (#4954).
/// </para>
/// </summary>
public static class Traversal
{
    /// <summary>
    /// What a player holding <paramref name="holdings"/> reaches in <paramref name="world"/>, judged by <paramref name="settings"/>,
    /// raising every flag they can.
    /// </summary>
    /// <param name="world">The world.</param>
    /// <param name="holdings">What the player holds.</param>
    /// <param name="settings">The randomizer's settings.</param>
    /// <param name="from">What a player of the same world holding no more than this one does reached; null to begin anew.</param>
    public static Reached Of(LogicWorld world, Holdings holdings, RandomizerSettings settings, Reached? from = null) =>
        Onward(world, holdings, settings, Pass(world, holdings, settings, from));

    /// <summary>What the player of <paramref name="from"/> reaches in all, going on with the flags they raised until they raise no more.</summary>
    public static Reached Onward(LogicWorld world, Holdings holdings, RandomizerSettings settings, Reached from)
    {
        ArgumentNullException.ThrowIfNull(from);
        Reached reached = from;
        while (reached.Raises)
            reached = Pass(world, holdings, settings, reached);
        return reached;
    }

    /// <summary>
    /// What a player holding <paramref name="holdings"/> reaches in one pass through <paramref name="world"/>, the flags raised
    /// and doors opened by the player of <paramref name="from"/> held as they are: every place those let them come to, with the
    /// flags they find and can come back from raised only for the next pass.
    /// </summary>
    public static Reached Pass(LogicWorld world, Holdings holdings, RandomizerSettings settings, Reached? from)
    {
        ArgumentNullException.ThrowIfNull(world);
        ArgumentNullException.ThrowIfNull(holdings);
        ArgumentNullException.ThrowIfNull(settings);
        WorldGraph laid = world.GraphFor(settings.Skill);
        LogicGraph graph = laid.Graph;
        Limits most = holdings.Limits(settings.Skill);
        IReadOnlySet<string> flags = from?.Flags ?? new HashSet<string>(), opened = from?.Opened ?? new HashSet<string>();
        var here = new Situation(holdings, most, flags, opened, settings.Skill, null, world, Backwards: false);
        Ways[] onward = Walk(laid, here, from?.Onward), back = Walk(laid, here with { Backwards = true }, from?.Back);

        var kept = new HashSet<string>(StringComparer.Ordinal);
        var trapped = new HashSet<string>(StringComparer.Ordinal);
        var raised = new HashSet<string>(flags, StringComparer.Ordinal);
        var open = new HashSet<string>(opened, StringComparer.Ordinal);
        var found = new HashSet<string>(flags, StringComparer.Ordinal);
        var rooms = new HashSet<int>();
        var left = new HashSet<ExitRef>();
        for (int place = 0; place < onward.Length; place++)
        {
            if (onward[place].Count == 0)
                continue;
            _ = rooms.Add(graph.RoomOf(place));
            int door = graph.DoorOpenedAt(place);
            if (door >= 0)
                _ = left.Add(graph.Doors[door]);
            (IReadOnlyList<string> items, IReadOnlyList<string> raises) = (graph.ItemsAt(place), graph.FlagsAt(place));
            found.UnionWith(raises);
            if ((items.Count == 0 && door < 0 && raises.All(raised.Contains)) || !Meet(onward[place], back[place], most))
            {
                trapped.UnionWith(items);
                continue;
            }

            kept.UnionWith(items);
            raised.UnionWith(raises);
            if (door >= 0 && laid.Remembered[door] is { } remembered)
                _ = open.Add(remembered);
        }

        trapped.ExceptWith(kept);
        Supplies end = Supplies.Full(false);
        return new Reached(onward, back)
        {
            Places = kept, Trapped = trapped, Flags = raised, Opened = open, Raises = raised.Count > flags.Count || open.Count > opened.Count,
            Rooms = rooms, Left = left, Finishes = world.Logic.Goal.Pay(ref end, here with { Flags = found }),
        };
    }

    /// <summary>Whether any way to a place leaves enough for any way on from it.</summary>
    private static bool Meet(in Ways there, in Ways on, in Limits most)
    {
        for (int one = 0; one < there.Count; one++)
        {
            for (int other = 0; other < on.Count; other++)
            {
                if (Supplies.Meet(there[one], on[other], most))
                    return true;
            }
        }

        return false;
    }

    /// <summary>Walks everywhere there is a way to from where play begins, or going backwards from everywhere there is a way from to it; the best ways to each place.</summary>
    private static Ways[] Walk(WorldGraph laid, Situation here, Ways[]? from)
    {
        LogicGraph graph = laid.Graph;
        (Limits most, bool backwards) = (here.Most, here.Backwards);
        var ways = new Ways[graph.Count];
        if (from is null)
        {
            _ = ways[graph.Start].Add(Supplies.Full(backwards), most, backwards);
        }
        else
        {
            for (int place = 0; place < ways.Length; place++)
                ways[place] = from[place].For(most, backwards);
        }

        // Each place come to anew, or better than before, is gone on from again, in the order of their numbers.
        bool[] now = new bool[ways.Length], next = new bool[ways.Length];
        for (int place = 0; place < ways.Length; place++)
            now[place] = ways[place].Count > 0;
        for (bool any = true; any;)
        {
            any = false;
            for (int place = 0; place < ways.Length; place++)
            {
                if (!now[place])
                    continue;
                now[place] = false;
                Ways at = ways[place];
                Situation inRoom = here with { Room = laid.RoomAt(place) };
                foreach (LogicGraph.Path path in backwards ? graph.Back[place] : graph.Onward[place])
                    Come(path.To, Along(path, at, inRoom));
                if (backwards)
                {
                    foreach (int door in laid.Into(place))
                    {
                        foreach (int opened in graph.OpenedPlaces(door))
                            Come(opened, Discharged(at, most, true));
                    }
                }
                else if (graph.DoorOpenedAt(place) is >= 0 and int door && laid.Through(door) is >= 0 and int beyond)
                {
                    Come(beyond, at);
                }
            }

            (now, next) = (next, now);

            void Come(int to, in Ways by)
            {
                bool better = false;
                for (int way = 0; way < by.Count; way++)
                    better |= ways[to].Add(by[way], most, backwards);
                if (better)
                    next[to] = any = true;
            }
        }

        return ways;
    }

    /// <summary>The ways of <paramref name="ways"/> gone on along <paramref name="path"/>, a shinecharge held only where it says one may be.</summary>
    private static Ways Along(in LogicGraph.Path path, in Ways ways, in Situation here)
    {
        bool before = here.Backwards ? path.ChargedAtEnd : path.ChargedAtStart, after = here.Backwards ? path.ChargedAtStart : path.ChargedAtEnd;
        Ways along = path.Requires.Through(before ? ways : Discharged(ways, here.Most, here.Backwards), here);
        return after ? along : Discharged(along, here.Most, here.Backwards);
    }

    /// <summary>The ways of <paramref name="ways"/> with no shinecharge held: going onwards it is lost, going backwards there is no way where one was needed.</summary>
    private static Ways Discharged(in Ways ways, in Limits most, bool backwards)
    {
        bool charged = false;
        for (int at = 0; at < ways.Count; at++)
            charged |= ways[at].Charge != 0;
        if (!charged)
            return ways;
        var discharged = new Ways();
        for (int at = 0; at < ways.Count; at++)
        {
            if (backwards && ways[at].Charge > 0)
                continue;
            _ = discharged.Add(ways[at] with { Charge = 0 }, most, backwards);
        }

        return discharged;
    }
}

/// <summary>What a traversal reached.</summary>
public sealed class Reached
{
    internal Reached(Ways[] onward, Ways[] back) => (Onward, Back) = (onward, back);

    /// <summary>The best ways to each place of the world, and from each back to where play begins.</summary>
    internal Ways[] Onward { get; }

    /// <inheritdoc cref="Onward"/>
    internal Ways[] Back { get; }

    /// <summary>The places of the items the player can take and come back with, by the names they are remembered by.</summary>
    public required IReadOnlySet<string> Places { get; init; }

    /// <summary>The places of the items the player can take but not come back with.</summary>
    public required IReadOnlySet<string> Trapped { get; init; }

    /// <summary>The flags of the world raised where the player can come back from.</summary>
    public required IReadOnlySet<string> Flags { get; init; }

    /// <summary>The doors opened for good where the player can come back from, by what their opening is remembered by.</summary>
    public required IReadOnlySet<string> Opened { get; init; }

    /// <summary>Whether any flag was raised or door opened by the last pass, so that another may go further.</summary>
    public required bool Raises { get; init; }

    /// <summary>The rooms reached, by their place in the logic, whether there is a way back or not.</summary>
    public required IReadOnlySet<int> Rooms { get; init; }

    /// <summary>The exits the player can leave by: reached, with their locks opened.</summary>
    public required IReadOnlySet<ExitRef> Left { get; init; }

    /// <summary>Whether what finishes the game was reached, with a way back or without.</summary>
    public required bool Finishes { get; init; }
}
