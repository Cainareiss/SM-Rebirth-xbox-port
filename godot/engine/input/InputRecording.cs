using System.Collections.Concurrent;
using System.Text;
using System.Threading;

namespace Engine.Input;

/// <summary>
/// A record of a session as the player plays it, asked for by starting the game with <c>--record</c> (a file named
/// for the time in the player's folder's <c>recordings</c>) or <c>--record=&lt;file&gt;</c>: enough to play the session
/// again update by update and to tell where each thing happened in it.
/// </summary>
/// <remarks>
/// The file is JSON lines, each written on one line (<see cref="RecordingStart"/>, <see cref="RecordingLine"/>). The first
/// is what the session starts from:
/// <code>{ "recording": 2, "version": "1.2.9", "started": "2026-12-08T12:00:00+00:00", "files": { "options.json": "...", "debug.json": "...", "saves/slot1.json": "..." } }</code>
/// the player's files as they stood, each as its text: every data file of the player's folder (the options, the tester's
/// assists and the like) and every file of its saves. (A recording of the first form, 1, gives "options", the options file
/// or null, and "saves", the saves by name, alone.) Then, in the order they come, one line each:
/// <code>
/// { "update": 1, "held": ["right", "jump"], "buttons": ["pad:0"] }   the actions held in an update, and the buttons that went down
/// { "update": 2, "held": [], "buttons": [], "pointer": [120, 64], "press": true, "back": true, "wheel": -1, "tap": true, "swipe": "Up" }   and what of the pointer changed
/// { "update": 3, "held": [], "buttons": [], "touches": [[40, 200, 0], [440, 210, 1]] }   and the fingers on a touch screen, each its place and number, as they change
/// { "update": 1, "screen": [256, 224] }                               the size of the picture, in the game's pixels, as it changes
/// { "update": 812, "room": "res://game/rooms/crateria/landing_site.tscn", "entry": "AtGunship" }   a room the player comes into, and by what ("" for a place given)
/// </code>
/// An input line is written before its update is played, so it is kept whatever the update does; a room line after
/// the update the player came into the room in. Only coming into a room is a room line: a pause, a menu or a message,
/// which take the player out of play for a while, are none. A thread of its own writes the lines, each flushed to the disk as it is
/// written, so the game's update never waits on the disk and a crash loses nothing written before it. A failure to
/// write is thrown on the game's thread with the next line asked for, and as the recording is closed.
/// </remarks>
public sealed class InputRecording : IDisposable
{
    /// <summary>The argument that asks for a recording, alone or with "=" and the file.</summary>
    private const string Argument = "--record";

    /// <summary>The form of the recording written.</summary>
    internal const int Form = 2;

    /// <summary>The folder of the player's folder the saves are kept in.</summary>
    internal const string SavesFolder = "saves";

    /// <summary>The lines waiting to be written.</summary>
    private readonly BlockingCollection<string> _lines = new();

    /// <summary>The thread that writes them.</summary>
    private readonly Thread _writer;

    /// <summary>What stopped the writing, to be thrown on the game's thread; null while it goes on.</summary>
    private volatile Exception? _failure;

    /// <summary>The player's coming into a room last written, none before the first.</summary>
    private Core.GameSession.RoomArrival? _arrival;

    /// <summary>The size of the picture last written, none before the first.</summary>
    private (int Width, int Height)? _screen;

    /// <summary>The fingers on a touch screen last written: none at first.</summary>
    private IReadOnlyList<Touch> _touches = [];

    private InputRecording(string file)
    {
        File = file;
        _writer = new Thread(Write) { Name = "Input recording", IsBackground = true };
        _writer.Start();
    }

    /// <summary>The file the recording is written to.</summary>
    public string File { get; }

    /// <summary>
    /// The file <paramref name="arguments"/> ask the session to be recorded to: the one named after <c>--record=</c>,
    /// or, for <c>--record</c> alone, one in <paramref name="defaultFolder"/> named for the time; null when none asks.
    /// </summary>
    public static string? AskedFile(IEnumerable<string> arguments, string defaultFolder)
    {
        ArgumentNullException.ThrowIfNull(arguments);
        foreach (string argument in arguments)
        {
            if (argument == Argument)
                return Path.Combine(defaultFolder, $"{DateTime.Now:yyyyMMdd-HHmmss}.jsonl");
            if (argument.StartsWith(Argument + "=", StringComparison.Ordinal))
            {
                string file = argument[(Argument.Length + 1)..];
                if (file.Length == 0)
                    throw new ArgumentException($"\"{argument}\" names no file to record to.");
                return Path.GetFullPath(file);
            }
        }

        return null;
    }

