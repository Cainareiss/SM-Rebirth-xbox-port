namespace Game.Randomizer;

/// <summary>
/// How much of one thing the player has on a way through the world: how much is spent of all they can carry, or how much is
/// left. The first holds as they come to carry more; the second does not.
/// </summary>
internal readonly record struct Level(int Code)
{
    /// <summary><paramref name="amount"/> spent of all that can be carried.</summary>
    public static Level Used(int amount) => new(amount);

    /// <summary><paramref name="amount"/> left.</summary>
    public static Level Left(int amount) => new(-amount - 1);

    public bool IsLeft => Code < 0;

    public int Amount => IsLeft ? -Code - 1 : Code;

    /// <summary>How much is left of <paramref name="most"/>, and how much is gone.</summary>
    public int Remaining(int most) => IsLeft ? Amount : most - Amount;

    /// <inheritdoc cref="Remaining"/>
    public int Missing(int most) => IsLeft ? most - Amount : Amount;
}

/// <summary>The most the player can carry of each thing a way spends.</summary>
internal readonly record struct Limits(int Energy, int Reserves, int Missiles, int SuperMissiles, int PowerBombs)
{
    /// <summary>All that the world's items give: what refills so much fills whatever is carried.</summary>
    public static Limits Whole { get; } = new(1499, 400, 230, 50, 50);
}

/// <summary>
/// What the player has left at a place of the world, as Map Rando's logic reckons it (<c>LocalState</c> of its
/// <c>maprando-logic</c>). Walked forwards, it is what they have left as they come there; walked backwards from where they are
/// to end, it is what they must have left there to get to the end: what is spent going forwards is added going backwards,
/// and what cannot be had is more than they can carry.
/// </summary>
internal record struct Supplies
{
    public Level Energy, Reserves, Missiles, SuperMissiles, PowerBombs;

    /// <summary>The best of each they have had on this way, which a place to farm fills up from anew.</summary>
    private Level _bestEnergy, _bestReserves, _bestMissiles, _bestSuperMissiles, _bestPowerBombs;

    /// <summary>The updates a round of farming has taken so far, from 1; 0 outside one.</summary>
    public int Cycle;

    /// <summary>The updates left of a shinecharge.</summary>
    public int Charge;

    /// <summary>Everything full, or going <paramref name="backwards"/> nothing needed but to be alive.</summary>
    public static Supplies Full(bool backwards)
    {
        var full = new Supplies { Energy = backwards ? Level.Left(1) : Level.Used(0) };
        full.Reserves = full.Missiles = full.SuperMissiles = full.PowerBombs = backwards ? Level.Left(0) : Level.Used(0);
        (full._bestEnergy, full._bestReserves, full._bestMissiles, full._bestSuperMissiles, full._bestPowerBombs) =
            (full.Energy, full.Reserves, full.Missiles, full.SuperMissiles, full.PowerBombs);
        return full;
    }

    private static int Available(Level level, int most, bool backwards) => backwards ? level.Missing(most) : level.Remaining(most);

    public readonly int EnergyRemaining(in Limits most, bool withReserves) => Energy.Remaining(most.Energy) + (withReserves ? Reserves.Remaining(most.Reserves) : 0);

    public readonly int EnergyAvailable(in Limits most, bool withReserves, bool backwards) =>
        Available(Energy, most.Energy, backwards) + (withReserves ? Available(Reserves, most.Reserves, backwards) : 0);

    public readonly int MissilesAvailable(in Limits most, bool backwards) => Available(Missiles, most.Missiles, backwards);

    public readonly int SuperMissilesAvailable(in Limits most, bool backwards) => Available(SuperMissiles, most.SuperMissiles, backwards);

    public readonly int PowerBombsAvailable(in Limits most, bool backwards) => Available(PowerBombs, most.PowerBombs, backwards);

    /// <summary>Spends <paramref name="amount"/> of one thing; whether there was as much.</summary>
    private static bool Use(ref Level level, int amount, int most, bool backwards)
    {
        int now = level.Amount + (level.IsLeft == backwards ? amount : -amount);
        bool more = level.IsLeft == backwards;
        if (more ? now > most : now < 0)
            return false;
        level = level.IsLeft ? Level.Left(now) : Level.Used(now);
        return true;
    }

