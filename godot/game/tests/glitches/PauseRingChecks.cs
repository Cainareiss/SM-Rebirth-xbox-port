using Engine.Core;
using Engine.Input;
using Engine.Shared;
using Engine.Tests;
using Game.Data;
using Game.Menus;

namespace Game.Tests.Glitches;

/// <summary>
/// The pause screen's pages turn in a ring, map, equipment, options (#4438): R forward and L back, the cartridge's
/// own turns kept, so that only the presses the cartridge does nothing with reach the options.
/// </summary>
public sealed class PauseRingChecks
{
    /// <summary>The most updates any one step of the check may take before it is taken to have failed.</summary>
    private const int Most = 400;

    /// <summary>
    /// Paused on the map: L held opens the options; R from the options turns back to the pause screen; R held there
    /// turns to the equipment as the cartridge does, and on to the options; L from the options turns back to the pause
    /// screen; item select over it opens the options too.
    /// </summary>
    [Check]
    public void RAndLTurnThePauseScreensPagesInARingWithTheOptions()
    {
        GlitchRoom room = GlitchRoom.Open("pause_ring", 16, 16, (_, row) => row == 12);
        using var play = new GlitchPlay(room, PixelPosition.FromWhole(128, 171), Facing.Right);
        play.Step(GameAction.Pause);
        StepUntil(play, () => play.Session.Mode is PauseScreen { Doing: PauseScreen.Phase.InUse }, [], "the pause screen comes into use");
        // The options fade in as a page of the pause screen does, and take no input until they have.
        int fadeIn = ((PauseScreen)play.Session.Mode).PageFade.InUpdates;

        // L does nothing on the cartridge's map: held, it turns back round the ring to the options.
        StepUntil(play, () => play.Session.Mode is OptionsMenuMode, [Actions.AngleDown], "L held on the map opens the options");
        play.Steps(fadeIn);

        // R from the options turns forward to the map, once they have faded out as a page does.
        play.Step(Actions.AngleUp);
        StepUntil(play, () => play.Session.Mode is PauseScreen, [], "R pressed in the options turns to the pause screen's map");

        // R held turns to the equipment, as on the cartridge, and on to the options, which R does nothing on there.
        int toOptions = StepUntil(play, () => play.Session.Mode is OptionsMenuMode, [Actions.AngleUp], "R held from the map turns through the equipment to the options");
        Expect.True(toOptions > 1, "the turn to the equipment came first");
        play.Steps(fadeIn);

        // L from the options turns back to the equipment.
        play.Step();
        play.Step(Actions.AngleDown);
        StepUntil(play, () => play.Session.Mode is PauseScreen, [], "L pressed in the options turns to the pause screen's equipment");

        // Item select on the pause screen opens the tester's debug page alone, not the settings (#4553, #4572), and item
        // select there hands back to the pause screen.
        play.Step();
        StepUntil(play, () => play.Session.Mode is PauseScreen { Doing: PauseScreen.Phase.InUse }, [], "the pause screen is in use again");
        // Its page fades in from the turn, as it does turning from its own pages, and takes no input until it has.
        play.Steps(2 * fadeIn);
        play.Step(Actions.ItemSelect);
        Expect.True(play.Session.Mode is OptionsMenuMode, "item select on the pause screen opens the debug page");
        play.Step();
        play.Step(Actions.ItemSelect);
        StepUntil(play, () => play.Session.Mode is PauseScreen, [], "item select on the debug page hands back to the pause screen");
    }

    /// <summary>Cancel does not leave the pause screen's CONFIG page: while paused it leaves no menu (#4752).</summary>
    [Check]
    public void CancelDoesNotLeaveTheConfigPage()
    {
        GlitchRoom room = GlitchRoom.Open("pause_ring", 16, 16, (_, row) => row == 12);
        using var play = new GlitchPlay(room, PixelPosition.FromWhole(128, 171), Facing.Right);
        play.Step(GameAction.Pause);
        StepUntil(play, () => play.Session.Mode is PauseScreen { Doing: PauseScreen.Phase.InUse }, [], "the pause screen comes into use");
        PageFade fade = ((PauseScreen)play.Session.Mode).PageFade;
        StepUntil(play, () => play.Session.Mode is OptionsMenuMode, [Actions.AngleDown], "L held on the map opens the options");
        play.Steps(fade.InUpdates);

        play.Step(GameAction.Cancel);
        play.Steps(fade.OutUpdates + fade.InUpdates + 2);
        Expect.True(play.Session.Mode is OptionsMenuMode, $"cancel left the CONFIG page for {play.Session.Mode.GetType().Name}");
    }

