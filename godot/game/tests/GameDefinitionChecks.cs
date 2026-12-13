using System.Text.RegularExpressions;
using Engine.Core;
using Engine.Input;
using Engine.Tests;
using Engine.Tests.Content;
using Game.Data;
using Godot;

namespace Game.Tests;

/// <summary>Checks that the engine is pointed at this game, and that the names this game's code refers to are sound.</summary>
public sealed class GameDefinitionChecks
{
    [Check]
    public void TheProjectIsPointedAtThisGame()
    {
        string path = ProjectSettings.GetSetting(GameLoop.GameDefinitionSetting, "").AsString();
        Expect.Equal(ProjectDefinition.Path, path);
        Expect.True(ProjectDefinition.Loaded is SuperMetroid);
    }

    /// <summary>The game opens widescreen (#4445): its window shows the standard screen whole and more of the room either side.</summary>
    [Check]
    public void TheGameOpensWidescreen()
    {
        var window = new Vector2I(
            ProjectSettings.GetSetting("display/window/size/window_width_override").AsInt32(),
            ProjectSettings.GetSetting("display/window/size/window_height_override").AsInt32());
        Expect.Equal(new Vector2I(1280, 720), window);
        Vector2I screen = GameLoop.ScreenFor(window, GameSession.StandardScreen);
        Expect.Equal(new Vector2I(426, 240), screen);
    }

    /// <summary>
    /// Of a mod's files, pictures, sounds and music, a player's tracks, a sound's layers, languages, filters and Samus's
    /// colours are look or sound alone, and a mod of nothing else is laid under TAS SYNC; any other data may change play (#4860).
    /// </summary>
    [Check]
    public void AModsPicturesSoundsWordsAndFiltersAreLookOrSoundAndItsOtherDataChangesPlay()
    {
        GameDefinition game = ProjectDefinition.Loaded;
        foreach (string path in (string[])["samus/pose.png", "music/crateria_arrival.ogg", "music/crateria_arrival.pcm", "music/crateria_arrival.wav",
            "sounds/hum.layers.json", "languages/klingon.json", "filters/crt/royale.slangp", "filters/crt/shaders/royale.slang", "samus/colours.json", "pictures.json"])
            Expect.True(game.IsLookOrSound(path), $"{path} is look or sound");
        foreach (string path in (string[])["samus/samus.json", "rooms/crateria/landing_site.json", "enemies/zoomer.json"])
            Expect.False(game.IsLookOrSound(path), $"{path} may change play");
    }

    [Check]
    public void TheGamesPlayerIsSamus()
    {
        Engine.Actors.Player player = ProjectDefinition.Loaded.CreatePlayer();
        Expect.True(player is Samus);
        player.Free();
    }

    [Check]
    public void TheGameAddsItsActionsAndBindsEachOne()
    {
        var definition = new SuperMetroid();
        Expect.True(definition.Actions.SequenceEqual(
            ["run", "item_select", "item_cancel", "angle_up", "angle_down", "missile", "super_missile", "power_bomb", "xray", "grapple", "arm"]));
        Expect.False(definition.Actions.Intersect(GameAction.Standard.Select(action => action.Name)).Any());

        using var assets = new TempAssets();
        Options options = Options.Load(Path.Combine(assets.Folder, "options.json"), definition.StandardBindings);
        options.AddMissingControls(definition.StandardControls);

        // The menus confirm with the cartridge's key for A; on a controller they follow its printed letters, so no
        // controller button is bound to them (FaceButtons.MenuButton).
        Expect.True(options.ButtonsOf(GameAction.Confirm.Name).Contains(options.ButtonsOf(GameAction.Jump.Name).Single(button => button.StartsWith("key:", StringComparison.Ordinal))));
        Expect.False(options.ButtonsOf(GameAction.Confirm.Name).Concat(options.ButtonsOf(GameAction.Cancel.Name)).Any(button => !button.StartsWith("key:", StringComparison.Ordinal)));
        // The actions of play and ARM have buttons from the start; the item buttons have none until the player gives them some.
        foreach (GameAction action in Actions.Play.Append(Actions.Arm))
            Expect.True(options.ButtonsOf(action.Name).Count > 0);
        foreach ((GameAction action, _) in Actions.ItemButtons)
            Expect.Equal(0, options.ButtonsOf(action.Name).Count);
        options.ApplyBindings(Actions.All);
        // Run's key goes in the input map; its controller button is read by the devices (#4753).
        Expect.Equal(1, InputMap.ActionGetEvents(Actions.Run.Name).Count);
        foreach (GameAction action in Actions.All)
            InputMap.EraseAction(action.Name);
    }

    [Check]
    public void EveryListOfNamesIsWrittenTheSameWayWithNoNameTwice()
    {
        IReadOnlyList<string>[] lists =
        [
            Equipment.All, Amounts.All, HitKinds.All, Areas.All, Bosses.All, StoryEvents.All, Music.All,
            [.. Actions.All.Select(action => action.Name)],
        ];
        foreach (IReadOnlyList<string> list in lists)
        {
            Expect.True(list.Count > 0);
            Expect.Equal(list.Count, list.Distinct(StringComparer.Ordinal).Count());
            foreach (string name in list)
                Expect.True(Regex.IsMatch(name, "^[a-z0-9]+(_[a-z0-9]+)*$"), name);
        }
    }

    [Check]
    public void NoTwoFactsInProgressShareAName()
    {
        // Equipment is not a fact, but story events and boss defeats are recorded side by side in progress.
        var facts = StoryEvents.All.Concat(Bosses.All.Select(Bosses.Defeated)).ToList();
        Expect.Equal(facts.Count, facts.Distinct(StringComparer.Ordinal).Count());
        Expect.Equal("kraid_defeated", Bosses.Defeated(Bosses.Kraid));
    }

    [Check]
    public void TheEnginesEnergyIsThisGamesEnergy() =>
        Expect.Equal(Engine.Actors.Inventory.Energy, Amounts.Energy);
}
