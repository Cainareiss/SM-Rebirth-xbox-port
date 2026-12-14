using System.Diagnostics;
using System.Runtime.InteropServices;

namespace SuperMetroid.RebirthDiagnostic;

/// <summary>
/// The frame-time diagnostic shipped beside the Windows game (#4907). It runs with an administrator's rights, which
/// Windows' CPU recorder needs, asked for once as it starts. It starts the game beside it,
/// <c>SuperMetroidRebirth.exe</c>, the player's own copy with their settings, renderer and mods, as a host's diagnostic
/// run (<c>--diagnose --diagnose-hosted</c>), whose window shows every step: it starts recording the CPU
/// (<see cref="CpuRecording"/>) and tells the game to begin, and the game plays every demo, nothing pressed reaching it,
/// timing every frame. Once the game says its play is over and its frame times are written, it stops the recording,
/// cuts it down to the game's own thread switches (<see cref="GameSwitchesFilter"/>), and packs the frame times and the
/// recording into parts small enough to send (<see cref="ReportPacker"/>) in the run's folder's <c>send</c>; the game
/// shows that folder and closes.
/// </summary>
/// <remarks>
/// It exits with 0 once the game has closed after it is done, and with 1 and the whole failure on any other end, which
/// the game shows too while it is still open. A recording still running at a failure is cancelled.
/// </remarks>
internal static partial class Program
{
    /// <summary>Keeps Windows from putting up a dialog over an unhandled failure: the failure is printed and returned.</summary>
    [LibraryImport("kernel32.dll")]
    private static partial uint SetErrorMode(uint errorMode);

    /// <summary>The game's program, beside this one.</summary>
    private const string Game = "SuperMetroidRebirth.exe";

    /// <summary>What the game says, before its folder, once its play is over: the engine's DiagnosticHost.PlayedLine.</summary>
    private const string PlayedLine = "[diagnostic] played ";

    /// <summary>The folder within the run's folder the parts to send are written into.</summary>
    private const string SendFolder = "send";

    /// <summary>Runs the diagnostic behind the no-dialog process boundary; a failing exit code on error.</summary>
    private static int Main()
    {
        if (OperatingSystem.IsWindows())
            _ = SetErrorMode(0x0001 | 0x0002 | 0x8000);
        try
        {
            return Run();
        }
        catch (Exception exception)
        {
            Console.Error.WriteLine(exception.ToString());
            return 1;
        }
    }

    private static int Run()
    {
        string folder = AppContext.BaseDirectory;
        string gamePath = Path.Combine(folder, Game);
        if (!File.Exists(gamePath))
            throw new FileNotFoundException($"The game is not beside the diagnostic: {gamePath}", gamePath);
        var start = new ProcessStartInfo(gamePath) { WorkingDirectory = folder, UseShellExecute = false, RedirectStandardInput = true, RedirectStandardOutput = true };
        start.ArgumentList.Add("--diagnose");
        start.ArgumentList.Add("--diagnose-hosted");
        using Process game = Process.Start(start) ?? throw new InvalidOperationException($"{gamePath} could not be started.");

        // The game's output is read as it comes, so that it never waits on a full pipe, and its played line kept.
        string? played = null;
        using var playedOrGone = new ManualResetEventSlim();
        game.OutputDataReceived += (_, line) =>
        {
            if (line.Data is null)
            {
                playedOrGone.Set();
                return;
            }

            Console.WriteLine(line.Data);
            if (line.Data.StartsWith(PlayedLine, StringComparison.Ordinal))
            {
                played = line.Data[PlayedLine.Length..];
                playedOrGone.Set();
            }
        };
        game.BeginOutputReadLine();

        try
        {
            Tell(game, "step starting");
            using CpuRecording recording = CpuRecording.Start();
            Tell(game, "begin");
            playedOrGone.Wait();
            string run = played ?? throw new InvalidOperationException("The game closed before its demos were over.");

            Tell(game, "step saving");
            string recorded = Path.Combine(run, "recorded.etl");
            recording.Stop(recorded);

            Tell(game, "step filtering");
            string filtered = Path.Combine(run, "trace.etl");
            GameSwitchesFilter.Filter(recorded, filtered, game.Id);
            File.Delete(recorded);

            string send = Path.Combine(run, SendFolder);
            Directory.CreateDirectory(send);
            int told = -1;
            ReportPacker.Pack(run, filtered, send, done =>
            {
                int percent = (int)(done * 100);
                if (percent == told)
                    return;
                told = percent;
                Tell(game, $"step packing {percent}");
            });
            File.Delete(filtered);

            Tell(game, $"done {send}");
            game.WaitForExit();
            return 0;
        }
        catch (Exception exception)
        {
            Console.Error.WriteLine(exception.ToString());
            if (!game.HasExited)
                Tell(game, $"failed {exception.Message.ReplaceLineEndings(" ")}");
            return 1;
        }
    }

    /// <summary>Tells the game a line of the host's.</summary>
    private static void Tell(Process game, string line)
    {
        game.StandardInput.WriteLine(line);
        game.StandardInput.Flush();
    }
}
