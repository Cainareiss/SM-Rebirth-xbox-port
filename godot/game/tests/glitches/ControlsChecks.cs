using Engine.Actors;
using Engine.Core;
using Engine.Input;
using Engine.Shared;
using Engine.Tests;
using Game.Data;
using Game.Menus;
using Game.Settings;

namespace Game.Tests.Glitches;

/// <summary>
/// The Controls page: AUTO RUN (#4290), the control STYLE's item buttons (#4295) and the button mapping (#4294). Each is
/// set aside under TAS SYNC.
/// </summary>
public sealed class ControlsChecks
{
    /// <summary>A flat room to stand in.</summary>
    private static GlitchRoom Floor() => GlitchRoom.Open("controls_floor", 32, 16, (_, row) => row >= 14);

    /// <summary>A play on the floor with TAS SYNC off, Samus with Missiles and Super Missiles, and the style <paramref name="style"/>.</summary>
    private static GlitchPlay Standing(GlitchRoom room, string style)
    {
        var play = new GlitchPlay(room, PixelPosition.FromWhole(256, 176), Facing.Right);
        PlayerSettings.TasSync.Set(play.Session.Options.Settings, false);
        PlayerSettings.ControlStyle.Set(play.Session.Options.Settings, style);
        foreach (string amount in new[] { Amounts.Missiles, Amounts.SuperMissiles })
        {
            play.Samus.Inventory.SetCapacity(amount, 10);
            play.Samus.Inventory.Fill(amount);
        }

        play.Step();
        return play;
    }

    [Check]
    public void AutoRunHoldsTheRunButNotUnderTasSync()
    {
        GlitchRoom room = Floor();
        using GlitchPlay play = Standing(room, "CLASSIC");
        Expect.False(play.Samus.DashIsHeld, "with AUTO RUN off nothing holds the run");
        PlayerSettings.AutoRun.Set(play.Session.Options.Settings, true);
        Expect.True(play.Samus.DashIsHeld, "with AUTO RUN on the run is held for her");
        PlayerSettings.TasSync.Set(play.Session.Options.Settings, true);
        Expect.False(play.Samus.DashIsHeld, "under TAS SYNC AUTO RUN is set aside");
    }

    [Check]
    public void ClassicItemButtonsToggleTheirItem()
    {
        GlitchRoom room = Floor();
        using GlitchPlay play = Standing(room, "CLASSIC");
        play.Step(Actions.Missile);
        Expect.Equal(Amounts.Missiles, play.Samus.Selected, "the Missile's button selects Missiles");
        play.Step();
        play.Step(Actions.SuperMissile);
        Expect.Equal(Amounts.SuperMissiles, play.Samus.Selected, "the Super Missile's button selects Super Missiles");
        play.Step();
        play.Step(Actions.SuperMissile);
        Expect.Equal("", play.Samus.Selected, "pressed again it puts the beam back");
        play.Step();
        play.Step(Actions.PowerBomb);
        Expect.Equal("", play.Samus.Selected, "the button of an item she has not does nothing");
    }

    [Check]
    public void GbaArmHeldPutsTheChosenItemInHand()
    {
        GlitchRoom room = Floor();
        using GlitchPlay play = Standing(room, "GBA");
        play.Step(Actions.ItemSelect);
        Expect.Equal("", play.Samus.Selected, "chosen without ARM, the item stays out of her hand");
        Expect.Equal(Amounts.Missiles, play.Samus.ShownSelected, "the HUD shows the item chosen");
        play.Step(Actions.Arm);
        Expect.Equal(Amounts.Missiles, play.Samus.Selected, "ARM held puts it in her hand");
        play.Step(Actions.Arm);
        Expect.Equal(Amounts.Missiles, play.Samus.Selected, "and it stays while ARM is held");
        play.Step();
        Expect.Equal("", play.Samus.Selected, "letting go of ARM puts it away");
        play.Step(Actions.SuperMissile);
        Expect.Equal(Amounts.SuperMissiles, play.Samus.ShownSelected, "a SELECT button chooses its item");
    }

