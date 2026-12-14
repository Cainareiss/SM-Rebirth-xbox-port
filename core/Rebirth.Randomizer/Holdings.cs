namespace Game.Randomizer;

/// <summary>
/// What the player holds as the randomizer's logic judges it: the equipment owned and how much of each amount can be
/// carried, from what they begin with and the items they have taken. It never changes; taking an item makes another.
/// </summary>
public sealed class Holdings
{
    /// <summary>The amounts whose capacities are the player's energy and the reserves' (the game's <c>Data.Amounts</c>).</summary>
    private const string Energy = "energy", ReserveEnergy = "reserve_energy";

    private readonly HashSet<string> _owned;
    private readonly Dictionary<string, int> _capacities;

    private Holdings(HashSet<string> owned, Dictionary<string, int> capacities)
    {
        (_owned, _capacities) = (owned, capacities);
    }

    /// <summary>What a player begins with: no equipment, and the capacities <paramref name="starting"/> gives.</summary>
    public static Holdings Starting(IReadOnlyDictionary<string, int> starting)
    {
        ArgumentNullException.ThrowIfNull(starting);
        return new Holdings(new HashSet<string>(StringComparer.Ordinal), new Dictionary<string, int>(starting, StringComparer.Ordinal));
    }

    /// <summary>These holdings with every item of <paramref name="types"/> taken besides.</summary>
    public Holdings With(IEnumerable<ItemGrant> types)
    {
        ArgumentNullException.ThrowIfNull(types);
        var owned = new HashSet<string>(_owned, StringComparer.Ordinal);
        var capacities = new Dictionary<string, int>(_capacities, StringComparer.Ordinal);
        foreach (ItemGrant type in types)
        {
            if (type.GrantsEquipment.Length > 0)
                owned.Add(type.GrantsEquipment);
            if (type.Expands.Length > 0)
                capacities[type.Expands] = capacities.GetValueOrDefault(type.Expands) + type.ExpandsBy;
        }

        return new Holdings(owned, capacities);
    }

    /// <summary>Whether <paramref name="equipment"/> is owned.</summary>
    public bool Owns(string equipment) => _owned.Contains(equipment);

    /// <summary>How much of <paramref name="amount"/> can be carried.</summary>
    public int Capacity(string amount) => _capacities.GetValueOrDefault(amount);

    /// <summary>All the energy that can be carried, the reserves' with the player's own.</summary>
    public int TotalEnergy => Capacity(Energy) + Capacity(ReserveEnergy);
}
