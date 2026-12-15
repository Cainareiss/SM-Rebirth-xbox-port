using System.Globalization;
using System.Text;
using Engine.Content;
using Engine.Ui;
using Godot;

namespace Engine.Core;

/// <summary>
/// The timing of a diagnostic run (#4907): the game started with <c>--diagnose</c> (<see cref="Flag"/>), as a player's
/// copy of it starts, with their settings, renderer and mods, plays its definition's diagnostic game unattended
/// (<see cref="GameDefinition.CreateDiagnosticGame"/>), no key, button or pointer the player presses reaching it (no
/// devices are watched, the picture passes nothing on, the window's controls take nothing), and ends once that has
/// played all it plays (<see cref="GameDefinition.HasDiagnosed"/>). Every frame drawn meanwhile is timed, each part of
/// it (<see cref="FrameTime"/>), and at the end written, in the folder <see cref="Folder"/> beside the game, as a CSV
/// of every frame and a summary: the machine, its graphics and display, the renderer, the player's settings and
/// mods, then the frames summed up (<see cref="FrameSummary"/>), which goes to Godot's log too. The summary is shown
/// in the system's file manager where anything is drawn. A run whose window is closed before it is over is written as
/// far as it went. On Android the run is asked for by an app of its own, which is handed both files
/// (<see cref="AndroidDiagnostic"/>).
/// </summary>
/// <remarks>
/// A host's run (<see cref="DiagnosticHost"/>, the Windows build's diagnostic program recording the CPU around it) shows
/// on a screen of words what the host is doing (<see cref="StatusScreen"/>): before its play, that the recording is
/// starting, and it plays nothing until the host says it has begun; after it, the host's steps as it saves, cuts down
/// and packs what it recorded, with how far each has come. Once the host is done the folder to send is shown and the
/// program ends; a host that fails, or goes away first, is said on the screen, which stays until the window is closed.
/// </remarks>
public sealed partial class FrameTimes : Node
{
    /// <summary>The argument that asks for a diagnostic run.</summary>
    public const string Flag = "--diagnose";

    /// <summary>The folder beside the game the runs are written into.</summary>
    public const string Folder = "diagnostics";

    /// <summary>How many of the slowest frames the summary lists.</summary>
    private const int Slowest = 40;

    /// <summary>
    /// The frames between two looks for the viewports to measure and the lights on: looking costs more than many a
    /// frame's own work. A viewport found that has left the tree since is not asked for its times.
    /// </summary>
    private const int LookEvery = 30;

    /// <summary>Whether <paramref name="arguments"/> ask for a diagnostic run.</summary>
    public static bool IsAsked(IEnumerable<string> arguments) => arguments.Contains(Flag);

    private readonly GameSession _session;
    private readonly List<FrameTime> _frames = [];
    private readonly List<Viewport> _viewports = [];
    private readonly DateTime _began = DateTime.Now;
    private ulong _frameStart, _lastFrameStart;
    private double _updateMs;
    private int _updates;
    private TimeSpan _gcPaused;
    private int _gcs;
    private int _sinceLook = LookEvery, _lightsOn, _shadowed;
    private bool _written;

    /// <summary>The host of the run, none for a run of its own.</summary>
    private readonly DiagnosticHost? _host;

    /// <summary>The app that asked for the run on Android and is handed what it timed, none otherwise.</summary>
    private readonly AndroidDiagnostic? _app;

    /// <summary>What a host's run shows before and after its play, over everything; none for a run of its own.</summary>
    private readonly CanvasLayer? _status;
    private readonly StatusScreen? _screen;

    /// <summary>Whether the run is playing, and so timed: a host's from when the host has begun until it is over.</summary>
    private bool _playing;

    /// <summary>Whether a host's run is waiting for the host to begin it.</summary>
    public bool Waits { get; private set; }

    /// <summary>
    /// The timing of a diagnostic run of <paramref name="session"/>, worked around by <paramref name="host"/>, or none for
    /// a run of its own; it times once it is in the tree, a host's once the host has begun it. What it timed is handed to
    /// <paramref name="app"/>, where Android's diagnostic app asked for the run.
    /// </summary>
    public FrameTimes(GameSession session, DiagnosticHost? host, AndroidDiagnostic? app)
    {
        _session = session ?? throw new ArgumentNullException(nameof(session));
        _host = host;
        _app = app;
        Name = nameof(FrameTimes);
        // Processed after every other node, so that its processing ends the frame's.
        ProcessPriority = int.MaxValue;
        _playing = host is null;
        Waits = host is not null;
        if (host is not null)
        {
            _screen = new StatusScreen("Screen");
            _status = new CanvasLayer { Name = "DiagnosticStatus", Layer = 128 };
            _status.AddChild(_screen);
            AddChild(_status);
            _screen.Say(Words(DiagnosticWords.Starting));
        }
    }

