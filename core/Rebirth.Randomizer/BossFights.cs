namespace Game.Randomizer;

/// <summary>
/// What a fight with each of the great bosses takes of the player, by how good at it the difficulty counts on them being, as Map
/// Rando reckons it (<c>boss_requirements.rs</c> of its <c>maprando-logic</c>), with this game's suits and super missiles.
/// </summary>
internal static class BossFights
{
    /// <summary>Damage no one lives through, past which a fight is not reckoned on.</summary>
    private const float Calamity = 10_000;

    /// <summary>What a charged shot does with the beams held; 0 without the Charge Beam.</summary>
    private static float Charged(Holdings holdings)
    {
        if (!holdings.Owns("charge_beam"))
            return 0;
        bool wave = holdings.Owns("wave_beam"), ice = holdings.Owns("ice_beam");
        float shot = holdings.Owns("plasma_beam")
            ? (wave, ice) switch { (false, false) => 150, (false, true) => 200, (true, false) => 250, _ => 300 }
            : holdings.Owns("spazer")
                ? (wave, ice) switch { (false, false) => 40, (false, true) => 60, (true, false) => 70, _ => 100 }
                : (wave, ice) switch { (false, false) => 20, (false, true) => 30, (true, false) => 50, _ => 60 };
        return 3 * shot;
    }

    private static bool Takes(ref Supplies supplies, in Situation here, float damage) =>
        damage <= Calamity && supplies.UseEnergy((int)damage, here.Most, here.Backwards);

    /// <summary>Shoots as many of what is had at <paramref name="health"/> as it takes, each doing <paramref name="damage"/>; how many.</summary>
    private static int Spend(ref float health, float damage, int available)
    {
        int shots = Math.Max(0, Math.Min(available, (int)MathF.Ceiling(health / damage)));
        health -= shots * damage;
        return shots;
    }

    public static bool Phantoon(ref Supplies supplies, in Situation here)
    {
        const float health = 2500;
        float skill = (float)here.Skill.Phantoon, rate = 0.5f + 0.5f * skill, charged = Charged(here.Holdings), time = float.PositiveInfinity;
        // Ammunition is not counted: his flames give it back.
        if (charged > 0)
            time = MathF.Min(time, MathF.Ceiling(health / charged) * 10 / rate);
        if (here.Most.Missiles > 0)
            time = MathF.Min(time, MathF.Ceiling(health / 100) * 10 / 3 / rate);
        if (here.Most.SuperMissiles > 0)
            time = MathF.Min(time, MathF.Ceiling(health / 600) * 30);
        if (float.IsInfinity(time))
            return false;
        float perSecond = 10 * (1 - 0.6f * skill) / here.SuitFactor - 4 * (0.25f + 0.75f * skill);
        return Takes(ref supplies, here, MathF.Max(0, perSecond) * time);
    }

