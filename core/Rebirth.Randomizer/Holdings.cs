namespace Game.Randomizer;

/// <summary>
/// What the player holds as the randomizer's logic judges it: the equipment owned and how much of each amount can be
/// carried, from what they begin with and the items they have taken. Of the ammunition found only a share is counted on
/// (<see cref="ItemPlacement.AmmunitionCounted"/>), in whole tanks, as Map Rando does, so that a player may miss some. It
/// never changes; taking an item makes another.
/// </summary>
public sealed class Holdings
{
    /// <summary>The amounts whose capacities are the player's energy and the reserves' (the game's <c>Data.Amounts</c>).</summary>
    private const string Energy = "energy", ReserveEnergy = "reserve_energy";

    private readonly HashSet<string> _owned;

    /// <summary>The capacity of each amount the player begins with, and the tanks found of each, by how much each raises it.</summary>
    private readonly IReadOnlyDictionary<string, int> _starting;
    private readonly Dictionary<(string Amount, int By), int> _tanks;
    private readonly float _ammunitionCounted;
    private readonly Dictionary<string, int> _capacities;

    private Holdings(HashSet<string> owned, IReadOnlyDictionary<string, int> starting, Dictionary<(string Amount, int By), int> tanks, float ammunitionCounted)
    {
        (_owned, _starting, _tanks, _ammunitionCounted) = (owned, starting, tanks, ammunitionCounted);
        _capacities = new Dictionary<string, int>(starting, StringComparer.Ordinal);
        foreach (((string amount, int by), int found) in tanks)
        {
            float counted = amount is Energy or ReserveEnergy ? found : MathF.Round(ammunitionCounted * found, MidpointRounding.AwayFromZero);
            _capacities[amount] = _capacities.GetValueOrDefault(amount) + (int)counted * by;
        }
    }

    /// <summary>What a player begins with by <paramref name="settings"/>: no equipment, and the capacities they give.</summary>
    public static Holdings Starting(RandomizerSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        return new Holdings(new HashSet<string>(StringComparer.Ordinal), settings.Starting, [], (float)settings.Placement.AmmunitionCounted);
    }

    /// <summary>These holdings with every item of <paramref name="types"/> taken besides.</summary>
    public Holdings With(IEnumerable<ItemGrant> types)
    {
        ArgumentNullException.ThrowIfNull(types);
        var owned = new HashSet<string>(_owned, StringComparer.Ordinal);
        var tanks = new Dictionary<(string, int), int>(_tanks);
        foreach (ItemGrant type in types)
        {
            if (type.GrantsEquipment.Length > 0)
                owned.Add(type.GrantsEquipment);
            if (type.Expands.Length > 0)
                tanks[(type.Expands, type.ExpandsBy)] = tanks.GetValueOrDefault((type.Expands, type.ExpandsBy)) + 1;
        }

        return new Holdings(owned, _starting, tanks, _ammunitionCounted);
    }

    /// <summary>Whether <paramref name="equipment"/> is owned.</summary>
    public bool Owns(string equipment) => _owned.Contains(equipment);

    /// <summary>How much of <paramref name="amount"/> can be carried.</summary>
    public int Capacity(string amount) => _capacities.GetValueOrDefault(amount);

    /// <summary>
    /// The most that can be carried of each thing a way spends. Of one the difficulty does not have manage their reserves
    /// (<paramref name="skill"/>), no more of those count than of their own energy, which is all that runs into it at once.
    /// </summary>
    internal Limits Limits(RandomizerSkill skill)
    {
        int energy = Capacity(Energy), reserves = Capacity(ReserveEnergy);
        return new Limits(energy, skill.ManagesReserves ? reserves : Math.Min(reserves, energy), Capacity("missiles"), Capacity("super_missiles"), Capacity("power_bombs"));
    }
}
