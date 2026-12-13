using Engine.Content;
using Engine.Core;
using Engine.Input;
using Engine.Shared;
using Engine.Tests.Content;
using Godot;

namespace Engine.Tests.Core;

/// <summary>Checks of what is kept outside a game being played: save slots, options, the game's words and recorded inputs.</summary>
public sealed class SavingChecks
{
    [Check]
    public void ASlotGivesBackWhatWasWrittenToIt()
    {
        using var assets = new TempAssets();
        var saves = new SaveFile(Path.Combine(assets.Folder, "saves"), 3);
        Expect.False(saves.Has(2));
        Expect.Throws<InvalidOperationException>(() => saves.Read(2));

        saves.Write(2, new SaveData
        {
            Facts = ["one", "two"], Explored = ["caves|3|4"], PlayUpdates = 1234, GameUpdates = 5678, Owned = ["boots"], SwitchedOn = ["boots"],
            Amounts = { ["energy"] = 55 }, Capacities = { ["energy"] = 99 }, Room = "room.tscn", EntryPoint = "Save",
        });
        SaveData read = saves.Read(2);

        Expect.True(read.Facts.SequenceEqual(["one", "two"]));
        Expect.True(read.Explored.SequenceEqual(["caves|3|4"]));
        Expect.Equal(1234L, read.PlayUpdates);
        Expect.Equal(5678L, read.GameUpdates);
        Expect.Equal(55, read.Amounts["energy"]);
        Expect.Equal(99, read.Capacities["energy"]);
        Expect.Equal("room.tscn", read.Room);
        Expect.Equal("Save", read.EntryPoint);
    }

    [Check]
    public void ASlotWrittenBeforeTheGameWroteItsOwnJsonIsRead()
    {
        using var assets = new TempAssets();
        string folder = Path.Combine(assets.Folder, "saves");
        var saves = new SaveFile(folder, 3);
        Directory.CreateDirectory(folder);
        // A save of v1.0.0: no updates of the game, carried equipment or settings, and the toggles and language it no longer keeps.
        File.WriteAllText(Path.Combine(folder, "slot1.json"), """
            {
              "Facts": ["one"], "Explored": ["caves|3|4"], "PlayUpdates": 12, "Owned": ["boots"], "SwitchedOn": [],
              "Amounts": { "energy": 55 }, "Capacities": { "energy": 99 }, "Room": "room.tscn", "EntryPoint": "Save",
              "Toggles": { "moonwalk": true }, "Language": "english", "Controls": { "jump": "a" }
            }
            """);
        SaveData read = saves.Read(1);
        Expect.True(read.Facts.SequenceEqual(["one"]));
        Expect.Equal(12L, read.PlayUpdates);
        Expect.True(read.GameUpdates is null, "an older save counts no updates of the game");
        Expect.Equal(0, read.Settings.Count);
        Expect.Equal("a", read.Controls["jump"]);

        saves.Write(1, read);
        string written = File.ReadAllText(Path.Combine(folder, "slot1.json"));
        Expect.True(written.Contains("\"PlayUpdates\": 12", StringComparison.Ordinal), "a save is written with the names it was written with before");
        Expect.False(written.Contains("GameUpdates", StringComparison.Ordinal), "what the save does not hold is not written");
    }

    [Check]
    public void SlotsAreCopiedAndClearedAndNumberedFromOne()
    {
        using var assets = new TempAssets();
        var saves = new SaveFile(Path.Combine(assets.Folder, "saves"), 3);
        saves.Write(1, new SaveData { Room = "first" });

        saves.Copy(1, 3);
        Expect.Equal("first", saves.Read(3).Room);
        saves.Clear(1);
        Expect.False(saves.Has(1));
        Expect.True(saves.Has(3));
        Expect.Throws<ArgumentOutOfRangeException>(() => saves.Has(0));
        Expect.Throws<ArgumentOutOfRangeException>(() => saves.Has(4));
    }

    [Check]
    public void RecordsAreDroppedBeforeTheSavesFolderIsMade()
    {
        // #4468: a fresh install has no saves folder until the first save, and the title drops the record of a
        // completion when no slot holds a game.
        using var assets = new TempAssets();
        string folder = Path.Combine(assets.Folder, "saves");
        var saves = new SaveFile(folder, 3);
        Expect.False(Directory.Exists(folder));

        saves.ForgetCompletion();
        saves.Clear(1);

        Expect.False(saves.GameCompleted);
        Expect.False(saves.Has(1));
        Expect.False(Directory.Exists(folder));
    }