    private static void Refill(ref Level level, int amount, int most, bool backwards)
    {
        int now = Math.Clamp(level.Amount + (level.IsLeft == backwards ? -amount : amount), 0, most);
        level = level.IsLeft ? Level.Left(now) : Level.Used(now);
    }

    public bool UseMissiles(int amount, in Limits most, bool backwards) => Use(ref Missiles, amount, most.Missiles, backwards);

    public bool UseSuperMissiles(int amount, in Limits most, bool backwards) => Use(ref SuperMissiles, amount, most.SuperMissiles, backwards);

    public bool UsePowerBombs(int amount, in Limits most, bool backwards) => Use(ref PowerBombs, amount, most.PowerBombs, backwards);

    public bool UseReserves(int amount, in Limits most, bool backwards) => Use(ref Reserves, amount, most.Reserves, backwards);

    /// <summary>Spends energy, and what it lacks from the reserves where they may be used; whether the player lives.</summary>
    public bool UseEnergy(int amount, in Limits most, bool backwards, bool fromReserves = true)
    {
        // Energy runs down to 1 and no further: from all but 1 of it used, or 1 left.
        (int least, int greatest) = Energy.IsLeft ? (1, most.Energy) : (0, most.Energy - 1);
        bool rises = Energy.IsLeft == backwards;
        int now = Energy.Amount + (rises ? amount : -amount);
        int beyond = rises ? now - greatest : least - now;
        int kept = Math.Clamp(now, least, greatest);
        Energy = Energy.IsLeft ? Level.Left(kept) : Level.Used(kept);
        return beyond <= 0 || (fromReserves && UseReserves(beyond, most, backwards));
    }

    /// <summary>Gains energy, and what there is no room for into the reserves.</summary>
    public void RefillEnergy(int amount, in Limits most, bool backwards)
    {
        (int least, int greatest) = Energy.IsLeft ? (backwards ? 1 : 0, most.Energy) : (0, most.Energy - 1);
        bool rises = Energy.IsLeft != backwards;
        int now = Energy.Amount + (rises ? amount : -amount);
        int beyond = rises ? now - greatest : least - now;
        int kept = Math.Clamp(now, least, greatest);
        Energy = Energy.IsLeft ? Level.Left(kept) : Level.Used(kept);
        if (beyond > 0)
            Refill(ref Reserves, beyond, most.Reserves, backwards);
    }

    /// <summary>Whether there is at least so much of one thing, or going backwards has there be.</summary>
    private static bool Has(ref Level level, int amount, int most, bool backwards)
    {
        if (!backwards)
            return level.Remaining(most) >= amount;
        int needed = Math.Max(level.Remaining(most), amount);
        if (needed > most)
            return false;
        level = level.IsLeft ? Level.Left(needed) : Level.Used(most - needed);
        return true;
    }

    /// <summary>Whether there is at least <paramref name="amount"/> energy, the reserves with it where <paramref name="withReserves"/> says.</summary>
    public bool HasEnergy(int amount, bool withReserves, in Limits most, bool backwards)
    {
        if (!backwards)
            return EnergyRemaining(most, withReserves) >= amount;
        int own = withReserves ? Math.Max(0, amount - Reserves.Remaining(most.Reserves)) : amount;
        return own > most.Energy
            ? Has(ref Energy, most.Energy, most.Energy, true) && Has(ref Reserves, own - most.Energy, most.Reserves, true)
            : Has(ref Energy, own, most.Energy, true);
    }

    /// <summary>Whether there is at least so much of the thing named.</summary>
    public bool Has(string thing, int amount, in Limits most, bool backwards) => thing switch
    {
        "energy" => HasEnergy(amount, false, most, backwards),
        "all_energy" => HasEnergy(amount, true, most, backwards),
        "reserve_energy" => Has(ref Reserves, amount, most.Reserves, backwards),
        "missiles" => Has(ref Missiles, amount, most.Missiles, backwards),
        "super_missiles" => Has(ref SuperMissiles, amount, most.SuperMissiles, backwards),
        "power_bombs" => Has(ref PowerBombs, amount, most.PowerBombs, backwards),
        _ => throw Unknown(thing),
    };

