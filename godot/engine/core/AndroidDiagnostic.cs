using Godot;

namespace Engine.Core;

/// <summary>
/// The diagnostic app that started the game on Android (#4942, <c>diagnostic/android</c>), where one did: a program of
/// its own, as the Windows build's is (<see cref="DiagnosticHost"/>). No app can read another's files there, nor give it
/// arguments, so it starts the game with an extra (<see cref="Extra"/>) that asks for a diagnostic run
/// (<see cref="FrameTimes"/>) and says where the game may write what it timed.
/// </summary>
public sealed class AndroidDiagnostic
{
    /// <summary>The extra of the game's start that says where the run's files are to be written, a content address.</summary>
    public const string Extra = "diagnose";

    private readonly string _address;

    private AndroidDiagnostic(string address) => _address = address;

    /// <summary>
    /// The app that asked for this run of the game as a diagnostic, none where the player started it. Asked as the game
    /// begins: Godot lets go of Android before the last of the game has left the tree.
    /// </summary>
    public static AndroidDiagnostic? Asking()
    {
        if (OS.GetName() != "Android")
            return null;
        GodotObject activity = Godot.Engine.GetSingleton("AndroidRuntime").Call("getActivity").AsGodotObject()
            ?? throw new InvalidOperationException("Android runs the game in no activity.");
        GodotObject start = activity.Call("getIntent").AsGodotObject()
            ?? throw new InvalidOperationException("Android does not say how the game was started.");
        string address = start.Call("getStringExtra", Extra).AsString();
        return address.Length > 0 ? new AndroidDiagnostic(address) : null;
    }

    /// <summary>Hands the app <paramref name="files"/>, the last of which tells it that it has them all.</summary>
    /// <exception cref="IOException">One could not be written.</exception>
    public void Give(IEnumerable<string> files)
    {
        ArgumentNullException.ThrowIfNull(files);
        foreach (string file in files)
        {
            string address = $"{_address}/{Path.GetFileName(file)}";
            using Godot.FileAccess given = Godot.FileAccess.Open(address, Godot.FileAccess.ModeFlags.Write)
                ?? throw new IOException($"{address} could not be opened: {Godot.FileAccess.GetOpenError()}");
            if (!given.StoreBuffer(File.ReadAllBytes(file)))
                throw new IOException($"{address} could not be written: {given.GetError()}");
        }
    }
}
