using Engine.World;
using Engine.World.Objects;

namespace Game.Randomizer;

/// <summary>
/// Makes a randomized world for a new game, once, as it is begun: the rooms laid out on a map drawn from the pool
/// (<see cref="MapPool"/>), the doors between areas shuffled and the items placed as the features chosen say, proven
/// finishable by the logic. As VARIA does, it tries again with a map drawn or the doors shuffled anew while a world
/// will not do, up to the settings' attempts; with the rooms and doors as authored it has one layout, and places the
/// items again while a fill will not do; and it stops at the settings' processor time whatever it is doing. It has its
/// own random numbers and touches nothing of play.
/// </summary>
public static class WorldRandomizer
{
    /// <summary>
    /// The world <paramref name="chosen"/> makes of <paramref name="index"/>'s, judged by <paramref name="logic"/> and
    /// <paramref name="settings"/>, its random numbers from <paramref name="seed"/>; a failure when none could be made.
    /// </summary>
    /// <param name="maps">The maps MAP draws from; none where MAP is not chosen.</param>
    /// <param name="escape">The escape's timings a world of MAP is timed by.</param>
    public static Generation Generate(
        Features chosen, RandomizerSettings settings, Logic logic, WorldIndex index, IReadOnlyList<PoolMap> maps, EscapeTimes escape,
        Func<string, ItemType> typeOf, int seed)
    {
        ArgumentNullException.ThrowIfNull(chosen);
        ArgumentNullException.ThrowIfNull(settings);
        ArgumentNullException.ThrowIfNull(logic);
        ArgumentNullException.ThrowIfNull(index);
        ArgumentNullException.ThrowIfNull(maps);
        ArgumentNullException.ThrowIfNull(escape);
        ArgumentNullException.ThrowIfNull(typeOf);
        if (chosen.Rooms == RoomRandomizing.Map && maps.Count == 0)
            throw new ArgumentException("MAP is chosen with no maps to draw from.", nameof(maps));
        var random = new Random(seed);
        var budget = new Budget(settings.Seconds);
        Holdings everything = Holdings.Starting(settings.Starting).With(index.ItemTypes.Values.Select(typeOf));
        IReadOnlySet<string> reachedAuthored = Traversal.Of(logic, Lookup(index.Authored.Leads), everything, settings).Places;
        bool laidAnew = chosen.Rooms != RoomRandomizing.None;
        int attempts = laidAnew ? settings.Attempts : 1;
        for (int attempt = 0; attempt < attempts; attempt++)
        {
            if (budget.IsSpent)
                return Generation.Failed;
            PoolMap? map = chosen.Rooms == RoomRandomizing.Map ? maps[random.Next(maps.Count)] : null;
            IReadOnlyDictionary<ExitRef, ExitRef?> world = map?.LeadsIn(index) ?? index.Authored.Leads;
            IReadOnlyDictionary<string, RoomPlace> places = map?.PlacesOf() ?? index.Authored.Places;
            IReadOnlyDictionary<ExitRef, ExitRef?> leads = chosen.Rooms == RoomRandomizing.Areas
                ? AreaShuffle.Leads(logic, index, world, room => places[room].Area, settings, everything, random)
                : world;
            Func<ExitRef, ExitRef?> leadsTo = Lookup(leads);

            // The world laid anew must be finishable holding everything; with the doors between areas shuffled on the
            // authored map, every place a player holding everything reaches in the authored world must be reached in it too.
            // A world of MAP is held to what Map Rando holds its own to, and may have rooms no player comes to.
            if (laidAnew)
            {
                Reached reached = Traversal.Of(logic, leadsTo, everything, settings);
                if (!reached.Finishes || (chosen.Rooms != RoomRandomizing.Map && !reachedAuthored.IsSubsetOf(reached.Places)))
                    continue;
            }

            // A world of MAP is given the time of its own escape, as Map Rando gives it; one whose ship Mother Brain's room
            // does not lead to will not do.
            int? escapeTime = null;
            if (chosen.Rooms == RoomRandomizing.Map && (escapeTime = escape.Hundredths(leadsTo, settings)) is null)
                continue;

            IReadOnlyDictionary<string, string>? items = index.ItemTypes;
            if (chosen.Items)
            {
                // A world laid out anew gets one fill and the next attempt lays one out anew; the authored one is filled again.
                do
                    items = ItemFiller.Fill(logic, leadsTo, index.ItemTypes, typeOf, settings, random, budget);
                while (items is null && !laidAnew && !budget.IsSpent);
            }

            if (items is null)
                continue;
            Dictionary<string, string> laid = new(index.ItemTypes, StringComparer.Ordinal);
            foreach ((string place, string type) in items)
                laid[place] = type;
            if (Solver.Rounds(logic, leadsTo, laid, typeOf, settings) is not { } rounds)
                continue;
            // A world of MAP lies on one map, and is shown as one (#4928).
            IReadOnlyDictionary<string, Godot.Vector2I> joinedAt = chosen.Rooms == RoomRandomizing.Map
                ? JoinedMap.Offsets(index, leads, places)
                : new Dictionary<string, Godot.Vector2I>();
            return new Generation(index.Laid(leads, laid, places, joinedAt), rounds, escapeTime);
        }

        return Generation.Failed;
    }

    private static Func<ExitRef, ExitRef?> Lookup(IReadOnlyDictionary<ExitRef, ExitRef?> leads) =>
        exit => leads.TryGetValue(exit, out ExitRef? to) ? to : null;
}

/// <summary>The features of a randomized world, as the page of them chooses: none is no randomizing.</summary>
/// <param name="Items">Whether the items are placed anew.</param>
/// <param name="Rooms">How the rooms are laid out: as authored, on a map drawn from the pool, or with the doors between areas shuffled.</param>
public sealed record Features(bool Items, RoomRandomizing Rooms)
{
    /// <summary>Whether any is chosen.</summary>
    public bool Any => Items || Rooms != RoomRandomizing.None;
}

/// <summary>
/// How a randomized world lays out its rooms (#4930): one way or none, as ROOM RANDOMIZE chooses. MAP and AREAS are not
/// both had: AREAS shuffles the doors between areas, and on a map MAP drew those are the doors laid touching the room
/// they lead to, so the map would no longer show where they lead.
/// </summary>
public enum RoomRandomizing
{
    /// <summary>The rooms and their doors as authored.</summary>
    None,

    /// <summary>The rooms laid out on a map drawn from the pool (<see cref="MapPool"/>).</summary>
    Map,

    /// <summary>The authored rooms, the doors between their areas shuffled (<see cref="AreaShuffle"/>).</summary>
    Areas,
}

/// <summary>A world the randomizer made, with the items a player takes round by round to finish it; or none.</summary>
/// <param name="Layout">The world; null when none could be made.</param>
/// <param name="Rounds">The places of the items taken, round by round, in proving it finishable.</param>
/// <param name="EscapeTime">How long the escape of a world of MAP lasts, in hundredths of a second (<see cref="EscapeTimes"/>); null for any other.</param>
public sealed record Generation(WorldLayout? Layout, IReadOnlyList<IReadOnlyList<string>> Rounds, int? EscapeTime)
{
    /// <summary>No world could be made.</summary>
    public static Generation Failed { get; } = new(null, [], null);
}
