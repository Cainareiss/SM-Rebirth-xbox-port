using Engine.Actors;
using Engine.Core;
using Engine.Shared;
using Engine.World.Objects;
using Game.Data;

namespace Game.Settings;

/// <summary>
/// What hard mode does (#3038): everything VARIA's hard mode does (RandomMetroidSolver at 5ce97e1,
/// <c>patches/common/src/hard_mode.asm</c> and <c>HardMode/</c>), its refill at save stations
/// (<c>refill_before_save.asm</c>), and no energy dropped at all, which the owner asked for beyond VARIA. It is chosen as
/// a file is made and recorded as a fact of the game, kept with its save (<see cref="Fact"/>), and like every option that
/// changes play it is set aside while play is held to the cartridge's (<see cref="CartridgePlay"/>): then the game is the
/// cartridge's.
/// </summary>
public static class HardModeRules
{
    /// <summary>How much of her energy and of her reserve a save station fills on each update, as VARIA's refill does.</summary>
    public const int EnergyFilledEachUpdate = 5;

    /// <summary>How many of her Missiles, Super Missiles and Power Bombs a save station fills on each update.</summary>
    public const int SuppliesFilledEachUpdate = 2;

    /// <summary>How many 65536ths of a point of energy one point is: the cartridge keeps parts of a point so.</summary>
    private const int PartsPerPoint = 0x10000;

    /// <summary>The hit kinds of her shots, whose damage VARIA halves where an enemy is shot ($A0:A6DE): beams, Missiles, Super Missiles and bombs.</summary>
    private static readonly HitKind[] HerShots =
        [new(HitKinds.Beam), new(HitKinds.Missile), new(HitKinds.SuperMissile), new(HitKinds.Bomb)];

    /// <summary>The fact a game on Hard records as it begins (#3038).</summary>
    public const string Fact = "hard mode";

    /// <summary>What a save made before v2.0.0 kept among its own settings for a game on Hard (<see cref="SaveData.OldSettings"/>).</summary>
    private const string OldSetting = "hard_mode";

    /// <summary>Whether hard mode holds in <paramref name="session"/> now: the game is on Hard, and play is not held to the cartridge's.</summary>
    public static bool Holds(GameSession session)
    {
        ArgumentNullException.ThrowIfNull(session);
        return session.Progress.Has(Fact) && !CartridgePlay.Holds(session);
    }

    /// <summary>Whether the game saved as <paramref name="save"/> is on Hard: it recorded so, or kept so among its old settings.</summary>
    public static bool IsOn(SaveData save)
    {
        ArgumentNullException.ThrowIfNull(save);
        return save.Facts.Contains(Fact) || save.OldSettings.GetValueOrDefault(OldSetting) == SettingValues.Written(true);
    }

    /// <summary>A game saved on Hard before v2.0.0, kept so among its old settings, records it as it is loaded, and keeps it with its next save (#4647).</summary>
    public static void TakeUp(GameSession session, SaveData save)
    {
        ArgumentNullException.ThrowIfNull(session);
        if (IsOn(save))
            session.Progress.Record(Fact);
    }

    /// <summary>
    /// The damage a hit does her before her suit lessens it: doubled in hard mode, as VARIA doubles it ahead of the
    /// suits' division ($A0:A45E). Spikes are hits here, and VARIA doubles theirs too ($94:8EAF, $94:8EEA, $94:8F25,
    /// $94:9886).
    /// </summary>
    public static int DamageToSamus(GameSession session, int damage) => Holds(session) ? damage * 2 : damage;

    /// <summary>
    /// What a liquid that does <paramref name="hundredths"/> adds to the update's ongoing damage, which has gathered
    /// <paramref name="gathered"/> before it. In hard mode VARIA doubles the part of a point the cartridge holds once the
    /// liquid's part is added ($90:81FE for lava, $90:8240 for acid): the part is shifted up a place, what is shifted out
    /// of it is a point added to the whole, and the whole the liquid adds is not doubled. Lava alone does a point an
    /// update in place of half a point; acid two in place of one and a half.
    /// </summary>
    public static int LiquidAdds(GameSession session, int gathered, int hundredths)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(gathered);
        ArgumentOutOfRangeException.ThrowIfNegative(hundredths);
        if (!Holds(session))
            return hundredths;
        long before = PartsOf(gathered), liquid = PartsOf(hundredths);

