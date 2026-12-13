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
    public static Generation Generate(
        Features chosen, RandomizerSettings settings, Logic logic, WorldIndex index, IReadOnlyList<PoolMap> maps, Func<string, ItemType> typeOf, int seed)
    {
        ArgumentNullException.ThrowIfNull(chosen);
        ArgumentNullException.ThrowIfNull(settings);
        ArgumentNullException.ThrowIfNull(logic);
        ArgumentNullException.ThrowIfNull(index);
        ArgumentNullException.ThrowIfNull(maps);
        ArgumentNullException.ThrowIfNull(typeOf);
        if (chosen.Map && maps.Count == 0)
            throw new ArgumentException("MAP is chosen with no maps to draw from.", nameof(maps));
        var random = new Random(seed);
        var budget = new Budget(settings.Seconds);
        Holdings everything = Holdings.Starting(settings.Starting).With(index.ItemTypes.Values.Select(typeOf));
        IReadOnlySet<string> reachedAuthored = Traversal.Of(logic, Lookup(index.Authored.Leads), everything, settings).Places;
        bool laidAnew = chosen.Areas || chosen.Map;
        int attempts = laidAnew ? settings.Attempts : 1;
        for (int attempt = 0; attempt < attempts; attempt++)
        {
            if (budget.IsSpent)
                return Generation.Failed;
            PoolMap? map = chosen.Map ? maps[random.Next(maps.Count)] : null;
            IReadOnlyDictionary<ExitRef, ExitRef?> world = map?.LeadsIn(index) ?? index.Authored.Leads;
            IReadOnlyDictionary<string, RoomPlace> places = map?.PlacesOf() ?? index.Authored.Places;
            IReadOnlyDictionary<ExitRef, ExitRef?> leads = chosen.Areas
                ? AreaShuffle.Leads(logic, index, world, room => places[room].Area, settings, everything, random)
                : world;
            Func<ExitRef, ExitRef?> leadsTo = Lookup(leads);

            // Every place a player holding everything reaches in the authored world must be reached in this one.
            if (laidAnew)
            {
                Reached reached = Traversal.Of(logic, leadsTo, everything, settings);
                if (!reached.Finishes || !reachedAuthored.IsSubsetOf(reached.Places))
                    continue;
            }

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
            return new Generation(index.Laid(leads, laid, places), rounds);
        }

        return Generation.Failed;
    }

    private static Func<ExitRef, ExitRef?> Lookup(IReadOnlyDictionary<ExitRef, ExitRef?> leads) =>
        exit => leads.TryGetValue(exit, out ExitRef? to) ? to : null;
}

/// <summary>The features of a randomized world, as the page of them chooses: all off is no randomizing.</summary>
/// <param name="Items">Whether the items are placed anew.</param>
/// <param name="Areas">Whether the doors between areas are shuffled.</param>
/// <param name="Map">Whether the rooms are laid out on a map drawn from the pool.</param>
public sealed record Features(bool Items, bool Areas, bool Map)
{
    /// <summary>Whether any is chosen.</summary>
    public bool Any => Items || Areas || Map;
}

/// <summary>A world the randomizer made, with the items a player takes round by round to finish it; or none.</summary>
/// <param name="Layout">The world; null when none could be made.</param>
/// <param name="Rounds">The places of the items taken, round by round, in proving it finishable.</param>
public sealed record Generation(WorldLayout? Layout, IReadOnlyList<IReadOnlyList<string>> Rounds)
{
    /// <summary>No world could be made.</summary>
    public static Generation Failed { get; } = new(null, []);
}
