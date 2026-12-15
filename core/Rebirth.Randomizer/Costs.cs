using Rebirth.Json;

namespace Game.Randomizer;

/// <summary>What is asked of an amount of a thing.</summary>
public enum Asks
{
    /// <summary>Room to carry so much.</summary>
    Capacity,

    /// <summary>Having so much.</summary>
    Available,

    /// <summary>Lacking no more than so much.</summary>
    Missing,

    /// <summary>Spending so much.</summary>
    Use,

    /// <summary>Being run down to so much.</summary>
    Drain,

    /// <summary>Being filled up to so much.</summary>
    Refill,
}

/// <summary>Something is asked of so much of a thing the player carries.</summary>
public sealed record Amount(Asks Asked, string Thing, int Count) : Requirement
{
    internal override bool Pay(ref Supplies supplies, in Situation here)
    {
        switch (Asked)
        {
            case Asks.Capacity:
                return here.Holdings.Capacity(Thing) >= Count;
            case Asks.Available:
                return supplies.Has(Thing, Count, here.Most, here.Backwards);
            case Asks.Missing:
                return supplies.Lacks(Thing, Count, here.Most, here.Backwards);
            case Asks.Use:
                return supplies.Use(Thing, Count, here.Most, here.Backwards);
            case Asks.Drain:
                return supplies.Drain(Thing, Count, here.Most, here.Backwards);
            default:
                supplies.FillTo(Thing, Count, here.Most, here.Backwards);
                return true;
        }
    }
}

/// <summary>What takes the player's energy for as long as they are in it.</summary>
public enum Hazard
{
    /// <summary>Heat, which either suit keeps out.</summary>
    Heat,

    /// <summary>Heat for no longer at any difficulty, as a ride's.</summary>
    HeatPlain,

    /// <summary>Heat with the Gravity Suit switched off.</summary>
    HeatWithoutGravity,

    /// <summary>Heat with both suits switched off.</summary>
    HeatWithoutSuits,

    /// <summary>Lava, which the Gravity Suit keeps out.</summary>
    Lava,

    /// <summary>Lava with the Gravity Suit switched off.</summary>
    LavaWithoutGravity,

    /// <summary>Acid.</summary>
    Acid,

    /// <summary>Acid with the Gravity Suit switched off.</summary>
    AcidWithoutGravity,

    /// <summary>A Metroid's grip.</summary>
    Metroids,
}

/// <summary>So many updates are spent in a hazard, which takes energy by the suits worn as on the cartridge.</summary>
public sealed record Exposure(Hazard Hazard, int Updates) : Requirement
{
    /// <summary>The techniques without which the difficulty has no one go into heat, or into lava, unprotected.</summary>
    private const string HeatRun = "canHeatRun", LavaDive = "canSuitlessLavaDive";

    internal override bool Pay(ref Supplies supplies, in Situation here) =>
        Takes(here) is { } energy && supplies.UseEnergy(energy, here.Most, here.Backwards);

    /// <summary>How much energy it takes; null where the difficulty has no one go into it.</summary>
    internal int? Takes(in Situation here)
    {
        bool varia = here.Holdings.Owns("varia_suit"), gravity = here.Holdings.Owns("gravity_suit");
        switch (Hazard)
        {
            case Hazard.Heat or Hazard.HeatPlain or Hazard.HeatWithoutGravity or Hazard.HeatWithoutSuits:
                if (Hazard != Hazard.HeatWithoutSuits && (varia || (gravity && Hazard != Hazard.HeatWithoutGravity)))
                    return 0;
                if (!here.Skill.Knows(HeatRun))
                    return null;
                return Hazard == Hazard.HeatPlain ? (int)MathF.Ceiling(Updates / 4f) : here.Energy(Updates, 1 / 4f);
            case Hazard.Lava:
                if (gravity)
                    return 0;
                return here.Skill.Knows(LavaDive) ? here.Energy(Updates, varia ? 1 / 4f : 1 / 2f) : null;
            case Hazard.LavaWithoutGravity:
                return here.Energy(Updates, varia ? 1 / 4f : 1 / 2f);
            case Hazard.Acid:
                return here.Energy(Updates, 1.5f / here.SuitFactor);
            case Hazard.AcidWithoutGravity:
                return here.Energy(Updates, varia ? 0.75f : 1.5f);
            case Hazard.Metroids:
                return here.Energy(Updates, 0.75f / here.SuitFactor);
            default:
                throw new InvalidOperationException($"{Hazard} is no hazard.");
        }
    }
}

