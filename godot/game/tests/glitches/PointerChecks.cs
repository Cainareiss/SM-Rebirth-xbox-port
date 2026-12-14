using Engine.Core;
using Engine.Shared;
using Engine.Tests;
using Engine.Ui;
using Game.Data;
using Godot;

namespace Game.Tests.Glitches;

/// <summary>
/// The pointer presses the HUD's controls and turns the pause screen's pages (#4627): her energy pauses on the
/// equipment page, the map pauses on the map, an item's icon chooses the item and pressed again puts it away, and a
/// side of the pause screen's bar turns to the page it names.
/// </summary>
public sealed class PointerChecks
{
    /// <summary>The most updates any one step of a check may take before it is taken to have failed.</summary>
    private const int Most = 400;

    /// <summary>Her energy on the HUD, pressed, pauses the game on the equipment page, where it would open on the map.</summary>
    [Check]
    public void TheHudsEnergyPausesOnTheEquipmentPage()
    {
        using GlitchPlay play = Play();
        play.PointAt(HudControl(play, "EnergyControl"), press: true);
        PauseScreen pause = StepUntilInUse(play);
        Expect.True(ShowsEquipment(pause), "the pause opened on the equipment page");
    }

    /// <summary>The map on the HUD, pressed, pauses the game as the pause button does: on the map.</summary>
    [Check]
    public void TheHudsMapPausesOnTheMap()
    {
        using GlitchPlay play = Play();
        play.PointAt(HudControl(play, "MapControl"), press: true);
        PauseScreen pause = StepUntilInUse(play);
        Expect.False(ShowsEquipment(pause), "the pause opened on the map page");
    }

    /// <summary>
    /// An item's icon on the HUD, pressed, chooses the item; pressed again, puts it away for the beam. Moved onto and not
    /// pressed, it chooses nothing.
    /// </summary>
    [Check]
    public void AnItemsIconChoosesItAndPressedAgainPutsItAway()
    {
        using GlitchPlay play = Play();
        // The HUD is pressed by nothing while play is held to the cartridge's, as the checks' play is.
        Game.Settings.PlayerSettings.TasSync.Set(play.Session.Options.Settings, false);
        play.Samus.Inventory.SetCapacity(Amounts.Missiles, 5);
        play.Samus.Inventory.Fill(Amounts.Missiles);
        play.Step();

        Control missiles = HudControl(play, $"{Amounts.Missiles}Control");
        play.PointAt(missiles, press: false);
        Expect.Equal("", play.Samus.Selected, "moved onto, the icon chose nothing");
        play.PointAt(missiles, press: true);
        Expect.Equal(Amounts.Missiles, play.Samus.Selected, "pressed, the icon chose the missiles");
        play.PointAt(missiles, press: true);
        Expect.Equal("", play.Samus.Selected, "pressed again, it put them away");
    }

    /// <summary>On the pause screen's map, the bar's side that names the equipment, pressed, turns to the equipment page.</summary>
    [Check]
    public void ASideOfThePauseScreensBarTurnsToItsPage()
    {
        using GlitchPlay play = Play();
        play.Step(Engine.Input.GameAction.Pause);
        PauseScreen pause = StepUntilInUse(play);
        Expect.False(ShowsEquipment(pause), "the pause opened on the map page");

        var side = (Control)(pause.FindChild("EquipmentSide", recursive: true, owned: false)
            ?? throw new CheckFailedException("The pause screen's bar shows no side for the equipment."));
        play.PointAt(side, press: true);
        StepUntil(play, () => ShowsEquipment(pause), "the bar's side turns to the equipment page");
    }

    /// <summary>The middle of the pause screen's bar, its EXIT and START, pressed, leaves the pause as START does (#4848).</summary>
    [Check]
    public void TheMiddleOfThePauseScreensBarLeaves()
    {
        using GlitchPlay play = Play();
        play.Step(Engine.Input.GameAction.Pause);
        PauseScreen pause = StepUntilInUse(play);
        var exit = (Control)(pause.FindChild("ExitSide", recursive: true, owned: false)
            ?? throw new CheckFailedException("The pause screen's bar shows no way out."));
        play.PointAt(exit, press: true);
        StepUntil(play, () => play.Session.Mode is PlayingMode, "the bar's middle leaves the pause for play");
    }

    /// <summary>Play on a floor, Samus standing on it.</summary>
    private static GlitchPlay Play() =>
        new(GlitchRoom.Open("pointer", 16, 16, (_, row) => row == 12), PixelPosition.FromWhole(128, 171), Facing.Right);

    /// <summary>The HUD's control named <paramref name="name"/>.</summary>
    private static Control HudControl(GlitchPlay play, string name)
    {
        GameHud hud = (play.Session.Mode as PlayingMode ?? throw new CheckFailedException("The game is not in play.")).Hud
            ?? throw new CheckFailedException("Play shows no HUD.");
        return hud.GetNode<Control>(name);
    }

    /// <summary>Whether the pause screen shows its equipment page.</summary>
    private static bool ShowsEquipment(PauseScreen pause) => pause.FindChild("Equipment", recursive: true, owned: false) is not null;

    /// <summary>Plays updates until the pause screen is in use, and gives it.</summary>
    private static PauseScreen StepUntilInUse(GlitchPlay play)
    {
        StepUntil(play, () => play.Session.Mode is PauseScreen { Doing: PauseScreen.Phase.InUse }, "the pause screen comes into use");
        return (PauseScreen)play.Session.Mode;
    }

    /// <summary>Plays updates with nothing held until <paramref name="done"/>.</summary>
    private static void StepUntil(GlitchPlay play, Func<bool> done, string what)
    {
        for (int update = 1; update <= Most; update++)
        {
            play.Step();
            if (done())
                return;
        }

        throw new CheckFailedException($"Not seen within {Most} updates: {what}.");
    }
}