    [Check]
    public void ModernItemButtonsUseTheirItemAtOnce()
    {
        GlitchRoom room = Floor();
        using GlitchPlay play = Standing(room, "MODERN");
        int before = play.Samus.Inventory.Amount(Amounts.Missiles);
        play.Step(Actions.Missile);
        Expect.Equal(Amounts.Missiles, play.Samus.Selected, "the Missile's button puts Missiles in hand");
        for (int update = 0; update < 4; update++)
            play.Step(Actions.Missile);
        Expect.Equal(before - 1, play.Samus.Inventory.Amount(Amounts.Missiles), "and fires one at once");
        play.Step();
        Expect.Equal("", play.Samus.Selected, "let go, the beam is back in hand");

        GameInput interpreted = ControlStyle.Interprets(play.Session, new GameInput([Actions.Xray], [Actions.Xray]));
        Expect.True(interpreted.IsHeld(Actions.Run), "the X-ray's button holds the run, which the scope is used by");

        // Nothing to cycle through: item select and item cancel do nothing, and have no rows (#4455, #4456).
        GameAction[] cycling = [Actions.ItemSelect, Actions.ItemCancel];
        GameInput cycled = ControlStyle.Interprets(play.Session, new GameInput(cycling, cycling));
        Expect.False(cycling.Any(action => cycled.IsHeld(action) || cycled.WasPressed(action)), "item select and item cancel reach play");
        play.Step(Actions.ItemSelect);
        Expect.Equal("", play.Samus.Selected, "item select chooses nothing");
        Expect.False(ButtonMapping.Rows("MODERN").Any(row => cycling.Contains(row.Action)), "the Modern's Mapping page lists item select or cancel");
        Expect.True(cycling.All(action => ButtonMapping.Rows("CLASSIC").Any(row => row.Action == action)), "the Classic's lists both");

        PlayerSettings.TasSync.Set(play.Session.Options.Settings, true);
        GameInput held = ControlStyle.Interprets(play.Session, new GameInput([Actions.Missile], [Actions.Missile]));
        Expect.False(held.IsHeld(GameAction.Attack), "under TAS SYNC an item button fires nothing");
        play.Step(Actions.Missile);
        Expect.Equal("", play.Samus.Selected, "under TAS SYNC an item button selects nothing");
    }

    [Check]
    public void AFaceButtonBoundBeforeIsNamedNothingUntilItIsBoundAgain()
    {
        GameText text = GameText.Read("the mapping's words", new Rebirth.Json.JsonReader(
            """{ "mapping_none": "NONE", "mapping_pad": "PAD {number}", "mapping_axis": "AXIS {number}" }"""));
        var options = new Options();
        options.Bindings[GameAction.Jump.Name] = ["key:X", "pad:1"];
        Expect.Equal("", ButtonMapping.NameOf(options, text, GameAction.Jump.Name, onController: true), "a face button bound before is blank");
        Expect.Equal("X", ButtonMapping.NameOf(options, text, GameAction.Jump.Name, onController: false), "its key is named as ever");
        options.Bindings[GameAction.Jump.Name] = ["key:X", "face:0"];
        Expect.Equal("A", ButtonMapping.NameOf(options, text, GameAction.Jump.Name, onController: true), "bound where it lies, it is named by its letter");
        options.Bindings[GameAction.Jump.Name] = ["key:X", "pad:9"];
        Expect.Equal("PAD 9", ButtonMapping.NameOf(options, text, GameAction.Jump.Name, onController: true), "any other button is named by its number");
    }

