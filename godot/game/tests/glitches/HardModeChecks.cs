using Engine.Actors;
using Engine.Core;
using Engine.Input;
using Engine.Shared;
using Engine.Tests;
using Game.Data;
using Game.Settings;
using Godot;

namespace Game.Tests.Glitches;

/// <summary>
/// Hard mode (#3038): what VARIA's hard mode does to the damage she takes and deals, to drops and to save stations;
/// none of it on Normal, nor on Hard under TAS SYNC; and the page of difficulties a new game opens on.
/// </summary>
public sealed class HardModeChecks
{
    /// <summary>The most updates any one step of a check may take before it is taken to have failed.</summary>
    private const int Most = 400;

    /// <summary>A hit's damage is doubled before her suit halves it on Hard, and is not on Normal or under TAS SYNC.</summary>
    [Check]
    public void TheDamageSheTakesIsDoubledBeforeHerSuitLessensIt()
    {
        using var play = Play("hard_damage");
        Samus samus = play.Samus;
        var hit = new Hit(30, HitSide.Enemies, HitKind.Contact);
        Expect.Equal(30, samus.EnergyLostTo(hit));
        play.Session.Progress.Record(HardModeRules.Fact);
        Expect.Equal(60, samus.EnergyLostTo(hit));
        samus.Inventory.Grant(Equipment.VariaSuit);
        Expect.Equal(30, samus.EnergyLostTo(hit));
        PlayerSettings.TasSync.Set(play.Session.Options.Settings, true);
        Expect.Equal(15, samus.EnergyLostTo(hit));
    }

    /// <summary>
    /// On Hard, lava does a point an update and acid two, as VARIA's doubling of the part of a point leaves them; with
    /// the heat's quarter of a point gathered first, the heat's part is doubled with them.
    /// </summary>
    [Check]
    public void LavaAndAcidAddWhatVariasDoublingOfThePartOfAPointLeaves()
    {
        using var play = Play("hard_liquids");
        GameSession session = play.Session;
        Expect.Equal(50, HardModeRules.LiquidAdds(session, 0, 50));
        Expect.Equal(150, HardModeRules.LiquidAdds(session, 25, 150));
        session.Progress.Record(HardModeRules.Fact);
        Expect.Equal(100, HardModeRules.LiquidAdds(session, 0, 50));
        Expect.Equal(200, HardModeRules.LiquidAdds(session, 0, 150));
        Expect.Equal(125, HardModeRules.LiquidAdds(session, 25, 50));
        Expect.Equal(225, HardModeRules.LiquidAdds(session, 25, 150));
        PlayerSettings.TasSync.Set(session.Options.Settings, true);
        Expect.Equal(50, HardModeRules.LiquidAdds(session, 0, 50));
    }

    /// <summary>
    /// On Hard her beams, Missiles, Super Missiles and bombs do half their damage, rounded up; her Power Bombs and her
    /// body's attacks do all of it, as do the enemies' own hits.
    /// </summary>
    [Check]
    public void HerShotsDoHalfTheirDamageRoundedUp()
    {
        using var play = Play("hard_shots");
        GameSession session = play.Session;
        Hit Of(int damage, string kind, HitSide side = HitSide.Player) => new(damage, side, new HitKind(kind));
        Expect.Equal(3, HardModeRules.DamageToEnemies(session, Of(3, HitKinds.Beam)));
        session.Progress.Record(HardModeRules.Fact);
        Expect.Equal(2, HardModeRules.DamageToEnemies(session, Of(3, HitKinds.Beam)));
        Expect.Equal(1, HardModeRules.DamageToEnemies(session, Of(1, HitKinds.Beam)));
        Expect.Equal(50, HardModeRules.DamageToEnemies(session, Of(100, HitKinds.Missile)));
        Expect.Equal(150, HardModeRules.DamageToEnemies(session, Of(300, HitKinds.SuperMissile)));
        Expect.Equal(15, HardModeRules.DamageToEnemies(session, Of(30, HitKinds.Bomb)));
        Expect.Equal(200, HardModeRules.DamageToEnemies(session, Of(200, HitKinds.PowerBomb)));
        Expect.Equal(2000, HardModeRules.DamageToEnemies(session, Of(2000, HitKinds.ScrewAttack)));
        Expect.Equal(3, HardModeRules.DamageToEnemies(session, Of(3, HitKinds.Beam, HitSide.Enemies)));
        Expect.Equal(3, session.Definition.DamageToEnemies(session, Of(5, HitKinds.Beam)));
    }