    /// <summary>
    /// Item select does not leave the pause screen's CONFIG page either, alone or on the confirm button it may be mapped
    /// to: it turned back to the map, so that confirming a row there left it (only Start, L and R leave a page of the ring).
    /// </summary>
    [Check]
    public void ItemSelectDoesNotLeaveTheConfigPage()
    {
        GlitchRoom room = GlitchRoom.Open("pause_ring", 16, 16, (_, row) => row == 12);
        using var play = new GlitchPlay(room, PixelPosition.FromWhole(128, 171), Facing.Right);
        play.Step(GameAction.Pause);
        StepUntil(play, () => play.Session.Mode is PauseScreen { Doing: PauseScreen.Phase.InUse }, [], "the pause screen comes into use");
        PageFade fade = ((PauseScreen)play.Session.Mode).PageFade;
        StepUntil(play, () => play.Session.Mode is OptionsMenuMode, [Actions.AngleDown], "L held on the map opens the options");
        play.Steps(fade.InUpdates);

        play.Step(Actions.ItemSelect);
        play.Steps(fade.OutUpdates + fade.InUpdates + 2);
        Expect.True(play.Session.Mode is OptionsMenuMode, $"item select left the CONFIG page for {play.Session.Mode.GetType().Name}");

        // MAPPING confirmed on the button item select is mapped to opens its page, as the player reported it did not.
        var options = (OptionsMenuMode)play.Session.Mode;
        play.PointAt(Shown(play, options, "menu_mapping"), press: false);
        play.Step(GameAction.Confirm, Actions.ItemSelect);
        play.Steps(fade.OutUpdates + fade.InUpdates + 2);
        Expect.True(play.Session.Mode is OptionsMenuMode, $"confirm on item select's button left the CONFIG page for {play.Session.Mode.GetType().Name}");
        Expect.True(Shows(play, options, "menu_reset_to_default"), "confirm on item select's button opened MAPPING");
    }

    /// <summary>
    /// On the pause screen's own pages, item select mapped to the confirm button is confirm: it opens no debug page,
    /// where item select alone does.
    /// </summary>
    [Check]
    public void ItemSelectOnTheConfirmButtonDoesNotOpenTheDebugPage()
    {
        GlitchRoom room = GlitchRoom.Open("pause_ring", 16, 16, (_, row) => row == 12);
        using var play = new GlitchPlay(room, PixelPosition.FromWhole(128, 171), Facing.Right);
        play.Step(GameAction.Pause);
        StepUntil(play, () => play.Session.Mode is PauseScreen { Doing: PauseScreen.Phase.InUse }, [], "the pause screen comes into use");
        play.Steps(((PauseScreen)play.Session.Mode).PageFade.InUpdates);

        play.Step(GameAction.Confirm, Actions.ItemSelect);
        Expect.True(play.Session.Mode is PauseScreen, $"confirm on item select's button opened {play.Session.Mode.GetType().Name}");
        play.Step();
        play.Step(Actions.ItemSelect);
        Expect.True(play.Session.Mode is OptionsMenuMode, "item select alone opens the debug page");
    }

    /// <summary>
    /// On the pause screen, going back from a page two deep, ADVANCED within GAMEPAD within CONTROLS as TOUCH MAPPING is
    /// within TOUCH on Android, comes back to the page that opened it, on its row; it crashed the game, looking for that
    /// row on the CONFIG page (#4863).
    /// </summary>
    [Check]
    public void BackFromAPageTwoDeepComesBackToThePageThatOpenedIt()
    {
        GlitchRoom room = GlitchRoom.Open("pause_ring", 16, 16, (_, row) => row == 12);
        using var play = new GlitchPlay(room, PixelPosition.FromWhole(128, 171), Facing.Right);
        play.Step(GameAction.Pause);
        StepUntil(play, () => play.Session.Mode is PauseScreen { Doing: PauseScreen.Phase.InUse }, [], "the pause screen comes into use");
        int fadeIn = ((PauseScreen)play.Session.Mode).PageFade.InUpdates;
        StepUntil(play, () => play.Session.Mode is OptionsMenuMode, [Actions.AngleDown], "L held on the map opens the options");
        play.Steps(fadeIn);
        var options = (OptionsMenuMode)play.Session.Mode;

        play.PointAt(Shown(play, options, "menu_gamepad"), press: true);
        play.Step();
        play.PointAt(Shown(play, options, "menu_advanced"), press: true);
        play.Step();
        Expect.True(Shows(play, options, "menu_continue"), "ADVANCED is open");
        play.Step(GameAction.Cancel);
        play.Step();
        Expect.True(play.Session.Mode is OptionsMenuMode, $"back left the options for {play.Session.Mode.GetType().Name}");
        Expect.True(Shows(play, options, "menu_advanced") && !Shows(play, options, "menu_continue"), "back came to GAMEPAD, which opened ADVANCED");
    }