    /// <summary>The game's words of <paramref name="name"/>, in the player's language, with what is written in their braces.</summary>
    private string Words(string name, params (string Name, string Value)[] filled) => _session.Text.Get(name, filled);

    /// <summary>A frame is late when it comes more than half as late again as the one update a frame the game draws at most.</summary>
    private static double LateMs => 1.5 * 1000.0 / Godot.Engine.PhysicsTicksPerSecond;

    /// <inheritdoc/>
    public override void _Ready()
    {
        GetTree().ProcessFrame += FrameBegins;
        (_gcPaused, _gcs) = (GC.GetTotalPauseDuration(), GC.CollectionCount(0));
        GD.Print($"[diagnostic] timing every frame until the run is over; it is written into {FolderPath}");
    }

    /// <summary>Notes that one update of the game was played, taking <paramref name="microseconds"/>.</summary>
    public void Updated(ulong microseconds)
    {
        _updateMs += microseconds / 1000.0;
        _updates++;
    }

    /// <summary>Godot begins a frame's processing: the frame's own updates are played before it.</summary>
    private void FrameBegins() => _frameStart = Time.GetTicksUsec();

    /// <inheritdoc/>
    public override void _Process(double delta)
    {
        try
        {
            ulong end = Time.GetTicksUsec();
            if (_host is not null)
                Hear(_host);
            if (_playing && _lastFrameStart != 0)
                _frames.Add(Frame(end));
            _lastFrameStart = _playing ? _frameStart : 0;
            (_updateMs, _updates) = (0, 0);
        }
        catch (Exception exception)
        {
            Fail(exception);
        }
    }

    /// <summary>The frame whose processing ends at <paramref name="end"/>.</summary>
    private FrameTime Frame(ulong end)
    {
        if (++_sinceLook >= LookEvery)
            Look();

        double cpu = RenderingServer.GetFrameSetupTimeCpu(), gpu = 0;
        foreach (Viewport viewport in _viewports)
        {
            if (!IsInstanceValid(viewport) || !viewport.IsInsideTree())
                continue;
            cpu += RenderingServer.ViewportGetMeasuredRenderTimeCpu(viewport.GetViewportRid());
            gpu += RenderingServer.ViewportGetMeasuredRenderTimeGpu(viewport.GetViewportRid());
        }

        TimeSpan paused = GC.GetTotalPauseDuration();
        int collections = GC.CollectionCount(0);
        double gcMs = (paused - _gcPaused).TotalMilliseconds;
        int gcs = collections - _gcs;
        (_gcPaused, _gcs) = (paused, collections);

        string room = _session.RoomInPlay is { } inPlay
            ? Path.GetFileNameWithoutExtension(inPlay.SceneFilePath.Length > 0 ? inPlay.SceneFilePath : inPlay.Name.ToString())
            : "";
        return new FrameTime(
            _frames.Count + 1,
            _session.Mode.GetType().Name,
            room,
            _updates,
            _updateMs,
            (end - _frameStart) / 1000.0,
            cpu,
            gpu,
            (_frameStart - _lastFrameStart) / 1000.0,
            gcMs,
            gcs,
            (int)Performance.GetMonitor(Performance.Monitor.RenderTotalDrawCallsInFrame),
            _lightsOn,
            _shadowed);
    }

    /// <summary>Finds the viewports to measure, each set to be measured, and counts the lights on.</summary>
    private void Look()
    {
        _sinceLook = 0;
        _viewports.Clear();
        Viewport root = GetTree().Root;
        _viewports.Add(root);
        (_lightsOn, _shadowed) = (0, 0);
        foreach (Node node in Everything(root))
        {
            if (node is SubViewport sub)
                _viewports.Add(sub);
            if (node is Light2D { Enabled: true } light && light.IsVisibleInTree())
            {
                _lightsOn++;
                if (light.ShadowEnabled)
                    _shadowed++;
            }
        }

        foreach (Viewport viewport in _viewports)
            RenderingServer.ViewportSetMeasureRenderTime(viewport.GetViewportRid(), true);
    }

