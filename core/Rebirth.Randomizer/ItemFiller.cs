namespace Game.Randomizer;

/// <summary>
/// Places the world's items at its item places so that the game can be finished, as Map Rando's randomizer places its own
/// (<c>randomize</c> and what it calls, of its <c>randomize.rs</c>, with its default settings' Neutral placement). It goes
/// step by step. At each, every place the player has come to fills: first with the items chosen to open more of the world,
/// taken in an order drawn for the world (<see cref="ItemPlacement"/>), where the player can take them and come back, and then
/// with items to fill the rest, a place reached one way only among them. The last of those chosen to open more is changed
/// for the next in the order until a place is opened that was not come to before. The items are the world's own, as its
/// scenes lay them, moved about.
/// </summary>
public sealed class ItemFiller
{
    /// <summary>With fewer items left than would fill the places at hand and so many more, every one not placed before is placed at once (KEY_ITEM_FINISH_THRESHOLD).</summary>
    private const int Finishing = 20;

    /// <summary>With so many places come to with no way back from them, a choice of items is not taken (one_way_reachable_limit).</summary>
    private const int MostTrapped = 20;

    /// <summary>The flag of the boss whose ship a map may lock away, who must be beaten with the rest.</summary>
    private const string PhantoonBeaten = "f_DefeatedPhantoon";

    private readonly LogicWorld _world;
    private readonly RandomizerSettings _settings;
    private readonly ItemPlacement _placement;
    private readonly Func<string, ItemGrant> _typeOf;
    private readonly Random _random;

    /// <summary>How many of each item the world has.</summary>
    private readonly Dictionary<string, int> _all;

    /// <summary>The order the items are chosen in.</summary>
    private readonly List<string> _order;

    private ItemFiller(LogicWorld world, IEnumerable<string> items, Func<string, ItemGrant> typeOf, RandomizerSettings settings, Random random)
    {
        (_world, _typeOf, _settings, _placement, _random) = (world, typeOf, settings, settings.Placement, random);
        _all = items.GroupBy(item => item, StringComparer.Ordinal).OrderBy(kind => kind.Key, StringComparer.Ordinal).ToDictionary(kind => kind.Key, kind => kind.Count(), StringComparer.Ordinal);
        _order = Order();
    }

