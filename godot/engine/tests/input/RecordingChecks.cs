using Engine.Input;

namespace Engine.Tests.Input;

/// <summary>
/// Checks that a recording is written a line a value by the generated JSON, and that recordings written before it, by
/// System.Text.Json, still play (#4793).
/// </summary>
public sealed class RecordingChecks
{
    [Check]
    public void ARecordingWrittenBeforeOurJsonPlays()
    {
        using var folder = new Folder();
        string file = folder.Write("""
            {"recording":2,"version":"1.3.5","started":"2026-12-08T12:00:00.0000000+00:00","files":{"options.json":"{\u0022Volume\u0022: 3}","saves/slot1.json":"{}"}}
            {"update":1,"screen":[256,224]}
            {"update":1,"held":["jump","right"],"buttons":["pad:0"]}
            {"update":2,"held":[],"buttons":[]}
            {"update":2,"room":"res://game/rooms/crateria/landing_site.tscn","entry":"AtGunship"}
            """);

        InputPlayback playback = InputPlayback.Read(file);

        Expect.Equal(2, playback.Updates);
        Expect.Equal((256, 224), playback.ScreenFor(2));
        Expect.True(playback.TakeActionsDown().SetEquals([GameAction.Jump, GameAction.Right]));
        Expect.Equal("pad:0", string.Join(",", playback.TakeButtonsPressed()));
        Expect.Equal(0, playback.TakeActionsDown().Count);
        string unpacked = playback.Unpack(folder.Path);
        Expect.Equal("{\"Volume\": 3}", File.ReadAllText(System.IO.Path.Combine(unpacked, "options.json")));
        Expect.Equal("{}", File.ReadAllText(System.IO.Path.Combine(unpacked, "saves", "slot1.json")));
    }

    [Check]
    public void ARecordingOfTheFirstFormPlays()
    {
        using var folder = new Folder();
        string file = folder.Write("""
            {"recording":1,"version":"1.2.0","started":"2026-11-01T12:00:00.0000000+00:00","options":null,"saves":{"slot1.json":"{}"}}
            {"update":1,"held":["left"],"buttons":[]}
            """);

        InputPlayback playback = InputPlayback.Read(file);

        Expect.Equal(1, playback.Updates);
        string unpacked = playback.Unpack(folder.Path);
        Expect.False(File.Exists(System.IO.Path.Combine(unpacked, "options.json")));
        Expect.Equal("{}", File.ReadAllText(System.IO.Path.Combine(unpacked, "saves", "slot1.json")));
    }

    [Check]
    public void ARecordingIsWrittenAValueALineAndPlaysBack()
    {
        using var folder = new Folder();
        string player = System.IO.Path.Combine(folder.Path, "player");
        Directory.CreateDirectory(System.IO.Path.Combine(player, InputRecording.SavesFolder));
        File.WriteAllText(System.IO.Path.Combine(player, "options.json"), "{\n  \"Volume\": 3\n}");
        string file = System.IO.Path.Combine(folder.Path, "written.jsonl");

        using (InputRecording recording = InputRecording.Begin(file, player, System.IO.Path.Combine(player, "options.json"), System.IO.Path.Combine(player, InputRecording.SavesFolder), "1.3.6"))
        {
            recording.Screen(1, 256, 224);
            recording.Played(1, new GameInput([GameAction.Right], [GameAction.Right], ["key:68"]));
            recording.Played(2, new GameInput([], []));
        }

        string[] lines = File.ReadAllLines(file);
        Expect.Equal(4, lines.Length);
        Expect.Equal("{\"update\":1,\"screen\":[256,224]}", lines[1]);
        Expect.Equal("{\"update\":1,\"held\":[\"right\"],\"buttons\":[\"key:68\"]}", lines[2]);
        InputPlayback playback = InputPlayback.Read(file);
        Expect.Equal(2, playback.Updates);
        Expect.True(playback.TakeActionsDown().SetEquals([GameAction.Right]));
        Expect.Equal("key:68", string.Join(",", playback.TakeButtonsPressed()));
        string unpacked = playback.Unpack(folder.Path);
        Expect.Equal("{\n  \"Volume\": 3\n}", File.ReadAllText(System.IO.Path.Combine(unpacked, "options.json")));
    }