    public static bool Draygon(ref Supplies supplies, in Situation here)
    {
        const float goops = 1 / 15f, swoops = goops * 2;
        Holdings holdings = here.Holdings;
        bool gravity = holdings.Owns("gravity_suit"), morph = holdings.Owns("morph_ball"), plasma = holdings.Owns("plasma_beam");
        float health = 6000, skill = (float)here.Skill.Draygon, accuracy = 0.5f + 0.5f * skill, firing = 0.5f + 0.5f * skill;
        float rate = firing * (gravity ? 1 : 0.5f) * (morph ? 1 : 0.7f);
        float charged = (plasma ? swoops + goops * 3 : 0.5f * swoops + goops) * rate * Charged(holdings) * accuracy;

        float farming = 0.1f + 0.2f * skill + 0.7f * skill * skill;
        float farmed = farming * (plasma ? holdings.Owns("wave_beam") ? 11 : 10 : 7) * (gravity ? 1 : 0.6f);
        float energyRate = 160 / here.SuitFactor >= here.Most.Energy ? 0 : goops * farmed * (5 * 0.02f + 20 * 0.12f);
        float missileRate = goops * MathF.Min(farmed * 2 * 0.44f, here.Most.Missiles);
        float hits = 160 * (goops + swoops) * (gravity || morph
            ? MathF.Pow(1 - skill, 2) * (gravity && morph ? 0.5f : 1)
            : MathF.Pow(1 - 0.9f * skill, 0.5f));

        // Every super missile first.
        float supers = MathF.Min(health / 300 / accuracy, supplies.SuperMissilesAvailable(here.Most, here.Backwards));
        health -= supers * accuracy * 300;
        float time = supers / ((5 * goops + swoops) * rate);
        if (health > 0)
        {
            float missiles = (12 * goops + 3 * swoops) * rate, net = missiles - missileRate, damage = 100 * missiles * accuracy;
            float dead = health / damage;
            float spent = here.Most.Missiles == 0 ? 0 : net > 0 ? supplies.MissilesAvailable(here.Most, here.Backwards) / net : float.PositiveInfinity;
            float shooting = MathF.Min(dead, spent);
            time += shooting;
            health -= shooting * damage;
            if (spent < dead)
            {
                // On with missiles as they are farmed, or charged shots, whichever does more.
                float after = MathF.Max(here.Most.Missiles > 0 ? 100 * missileRate * accuracy : 0, charged);
                if (after == 0)
                    return false;
                time += health / after;
            }
        }

        // The ammunition is not counted: it is farmed, or picked up after.
        return Bears(here.Skill, time * firing * accuracy, 150, 240, 360)
            && Takes(ref supplies, here, MathF.Max(0, hits / here.SuitFactor - energyRate) * time);
    }

    public static bool Ridley(ref Supplies supplies, in Situation here, FightsRidley how)
    {
        Holdings holdings = here.Holdings;
        bool bottom = how.Stuck == "bottom", stuck = how.Stuck != "no", morph = holdings.Owns("morph_ball");
        float health = 18_000, time = 0, skill = (float)here.Skill.Ridley, accuracy = 0.8f + 0.2f * skill, rate = 0.15f + 0.85f * skill;
        float charged = Charged(holdings) * accuracy, missile = 100 * accuracy, bomb = 400 * accuracy;
        float superTime = (bottom ? 0.34f : 0.5f) / rate, chargeTime = (bottom ? 1.1f : 1.4f) / rate, missileTime = (bottom ? 0.17f : 0.34f) / rate, bombTime = (bottom ? 2.65f : 3) / rate;

        int supers = Spend(ref health, 600 * accuracy, supplies.SuperMissilesAvailable(here.Most, here.Backwards));
        time += supers * superTime;
        if (charged > 0 && charged / chargeTime >= missile / missileTime)
            time += Spend(ref health, charged, int.MaxValue) * chargeTime;
        int missiles = Spend(ref health, missile, supplies.MissilesAvailable(here.Most, here.Backwards));
        time += missiles * missileTime;
        if (charged > 0 && charged / chargeTime >= bomb / bombTime)
            time += Spend(ref health, charged, int.MaxValue) * chargeTime;
        int bombs = morph && how.WithPowerBombs ? Spend(ref health, bomb, supplies.PowerBombsAvailable(here.Most, here.Backwards)) : 0;
        time += bombs * bombTime;
        if (charged > 0)
            time += Spend(ref health, charged, int.MaxValue) * chargeTime;
        if (health > 0 || !supplies.UseSuperMissiles(supers, here.Most, here.Backwards) || !supplies.UseMissiles(missiles, here.Most, here.Backwards)
            || !supplies.UsePowerBombs(bombs, here.Most, here.Backwards) || !Bears(here.Skill, time * rate * accuracy * (stuck ? 1 : 1.15f), 120, 180, 360))
            return false;

        float hitRate = morph ? 0.5f - 0.5f * skill : holdings.Owns("screw_attack") ? 1 - skill : 1 - 0.8f * skill;
        float damage = (stuck ? 0 : 50) * hitRate * time;
        if (damage > Calamity)
            return false;
        int energy = (int)(damage / here.SuitFactor);
        if (here.InHeat && !how.GMode)
            energy += (int)((time + 16) * 15);
        return supplies.UseEnergy(energy, here.Most, here.Backwards);
    }

