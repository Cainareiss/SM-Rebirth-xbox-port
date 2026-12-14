using Engine.World;
using Engine.World.Objects;

namespace Game.Randomizer;

/// <summary>
/// Places the world's items at its item places so that the game can be finished, filling forward as VARIA's filler
/// does: from where play begins, each item goes to a place reachable holding the items already placed, so the order they
/// were placed in is an order a player can take them in. While few places are open, the item placed is one that opens
/// more, so the fill seldom shuts itself in; one that does gives no world, and the randomizer tries again.
/// The items are the world's own, as its scenes lay them, moved about; a place no player reaches even holding everything
/// is given an amount's item, never a piece of equipment.
/// </summary>
public static class ItemFiller
{
    /// <summary>How few open places make the fill place an item that opens more.</summary>
    private const int Scarce = 2;

    /// <summary>
    /// Where each item lies, by the name its place is remembered by, the items of <paramref name="authored"/> placed
    /// about the world whose exits lead as <paramref name="leadsTo"/> says; null when the fill shut itself in, or the
    /// budget ran out first.
    /// </summary>
    public static Dictionary<string, string>? Fill(
        Logic logic, Func<ExitRef, ExitRef?> leadsTo, IReadOnlyDictionary<string, string> authored, Func<string, ItemType> typeOf,
        RandomizerSettings settings, Random random, Budget budget)
    {
        ArgumentNullException.ThrowIfNull(logic);
        ArgumentNullException.ThrowIfNull(leadsTo);
        ArgumentNullException.ThrowIfNull(authored);
        ArgumentNullException.ThrowIfNull(typeOf);
        ArgumentNullException.ThrowIfNull(settings);
        ArgumentNullException.ThrowIfNull(random);
        ArgumentNullException.ThrowIfNull(budget);
        var placed = new Dictionary<string, string>(StringComparer.Ordinal);
        List<string> places = [.. logic.ItemPlaces.Order(StringComparer.Ordinal)];
        List<string> pool = [.. places.Select(place => authored[place]).OrderBy(_ => random.Next())];
        Holdings starting = Holdings.Starting(settings.Starting);

        IReadOnlySet<string> everywhere = Traversal.Of(logic, leadsTo, starting.With(pool.Select(typeOf)), settings).Places;
        foreach (string place in places.Where(place => !everywhere.Contains(place)))
        {
            string amount = pool.FirstOrDefault(item => typeOf(item).GrantsEquipment.Length == 0)
                ?? throw new InvalidOperationException("Every item of the world is a piece of equipment: none can go where no player reaches.");
            placed.Add(place, amount);
            pool.Remove(amount);
        }

        var held = new List<string>();
        while (pool.Count > 0)
        {
            if (budget.IsSpent)
                return null;
            List<string> open = Open(logic, leadsTo, starting.With(held.Select(typeOf)), settings, placed);
            if (open.Count == 0)
                return null;
            string item;
            if (open.Count <= Scarce && pool.Count > 1)
            {
                string? opener = pool.Distinct(StringComparer.Ordinal).OrderBy(_ => random.Next())
                    .FirstOrDefault(kind => Open(logic, leadsTo, starting.With(held.Append(kind).Select(typeOf)), settings, placed).Count > 1);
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
    }

    /// <summary>The places a player holding <paramref name="holdings"/> reaches that hold nothing yet.</summary>
    private static List<string> Open(Logic logic, Func<ExitRef, ExitRef?> leadsTo, Holdings holdings, RandomizerSettings settings, Dictionary<string, string> placed) =>
        [.. Traversal.Of(logic, leadsTo, holdings, settings).Places.Where(place => !placed.ContainsKey(place)).Order(StringComparer.Ordinal)];
}