    /// <summary>Spends so much of the thing named; whether there was as much.</summary>
    public bool Use(string thing, int amount, in Limits most, bool backwards) => thing switch
    {
        "energy" or "all_energy" => UseEnergy(amount, most, backwards),
        "reserve_energy" => UseReserves(amount, most, backwards),
        "missiles" => UseMissiles(amount, most, backwards),
        "super_missiles" => UseSuperMissiles(amount, most, backwards),
        "power_bombs" => UsePowerBombs(amount, most, backwards),
        _ => throw Unknown(thing),
    };

    private static bool Lacks(ref Level level, int amount, int most, bool backwards)
    {
        int missing = level.Missing(most);
        if (!backwards)
            return missing <= amount;
        level = Level.Used(Math.Min(missing, amount));
        return true;
    }

    /// <summary>Whether no more than so much of the thing named is gone, or going backwards has it be so.</summary>
    public bool Lacks(string thing, int amount, in Limits most, bool backwards)
    {
        switch (thing)
        {
            case "energy" or "all_energy":
                int missing = most.Energy - Energy.Remaining(most.Energy) + (thing == "all_energy" ? Reserves.Missing(most.Reserves) : 0);
                if (!backwards)
                    return missing <= amount;
                int own = Math.Min(Math.Min(missing, amount), most.Energy - 1);
                Energy = Level.Used(own);
                if (thing == "all_energy")
                    Reserves = Level.Used(Math.Min(Reserves.Missing(most.Reserves), amount - own));
                return true;
            case "reserve_energy":
                return Lacks(ref Reserves, amount, most.Reserves, backwards);
            case "missiles":
                return Lacks(ref Missiles, amount, most.Missiles, backwards);
            case "super_missiles":
                return Lacks(ref SuperMissiles, amount, most.SuperMissiles, backwards);
            case "power_bombs":
                return Lacks(ref PowerBombs, amount, most.PowerBombs, backwards);
            default:
                throw Unknown(thing);
        }
    }

    /// <summary>Runs the thing named down to <paramref name="amount"/>.</summary>
    public bool Drain(string thing, int amount, in Limits most, bool backwards)
    {
        switch (thing)
        {
            case "energy":
                int energy = Energy.Remaining(most.Energy);
                if (backwards)
                    return UseReserves(Math.Max(0, energy - amount), most, true);
                Energy = Level.Left(Math.Min(amount, energy));
                return true;
            case "reserve_energy":
                return Drain(ref Reserves, amount, most.Reserves, backwards);
            case "missiles":
                return Drain(ref Missiles, amount, most.Missiles, backwards);
            default:
                throw Unknown(thing);
        }
    }

    private static bool Drain(ref Level level, int amount, int most, bool backwards)
    {
        int left = level.Remaining(most);
        if (backwards)
            return left <= amount;
        level = Level.Left(Math.Min(amount, left));
        return true;
    }

    /// <summary>Fills the thing named up to <paramref name="limit"/>, as a station or a room's enemies do.</summary>
    public void FillTo(string thing, int limit, in Limits most, bool backwards)
    {
        Limits whole = Limits.Whole;
        switch (thing)
        {
            case "energy":
                FillTo(ref Energy, ref _bestEnergy, limit, most.Energy, whole.Energy, 1, backwards);
                break;
            case "all_energy":
                // The reserves are filled with what is over the energy.
                FillTo(ref Energy, ref _bestEnergy, limit, most.Energy, whole.Energy, 1, backwards);
                FillTo(ref Reserves, ref _bestReserves, Math.Max(0, limit - most.Energy), most.Reserves, limit >= whole.Energy + whole.Reserves ? 0 : int.MaxValue, 0, backwards);
                break;
            case "reserve_energy":
                FillTo(ref Reserves, ref _bestReserves, limit, most.Reserves, whole.Reserves, 0, backwards);
                break;
            case "missiles":
                FillTo(ref Missiles, ref _bestMissiles, limit, most.Missiles, whole.Missiles, 0, backwards);
                break;
            case "super_missiles":
                FillTo(ref SuperMissiles, ref _bestSuperMissiles, limit, most.SuperMissiles, whole.SuperMissiles, 0, backwards);
                break;
            case "power_bombs":
                FillTo(ref PowerBombs, ref _bestPowerBombs, limit, most.PowerBombs, whole.PowerBombs, 0, backwards);
                break;
            default:
                throw Unknown(thing);
        }
    }

