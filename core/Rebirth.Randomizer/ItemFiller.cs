
namespace Game.Randomizer;

/// <summary>
/// Places the world's items at its item places so that the game can be finished, filling forward as VARIA's filler
/// does: from where play begins, each item goes to a place reachable holding the items already placed, so the order they
/// were placed in is an order a player can take them in. A place counts as open only where the player can come back from
/// it with what lies there (<see cref="Reached.Places"/>). While few places are open, the item placed is one that opens
/// more, so the fill seldom shuts itself in; one that does gives no world, and the randomizer tries again.
/// The items are the world's own, as its scenes lay them, moved about. A place the player cannot come back from is
/// never given a piece of equipment while that is so, as Map Rando gives a place reached one way only filler (#4954): it
/// is given an amount's item as it is first reached, which is the player's once there is a way back; and so is a place no
/// player comes back from, or reaches at all, even holding everything.
/// </summary>
public static class ItemFiller
{
    /// <summary>How few open places make the fill place an item that opens more.</summary>
    private const int Scarce = 2;

    /// <summary>
    /// Where each item lies, by the name its place is remembered by, the items of <paramref name="authored"/> placed
    /// about <paramref name="world"/>; null when the fill shut itself in, when more of
    /// the places lie where no player takes and comes back than there are items that are no equipment to put there (a world of MAP may
    /// leave most of its rooms out of reach), or when the budget ran out first.
    /// </summary>
    public static Dictionary<string, string>? Fill(
        LogicWorld world, IReadOnlyDictionary<string, string> authored, Func<string, ItemGrant> typeOf,
        RandomizerSettings settings, Random random, Budget budget)
    {
        ArgumentNullException.ThrowIfNull(world);
        ArgumentNullException.ThrowIfNull(authored);
        ArgumentNullException.ThrowIfNull(typeOf);
        ArgumentNullException.ThrowIfNull(settings);
        ArgumentNullException.ThrowIfNull(random);
        ArgumentNullException.ThrowIfNull(budget);
        var placed = new Dictionary<string, string>(StringComparer.Ordinal);
        List<string> places = [.. world.Logic.ItemPlaces.Order(StringComparer.Ordinal)];
        List<string> pool = [.. places.Select(place => authored[place]).OrderBy(_ => random.Next())];
        Holdings starting = Holdings.Starting(settings.Starting);

        IReadOnlySet<string> everywhere = Traversal.Of(world, starting.With(pool.Select(typeOf)), settings).Places;
        foreach (string place in places.Where(place => !everywhere.Contains(place)))
        {
            if (!PlaceAmount(place))
                return null;
        }

        // What the player has taken and come back with, and the places of what lies where there has been no way back from yet.
        var held = new List<string>();
        var buried = new HashSet<string>(StringComparer.Ordinal);
        IReadOnlySet<string>? raised = null;
        while (pool.Count > 0)
        {
            if (budget.IsSpent)
                return null;
            Reached reached = Taking(held);
            raised = reached.Flags;
            held.AddRange(buried.Where(reached.Places.Contains).Select(place => placed[place]));
            buried.ExceptWith(reached.Places);

            // What lies where there is no way back yet is an amount's, where one is left, and no one's until there is one.
            foreach (string place in reached.Trapped.Where(place => !placed.ContainsKey(place)).Order(StringComparer.Ordinal).ToList())
            {
                if (PlaceAmount(place))
                    buried.Add(place);
            }

            if (pool.Count == 0)
                break;
            List<string> open = Open(reached);
            if (open.Count == 0)
                return null;
            string item;
            if (open.Count <= Scarce && pool.Count > 1)
            {
                string? opener = pool.Distinct(StringComparer.Ordinal).OrderBy(_ => random.Next())
                    .FirstOrDefault(kind => Open(Taking([.. held, kind])).Count > 1);
                if (opener is null)
                    return null;
                item = opener;
            }
            else
            {
                item = pool[random.Next(pool.Count)];
            }

            placed.Add(open[random.Next(open.Count)], item);
            held.Add(item);
            pool.Remove(item);
        }

        return placed;

        // What the player reaches who holds those items, and takes what lies buried as they come to a way back from it.
        Reached Taking(IReadOnlyCollection<string> items)
        {
            int dug = 0;
            Reached reached = Traversal.Of(world, starting.With(items.Select(typeOf)), settings, raised);
            while (buried.Where(reached.Places.Contains).Select(place => placed[place]).ToList() is { } more && more.Count > dug)
            {
                dug = more.Count;
                reached = Traversal.Of(world, starting.With(items.Concat(more).Select(typeOf)), settings, reached.Flags);
            }

            return reached;
        }

        // The places the player comes back from that hold nothing yet.
        List<string> Open(Reached reached) => [.. reached.Places.Where(place => !placed.ContainsKey(place)).Order(StringComparer.Ordinal)];

        // Gives a place an amount's item, where one is left.
        bool PlaceAmount(string place)
        {
            string? amount = pool.FirstOrDefault(item => typeOf(item).GrantsEquipment.Length == 0);
            if (amount is null)
                return false;
            placed.Add(place, amount);
            pool.Remove(amount);
            return true;
        }
    }
}
