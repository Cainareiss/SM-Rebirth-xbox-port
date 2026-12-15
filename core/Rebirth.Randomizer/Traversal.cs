
namespace Game.Randomizer;

/// <summary>
/// Where the player can get to in a world, holding what they hold, and from where of it they can come back: every node
/// reached from where play begins, through the ways the logic gives and the doors as the world's exits join them. A
/// room's obstacles cleared are its own and are forgotten as it is left.
/// <para>
/// What a player gets is theirs only where they can bring it back to where play begins, as Map Rando's randomizer has it
/// (its "bireachable" places and flags): an item's place counts as reached, and a flag of the world as raised, only where
/// there is a way back from it, the flag and any other found on the way helping, as a boss's death opens the boss's doors.
/// What ends the game needs no way back. Anything else the player can come to lies where they would be trapped (#4954).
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
    /// <param name="raised">The flags raised already, by a player of the same world holding no more than this one does; none to raise them all anew.</param>
    public static Reached Of(LogicWorld world, Holdings holdings, RandomizerSettings settings, IReadOnlySet<string>? raised = null)
    {
        return Onward(world, holdings, settings, Pass(world, holdings, settings, raised ?? new HashSet<string>()));
    }

    /// <summary>What the player of <paramref name="from"/> reaches in all, going on with the flags they raised until they raise no more.</summary>
    public static Reached Onward(LogicWorld world, Holdings holdings, RandomizerSettings settings, Reached from)
    {
        ArgumentNullException.ThrowIfNull(from);
        Reached reached = from;
        while (reached.Raises)
            reached = Pass(world, holdings, settings, reached.Flags);
        return reached;
    }

    /// <summary>
    /// What a player holding <paramref name="holdings"/> reaches in one pass through <paramref name="world"/>, the flags
    /// <paramref name="raised"/> held as they are: every place those let them come to, with the flags they find and can come
    /// back from raised only for the next pass.
    /// </summary>
    public static Reached Pass(LogicWorld world, Holdings holdings, RandomizerSettings settings, IReadOnlySet<string> raised)
    {
        ArgumentNullException.ThrowIfNull(world);
        ArgumentNullException.ThrowIfNull(holdings);
        ArgumentNullException.ThrowIfNull(settings);
        ArgumentNullException.ThrowIfNull(raised);
        Logic logic = world.Logic;
        var flags = new HashSet<string>(raised, StringComparer.Ordinal);
        var walk = new Walk(world, holdings, settings.Skill, flags);
        walk.From((logic.Start.Room, logic.Start.Node, 0));
        HashSet<Place> home = walk.ComingBackTo(logic.Start);
        var now = new HashSet<string>(flags, StringComparer.Ordinal);
        foreach ((Place at, IReadOnlyList<string> here) in walk.Found)
        {
            if (!here.All(now.Contains) && (home.Contains(at) || GoesOn(at, here, flags, on => on.Meets(home))))
                now.UnionWith(here);
        }

        var kept = new HashSet<string>(StringComparer.Ordinal);
        var trapped = new HashSet<string>(StringComparer.Ordinal);
        foreach ((Place at, string place) in walk.Items)
            (home.Contains(at) ? kept : trapped).Add(place);
        trapped.ExceptWith(kept);
        return new Reached(() => Ends(flags) || walk.Found.Any(each => GoesOn(each.At, each.Flags, flags, on => Ends(on.Flags))))
        {
            Places = kept, Trapped = trapped, Flags = now, Raises = now.Count > flags.Count, Rooms = walk.Rooms, Left = walk.Left,
        };

        bool Ends(HashSet<string> held) => logic.Goal.Holds(new Situation(holdings, held, settings.Skill, 0, null, world));

        // Whether a player who finds those flags there, and then any more on the way, comes to what is asked for. What they
        // can bring back to where they are they have all of; what they cannot, they go on from, each way by itself.
        bool GoesOn(Place start, IReadOnlyList<string> there, HashSet<string> held, Func<Walk, bool> arrives)
        {
            var tried = new HashSet<(Place At, string Flags)>();
            var waiting = new Queue<(Place At, HashSet<string> Flags)>([(start, [.. held, .. there])]);
            while (waiting.TryDequeue(out (Place At, HashSet<string> Flags) next))
            {
                Walk on;
                int before;
                do
                {
                    before = next.Flags.Count;
                    on = new Walk(world, holdings, settings.Skill, next.Flags);
                    on.From(next.At);
                    if (arrives(on))
                        return true;
                    HashSet<Place> back = on.ComingBackTo((next.At.Room, next.At.Node));
                    foreach ((Place at, IReadOnlyList<string> more) in on.Found.Where(each => back.Contains(each.At)).ToList())
                        next.Flags.UnionWith(more);
                }
                while (next.Flags.Count > before);

                foreach ((Place at, IReadOnlyList<string> more) in on.Found)
                {
                    HashSet<string> all = [.. next.Flags, .. more];
                    if (all.Count > next.Flags.Count && tried.Add((at, string.Join(',', all.Order(StringComparer.Ordinal)))))
                        waiting.Enqueue((at, all));
                }
            }

            return false;
        }
    }

    /// <summary>Where a player is: a room, a node of it and the room's obstacles cleared.</summary>
    private readonly record struct Place(int Room, int Node, int Obstacles)
    {
        public static implicit operator Place((int Room, int Node, int Obstacles) at) => new(at.Room, at.Node, at.Obstacles);
    }

    /// <summary>One walk through the world with the flags raised held as they are: every place it comes to, and how.</summary>
    private sealed class Walk(LogicWorld world, Holdings holdings, RandomizerSkill skill, HashSet<string> flags)
    {
        /// <summary>The flags raised as it goes.</summary>
        public HashSet<string> Flags => flags;

        /// <summary>The places come to, each with those it was come to from.</summary>
        private readonly Dictionary<Place, List<Place>> _cameFrom = [];

        /// <summary>Where flags are found, with the flags found there.</summary>
        public List<(Place At, IReadOnlyList<string> Flags)> Found { get; } = [];

        /// <summary>Where items are taken, each with its place's name.</summary>
        public List<(Place At, string Name)> Items { get; } = [];

        /// <summary>The rooms come to, by their place in the logic.</summary>
        public HashSet<int> Rooms { get; } = [];

        /// <summary>The exits left by.</summary>
        public HashSet<ExitRef> Left { get; } = [];

        /// <summary>Whether it came to any of <paramref name="places"/>.</summary>
        public bool Meets(HashSet<Place> places) => _cameFrom.Keys.Any(places.Contains);

        /// <summary>The places come to from which there is a way to the node <paramref name="node"/>, where play begins.</summary>
        public HashSet<Place> ComingBackTo((int Room, int Node) node)
        {
            var back = new HashSet<Place>(_cameFrom.Keys.Where(at => at.Room == node.Room && at.Node == node.Node));
            var waiting = new Queue<Place>(back);
            while (waiting.TryDequeue(out Place at))
            {
                foreach (Place from in _cameFrom[at])
                {
                    if (back.Add(from))
                        waiting.Enqueue(from);
                }
            }

            return back;
        }

        /// <summary>Walks everywhere there is a way to from <paramref name="start"/>.</summary>
        public void From(Place start)
        {
            var waiting = new Queue<Place>();
            _cameFrom.Add(start, []);
            waiting.Enqueue(start);
            while (waiting.TryDequeue(out Place at))
            {
                LogicRoom room = world.Logic.Rooms[at.Room];
                Rooms.Add(at.Room);
                var here = new Situation(holdings, flags, skill, at.Obstacles, room, world);
                // An item is taken only where its lock holds (#4931): one the game puts there only under a state of the world.
                if (room.Items.TryGetValue(at.Node, out string? place) && world.Opens(room, at.Node, here))
                    Items.Add((at, place));
                if (room.Yields.TryGetValue(at.Node, out IReadOnlyList<string>? yielded))
                    Found.Add((at, yielded));
                foreach (LogicLink link in room.From(at.Node))
                {
                    if (!link.Requires.Holds(here))
                        continue;
                    Place to = (at.Room, link.To, at.Obstacles | link.Clears);
                    if (link.Sets.Count > 0)
                        Found.Add((to, link.Sets));
                    Come(to, at);
                }

                if (room.Doors.TryGetValue(at.Node, out string? exit) && world.Opens(room, at.Node, here))
                {
                    var leaving = new ExitRef(room.Scene, exit);
                    Left.Add(leaving);
                    if (world.LeadsTo(leaving) is { } to && world.Logic.TryNodeOf(to, out (int Room, int Node) arrival))
                        Come((arrival.Room, world.Logic.Rooms[arrival.Room].Spawn.GetValueOrDefault(arrival.Node, arrival.Node), 0), at);
                }
            }

            void Come(Place to, Place from)
            {
                if (!_cameFrom.TryGetValue(to, out List<Place>? ways))
                {
                    _cameFrom.Add(to, ways = []);
                    waiting.Enqueue(to);
                }

                ways.Add(from);
            }
        }
    }
}

/// <summary>What a traversal reached.</summary>
/// <param name="finishes">Judges whether what finishes the game was reached, which takes walks of its own.</param>
public sealed class Reached(Func<bool> finishes)
{
    private readonly Lazy<bool> _finishes = new(finishes);

    /// <summary>The places of the items the player can take and come back with, by the names they are remembered by.</summary>
    public required IReadOnlySet<string> Places { get; init; }

    /// <summary>The places of the items the player can take but not come back with.</summary>
    public required IReadOnlySet<string> Trapped { get; init; }

    /// <summary>The flags of the world raised where the player can come back from.</summary>
    public required IReadOnlySet<string> Flags { get; init; }

    /// <summary>Whether any of those was raised by the last pass, so that another may go further.</summary>
    public required bool Raises { get; init; }

    /// <summary>The rooms reached, by their place in the logic, whether there is a way back or not.</summary>
    public required IReadOnlySet<int> Rooms { get; init; }

    /// <summary>The exits the player can leave by: reached, with their locks opened.</summary>
    public required IReadOnlySet<ExitRef> Left { get; init; }

    /// <summary>Whether what finishes the game was reached.</summary>
    public bool Finishes => _finishes.Value;
}