    [Check]
    public void AFolderWhereARecordIsKeptIsDeletedForIt()
    {
        // A player made a folder named "completed" in the saves folder, and the ending's record of the completion,
        // written there as the credits end, crashed the game.
        using var assets = new TempAssets();
        assets.With("saves/completed/note.txt", "made by hand");
        assets.With("saves/chosen/note.txt", "made by hand");
        assets.With("saves/slot2.json/note.txt", "made by hand");
        var saves = new SaveFile(Path.Combine(assets.Folder, "saves"), 3);

        saves.MarkCompleted();
        saves.ChosenSlot = 3;
        saves.Write(2, new SaveData { Room = "kept" });

        Expect.True(saves.GameCompleted);
        Expect.Equal(3, saves.ChosenSlot);
        Expect.Equal("kept", saves.Read(2).Room);
    }

    [Check]
    public void ASlotThatCannotBeReadSaysSo()
    {
        using var assets = new TempAssets();
        assets.With("saves/slot1.json", "this is not a save");
        var saves = new SaveFile(Path.Combine(assets.Folder, "saves"), 3);
        Expect.Throws<InvalidDataException>(() => saves.Read(1));
    }

    [Check]
    public void ASavedGameIsPutBackIntoASession()
    {
        using var game = new StandInGame();
        GameSession session = game.Session;
        session.Progress.Record("a fact");
        session.Progress.MarkExplored("caves", 3, 4);
        session.Player.Inventory.Grant("boots");
        session.Player.Inventory.Grant("visor");
        session.Player.Inventory.Switch("visor", false);
        session.Player.Inventory.SetCapacity("energy", 99);
        session.Player.Inventory.Restore("energy", 42);
        game.Step(7);
        SaveData save = SaveData.Capture(session, "b", "West");

        session.BeginAgain();
        Expect.False(session.Progress.Has("a fact"));
        save.ApplyTo(session);

        Expect.True(session.Progress.Has("a fact"));
        Expect.True(session.Progress.IsExplored("caves", 3, 4));
        Expect.Equal(7L, session.Progress.PlayUpdates);
        Expect.True(session.Player.Inventory.Owns("boots"));
        Expect.True(session.Player.Inventory.IsOn("boots"));
        Expect.True(session.Player.Inventory.Owns("visor"));
        Expect.False(session.Player.Inventory.IsOn("visor"));
        Expect.Equal(99, session.Player.Inventory.Capacity("energy"));
        Expect.Equal(42, session.Player.Inventory.Amount("energy"));
        session.Player.Free();
    }

    [Check]
    public void OptionsAreKeptInTheirFile()
    {
        using var assets = new TempAssets();
        string file = Path.Combine(assets.Folder, "options.json");
        // A game's standard buttons come before the engine's for a control with no binding yet.
        var gameStandard = new Dictionary<string, List<string>> { [GameAction.Cancel.Name] = ["key:Q"] };
        Options fresh = Options.Load(file, gameStandard);
        Expect.True(fresh.Bindings[GameAction.Jump.Name].SequenceEqual(["key:X", "face:0"]));
        Expect.True(fresh.Bindings[GameAction.Cancel.Name].SequenceEqual(["key:Q"]));

        fresh.Bindings[GameAction.Jump.Name] = ["key:Space"];
        fresh.Bindings.Remove(GameAction.Attack.Name);
        fresh.Save(file);
        Options read = Options.Load(file, gameStandard);

        Expect.True(read.Bindings[GameAction.Jump.Name].SequenceEqual(["key:Space"]));
        Expect.True(read.Bindings[GameAction.Attack.Name].SequenceEqual(["key:Z", "face:2"]));
    }

    [Check]
    public void DirectionsOfAnOlderFileTakeTheStandardOfNow()
    {
        using var assets = new TempAssets();
        string file = Path.Combine(assets.Folder, "options.json");

        // Before #4747 the directions were no control a player set: a file then holds their standard of then.
        // A file of v1.0.0, which kept the language and toggles that are settings now.
        File.WriteAllText(file, """{ "Language": "english", "Toggles": {}, "Controls": {}, "Bindings": { "left": ["key:Left", "pad:13"], "jump": ["key:Space"] } }""");
        Options older = Options.Load(file, new Dictionary<string, List<string>>());
        Expect.True(older.Bindings[GameAction.Left.Name].SequenceEqual(Options.StandardBindings[GameAction.Left.Name]), "the left of an older file is the standard of now");
        Expect.True(older.Bindings[GameAction.Jump.Name].SequenceEqual(["key:Space"]), "the rest of it is kept");

        older.Bindings[GameAction.Left.Name] = ["key:A"];
        older.Save(file);
        Expect.True(Options.Load(file, new Dictionary<string, List<string>>()).Bindings[GameAction.Left.Name].SequenceEqual(["key:A"]), "a left the player set is kept");
    }