/// <summary>So many enemies' drops, and how likely each drop is to leave each thing.</summary>
internal sealed record Drop(int Count, float Nothing, float Small, float Large, float Missile, float SuperMissile, float PowerBomb)
{
    /// <summary>The energy a small and a large drop give, and the missiles a missile gives, as on the cartridge.</summary>
    private const float SmallEnergy = 5, LargeEnergy = 20, Missiles = 2;

    /// <summary>How likely a thing must be among the drops for the player to come full of it, and so have energy left in its place.</summary>
    private const float Worthwhile = 0.05f;

    internal static Drop[] ReadList(JsonReader reader)
    {
        var drops = new List<Drop>();
        reader.BeginArray();
        while (reader.NextItem())
        {
            float[] values = new float[7];
            reader.BeginArray();
            for (int at = 0; at < values.Length; at++)
                values[at] = reader.NextItem() ? reader.ReadSingle() : throw reader.Fail("gives too few values");
            if (reader.NextItem())
                throw reader.Fail("gives too many values");
            drops.Add(new Drop((int)values[0], values[1], values[2], values[3], values[4], values[5], values[6]));
        }

        return [.. drops];
    }

    /// <summary>
    /// The energy these drops leave a player with <paramref name="supplies"/> (get_enemy_drop_energy_value): more where what
    /// else they might leave is full, which going <paramref name="backwards"/>, where <paramref name="full"/> says, they are then to come with.
    /// </summary>
    public int EnergyFor(ref Supplies supplies, bool backwards, bool full)
    {
        (float small, float large, float missile) = (Small, Large, Missile);
        float alike = Nothing + small + large + missile;
        (float smallShare, float largeShare, float missileShare) = (small / alike, large / alike, missile / alike);
        Level all = Level.Used(0);
        if (!backwards || full)
        {
            if (supplies.PowerBombs == all || (full && PowerBomb > Worthwhile))
            {
                (small, large, missile) = (small + PowerBomb * smallShare, large + PowerBomb * largeShare, missile + PowerBomb * missileShare);
                if (backwards)
                    supplies.PowerBombs = all;
            }

            if (supplies.SuperMissiles == all || (full && SuperMissile > Worthwhile))
            {
                (small, large, missile) = (small + SuperMissile * smallShare, large + SuperMissile * largeShare, missile + SuperMissile * missileShare);
                if (backwards)
                    supplies.SuperMissiles = all;
            }

            if ((supplies.Missiles == all || (full && missile > Worthwhile)) && small + large > 0)
            {
                // As Map Rando has it, the large ones' share is taken after the small ones have had theirs.
                small += missile * small / (small + large);
                large += missile * large / (small + large);
                if (backwards)
                    supplies.Missiles = all;
            }
        }

        return (int)((small * SmallEnergy + large * LargeEnergy) * Count);
    }

    /// <summary>What these drops leave of each thing on average, where the player is full of all the rest.</summary>
    public (float Energy, float Missiles, float SuperMissiles, float PowerBombs) Round()
    {
        float withoutMissiles = Nothing + Small + Large, withoutEnergy = Nothing + Missile;
        return (withoutMissiles > 0 ? (Small * SmallEnergy + Large * LargeEnergy) / withoutMissiles * Count : 0,
            withoutEnergy > 0 ? Missile / withoutEnergy * Missiles * Count : 0, SuperMissile * Count, PowerBomb * Count);
    }
}

/// <summary>So many updates are spent in heat or lava among enemies whose drops give energy back.</summary>
internal sealed record ExposureWithDrops(Hazard Hazard, int Updates, Drop[] Drops) : Requirement
{
    internal override bool Pay(ref Supplies supplies, in Situation here) => Pay(ref supplies, here, full: false);