    [Check]
    public void ThePointerIsWrittenAsItChangesAndPlaysBackWhereItLastMoved()
    {
        using var folder = new Folder();
        string player = System.IO.Path.Combine(folder.Path, "player");
        Directory.CreateDirectory(player);
        string file = System.IO.Path.Combine(folder.Path, "pointer.jsonl");

        using (InputRecording recording = InputRecording.Begin(file, player, System.IO.Path.Combine(player, "options.json"), System.IO.Path.Combine(player, InputRecording.SavesFolder), "1.4.0"))
        {
            recording.Played(1, new GameInput([], [], pointer: new Pointer(new Godot.Vector2I(120, 64), Moved: true, Pressed: true, Back: false, Wheel: 0)));
            recording.Played(2, new GameInput([], [], pointer: new Pointer(new Godot.Vector2I(120, 64), Moved: false, Pressed: false, Back: true, Wheel: -2)));
            recording.Played(3, new GameInput([], []));
        }

        string[] lines = File.ReadAllLines(file);
        Expect.Equal("{\"update\":1,\"held\":[],\"buttons\":[],\"pointer\":[120,64],\"press\":true}", lines[1]);
        Expect.Equal("{\"update\":2,\"held\":[],\"buttons\":[],\"back\":true,\"wheel\":-2}", lines[2]);
        Expect.Equal("{\"update\":3,\"held\":[],\"buttons\":[]}", lines[3]);
        InputPlayback playback = InputPlayback.Read(file);
        playback.TakeActionsDown();
        Expect.Equal(new Pointer(new Godot.Vector2I(120, 64), true, true, false, 0), playback.TakePointer());
        playback.TakeActionsDown();
        Expect.Equal(new Pointer(new Godot.Vector2I(120, 64), false, false, true, -2), playback.TakePointer());
        playback.TakeActionsDown();
        Expect.Equal(new Pointer(new Godot.Vector2I(120, 64), false, false, false, 0), playback.TakePointer());
    }

    [Check]
    public void TheFingersAreWrittenAsTheyChangeAndPlayBackAsTheyStand()
    {
        using var folder = new Folder();
        string player = System.IO.Path.Combine(folder.Path, "player");
        Directory.CreateDirectory(player);
        string file = System.IO.Path.Combine(folder.Path, "touches.jsonl");
        Touch[] two = [new(0, new(40, 200)), new(1, new(440, 210))];

        using (InputRecording recording = InputRecording.Begin(file, player, System.IO.Path.Combine(player, "options.json"), System.IO.Path.Combine(player, InputRecording.SavesFolder), "1.4.0"))
        {
            recording.Played(1, new GameInput([], [], touches: two));
            recording.Played(2, new GameInput([], [], touches: two));
            recording.Played(3, new GameInput([], []));
        }

        string[] lines = File.ReadAllLines(file);
        Expect.Equal("{\"update\":1,\"held\":[],\"buttons\":[],\"touches\":[[40,200,0],[440,210,1]]}", lines[1]);
        Expect.Equal("{\"update\":2,\"held\":[],\"buttons\":[]}", lines[2]);
        Expect.Equal("{\"update\":3,\"held\":[],\"buttons\":[],\"touches\":[]}", lines[3]);
        InputPlayback playback = InputPlayback.Read(file);
        foreach (int count in new[] { 2, 2, 0 })
        {
            playback.TakeActionsDown();
            Expect.Equal(count, playback.TakeTouches().Count);
        }
    }

    [Check]
    public void ATapAndASwipePlayBackAsTheyWereRecorded()
    {
        using var folder = new Folder();
        string player = System.IO.Path.Combine(folder.Path, "player");
        Directory.CreateDirectory(player);
        string file = System.IO.Path.Combine(folder.Path, "gestures.jsonl");
        var tap = new Pointer(new Godot.Vector2I(40, 50), Moved: true, Pressed: true, Back: false, Wheel: 0, Tapped: true);
        var swipe = tap with { Moved = false, Pressed = false, Tapped = false, Swiped = Swipe.Left };

        using (InputRecording recording = InputRecording.Begin(file, player, System.IO.Path.Combine(player, "options.json"), System.IO.Path.Combine(player, InputRecording.SavesFolder), "1.4.0"))
        {
            recording.Played(1, new GameInput([], [], pointer: tap));
            recording.Played(2, new GameInput([], [], pointer: swipe));
        }

        InputPlayback playback = InputPlayback.Read(file);
        playback.TakeActionsDown();
        Expect.Equal(tap, playback.TakePointer());
        playback.TakeActionsDown();
        Expect.Equal(swipe, playback.TakePointer());
    }

    [Check]
    public void ALineOfARecordingThatIsNoneIsNamed()
    {
        using var folder = new Folder();
        string file = folder.Write("""
            {"recording":2,"files":{}}
            {"update":1,"held":["left"],"buttons":[],"jumped":true}
            """);

        Expect.Throws<InvalidDataException>(() => InputPlayback.Read(file));
    }

    /// <summary>A folder of its own for one check's recording, removed after it.</summary>
    private sealed class Folder : IDisposable
    {
        public string Path { get; } = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "engine-checks", Guid.NewGuid().ToString("N"));

        public Folder() => Directory.CreateDirectory(Path);

        public string Write(string lines)
        {
            string file = System.IO.Path.Combine(Path, "recording.jsonl");
            File.WriteAllText(file, lines.ReplaceLineEndings("\n") + "\n");
            return file;
        }

        public void Dispose() => Directory.Delete(Path, recursive: true);
    }
}