    [Check]
    public void KeysArePutIntoTheInputMapAndAControllersBindingsAreNot()
    {
        // A controller is read through ControllerInput, which a layout the player made changes (#4753), never by the map.
        var options = new Options { Bindings = { ["check jump"] = ["key:Space", "pad:3", "axis:5+"] } };
        options.ApplyBindings([new GameAction("check jump"), new GameAction("check unbound")]);

        Expect.True(InputMap.HasAction("check unbound"));
        Godot.Collections.Array<InputEvent> events = InputMap.ActionGetEvents("check jump");
        Expect.Equal(1, events.Count);
        Expect.Equal(Key.Space, ((InputEventKey)events[0]).Keycode);

        options.Bindings["check jump"] = ["key:A"];
        options.ApplyBindings([new GameAction("check jump")]);
        Expect.Equal(Key.A, ((InputEventKey)InputMap.ActionGetEvents("check jump")[0]).Keycode);
        InputMap.EraseAction("check jump");
        InputMap.EraseAction("check unbound");
    }

    [Check]
    public void ABindingThatCannotBeReadSaysSo()
    {
        Expect.Throws<InvalidDataException>(() => new Options { Bindings = { ["check bad"] = ["key:NoSuchKeyAtAll"] } }.ApplyBindings([new GameAction("check bad")]));
        Expect.Throws<InvalidDataException>(() => new Options { Bindings = { ["check bad"] = ["mouse:1"] } }.ApplyBindings([new GameAction("check bad")]));
        Expect.Throws<InvalidDataException>(() => new Options { Bindings = { ["check bad"] = ["pad:x"] } }.ApplyBindings([new GameAction("check bad")]));
        InputMap.EraseAction("check bad");
    }

    [Check]
    public void TheGamesWordsAreAskedForByName()
    {
        using var game = new StandInGame();
        Expect.Equal("HELLO", game.Session.Text.Get("hello"));
        Expect.Throws<ContentException>(() => game.Session.Text.Get("no such words"));
    }

    [Check]
    public void TheWordsComeFromTheLanguageTheGameNames()
    {
        using var game = new StandInGame();
        game.Assets.With("languages/french.json", """{ "hello": "BONJOUR" }""");
        ((StandInDefinition)game.Session.Definition).Words = "french";
        Expect.Equal("BONJOUR", game.Session.Text.Get("hello"));
        Expect.Equal("english french", string.Join(' ', game.Session.Languages), "the languages are the files of the languages folder");
    }

    [Check]
    public void ARecordingGivesItsInputsUpdateByUpdateThenNothing()
    {
        using var assets = new TempAssets();
        assets.With("demo.json", """
            { "room": "demo.tscn", "entry_point": "Start",
              "inputs": [ { "held": ["right"], "updates": 2 }, { "held": ["right", "jump"], "updates": 1 }, { "held": [], "updates": 1 } ] }
            """);
        DemoRecording recording = DemoRecording.Read(assets.Library, "demo.json");
        Expect.Equal("demo.tscn", recording.Room);
        Expect.Equal("Start", recording.EntryPoint);
        Expect.Equal(4, recording.Updates.Count);

        var source = new RecordedInputSource(recording);
        var sampler = new InputSampler(source);
        GameInput first = sampler.Sample();
        Expect.True(first.WasPressed(GameAction.Right));
        GameInput second = sampler.Sample();
        Expect.True(second.IsHeld(GameAction.Right));
        Expect.False(second.WasPressed(GameAction.Right));
        GameInput third = sampler.Sample();
        Expect.True(third.WasPressed(GameAction.Jump));
        Expect.False(source.IsOver);
        Expect.False(sampler.Sample().IsHeld(GameAction.Right));
        Expect.True(source.IsOver);
        Expect.False(sampler.Sample().IsHeld(GameAction.Right));
    }

    [Check]
    public void ARecordingWithAStretchOfNoUpdatesIsRefused()
    {
        using var assets = new TempAssets();
        assets.With("demo.json", """{ "room": "r", "entry_point": "e", "inputs": [ { "held": [], "updates": 0 } ] }""");
        Expect.Throws<ContentException>(() => DemoRecording.Read(assets.Library, "demo.json"));
    }
}