    private static IEnumerable<Node> Everything(Node from)
    {
        foreach (Node child in from.GetChildren(includeInternal: true))
        {
            yield return child;
            foreach (Node below in Everything(child))
                yield return below;
        }
    }

    /// <summary>Takes in turn everything the host has said, and does as it says.</summary>
    private void Hear(DiagnosticHost host)
    {
        StatusScreen screen = _screen ?? throw new InvalidOperationException("A host's run has no screen.");
        while (host.TryTake(out DiagnosticHost.Message message))
        {
            switch (message.Kind)
            {
                case DiagnosticHost.Kind.Begin:
                    Waits = false;
                    _playing = true;
                    (_gcPaused, _gcs) = (GC.GetTotalPauseDuration(), GC.CollectionCount(0));
                    _status!.Visible = false;
                    GD.Print("[diagnostic] the host has begun the run");
                    break;
                case DiagnosticHost.Kind.Step:
                    _status!.Visible = true;
                    screen.Say(message.Done is { } done
                        ? Words(message.Words, ("percent", ((int)Math.Round(done * 100)).ToString(CultureInfo.InvariantCulture)))
                        : Words(message.Words));
                    screen.Measure(message.Done);
                    break;
                case DiagnosticHost.Kind.Done:
                    screen.Measure(null);
                    screen.Say(Words(DiagnosticWords.Done));
                    GD.Print($"[diagnostic] the host is done: {message.Text}");
                    OS.ShellShowInFileManager(message.Text);
                    GetTree().Quit(0);
                    return;
                case DiagnosticHost.Kind.Failed:
                    screen.Measure(null);
                    screen.Say(Words(DiagnosticWords.Failed, ("reason", message.Text)));
                    GD.PrintErr($"[diagnostic] the host failed: {message.Text}");
                    break;
                default:
                    screen.Measure(null);
                    screen.Say(Words(DiagnosticWords.Lost));
                    GD.PrintErr("[diagnostic] the host went away before it was done");
                    return;
            }
        }
    }

    /// <summary>
    /// The run's play is over: what it timed is written; a run of its own shows it and ends the program, and a host's
    /// tells the host, whose steps it then shows.
    /// </summary>
    public void Finish()
    {
        _playing = false;
        string folder = Write(whole: true);
        if (_host is null)
        {
            ShowWritten(folder);
            GetTree().Quit(0);
            return;
        }

        _status!.Visible = true;
        _screen!.Say(Words(DiagnosticWords.Saving));
        DiagnosticHost.Played(folder);
    }

    /// <summary>
    /// Shows the summary in <paramref name="folder"/> to the player who watched it, or hands what is there to the app that
    /// asked for the run; a run where nothing is drawn has no one watching.
    /// </summary>
    private void ShowWritten(string folder)
    {
        if (_app is not null)
            _app.Give([Path.Combine(folder, FramesFile), Path.Combine(folder, SummaryFile)]);
        else if (DisplayServer.GetName() != "headless")
            OS.ShellShowInFileManager(Path.Combine(folder, SummaryFile));
    }

    /// <summary>The names of the summary and of the CSV of every frame, in the run's own folder.</summary>
    private const string SummaryFile = "summary.txt", FramesFile = "frames.csv";

    /// <summary>A run left before it is over, its window closed, is written as far as it went.</summary>
    public override void _ExitTree()
    {
        GetTree().ProcessFrame -= FrameBegins;
        if (_written)
            return;
        try
        {
            string folder = Write(whole: false);
            if (_host is null)
                ShowWritten(folder);
        }
        catch (Exception exception)
        {
            Fail(exception);
        }
    }

    /// <summary>The folder the runs are written into, beside the assets tree: beside the exported game, in its own folder.</summary>
    private static string FolderPath => Path.Combine(
        Path.GetDirectoryName(ContentLibrary.ProjectFolder) ?? throw new InvalidOperationException($"The assets' folder {ContentLibrary.ProjectFolder} is in no folder."),
        Folder);

