using Engine.World;
using Engine.World.Objects;

namespace Game.Randomizer;

/// <summary>
/// Proves a world can be finished: from where play begins, holding nothing, the player takes every item they can reach,
/// and again with what those give, until what finishes the game is reached or nothing more can be.
/// </summary>
public static class Solver
{
    /// <summary>
    /// The items taken, round by round, in the world whose exits lead as <paramref name="leadsTo"/> says and whose items
    /// lie as <paramref name="items"/> says; null when the game cannot be finished.
    /// </summary>
    public static IReadOnlyList<IReadOnlyList<string>>? Rounds(
        Logic logic, Func<ExitRef, ExitRef?> leadsTo, IReadOnlyDictionary<string, string> items, Func<string, ItemType> typeOf,
        RandomizerSettings settings)
    {
        ArgumentNullException.ThrowIfNull(logic);
        ArgumentNullException.ThrowIfNull(leadsTo);
        ArgumentNullException.ThrowIfNull(items);
        ArgumentNullException.ThrowIfNull(typeOf);
        ArgumentNullException.ThrowIfNull(settings);
        Holdings holdings = Holdings.Starting(settings.Starting);
        var taken = new HashSet<string>(StringComparer.Ordinal);
        var rounds = new List<IReadOnlyList<string>>();
        while (true)
        {
            Reached reached = Traversal.Of(logic, leadsTo, holdings, settings);
            if (reached.Finishes)
                return rounds;
            List<string> round = [.. reached.Places.Where(place => !taken.Contains(place)).Order(StringComparer.Ordinal)];
            if (round.Count == 0)
                return null;
            taken.UnionWith(round);
            holdings = holdings.With(round.Select(place => typeOf(items[place])));
            rounds.Add(round);
        }
    }
}