    /// <summary>
    /// On Hard no energy is left by a drop, a Missile drop gives one in place of two, and Super Missiles and Power Bombs
    /// are left as they are; on Normal every drop is left as rolled.
    /// </summary>
    [Check]
    public void DropsLeaveNoEnergyAndHalfTheMissiles()
    {
        using var play = Play("hard_drops");
        GameSession session = play.Session;
        PickupType Read(string name) => PickupType.Read(session.Content, $"pickups/{name}.json");
        PickupType small = Read("small_energy"), big = Read("big_energy"), missile = Read("missile"), super = Read("super_missile"), bomb = Read("power_bomb");
        foreach (PickupType each in new[] { small, big, missile, super, bomb })
            Expect.True(ReferenceEquals(each, session.Definition.DropLeft(session, each)), $"on Normal {each.Name} is left as rolled");
        session.Progress.Record(HardModeRules.Fact);
        Expect.True(session.Definition.DropLeft(session, small) is null, "on Hard small energy is not left");
        Expect.True(session.Definition.DropLeft(session, big) is null, "on Hard big energy is not left");
        PickupType halved = session.Definition.DropLeft(session, missile) ?? throw new CheckFailedException("on Hard a Missile drop is left");
        Expect.Equal(missile.Quantity / 2, halved.Quantity);
        Expect.Equal(1, halved.Quantity);
        Expect.True(ReferenceEquals(super, session.Definition.DropLeft(session, super)), "on Hard a Super Missile drop is left as rolled");
        Expect.True(ReferenceEquals(bomb, session.Definition.DropLeft(session, bomb)), "on Hard a Power Bomb drop is left as rolled");
    }

    /// <summary>
    /// On Hard a save station holds her and fills her energy and reserve by five an update and her ammunition by two,
    /// and asks to save only once all of it is full; on Normal, and on Hard under TAS SYNC, it asks at once.
    /// </summary>
    [Check]
    public void OnHardASaveStationRefillsHerBeforeItAsks()
    {
        (bool askedAtOnce, IReadOnlyList<int> rises, int[] atAsking) = UseSaveStation(hard: true, tasSync: false);
        Expect.False(askedAtOnce, "on Hard the station does not ask on the update it takes her");
        Expect.True(rises.All(rise => rise == 5 || rise == 0), $"while held her energy rises by five an update or is full: {string.Join(" ", rises)}");
        Expect.Equal("200 100 10 5 4", string.Join(" ", atAsking));

        (askedAtOnce, _, atAsking) = UseSaveStation(hard: false, tasSync: false);
        Expect.True(askedAtOnce, "on Normal the station asks on the update it takes her");
        Expect.Equal("20 0 0 0 0", string.Join(" ", atAsking));

        (askedAtOnce, _, atAsking) = UseSaveStation(hard: true, tasSync: true);
        Expect.True(askedAtOnce, "on Hard under TAS SYNC the station asks on the update it takes her");
        Expect.Equal("20 0 0 0 0", string.Join(" ", atAsking));
    }