    private static void FillTo(ref Level level, ref Level best, int limit, int most, int whole, int least, bool backwards)
    {
        int left = level.Remaining(most);
        if (backwards ? left <= limit : limit >= whole || left < limit)
            best = level = backwards ? Level.Left(least) : limit >= whole ? Level.Used(0) : Level.Left(Math.Min(limit, most));
    }

    /// <summary>
    /// Has the reserves go into the energy as it runs out, between <paramref name="least"/> and <paramref name="greatest"/> of
    /// them, a quarter of them lost to heat where it is <paramref name="hot"/>.
    /// </summary>
    public bool TriggerReserves(int least, int greatest, bool hot, in Limits most, bool backwards)
    {
        int reserves = Reserves.Remaining(most.Reserves);
        if (backwards)
        {
            int needed = Energy.Remaining(most.Energy);
            if (hot)
                needed = (needed * 4 + 2) / 3;
            if (needed > most.Reserves || needed > greatest || reserves > 0)
                return false;
            (Energy, Reserves) = (Level.Left(1), Level.Left(Math.Max(least, needed)));
            return true;
        }

        if (reserves < least)
            return false;
        int usable = Math.Min(reserves, most.Energy);
        (Energy, Reserves) = (Level.Left(Math.Min(hot ? usable * 3 / 4 : usable, greatest)), Level.Left(0));
        return true;
    }

    /// <summary>Remembers what there is of each thing where it is better than any there was on this way.</summary>
    public void KeepBest(in Limits most, bool backwards)
    {
        Keep(ref _bestEnergy, Energy, most.Energy, backwards);
        Keep(ref _bestReserves, Reserves, most.Reserves, backwards);
        Keep(ref _bestMissiles, Missiles, most.Missiles, backwards);
        Keep(ref _bestSuperMissiles, SuperMissiles, most.SuperMissiles, backwards);
        Keep(ref _bestPowerBombs, PowerBombs, most.PowerBombs, backwards);

        // Spelled as Map Rando's update_farm_baseline has it: the place to farm starts from the less of the two.
        static void Keep(ref Level best, Level now, int most, bool backwards)
        {
            if (Available(best, most, backwards) > Available(now, most, backwards))
                best = now;
        }
    }

    /// <summary>Goes back to what was remembered, with so much of each gained by farming besides.</summary>
    public void FarmFromBest(int energy, int missiles, int superMissiles, int powerBombs, in Limits most, bool backwards)
    {
        (Energy, Reserves, Missiles, SuperMissiles, PowerBombs) = (_bestEnergy, _bestReserves, _bestMissiles, _bestSuperMissiles, _bestPowerBombs);
        RefillEnergy(energy, most, backwards);
        Refill(ref Missiles, missiles, most.Missiles, backwards);
        Refill(ref SuperMissiles, superMissiles, most.SuperMissiles, backwards);
        Refill(ref PowerBombs, powerBombs, most.PowerBombs, backwards);
    }

    /// <summary>Takes from <paramref name="before"/> whatever there was more of, farming having cost it.</summary>
    public void KeepWhatWasMore(in Supplies before, in Limits most, bool backwards)
    {
        Keep(ref Energy, before.Energy, most.Energy, backwards);
        Keep(ref Reserves, before.Reserves, most.Reserves, backwards);
        Keep(ref Missiles, before.Missiles, most.Missiles, backwards);
        Keep(ref SuperMissiles, before.SuperMissiles, most.SuperMissiles, backwards);
        Keep(ref PowerBombs, before.PowerBombs, most.PowerBombs, backwards);

        static void Keep(ref Level now, Level before, int most, bool backwards)
        {
            if (Available(before, most, backwards) > Available(now, most, backwards))
                now = before;
        }
    }