    internal override Ways Through(in Ways ways, in Situation here)
    {
        var through = new Ways();
        for (int at = 0; at < ways.Count; at++)
        {
            // Going backwards, the player may be had to come with little ammunition, or full of it for the drops to give more energy.
            for (int full = 0; full <= (here.Backwards ? 1 : 0); full++)
            {
                Supplies supplies = ways[at];
                if (Pay(ref supplies, here, full == 1))
                    _ = through.Add(supplies, here.Most, here.Backwards);
            }
        }

        return through;
    }

    private bool Pay(ref Supplies supplies, in Situation here, bool full)
    {
        if (new Exposure(Hazard, Updates).Takes(here) is not { } takes)
            return false;
        if (takes == 0)
            return true;
        int gives = 0;
        foreach (Drop drop in Drops)
            gives += drop.EnergyFor(ref supplies, here.Backwards, full);
        if (Hazard == Hazard.Heat)
        {
            int net = Math.Max(0, takes - gives);
            return here.Backwards
                ? supplies.UseEnergy(net, here.Most, true) && supplies.HasEnergy(takes + 1, true, here.Most, true)
                : supplies.HasEnergy(takes + 1, true, here.Most, false) && supplies.UseEnergy(net, here.Most, false);
        }

        gives = Math.Min(gives, takes);
        if (here.Backwards)
            supplies.RefillEnergy(gives, here.Most, true);
        if (!supplies.UseEnergy(takes, here.Most, here.Backwards))
            return false;
        if (!here.Backwards)
            supplies.RefillEnergy(gives, here.Most, false);
        return true;
    }
}

/// <summary>So much damage is taken, less by the suits worn; as much as the player's own energy and more only by one who manages their reserves.</summary>
public sealed record TakesDamage(int Damage) : Requirement
{
    internal override bool Pay(ref Supplies supplies, in Situation here)
    {
        int energy = Damage / here.SuitFactor;
        return (energy < here.Most.Energy || here.Skill.ManagesReserves) && supplies.UseEnergy(energy, here.Most, here.Backwards);
    }
}

/// <summary>So many enemies are shot dead: with missiles first, then super missiles, then power bombs, which hurt them all at once (apply_enemy_kill_requirement).</summary>
public sealed record Shoots(int Count, int Health, int Missile, int SuperMissile, int PowerBomb) : Requirement
{
    internal override bool Pay(ref Supplies supplies, in Situation here)
    {
        (int health, int missiles) = (Health, 0);
        if (Missile > 0)
        {
            int each = Math.Max(0, Math.Min(supplies.MissilesAvailable(here.Most, here.Backwards) / Count, (health + Missile - 1) / Missile));
            (health, missiles) = (health - each * Missile, each * Count);
        }

        if (SuperMissile > 0)
        {
            int each = Math.Max(0, Math.Min(supplies.SuperMissilesAvailable(here.Most, here.Backwards) / Count, (health + SuperMissile - 1) / SuperMissile));
            health -= each * SuperMissile;
            if (!supplies.UseSuperMissiles(each * Count, here.Most, here.Backwards))
                return false;
        }

        if (PowerBomb > 0 && here.Holdings.Owns("morph_ball"))
        {
            int bombs = Math.Max(0, Math.Min(supplies.PowerBombsAvailable(here.Most, here.Backwards), (health + PowerBomb - 1) / PowerBomb));
            health -= bombs * PowerBomb;
            if (!supplies.UsePowerBombs(bombs, here.Most, here.Backwards))
                return false;
        }

        if (health > 0)
            return false;
        // Missiles that what came after them made needless are kept.
        if (Missile > 0)
            missiles = Math.Max(0, missiles - -health / Missile * Count);
        return supplies.UseMissiles(missiles, here.Most, here.Backwards);
    }
}