    /// <summary>
    /// A new game opens on the page of difficulties, but under TAS SYNC on the opening; a game saved on Hard is read as
    /// on Hard, and one saved without it as on Normal.
    /// </summary>
    [Check]
    public void ANewGameOpensOnItsDifficultiesAndAGameSavedOnHardIsReadSo()
    {
        using var play = Play("hard_new_game");
        GameSession session = play.Session;
        GameMode first = session.Definition.CreateModeForNewGame(session);
        Expect.True(first is Menus.DifficultyMode, $"a new game opens on the page of difficulties, not {first.GetType().Name}");
        first.Free();
        PlayerSettings.TasSync.Set(session.Options.Settings, true);
        first = session.Definition.CreateModeForNewGame(session);
        Expect.True(first is Cinematics.Intro, $"under TAS SYNC a new game opens on the opening, not {first.GetType().Name}");
        first.Free();

        Expect.True(HardModeRules.IsOn(new SaveData { Facts = [HardModeRules.Fact] }), "a game saved on Hard is on Hard");
        Expect.False(HardModeRules.IsOn(new SaveData()), "a game saved without a difficulty is on Normal");
    }

    /// <summary>
    /// Has her stand still on a save station with energy 20 of 200, an empty reserve of 100, no Missiles of 10, no Super
    /// Missiles of 5 and no Power Bombs of 4, until it asks to save: whether it asked on the update it took her, how her
    /// energy rose on each update it held her, and her five amounts as it asked.
    /// </summary>
    private static (bool AskedAtOnce, IReadOnlyList<int> Rises, int[] AtAsking) UseSaveStation(bool hard, bool tasSync)
    {
        GlitchRoom room = GlitchRoom.Open("hard_save", 16, 16, (_, down) => down == 10) with
        {
            Furnishing = () =>
            {
                var station = ResourceLoader.Load<PackedScene>("res://game/objects/station/save_station.tscn").Instantiate<Engine.World.Objects.Station>();
                station.Position = PixelPosition.FromWhole(8 * 16 + 8, 10 * 16 - station.Size.Y);
                return [station];
            },
        };
        using var play = new GlitchPlay(room, PixelPosition.FromWhole(40, 40), Facing.Right);
        if (hard)
            play.Session.Progress.Record(HardModeRules.Fact);
        PlayerSettings.TasSync.Set(play.Session.Options.Settings, tasSync);
        Samus samus = play.Samus;
        Inventory inventory = samus.Inventory;
        string[] amounts = [Amounts.Energy, Amounts.ReserveEnergy, Amounts.Missiles, Amounts.SuperMissiles, Amounts.PowerBombs];
        foreach ((string amount, int capacity) in amounts.Zip(new[] { 200, 100, 10, 5, 4 }))
            inventory.SetCapacity(amount, capacity);
        inventory.Lose(Amounts.Energy, inventory.Amount(Amounts.Energy) - 20);
        foreach (string amount in amounts.Skip(1))
            inventory.Lose(amount, inventory.Amount(amount));

        samus.ChangeState(new StandingState());
        samus.Position = PixelPosition.FromWhole(136, 160 - samus.HalfHeight);
        var rises = new List<int>();
        bool held = false, askedAtOnce = false;
        for (int update = 1; update <= Most; update++)
        {
            int before = inventory.Amount(Amounts.Energy);
            play.Step();
            bool asked = play.Session.Mode is not PlayingMode;
            if (asked)
            {
                askedAtOnce = !held;
                return (askedAtOnce, rises, [.. amounts.Select(inventory.Amount)]);
            }

            if (samus.State is UsingStationState)
            {
                if (held)
                    rises.Add(inventory.Amount(Amounts.Energy) - before);
                held = true;
            }
        }

        throw new CheckFailedException($"The save station did not ask within {Most} updates (hard {hard}, TAS SYNC {tasSync}).");
    }

    /// <summary>Play in a plain room, with TAS SYNC off, which the checks' play has on as the harnesses that play recordings do.</summary>
    private static GlitchPlay Play(string name)
    {
        var play = new GlitchPlay(GlitchRoom.Open(name, 16, 16, (_, row) => row == 12), PixelPosition.FromWhole(128, 171), Facing.Right);
        PlayerSettings.TasSync.Set(play.Session.Options.Settings, false);
        return play;
    }
}