    /// <summary>
    /// Whether one who comes to a place with <paramref name="there"/> left can go on from it by a way that must have
    /// <paramref name="on"/> left there (is_bireachable_state): of each thing enough, farming on the one way or on the other but not both.
    /// </summary>
    public static bool Meet(Supplies there, Supplies on, in Limits most)
    {
        there.KeepBest(most, false);
        on.KeepBest(most, true);
        return Enough(there.Reserves.Remaining(most.Reserves), there._bestReserves.Remaining(most.Reserves), on.Reserves.Remaining(most.Reserves), on._bestReserves.Remaining(most.Reserves))
            && Enough(there.EnergyRemaining(most, true), there.BestEnergy(most), on.EnergyRemaining(most, true), on.BestEnergy(most))
            && Enough(there.Missiles.Remaining(most.Missiles), there._bestMissiles.Remaining(most.Missiles), on.Missiles.Remaining(most.Missiles), on._bestMissiles.Remaining(most.Missiles))
            && Enough(there.SuperMissiles.Remaining(most.SuperMissiles), there._bestSuperMissiles.Remaining(most.SuperMissiles), on.SuperMissiles.Remaining(most.SuperMissiles), on._bestSuperMissiles.Remaining(most.SuperMissiles))
            && Enough(there.PowerBombs.Remaining(most.PowerBombs), there._bestPowerBombs.Remaining(most.PowerBombs), on.PowerBombs.Remaining(most.PowerBombs), on._bestPowerBombs.Remaining(most.PowerBombs))
            && on.Charge <= there.Charge;

        static bool Enough(int there, int thereUnfarmed, int on, int onUnfarmed) => thereUnfarmed >= on || there >= onUnfarmed;
    }

    private readonly int BestEnergy(in Limits most) => _bestEnergy.Remaining(most.Energy) + _bestReserves.Remaining(most.Reserves);

    /// <summary>What this has cost, by energy first and by ammunition first: the less, the better (compute_cost).</summary>
    public readonly (long ByEnergy, long ByAmmunition) Cost(in Limits most, bool backwards)
    {
        long energy = Of(Energy, most.Energy), reserves = Of(Reserves, most.Reserves);
        long ammunition = Of(Missiles, most.Missiles) + 10 * Of(SuperMissiles, most.SuperMissiles) + 20 * Of(PowerBombs, most.PowerBombs);
        long charge = backwards ? Charge : -Charge;
        return (100_000 * (energy + reserves) + 100 * reserves + ammunition + charge + Cycle, energy + reserves + 2_000 * ammunition + 100_000 * charge + Cycle);

        long Of(Level level, int most) => (level.IsLeft ? (most - level.Amount) * 2 + 1 : level.Amount * 2) * (backwards ? -1 : 1);
    }

    private static InvalidDataException Unknown(string thing) => new($"The logic spends \"{thing}\", which is nothing a way spends.");
}

/// <summary>The ways to a place worth keeping: the one that spares energy most and the one that spares ammunition most, which may be one.</summary>
internal struct Ways
{
    private Supplies _sparing, _armed;
    private long _leastByEnergy, _leastByAmmunition;

    /// <summary>How many there are: none, one or two.</summary>
    public int Count { get; private set; }

    /// <summary>The one, or the first of the two.</summary>
    public readonly ref readonly Supplies this[int at]
    {
        [System.Diagnostics.CodeAnalysis.UnscopedRef]
        get
        {
            if (at == 0)
                return ref _sparing;
            return ref _armed;
        }
    }

    /// <summary>Adds a way where it is better than those there are by either measure; whether it is.</summary>
    public bool Add(in Supplies way, in Limits most, bool backwards)
    {
        (long byEnergy, long byAmmunition) = way.Cost(most, backwards);
        bool sparing = Count == 0 || byEnergy < _leastByEnergy, armed = Count == 0 || byAmmunition < _leastByAmmunition;
        if (!sparing && !armed)
            return false;
        if (Count == 1)
            (_armed, Count) = (_sparing, 2);
        if (sparing)
            (_sparing, _leastByEnergy) = (way, byEnergy);
        if (armed)
            (_armed, _leastByAmmunition) = (way, byAmmunition);
        Count = _sparing == _armed ? 1 : 2;
        return true;
    }

    /// <summary>The same ways, their measures taken anew for a player who can carry <paramref name="most"/>.</summary>
    public readonly Ways For(in Limits most, bool backwards)
    {
        var again = new Ways();
        for (int at = 0; at < Count; at++)
            _ = again.Add(this[at], most, backwards);
        return again;
    }
}