    public static bool Botwoon(ref Supplies supplies, in Situation here, bool second)
    {
        Holdings holdings = here.Holdings;
        float health = 1500, time = 0, skill = (float)here.Skill.Botwoon, rate = 0.3f + 0.7f * skill, full = Charged(holdings);
        float charged = full * (0.25f + 0.65f * skill), super = 300 * (0.3f + 0.7f * skill), missile = 100 * (0.2f + 0.7f * skill);
        int supers = 0, missiles = 0;
        // While he hits back, what does most at once; once he does not, what costs no ammunition.
        if (second ? full > 0 : full >= 450)
        {
            time += Spend(ref health, charged, int.MaxValue) * 3 / rate;
        }
        else if (second)
        {
            missiles = Spend(ref health, missile, supplies.MissilesAvailable(here.Most, here.Backwards));
            supers = Spend(ref health, super, supplies.SuperMissilesAvailable(here.Most, here.Backwards));
        }
        else
        {
            supers = Spend(ref health, super, supplies.SuperMissilesAvailable(here.Most, here.Backwards));
            missiles = Spend(ref health, missile, supplies.MissilesAvailable(here.Most, here.Backwards));
            time += (supers * 2 + missiles) / rate;
            if (full > 0)
                time += Spend(ref health, charged, int.MaxValue) * 3 / rate;
        }

        if (health > 0 || !supplies.UseSuperMissiles(supers, here.Most, here.Backwards) || !supplies.UseMissiles(missiles, here.Most, here.Backwards))
            return false;
        if (second)
            return true;
        (float worst, float best) = (holdings.Owns("morph_ball"), holdings.Owns("gravity_suit")) switch
        {
            (false, false) => (1, 0.25f),
            (false, true) => (0.8f, 0.2f),
            (true, false) => (0.7f, 0.125f),
            _ => (0.5f, 0f),
        };
        float hits = MathF.Round(0.1f * (worst * (1 - skill) + best * skill) * time, MidpointRounding.AwayFromZero);
        return Takes(ref supplies, here, hits * 96 / here.SuitFactor);
    }

    /// <summary>Mother Brain on her feet, her rainbow beam with it; a super missile does no more to her than on the cartridge.</summary>
    public static bool MotherBrain(ref Supplies supplies, in Situation here)
    {
        float health = 18_000, time = 0, skill = (float)here.Skill.MotherBrain, accuracy = 0.75f + 0.25f * skill, rate = 0.6f + 0.4f * skill;
        float full = Charged(here.Holdings), charged = full * accuracy;
        int supers = Spend(ref health, 300 * accuracy, supplies.SuperMissilesAvailable(here.Most, here.Backwards));
        time += supers * 0.35f / rate;
        if (full >= 500)
            time += Spend(ref health, charged, int.MaxValue) * 1.1f / rate;
        int missiles = Spend(ref health, 100 * accuracy, supplies.MissilesAvailable(here.Most, here.Backwards));
        time += missiles * 0.17f / rate;
        if (full > 0)
            time += Spend(ref health, charged, int.MaxValue) * 1.1f / rate;
        if (health > 0 || !supplies.UseSuperMissiles(supers, here.Most, here.Backwards) || !supplies.UseMissiles(missiles, here.Most, here.Backwards)
            || (time >= 180 && !here.Skill.Knows("canBeVeryPatient")))
            return false;
        float damage = 20 * (1 - skill) * time;
        // Her beam takes 300 of one in the Varia Suit and 600 of any other, who must have the tanks to live through it.
        bool varia = here.Holdings.Owns("varia_suit");
        return damage <= Calamity && here.Most.Energy >= (varia ? 151 : 301)
            && supplies.UseEnergy((int)(damage / here.SuitFactor) + (varia ? 300 : 600), here.Most, here.Backwards);
    }

    /// <summary>Whether the difficulty counts on the player bearing with a fight of <paramref name="seconds"/>.</summary>
    private static bool Bears(RandomizerSkill skill, float seconds, float patient, float veryPatient, float extremelyPatient) =>
        (seconds < patient || skill.Knows("canBePatient")) && (seconds < veryPatient || skill.Knows("canBeVeryPatient")) && (seconds < extremelyPatient || skill.Knows("canBeExtremelyPatient"));
}