    [Check]
    public void MappingBindsSwapsAndResets()
    {
        GlitchRoom room = Floor();
        using GlitchPlay play = Standing(room, "CLASSIC");
        Options options = play.Session.Options;
        var mapping = new ButtonMapping(play.Session, keepsMenuDirections: false);
        try
        {
            // A button of another of the cartridge's controls swaps the two actions, as on the cartridge's page.
            string jumpControl = options.ControlOf(GameAction.Jump.Name), shotControl = options.ControlOf(GameAction.Attack.Name);
            Expect.True(mapping.Bind(GameAction.Attack, options.Bindings[jumpControl][0]), "the shot takes the jump's button");
            Expect.Equal(jumpControl, options.ControlOf(GameAction.Attack.Name), "the shot is on the jump's control");
            Expect.Equal(shotControl, options.ControlOf(GameAction.Jump.Name), "and the jump on the one the shot left");

            // Start keeps its button.
            Expect.False(mapping.Bind(GameAction.Jump, options.ButtonsOf(GameAction.Pause.Name)[0]), "no row takes Start's button");

            // A D-pad button given to an item button leaves the player's direction and stays the menus' (#4747); the
            // cartridge's own page gives no row a button of the menus' directions.
            Expect.True(mapping.Bind(Actions.Xray, "pad:11"), "an item button takes the D-pad's up");
            Expect.False(options.ButtonsOf(GameAction.Up.Name).Contains("pad:11"), "the player's up gives it up");
            Expect.True(options.ButtonsOf(GameAction.MenuUp.Name).Contains("pad:11"), "the menus' up keeps it");
            Expect.False(new ButtonMapping(play.Session, keepsMenuDirections: true).Bind(GameAction.Jump, "pad:12"), "the cartridge's page takes no button of the menus' directions");

            // A direction takes the stick alone, and the menus' direction has the stick as well as its own buttons.
            Expect.True(mapping.Bind(GameAction.Left, "axis:0-"), "the player's left takes the stick");
            Expect.True(options.ButtonsOf(GameAction.Left.Name).SequenceEqual(["axis:0-"]), "the player's left is the stick's alone");
            Expect.True(options.ButtonsOf(GameAction.MenuLeft.Name).SequenceEqual(["key:Left", "pad:13", "axis:0-"]), "the menus' left has its own and the stick");

            // An item button takes a button of the cartridge's controls, which the control gives up (#4457).
            string taken = options.Bindings[jumpControl][0];
            Expect.True(mapping.Bind(Actions.Missile, taken), "an item button takes a button of the cartridge's controls");
            Expect.True(options.ButtonsOf(Actions.Missile.Name).SequenceEqual([taken]), "the item button has it");
            Expect.False(options.Bindings[jumpControl].Contains(taken), "and the control it was on gives it up");
            Expect.True(mapping.Bind(Actions.Missile, "key:Q"), "an item button takes a free button");
            Expect.Equal("Q", mapping.ButtonOf(Actions.Missile), "and shows it");
            Expect.True(mapping.Bind(Actions.Grapple, "key:Q"), "another item button takes it from the first");
            Expect.Equal("NONE", mapping.ButtonOf(Actions.Missile), "which is left with none");

            mapping.Reset();
            Expect.Equal(play.Session.Definition.StandardControls[GameAction.Attack.Name], options.ControlOf(GameAction.Attack.Name), "reset puts the shot back");
            Expect.Equal("NONE", mapping.ButtonOf(Actions.Grapple), "and the item buttons back to none");
            Expect.True(options.ButtonsOf(GameAction.Left.Name).SequenceEqual(Options.StandardBindings[GameAction.Left.Name]), "and the directions back to all of theirs");
        }
        finally
        {
            mapping.Reset();
        }
    }

    /// <summary>
    /// The controls the player sets on the options menu hold whichever slot is then chosen, new or saved (#4908); under
    /// TAS SYNC a slot gives its own, as the cartridge's file does: a new one the cartridge's layout, a saved one the
    /// controls it kept.
    /// </summary>
    [Check]
    public void ChosenSlotKeepsThePlayersControlsButNotUnderTasSync()
    {
        GlitchRoom room = Floor();
        using GlitchPlay play = Standing(room, "CLASSIC");
        Options options = play.Session.Options;
        IReadOnlyDictionary<string, string> standard = play.Session.Definition.StandardControls;
        var saved = new SaveData { Controls = new Dictionary<string, string>(standard) { [GameAction.Jump.Name] = Controls.Y } };

        options.PutOn(GameAction.Attack.Name, Controls.A, [.. Actions.Play.Select(action => action.Name)]);
        FileSelectMode.TakeSlotControls(play.Session, save: null);
        Expect.Equal(Controls.A, options.ControlOf(GameAction.Attack.Name), "a new game keeps the shot where the player put it");
        Expect.Equal(Controls.X, options.ControlOf(GameAction.Jump.Name), "and the jump where it went in the swap");
        FileSelectMode.TakeSlotControls(play.Session, saved);
        Expect.Equal(Controls.A, options.ControlOf(GameAction.Attack.Name), "a saved game keeps it there too");
        Expect.Equal(Controls.X, options.ControlOf(GameAction.Jump.Name), "and the jump, whatever the save kept");

        PlayerSettings.TasSync.Set(options.Settings, true);
        FileSelectMode.TakeSlotControls(play.Session, save: null);
        Expect.Equal(standard[GameAction.Attack.Name], options.ControlOf(GameAction.Attack.Name), "under TAS SYNC a new game has the cartridge's layout");
        FileSelectMode.TakeSlotControls(play.Session, saved);
        Expect.Equal(Controls.Y, options.ControlOf(GameAction.Jump.Name), "and a saved game the controls it kept");
    }
}
