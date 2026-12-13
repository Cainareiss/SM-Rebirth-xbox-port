using System.Diagnostics;
using System.Runtime.InteropServices;

namespace SuperMetroid.RebirthDiagnostic;

/// <summary>
/// The frame-time diagnostic shipped beside the Windows game (#4907): it starts the game beside it,
/// <c>SuperMetroidRebirth.exe</c>, with <c>--diagnose</c>, and ends. The game is the player's own copy, so the run is
/// played with their settings, renderer and mods: every demo plays through, nothing pressed reaching it, every frame is timed,
/// and the game closes itself, leaving its report in the <c>diagnostics</c> folder beside it, shown in Explorer.
/// </summary>
/// <remarks>It exits with 0 once the game is started, and with 1 and the whole failure when it cannot be.</remarks>
internal static partial class Program
{
    /// <summary>Keeps Windows from putting up a dialog over an unhandled failure: the failure is printed and returned.</summary>
    [LibraryImport("kernel32.dll")]
    private static partial uint SetErrorMode(uint errorMode);

    /// <summary>The game's program, beside this one.</summary>
    private const string Game = "SuperMetroidRebirth.exe";

    /// <summary>The game's argument that asks for a diagnostic run.</summary>
    private const string Diagnose = "--diagnose";

    /// <summary>Starts the game for a diagnostic run behind the no-dialog process boundary; a failing exit code on error.</summary>
    private static int Main()
    {
        if (OperatingSystem.IsWindows())
            _ = SetErrorMode(0x0001 | 0x0002 | 0x8000);
        try
        {
            string folder = AppContext.BaseDirectory;
            string game = Path.Combine(folder, Game);
            if (!File.Exists(game))
                throw new FileNotFoundException($"The game is not beside the diagnostic: {game}", game);
            var start = new ProcessStartInfo(game) { WorkingDirectory = folder, UseShellExecute = false };
            start.ArgumentList.Add(Diagnose);
            using Process started = Process.Start(start) ?? throw new InvalidOperationException($"{game} could not be started.");
            Console.WriteLine($"Started {Game} {Diagnose}: it plays every demo and closes, then shows its report in the diagnostics folder.");
            return 0;
        }
        catch (Exception exception)
        {
            Console.Error.WriteLine(exception.ToString());
            return 1;
        }
    }
}