/// <summary>The player's energy runs out and their reserves go into it.</summary>
public sealed record RunsIntoReserves(int Least, int Greatest, int Hot) : Requirement
{
    internal override bool Pay(ref Supplies supplies, in Situation here) =>
        supplies.TriggerReserves(Least, Greatest, Hot == 2 || (Hot == 1 && here.InHeat), here.Most, here.Backwards);
}

/// <summary>What a run is for.</summary>
public enum RunFor
{
    /// <summary>A shinespark's charge.</summary>
    Shinecharge,

    /// <summary>Full speed.</summary>
    FullSpeed,

    /// <summary>Rolling at full speed.</summary>
    Ball,
}

/// <summary>A run is long enough for the difficulty to count on it.</summary>
public sealed record RunsUp(RunFor For, double Tiles, bool Heated) : Requirement
{
    /// <summary>The updates a charge lasts.</summary>
    private const int ChargeUpdates = 181;

    internal override bool Pay(ref Supplies supplies, in Situation here)
    {
        bool hot = Heated && here.InHeat;
        double more = hot ? here.Skill.HeatedRunway - here.Skill.Runway : 0;
        if (Tiles < (For == RunFor.Ball ? here.Skill.BallRunway : here.Skill.Runway) + more)
            return false;
        if (For == RunFor.Shinecharge)
            supplies.Charge = here.Backwards ? 0 : Lasts(here.Skill);
        return true;
    }

    /// <summary>The updates of a charge the difficulty counts on.</summary>
    internal static int Lasts(RandomizerSkill skill) => ChargeUpdates - skill.ChargeSpared;
}

/// <summary>A shinespark's charge is held so many updates.</summary>
public sealed record HoldsCharge(int Updates) : Requirement
{
    internal override bool Pay(ref Supplies supplies, in Situation here)
    {
        supplies.Charge += here.Backwards ? Updates : -Updates;
        return here.Backwards ? supplies.Charge <= RunsUp.Lasts(here.Skill) : supplies.Charge >= 1;
    }
}

/// <summary>A shinespark of so many updates, which take one energy each while the player has more than 29; so many of them may be cut short.</summary>
public sealed record Sparks(int Updates, int Spare) : Requirement
{
    /// <summary>The energy a spark ends at.</summary>
    private const int EndsAt = 29;

    internal override bool Pay(ref Supplies supplies, in Situation here)
    {
        bool reserves = here.Skill.ManagesReserves;
        int own = supplies.EnergyRemaining(here.Most, false), needed = Updates - Spare;
        if (here.Backwards)
        {
            supplies.Charge = 1;
            if (own <= EndsAt && supplies.Energy.IsLeft)
                return needed == 0 || supplies.HasEnergy(EndsAt + needed, false, here.Most, true);
            return supplies.UseEnergy(Updates, here.Most, true, reserves);
        }

        if (supplies.Charge <= 0)
            return false;
        if (needed == 0 && own <= EndsAt)
            return true;
        if (supplies.EnergyRemaining(here.Most, reserves) < EndsAt + needed)
            return false;
        if (own >= EndsAt + Updates)
            return supplies.UseEnergy(Updates, here.Most, false, reserves);
        supplies.Energy = Level.Left(EndsAt);
        return supplies.UseReserves(Math.Max(0, EndsAt + needed - own), here.Most, false);
    }
}

/// <summary>So much of a round of farming goes by.</summary>
public sealed record TakesTime(int Updates, bool Plain) : Requirement
{
    internal override bool Pay(ref Supplies supplies, in Situation here)
    {
        supplies.Cycle += Plain ? Updates : here.Energy(Updates, 1);
        return true;
    }
}

/// <summary>A round of farming, what it asks and what its enemies drop: done over and over for as long as the difficulty has anyone wait (apply_farm_requirement).</summary>
internal sealed record Farms(Requirement Round, Drop[] Drops) : Requirement
{
    /// <summary>The updates farming goes on for at most: 90 seconds, at any difficulty.</summary>
    private const float Patience = 90 * 60;