    /// <summary>
    /// Begins a recording to <paramref name="file"/> of a session that starts from the player's files in
    /// <paramref name="playerFolder"/>, the options in <paramref name="options"/> and the saves in <paramref name="saves"/>
    /// as they stand now, of the game's version <paramref name="version"/>.
    /// </summary>
    public static InputRecording Begin(string file, string playerFolder, string options, string saves, string version)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(file);
        ArgumentException.ThrowIfNullOrWhiteSpace(saves);
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(file)) ?? throw new ArgumentException($"\"{file}\" is in no folder."));
        var files = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (string data in Directory.Exists(playerFolder) ? Directory.GetFiles(playerFolder, "*.json").Order(StringComparer.Ordinal) : Enumerable.Empty<string>())
            files[Path.GetFileName(data)] = System.IO.File.ReadAllText(data);

        // The options are the ones kept with the game, whatever an older version's copy on the device holds.
        files.Remove(Core.PlayerFiles.OptionsFile);
        if (System.IO.File.Exists(options))
            files[Core.PlayerFiles.OptionsFile] = System.IO.File.ReadAllText(options);
        foreach (string save in Directory.Exists(saves) ? Directory.GetFiles(saves).Order(StringComparer.Ordinal) : Enumerable.Empty<string>())
            files[$"{SavesFolder}/{Path.GetFileName(save)}"] = System.IO.File.ReadAllText(save);

        var recording = new InputRecording(file);
        recording.Add(new RecordingStart
        {
            Recording = Form,
            Version = version,
            Started = DateTimeOffset.Now.ToString("O"),
            Files = files,
        }.Serialize());
        return recording;
    }

    /// <summary>Writes the input of update <paramref name="update"/>, before it is played.</summary>
    public void Played(long update, GameInput input)
    {
        ArgumentNullException.ThrowIfNull(input);
        Add(new RecordingLine
        {
            Update = update,
            Held = [.. input.Held.Select(action => action.Name).Order(StringComparer.Ordinal)],
            Buttons = [.. input.ButtonsPressed],
            Pointer = input.Pointer is { Moved: true, At: { } at } ? [at.X, at.Y] : null,
            Press = input.Pointer.Pressed ? true : null,
            Back = input.Pointer.Back ? true : null,
            Wheel = input.Pointer.Wheel != 0 ? input.Pointer.Wheel : null,
            Tap = input.Pointer.Tapped ? true : null,
            Swipe = input.Pointer.Swiped != Engine.Input.Swipe.None ? input.Pointer.Swiped : null,
            Touches = TouchesChanged(input.Touches) ? [.. input.Touches.Select(touch => new List<int> { touch.At.X, touch.At.Y, touch.Finger })] : null,
        }.Serialize());
    }

    /// <summary>Whether the fingers are not as last written; if not, they are taken as written.</summary>
    private bool TouchesChanged(IReadOnlyList<Touch> touches)
    {
        if (touches.SequenceEqual(_touches))
            return false;
        _touches = touches;
        return true;
    }

    /// <summary>
    /// Writes the player's coming into a room in update <paramref name="update"/>, <paramref name="arrival"/>, when it
    /// is another than was last written: each coming in is its own, into the same room again among them.
    /// </summary>
    public void Arrived(long update, Core.GameSession.RoomArrival? arrival)
    {
        if (arrival is null || ReferenceEquals(arrival, _arrival))
            return;
        _arrival = arrival;
        Add(new RecordingLine { Update = update, Room = arrival.Room, Entry = arrival.EntryPoint }.Serialize());
    }

    /// <summary>Writes the size of the picture, in the game's pixels, as of update <paramref name="update"/>, when it has changed.</summary>
    public void Screen(long update, int width, int height)
    {
        if (_screen == (width, height))
            return;
        _screen = (width, height);
        Add(new RecordingLine { Update = update, Screen = [width, height] }.Serialize());
    }

    /// <summary>Writes every line asked for, and throws what stopped the writing, if anything did.</summary>
    public void Dispose()
    {
        if (!_lines.IsAddingCompleted)
            _lines.CompleteAdding();
        _writer.Join();
        _lines.Dispose();
        if (_failure is { } failure)
            throw new IOException($"The recording to {File} could not be written.", failure);
    }

    /// <summary>Hands a line to the writer, first throwing what stopped the writing, if anything did.</summary>
    private void Add(string line)
    {
        if (_failure is { } failure)
            throw new IOException($"The recording to {File} could not be written.", failure);
        _lines.Add(line);
    }

    /// <summary>
    /// The writer's thread: each line to the file, flushed. What stops it is kept for the game's thread to throw, as an
    /// exception may not leave a thread of the process (AGENTS.md, process-boundary error handling).
    /// </summary>
    private void Write()
    {
        try
        {
            using var writer = new StreamWriter(File, append: false, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
            foreach (string line in _lines.GetConsumingEnumerable())
            {
                writer.WriteLine(line);
                writer.Flush();
            }
        }
        catch (Exception exception)
        {
            _failure = exception;
        }
    }
}