    /// <summary>
    /// Writes the CSV of every frame and the summary into the run's own folder, named for when it began, and prints the
    /// summary into Godot's log; answers the folder.
    /// </summary>
    private string Write(bool whole)
    {
        _written = true;
        string folder = Path.Combine(FolderPath, _began.ToString("yyyy-MM-dd_HH-mm-ss", CultureInfo.InvariantCulture));
        Directory.CreateDirectory(folder);
        string csv = Path.Combine(folder, FramesFile);
        string summary = Path.Combine(folder, SummaryFile);
        File.WriteAllText(csv, Csv());
        List<string> lines = [.. Machine(whole), "", .. FrameSummary.Lines(_frames, LateMs, Slowest)];
        File.WriteAllLines(summary, lines);
        foreach (string line in lines)
            GD.Print(line);
        GD.Print($"[diagnostic] wrote {summary} and {csv}");
        return folder;
    }

    /// <summary>Every frame, a row each.</summary>
    private string Csv()
    {
        var csv = new StringBuilder("frame,mode,room,updates,update_ms,process_ms,cpu_draw_ms,gpu_ms,frame_ms,gc_ms,gcs,draw_calls,lights_on,shadowed\n");
        foreach (FrameTime frame in _frames)
        {
            csv.Append(CultureInfo.InvariantCulture,
                $"{frame.Frame},{frame.Mode},{frame.Room},{frame.Updates},{frame.UpdateMs:0.000},{frame.ProcessMs:0.000},{frame.CpuDrawMs:0.000},{frame.GpuMs:0.000},{frame.FrameMs:0.000},{frame.GcMs:0.000},{frame.Gcs},{frame.DrawCalls},{frame.LightsOn},{frame.Shadowed}\n");
        }

        return csv.ToString();
    }

    /// <summary>The run, the machine it ran on, its graphics and display, and the player's settings and mods.</summary>
    private IEnumerable<string> Machine(bool whole)
    {
        Window window = GetWindow();
        int screen = DisplayServer.WindowGetCurrentScreen();
        Vector2I screenSize = DisplayServer.ScreenGetSize(screen);
        Renderer running = Renderer.Running;
        yield return "Frame-time diagnostic";
        yield return $"Version: {ProjectSettings.GetSetting("application/config/version", "").AsString()}";
        yield return $"Began: {_began.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture)}; {(whole ? "ran to the end" : "ended early: the window was closed")}";
        yield return $"System: {OS.GetName()} {OS.GetVersion()}";
        yield return $"Processor: {OS.GetProcessorName()}, {OS.GetProcessorCount()} threads";
        yield return $"Graphics: {RenderingServer.GetVideoAdapterName()} ({RenderingServer.GetVideoAdapterVendor()}), {RenderingServer.GetVideoAdapterApiVersion()}";
        yield return $"Driver: {string.Join(" ", OS.GetVideoAdapterDriverInfo())}";
        yield return $"Renderer: {running.Method} on {running.Driver}";
        yield return FormattableString.Invariant(
            $"Display: {screenSize.X}x{screenSize.Y} at {DisplayServer.ScreenGetRefreshRate(screen):0.##} Hz; window {window.Size.X}x{window.Size.Y}, {window.Mode}; vsync {DisplayServer.WindowGetVsyncMode()}; at most {Godot.Engine.MaxFps} frames a second");
        yield return FormattableString.Invariant(
            $"Video memory in use at the end: {Performance.GetMonitor(Performance.Monitor.RenderVideoMemUsed) / (1024 * 1024):0} MB");
        yield return $"Settings: {string.Join(", ", _session.Options.Settings.OrderBy(setting => setting.Key, StringComparer.Ordinal).Select(setting => $"{setting.Key}={setting.Value}"))}";
        IReadOnlyList<InstalledMod> mods = _session.Mods.All;
        yield return mods.Count == 0 ? "Mods: none" : "Mods:";
        foreach (InstalledMod mod in mods)
        {
            string options = string.Join(", ", mod.Options.Where(option => option.On).Select(option => option.Name));
            yield return $"  {mod.Manifest.Name} {mod.Manifest.Version}: {(mod.On ? "on" : "off")}{(options.Length > 0 ? $" ({options})" : "")}";
        }
    }

    /// <summary>The process boundary: the error is printed in full and the program ends failing.</summary>
    private void Fail(Exception exception)
    {
        GD.PrintErr(exception.ToString());
        SetProcess(false);
        GetTree().Quit(1);
    }
}