    internal override bool Pay(ref Supplies supplies, in Situation here)
    {
        (Limits most, bool backwards) = (here.Most, here.Backwards);

        // What a round costs, begun with everything full.
        Supplies full = Supplies.Full(backwards);
        (full.Energy, full.Cycle) = (backwards ? Level.Left(0) : Level.Used(0), 1);
        Supplies after = full;
        if (!Round.Pay(ref after, here))
            return false;
        float rounds = MathF.Floor(Patience / (after.Cycle - full.Cycle));
        (float Energy, float Missiles, float SuperMissiles, float PowerBombs) gain = default;
        foreach (Drop drop in Drops)
        {
            (float energy, float missiles, float superMissiles, float powerBombs) = drop.Round();
            gain = (gain.Energy + energy, gain.Missiles + missiles, gain.SuperMissiles + superMissiles, gain.PowerBombs + powerBombs);
        }

        int netEnergy = (int)((gain.Energy + after.EnergyAvailable(most, true, backwards) - full.EnergyAvailable(most, true, backwards)) * rounds);
        int netMissiles = (int)((gain.Missiles + after.MissilesAvailable(most, backwards) - full.MissilesAvailable(most, backwards)) * rounds);
        int netSuperMissiles = (int)((gain.SuperMissiles + after.SuperMissilesAvailable(most, backwards) - full.SuperMissilesAvailable(most, backwards)) * rounds);
        int netPowerBombs = (int)((gain.PowerBombs + after.PowerBombsAvailable(most, backwards) - full.PowerBombsAvailable(most, backwards)) * rounds);
        if (netEnergy < 0 || netMissiles < 0 || netSuperMissiles < 0 || netPowerBombs < 0)
            return false;

        // Forwards the round is done and then what it gives is had; backwards the other way about.
        Supplies before = supplies;
        if (!backwards && !Round.Pay(ref supplies, here))
            return false;
        supplies.KeepBest(most, backwards);
        supplies.FarmFromBest(netEnergy, netMissiles, netSuperMissiles, netPowerBombs, most, backwards);
        if (backwards && !Round.Pay(ref supplies, here))
            return false;
        (supplies.Cycle, supplies.Charge) = (0, before.Charge);
        supplies.KeepWhatWasMore(before, most, backwards);
        Limits whole = Limits.Whole;
        if (netEnergy >= whole.Energy + whole.Reserves)
            supplies.FillTo("all_energy", int.MaxValue, most, backwards);
        if (netMissiles >= whole.Missiles)
            supplies.FillTo("missiles", int.MaxValue, most, backwards);
        if (netSuperMissiles >= whole.SuperMissiles)
            supplies.FillTo("super_missiles", int.MaxValue, most, backwards);
        if (netPowerBombs >= whole.PowerBombs)
            supplies.FillTo("power_bombs", int.MaxValue, most, backwards);
        return true;
    }

    internal override Requirement Knowing(in Known known) => Round.Knowing(known) is var round && round is Never ? round : new Farms(round, Drops);
}

/// <summary>One of the bosses is fought, by name (<see cref="BossFights"/>).</summary>
public sealed record Fights(string Boss) : Requirement
{
    internal override bool Pay(ref Supplies supplies, in Situation here) => Boss switch
    {
        "phantoon" => BossFights.Phantoon(ref supplies, here),
        "draygon" => BossFights.Draygon(ref supplies, here),
        "botwoon_1" => BossFights.Botwoon(ref supplies, here, second: false),
        "botwoon_2" => BossFights.Botwoon(ref supplies, here, second: true),
        "mother_brain" => BossFights.MotherBrain(ref supplies, here),
        _ => throw new InvalidDataException($"The logic has a fight with \"{Boss}\", which is no boss it knows."),
    };
}

/// <summary>Ridley is fought.</summary>
/// <param name="WithPowerBombs">Whether power bombs are used on him.</param>
/// <param name="GMode">Whether the heat of his room is kept out by G-mode.</param>
/// <param name="Stuck">Where he is stuck: "top", "bottom" or "no".</param>
public sealed record FightsRidley(bool WithPowerBombs, bool GMode, string Stuck) : Requirement
{
    internal override bool Pay(ref Supplies supplies, in Situation here) => BossFights.Ridley(ref supplies, here, this);
}