        // The parts are added as one word: a point carried out of the addition is lost to the shift that follows it.
        long part = ((before % PartsPerPoint) + (liquid % PartsPerPoint)) % PartsPerPoint;
        long shifted = part << 1;
        long whole = (before / PartsPerPoint) + (liquid / PartsPerPoint) + (shifted / PartsPerPoint);
        long after = whole * PartsPerPoint + (shifted % PartsPerPoint);
        return HundredthsOf(after) - gathered;
    }

    /// <summary>
    /// The damage a hit brings to an enemy: one of her shots in hard mode has half of its damage, rounded down, taken
    /// off ($A0:A6E4), so it does half, rounded up. Her body's attacks, her grapple and her Power Bombs are not halved.
    /// </summary>
    public static int DamageToEnemies(GameSession session, Hit hit)
    {
        ArgumentNullException.ThrowIfNull(hit);
        if (hit.Side != HitSide.Player || !hit.CarriesAny(HerShots) || !Holds(session))
            return hit.Damage;
        return hit.Damage - hit.Damage / 2;
    }

    /// <summary>
    /// What a drop rolled as <paramref name="rolled"/> leaves: in hard mode, no energy at all, and a Missile drop that
    /// gives half, rounded down, as VARIA halves it ($86:F0EB). Super Missiles and Power Bombs are left as they are, as
    /// VARIA leaves them ($86:F0DC, $86:F0FA).
    /// </summary>
    public static PickupType? DropLeft(GameSession session, PickupType rolled)
    {
        ArgumentNullException.ThrowIfNull(rolled);
        if (!Holds(session))
            return rolled;
        return rolled.AddsTo switch
        {
            Amounts.Energy => null,
            Amounts.Missiles => rolled.WithQuantity(rolled.Quantity / 2),
            _ => rolled,
        };
    }

    /// <summary>
    /// What a save station does with Samus in hard mode before it asks to save, as VARIA's refill does it: she is held
    /// in the saving pose, the low-energy warning is turned off, and on each update her energy and her reserve fill by
    /// <see cref="EnergyFilledEachUpdate"/> and her Missiles, Super Missiles and Power Bombs by
    /// <see cref="SuppliesFilledEachUpdate"/>. It asks on the first update that finds all five full, which is the first
    /// when she comes full.
    /// </summary>
    public sealed class SaveRefill : IStationPrelude
    {
        private readonly Inventory _inventory;

        /// <summary>The refill of <paramref name="samus"/>, its warning turned off as it begins.</summary>
        public SaveRefill(Samus samus)
        {
            ArgumentNullException.ThrowIfNull(samus);
            _inventory = samus.Inventory;
            samus.SilenceLowEnergyWarning();
        }

        /// <inheritdoc/>
        public bool Continues()
        {
            bool filling = Fill(Amounts.Energy, EnergyFilledEachUpdate);
            filling |= Fill(Amounts.ReserveEnergy, EnergyFilledEachUpdate);
            filling |= Fill(Amounts.Missiles, SuppliesFilledEachUpdate);
            filling |= Fill(Amounts.SuperMissiles, SuppliesFilledEachUpdate);
            filling |= Fill(Amounts.PowerBombs, SuppliesFilledEachUpdate);
            return filling;
        }

        /// <summary>Fills one amount by <paramref name="by"/>, no further than full; whether it was not yet full.</summary>
        private bool Fill(string amount, int by)
        {
            if (_inventory.IsFull(amount))
                return false;
            _inventory.Add(amount, by);
            return true;
        }
    }

    private static long PartsOf(int hundredths)
    {
        long scaled = (long)hundredths * PartsPerPoint;
        if (scaled % 100 != 0)
            throw new ArgumentOutOfRangeException(nameof(hundredths), hundredths, "Ongoing damage is a whole number of 65536ths of a point.");
        return scaled / 100;
    }

    private static int HundredthsOf(long parts)
    {
        long scaled = parts * 100;
        if (scaled % PartsPerPoint != 0)
            throw new InvalidOperationException($"{parts} 65536ths of a point is no whole number of hundredths.");
        return checked((int)(scaled / PartsPerPoint));
    }
}
