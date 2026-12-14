using Engine.World;

namespace Game.Randomizer;

/// <summary>
/// Where the player can get to in a world, holding what they hold: every node reached from where play begins, through
/// the ways the logic gives and the doors as the world's exits join them, the flags of the world reached on the way
/// and the places of the items reached. A room's obstacles cleared are its own and are forgotten as it is left.
/// </summary>
public static class Traversal
{
    /// <summary>
    /// What a player holding <paramref name="holdings"/> reaches in the world whose exits lead as
    /// <paramref name="leadsTo"/> says, judged by <paramref name="settings"/>.
    /// </summary>
    public static Reached Of(Logic logic, Func<ExitRef, ExitRef?> leadsTo, Holdings holdings, RandomizerSettings settings)
    {
        ArgumentNullException.ThrowIfNull(logic);
        ArgumentNullException.ThrowIfNull(leadsTo);
        ArgumentNullException.ThrowIfNull(holdings);
        ArgumentNullException.ThrowIfNull(settings);
        var flags = new HashSet<string>(StringComparer.Ordinal);
        while (true)
        {
            var places = new HashSet<string>(StringComparer.Ordinal);
            var rooms = new HashSet<int>();
            var left = new HashSet<ExitRef>();
            var found = new HashSet<string>(StringComparer.Ordinal);
            var seen = new HashSet<(int Room, int Node, int Obstacles)>();
            var waiting = new Queue<(int Room, int Node, int Obstacles)>();
            void Reach((int Room, int Node, int Obstacles) at)
            {
                if (seen.Add(at))
                    waiting.Enqueue(at);
            }

            Reach((logic.Start.Room, logic.Start.Node, 0));
            while (waiting.TryDequeue(out (int Room, int Node, int Obstacles) at))
            {
                LogicRoom room = logic.Rooms[at.Room];
                rooms.Add(at.Room);
                var here = new Situation(holdings, flags, settings, at.Obstacles);
                // An item is taken only where its lock holds (#4931): one the game puts there only under a state of the world.
                if (room.Items.TryGetValue(at.Node, out string? place)
                    && (!room.Locks.TryGetValue(at.Node, out Requirement? taking) || taking.Holds(here)))
                    places.Add(place);
                if (room.Yields.TryGetValue(at.Node, out IReadOnlyList<string>? yielded))
                    found.UnionWith(yielded);
                foreach (LogicLink link in room.From(at.Node))
                {
                    if (!link.Requires.Holds(here))
                        continue;
                    found.UnionWith(link.Sets);
                    Reach((at.Room, link.To, at.Obstacles | link.Clears));
                }

                if (room.Doors.TryGetValue(at.Node, out string? exit)
                    && (!room.Locks.TryGetValue(at.Node, out Requirement? locked) || locked.Holds(here)))
                {
                    var leaving = new ExitRef(room.Scene, exit);
                    left.Add(leaving);
                    if (leadsTo(leaving) is { } to && logic.TryNodeOf(to, out (int Room, int Node) arrival))
                    {
                        LogicRoom next = logic.Rooms[arrival.Room];
                        Reach((arrival.Room, next.Spawn.GetValueOrDefault(arrival.Node, arrival.Node), 0));
                    }
                }
            }

            found.ExceptWith(flags);
            if (found.Count == 0)
                return new Reached(places, flags, rooms, left, logic.Goal.Holds(new Situation(holdings, flags, settings, 0)));
            flags.UnionWith(found);
        }
    }
}

/// <summary>What a traversal reached.</summary>
/// <param name="Places">The places of the items reached, by the names they are remembered by.</param>
/// <param name="Flags">The flags of the world reached.</param>
/// <param name="Rooms">The rooms reached, by their place in the logic.</param>
/// <param name="Left">The exits the player can leave by: reached, with their locks opened.</param>
/// <param name="Finishes">Whether what finishes the game was reached.</param>
public sealed record Reached(IReadOnlySet<string> Places, IReadOnlySet<string> Flags, IReadOnlySet<int> Rooms, IReadOnlySet<ExitRef> Left, bool Finishes);
