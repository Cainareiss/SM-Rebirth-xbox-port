using System.Text;
using System.Threading.Tasks;
using Engine.Audio;
using Engine.Content;
using Engine.Core;
using Godot;

namespace Game.Tests.Movies;

/// <summary>
/// A recorded movie played on an Android device, the scene the movie's own package starts in
/// (<c>godot/android-movie.ps1</c>, #4815): the game's assets made from the ROM kept beside them, as the game makes
/// them, then the movie played drawn, one update a frame as fast as the device draws them, and checked against the
/// cartridge on every update, as the movie runner checks it (<see cref="MovieRunner"/>). Everything it prints goes to
/// Godot's log, which the device's log carries, and it ends with the line <c>MOVIE EXIT</c> and the code its report
/// gives (<see cref="MovieReport"/>), or 2 on an error.
/// </summary>
/// <remarks>
/// A device's launcher passes the game no arguments, so the computer leaves them in the game's own folder of the
/// device's storage, beside its assets (<see cref="ContentLibrary.InstalledFolder"/>): <c>movie/arguments</c>, one a
/// line, as the movie runner takes them after Godot's <c>--</c>, the trace's folder given from
/// <c>movie/repository</c>, which holds the trace and the movie's file by the paths the repository gives them.
/// </remarks>
public partial class AndroidMovie : Node
{
    /// <summary>How many of the movie's updates are played between two lines that say how far it has come.</summary>
    private const int UpdatesPerProgressLine = 1000;

    private Task<int>? _making;
    private MoviePlayback? _movie;
    private MovieReport? _report;
    private IEnumerator<MovieStep>? _steps;
    private string _folder = "";
    private MovieFolders? _folders;
    private int _until, _lastProgress;
    private bool _done;

    /// <inheritdoc/>
    public override void _Ready()
    {
        try
        {
            Console.SetOut(TextWriter.Synchronized(new LogLines(GD.Print)));
            Console.SetError(TextWriter.Synchronized(new LogLines(GD.PrintErr)));
            string place = Path.GetDirectoryName(ContentLibrary.InstalledFolder)
                ?? throw new InvalidOperationException($"The assets' folder {ContentLibrary.InstalledFolder} is in no folder.");
            string root = Path.Combine(place, "movie");
            string repository = Path.Combine(root, "repository");
            string[] arguments = File.ReadAllLines(Path.Combine(root, "arguments")).Where(line => line.Length > 0).ToArray();
            (string trace, _until) = MovieArguments.Read(arguments);
            _folder = Path.Combine(repository, trace);
            _folders = new MovieFolders(repository, OS.GetUserDataDir());
            Console.WriteLine($"[movie] {_folder}, until {(_until == int.MaxValue ? "the end" : _until)}; assets in {ContentLibrary.InstalledFolder}");

            // Made off the drawing thread, as the game's own setup makes them, and told as the launcher's step tells it.
            var assets = new InstalledAssets(ProjectDefinition.Loaded.AssetsMaker, ContentLibrary.InstalledFolder);
            Engine.Shared.GameText words = assets.Maker.Words(new SettingValues(new Dictionary<string, string>()));
            _making = Task.Run(() => AssetsPreparation.Run(assets, words, [], Console.Out, Console.Error));
        }
        catch (Exception exception)
        {
            Fail(exception);
        }
    }

    /// <inheritdoc/>
    public override void _Process(double delta)
    {
        if (_done || _making is not { IsCompleted: true } making)
            return;
        try
        {
            if (_steps is null)
            {
                if (making.Result != 0)
                {
                    Finish(2);
                    return;
                }

                Begin();
            }

            IEnumerator<MovieStep> steps = _steps ?? throw new InvalidOperationException("The movie has not been begun.");
            MovieReport report = _report ?? throw new InvalidOperationException("The movie has not been begun.");
            if (!steps.MoveNext())
            {
                Finish(report.Ended());
                return;
            }

            MovieStep step = steps.Current;
            if (step.Ends && step.Update.Number >= _lastProgress + UpdatesPerProgressLine)
            {
                _lastProgress = step.Update.Number;
                Console.WriteLine($"[movie] update {step.Update.Number} of {_movie?.Trace.Updates.Count}");
            }

            if (report.After(step) is { } exitCode)
                Finish(exitCode);
        }
        catch (Exception exception)
        {
            Fail(exception);
        }
    }

    /// <summary>Begins the movie's game, drawn as fast as the device draws.</summary>
    private void Begin()
    {
        MovieFolders folders = _folders ?? throw new InvalidOperationException("The movie's folders are not read.");
        DisplayServer.WindowSetVsyncMode(DisplayServer.VSyncMode.Disabled);
        Godot.Engine.MaxFps = 0;
        _movie = new MoviePlayback(this, _folder, folders, session => new AudioDirector(session), loop => loop.FitToWindow(), new Game.Tools.RecordedLook(Lights: true, Effects3D: true));
        _report = new MovieReport(_movie, _until);
        _steps = _movie.Play().GetEnumerator();
    }

    /// <summary>The process boundary: an error is told whole and the movie ends with 2.</summary>
    private void Fail(Exception exception)
    {
        Console.Error.WriteLine(exception.ToString());
        Finish(2);
    }

    /// <summary>Tells the code the movie ends with, and ends it.</summary>
    private void Finish(int exitCode)
    {
        _done = true;
        try
        {
            _steps?.Dispose();
            _movie?.Dispose();
        }
        catch (Exception exception)
        {
            // Still the process boundary: a failure to close the movie is told whole and ends it as an error.
            Console.Error.WriteLine(exception.ToString());
            exitCode = 2;
        }

        Console.WriteLine($"MOVIE EXIT {exitCode}");
        GetTree().Quit(exitCode);
    }

    /// <summary>Hands what is written, a whole line at a time, to Godot's log.</summary>
    private sealed class LogLines(Action<string> print) : TextWriter
    {
        private readonly StringBuilder _line = new();

        /// <inheritdoc/>
        public override Encoding Encoding => Encoding.UTF8;

        /// <inheritdoc/>
        public override void Write(char value)
        {
            if (value != '\n')
            {
                _line.Append(value);
                return;
            }

            print(_line.ToString().TrimEnd('\r'));
            _line.Clear();
        }
    }
}