    /// <summary>The label <paramref name="options"/> shows with the words named <paramref name="words"/>, a page's opener with its mark after them.</summary>
    private static Godot.Label Shown(GlitchPlay play, OptionsMenuMode options, string words) =>
        options.FindChildren("*", "Label", true, false).OfType<Godot.Label>().FirstOrDefault(label => IsOf(play, label, words))
        ?? throw new CheckFailedException($"The options show no {play.Session.Text.Get(words)}.");

    /// <summary>Whether <paramref name="options"/> shows the words named <paramref name="words"/>.</summary>
    private static bool Shows(GlitchPlay play, OptionsMenuMode options, string words) =>
        options.FindChildren("*", "Label", true, false).OfType<Godot.Label>().Any(label => IsOf(play, label, words));

    /// <summary>
    /// Whether <paramref name="label"/> is shown with the words named <paramref name="words"/>, an opener's mark after them
    /// or not: one of a page laid out before, let go of but not yet freed, as no frame passes between a check's updates, is not.
    /// </summary>
    private static bool IsOf(GlitchPlay play, Godot.Label label, string words)
    {
        for (Godot.Node? node = label; node is not null; node = node.GetParent())
        {
            if (node.IsQueuedForDeletion())
                return false;
        }

        return label.IsVisibleInTree() && label.Text.TrimEnd(' ', '>') == play.Session.Text.Get(words);
    }

    /// <summary>
    /// QUIT TO TITLE leaves the game's own layer of settings behind with the game: the title, and the options laid over
    /// it, go by the player's own settings alone, so that what the game had changed can be changed there (#4707).
    /// </summary>
    [Check]
    public void QuittingToTheTitleForgetsTheGamesSettings()
    {
        GlitchRoom room = GlitchRoom.Open("pause_ring", 16, 16, (_, row) => row == 12);
        using var play = new GlitchPlay(room, PixelPosition.FromWhole(128, 171), Facing.Right);
        play.Session.GameLayer[Game.Settings.PlayerSettings.Moonwalk.Name] = "true";
        play.Step(GameAction.Pause);
        StepUntil(play, () => play.Session.Mode is PauseScreen { Doing: PauseScreen.Phase.InUse }, [], "the pause screen comes into use");
        int fadeIn = ((PauseScreen)play.Session.Mode).PageFade.InUpdates;
        StepUntil(play, () => play.Session.Mode is OptionsMenuMode, [Actions.AngleDown], "L held on the map opens the options");
        play.Steps(fadeIn);

        // QUIT TO TITLE is the page's last row, up from the first.
        play.Step(GameAction.MenuUp);
        play.Step();
        play.Step(GameAction.Confirm);
        StepUntil(play, () => play.Session.Mode is TitleMode, [], "QUIT TO TITLE goes to the title");
        Expect.Equal(0, play.Session.GameLayer.Count, "the game's settings are gone with it");
        Expect.False(Game.Settings.PlayerSettings.Moonwalk.In(play.Session.Settings), "MOONWALK is the player's own again");
    }

    /// <summary>Plays updates with <paramref name="held"/> held until <paramref name="done"/>; returns how many it took.</summary>
    private static int StepUntil(GlitchPlay play, Func<bool> done, GameAction[] held, string what)
    {
        for (int update = 1; update <= Most; update++)
        {
            play.Step(held);
            if (done())
                return update;
        }

        throw new CheckFailedException($"Not seen within {Most} updates: {what}.");
    }
}
