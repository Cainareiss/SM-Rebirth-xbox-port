using System.Diagnostics;
using System.Globalization;
using System.Text.RegularExpressions;

namespace SuperMetroid.RebirthDiagnostic;

/// <summary>
/// The CPU recording around a diagnostic run, made by Windows' own recorder (<c>wpr.exe</c>, which needs the rights of
/// an administrator): the CPU sampled every <see cref="SampleInterval"/> with each sample's call stack, every thread
/// switch without one, and the records of processes, threads and modules that name the code sampled (<see cref="Profile"/>).
/// It is written to a file as it goes. Started, it is stopped into a file, or, left unstopped, cancelled as it is
/// disposed; either way the sampling interval the machine had before is put back.
/// </summary>
internal sealed partial class CpuRecording : IDisposable
{
    /// <summary>How often the CPU is sampled, in Windows' hundreds of nanoseconds: every 10 ms.</summary>
    private const int SampleInterval = 100_000;

    /// <summary>The recording profile's name within <see cref="Profile"/>.</summary>
    private const string ProfileName = "DiagCpu";

    /// <summary>
    /// The recording profile: no ready-thread events, no stacks but the samples', no user-mode providers, and buffers
    /// large enough that nothing is dropped.
    /// </summary>
    private const string Profile = """
        <?xml version="1.0" encoding="utf-8"?>
        <WindowsPerformanceRecorder Version="1.0" Author="Super Metroid Rebirth">
          <Profiles>
            <SystemCollector Id="DiagSystemCollector" Name="NT Kernel Logger">
              <BufferSize Value="1024" />
              <Buffers Value="256" />
            </SystemCollector>
            <SystemProvider Id="DiagSystemProvider">
              <Keywords>
                <Keyword Value="ProcessThread" />
                <Keyword Value="Loader" />
                <Keyword Value="SampledProfile" />
                <Keyword Value="CSwitch" />
              </Keywords>
              <Stacks>
                <Stack Value="SampledProfile" />
              </Stacks>
            </SystemProvider>
            <Profile Id="DiagCpu.Verbose.File" Name="DiagCpu" Description="Frame-time diagnostic CPU samples" LoggingMode="File" DetailLevel="Verbose">
              <Collectors>
                <SystemCollectorId Value="DiagSystemCollector">
                  <SystemProviderId Value="DiagSystemProvider" />
                </SystemCollectorId>
              </Collectors>
            </Profile>
          </Profiles>
        </WindowsPerformanceRecorder>
        """;

    private static string Wpr => Path.Combine(Environment.SystemDirectory, "wpr.exe");

    /// <summary>The machine's sampling interval before the recording, put back once it is over.</summary>
    private readonly int _intervalBefore;

    /// <summary>The profile's file, removed once the recording is over.</summary>
    private readonly string _profileFile;

    /// <summary>Whether the recording is running.</summary>
    private bool _running;

    private CpuRecording(int intervalBefore, string profileFile) => (_intervalBefore, _profileFile) = (intervalBefore, profileFile);

    /// <summary>Starts recording.</summary>
    /// <exception cref="InvalidOperationException">The recorder failed.</exception>
    public static CpuRecording Start()
    {
        int before = Interval();
        string profile = Path.Combine(Path.GetTempPath(), $"SuperMetroidRebirthDiagnostic-{Environment.ProcessId}.wprp");
        File.WriteAllText(profile, Profile);
        var recording = new CpuRecording(before, profile);
        try
        {
            Run("-setprofint", SampleInterval.ToString(CultureInfo.InvariantCulture));
            Run("-start", $"{profile}!{ProfileName}", "-filemode");
        }
        catch
        {
            // The interval set is put back and the profile removed before the failure goes on.
            recording.Dispose();
            throw;
        }

        recording._running = true;
        return recording;
    }

    /// <summary>Stops recording into <paramref name="trace"/>, without making symbol files beside it.</summary>
    /// <exception cref="InvalidOperationException">The recorder failed.</exception>
    public void Stop(string trace)
    {
        _running = false;
        Run("-stop", trace, "-skipPdbGen");
    }

    /// <summary>Cancels a recording still running and puts the sampling interval back.</summary>
    public void Dispose()
    {
        if (_running)
        {
            _running = false;
            Run("-cancel");
        }

        Run("-setprofint", _intervalBefore.ToString(CultureInfo.InvariantCulture));
        File.Delete(_profileFile);
    }

    /// <summary>The machine's sampling interval now.</summary>
    private static int Interval()
    {
        string said = Run("-profint");
        Match interval = IntervalSaid().Match(said);
        return interval.Success
            ? int.Parse(interval.Groups[1].Value, CultureInfo.InvariantCulture)
            : throw new InvalidOperationException($"wpr -profint said \"{said.Trim()}\", which names no interval.");
    }

    [GeneratedRegex(@"Profile Interval = (\d+)")]
    private static partial Regex IntervalSaid();

    /// <summary>Runs the recorder with <paramref name="arguments"/>, answering what it printed.</summary>
    /// <exception cref="InvalidOperationException">It ended failing.</exception>
    private static string Run(params string[] arguments)
    {
        var start = new ProcessStartInfo(Wpr) { UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true, CreateNoWindow = true };
        foreach (string argument in arguments)
            start.ArgumentList.Add(argument);
        using Process wpr = Process.Start(start) ?? throw new InvalidOperationException("wpr.exe could not be started.");
        Task<string> error = wpr.StandardError.ReadToEndAsync();
        string output = wpr.StandardOutput.ReadToEnd();
        wpr.WaitForExit();
        string said = output + error.Result;
        return wpr.ExitCode == 0
            ? said
            : throw new InvalidOperationException($"wpr {string.Join(' ', arguments)} failed with {wpr.ExitCode}: {said.Trim()}");
    }
}