    /// <summary>
    /// Where each item lies, by the name its place is remembered by, the items of <paramref name="authored"/> placed
    /// about <paramref name="world"/>; null when no choice of items opened more of the world, when the game cannot be finished
    /// with every kind of item found and Phantoon beaten, or when the budget ran out first.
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
        List<string> places = [.. world.Logic.ItemPlaces.Order(StringComparer.Ordinal)];
        return new ItemFiller(world, places.Select(place => authored[place]), typeOf, settings, random).Fill(places, budget);
    }

    private Dictionary<string, string>? Fill(List<string> places, Budget budget)
    {
        var placed = new Dictionary<string, string>(StringComparer.Ordinal);
        var taken = new HashSet<string>(StringComparer.Ordinal);
        var left = new Dictionary<string, int>(_all, StringComparer.Ordinal);
        var found = new HashSet<string>(StringComparer.Ordinal);
        Holdings held = Holdings.Starting(_settings);
        Reached reached = Traversal.Pass(_world, held, _settings, new HashSet<string>());
        if (reached.Places.Count == 0)
            return null;
        while (true)
        {
            if (budget.IsSpent)
                return null;
            if (_random.Next(2) == 1)
                Trade(_order, _placement.Traded);

            // What the flags raised open is come to before any more is placed.
            (int places, int flags) before = (reached.Places.Count, reached.Flags.Count);
            reached = Traversal.Onward(_world, held, _settings, reached);
            string[] uncovered = [.. placed.Keys.Where(place => !taken.Contains(place) && reached.Places.Contains(place)).Order(StringComparer.Ordinal)];
            string[] open = Drawn(reached.Places.Where(place => !placed.ContainsKey(place)));
            string[] trapped = Drawn(reached.Trapped.Where(place => !placed.ContainsKey(place)));
            if (Choose(left, held, found, reached, [.. uncovered.Select(place => placed[place])], open.Length, trapped.Length) is not { } chosen)
                return null;
            (left, held, reached) = (chosen.Left, chosen.Held, chosen.Reached);
            foreach ((string place, string item) in open.Concat(trapped).Zip(chosen.Items))
                placed.Add(place, item);
            taken.UnionWith(uncovered);
            taken.UnionWith(open);
            found.UnionWith(uncovered.Concat(open).Select(place => placed[place]));
            if (reached.Places.Count > before.places || reached.Flags.Count > before.flags)
                continue;

            if (!reached.Finishes || !found.SetEquals(_all.Keys) || !reached.Flags.Contains(PhantoonBeaten))
                return null;
            string[] rest = [.. _all.Keys.SelectMany(kind => Enumerable.Repeat(kind, left[kind]))];
            _random.Shuffle(rest);
            foreach ((string place, string item) in places.Where(place => !placed.ContainsKey(place)).ToList().Zip(rest))
                placed.Add(place, item);
            return placed;
        }
    }

    /// <summary>What a step placed, in the order of the places it fills, and how the world stands with it.</summary>
    private sealed record Choice(IReadOnlyList<string> Items, Dictionary<string, int> Left, Holdings Held, Reached Reached);

    /// <summary>
    /// Chooses the items of a step for <paramref name="open"/> places there is a way back from and <paramref name="trapped"/>
    /// there is none from; null where no choice opens more (multi_attempt_select_items).
    /// </summary>
    private Choice? Choose(Dictionary<string, int> left, Holdings held, HashSet<string> found, Reached reached, IReadOnlyList<string> uncovered, int open, int trapped)
    {
        int keys = KeysToPlace(left, open, trapped);
        List<string> fillers = Fillers(left, found, open - keys, open + trapped - keys);
        var after = new Dictionary<string, int>(left, StringComparer.Ordinal);
        foreach (string item in fillers)
            after[item]--;

        for (int attempt = 0; KeyItems(after, keys, attempt) is { } chosen; attempt++)
        {
            string[] items = [.. chosen, .. fillers];
            var now = new Dictionary<string, int>(after, StringComparer.Ordinal);
            foreach (string item in chosen)
                now[item]--;
            Holdings holding = held.With(uncovered.Concat(items.Take(open)).Select(_typeOf));
            Reached then = Traversal.Pass(_world, holding, _settings, reached.Flags);
            bool opens = _all.Keys.All(kind => now[kind] < _all[kind])
                || then.Places.Any(place => !reached.Places.Contains(place) && !reached.Trapped.Contains(place));
            if (then.Trapped.Count < MostTrapped && opens)
                return new Choice(items, now, holding, then);
        }

        return null;
    }

    /// <summary>How many of the places at hand are given items chosen to open more (determine_item_split).</summary>
    private int KeysToPlace(Dictionary<string, int> left, int open, int trapped)
    {
        int unplaced = _order.Count(kind => left[kind] == _all[kind]), items = left.Values.Sum();
        int keys = items == 0 ? 0 : Math.Max(1, (int)Math.Round(_placement.Rate * unplaced / items * open, MidpointRounding.AwayFromZero));
        if (items < open + trapped + Finishing)
            keys = unplaced;
        return Math.Min(keys, Math.Min(open, unplaced));
    }

    /// <summary>
    /// The items that fill <paramref name="count"/> places, <paramref name="open"/> of them with a way back (select_filler_items):
    /// one of each early filler not found yet, the fillers mixed, and then, with none of those left, whatever comes next in the order.
    /// </summary>
    private List<string> Fillers(Dictionary<string, int> left, HashSet<string> found, int open, int count)
    {
        var first = new List<string>();
        var mixed = new List<string>(Enumerable.Repeat(_placement.Last, left[_placement.Last]));
        var tanks = new List<string>();
        var rest = new List<string>();
        foreach (string kind in _order.Where(kind => kind != _placement.Last && left[kind] > 0))
        {
            bool early = _placement.EarlyFillers.Contains(kind);
            int more = left[kind];
            if (early && !found.Contains(kind) && first.Count < open)
            {
                first.Add(kind);
                more--;
            }

            List<string> among = early || _placement.Fillers.Contains(kind) ? mixed : _typeOf(kind).GrantsEquipment.Length == 0 ? tanks : rest;
            among.AddRange(Enumerable.Repeat(kind, more));
        }

        string[] drawn = [.. mixed];
        _random.Shuffle(drawn);
        List<string> all = [.. first, .. drawn, .. tanks, .. rest];
        PutInOrder(all);
        return all[..count];
    }

    /// <summary>
    /// The <paramref name="count"/> items chosen to open more, at the <paramref name="attempt"/>th try: those not placed before
    /// in their order, then those that were, the last of them changed at each try; null once there is no other (select_key_items).
    /// </summary>
    private List<string>? KeyItems(Dictionary<string, int> left, int count, int attempt)
    {
        if (count == 0)
            return attempt == 0 ? [] : null;
        List<string> kinds = [.. _order.Where(kind => left[kind] > 0)];
        List<string> all =
        [
            .. kinds.Where(kind => left[kind] == _all[kind]), .. kinds.Where(kind => left[kind] < _all[kind]),
            .. kinds.SelectMany(kind => Enumerable.Repeat(kind, left[kind] - 1)),
        ];
        int last = count - 1 + attempt;
        return attempt > 0 && last >= kinds.Count ? null : [.. all[..(count - 1)], all[last]];
    }

    /// <summary>
    /// The order the world's items are chosen in, drawn anew (get_item_precedence, of Moderate strength): each early one the
    /// sooner of two draws, each late one the later, and <see cref="ItemPlacement.Last"/> after all.
    /// </summary>
    private List<string> Order()
    {
        string[] drawn =
        [
            .. _all.Keys.Where(kind => kind != _placement.Last)
                .SelectMany(kind => Enumerable.Repeat(kind, _placement.Early.Contains(kind) || _placement.Late.Contains(kind) ? 2 : 1)),
        ];
        _random.Shuffle(drawn);
        List<string> order = [.. drawn.Where((kind, at) => !(_placement.Early.Contains(kind) && Array.IndexOf(drawn, kind) < at) && !(_placement.Late.Contains(kind) && Array.LastIndexOf(drawn, kind) > at)), _placement.Last];
        PutInOrder(order);
        return order;
    }

    /// <summary>Has the first of <see cref="ItemPlacement.InOrder"/> stand where the second does, where that stands sooner.</summary>
    private void PutInOrder(List<string> items)
    {
        (int first, int second) = (items.IndexOf(_placement.InOrder[0]), items.IndexOf(_placement.InOrder[1]));
        if (first >= 0 && second >= 0 && second < first)
            Trade(items, _placement.InOrder);
    }

    /// <summary>Has the two items of <paramref name="pair"/> change places in <paramref name="items"/>.</summary>
    private static void Trade(List<string> items, List<string> pair)
    {
        (int one, int other) = (items.IndexOf(pair[0]), items.IndexOf(pair[1]));
        if (one >= 0 && other >= 0)
            (items[one], items[other]) = (items[other], items[one]);
    }

    private string[] Drawn(IEnumerable<string> places)
    {
        string[] drawn = [.. places.Order(StringComparer.Ordinal)];
        _random.Shuffle(drawn);
        return drawn;
    }
}
