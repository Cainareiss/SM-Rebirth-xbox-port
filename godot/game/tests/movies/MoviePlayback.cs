using Engine.Audio;
using Engine.Core;
using Game.Saves;
using Engine.Input;
using Godot;

namespace Game.Tests.Movies;

/// <summary>
/// One recorded movie played through the game, an update of the game at a time, and checked against the cartridge on
/// every update of the movie: what the movie runner (<see cref="MovieRunner"/>) plays straight through and the
/// recorder (<c>Game.Tools.Recorder</c>) plays a frame at a time. The game is given one update for each update of the
/// movie, with the movie's buttons; hardware lag is not played. It never puts the game right from the movie. What
/// the host of a recording stands in for is the hardware the recording was made on: its sound program answers the
/// game when the cartridge's answered, and its doors load their rooms at the pace the console did
/// (<see cref="MovieGame"/>).
/// </summary>
/// <remarks>
/// A movie that begins as the console is switched on begins the game as a player's is, on an empty folder of saves
/// holding the cartridge's saved games. One that begins from a snapshot is brought to the snapshot first
/// (<see cref="MovieStart"/>), as it is made. A reset of the console inside a movie ends the game and begins it again
/// on the same saves. A message box, which the cartridge plays inside one of its updates reading the controller
/// itself, is played with the movie's own frames (<see cref="MovieFile"/>) for as long as the cartridge's lasted.
/// </remarks>
public sealed class MoviePlayback : IDisposable
{
    private readonly Node _host;
    private readonly Func<GameSession, AudioDirector> _directorOf;
    private readonly Action<GameLoop> _begun;
    private readonly MovieFile _file;
    private readonly GameDefinition _definition;
    private readonly string _saves;
    private readonly Game.Tools.RecordedLook _look;

    private GameLoop? _loop;
    private AudioDirector? _director;
    private MovieController? _controller;

    /// <summary>The states of the cartridge's sound handler in the record of the update last played; null when that update had none.</summary>
    private int[]? _soundStates;

    /// <summary>The names of the settings the cartridge keeps with a file.</summary>
    private static readonly string[] FileSettings =
        [Settings.PlayerSettings.IconCancel.Name, Settings.PlayerSettings.Moonwalk.Name, Settings.PlayerSettings.Language.Name];

    /// <summary>The special settings and the controls the cartridge has with each file, by its slot; and the slot of the file being played.</summary>
    private readonly Dictionary<int, (Dictionary<string, string> Settings, Dictionary<string, string> Controls)> _ofFile = [];
    private int? _playing;

    /// <summary>
    /// Opens the movie whose trace is the folder <paramref name="folder"/>, played from <paramref name="folders"/>, and
    /// begins its game under <paramref name="host"/>: <paramref name="directorOf"/> makes the host of a game's sounds,
    /// and <paramref name="begun"/> is told of each game begun, the first and any begun again by a reset; each is drawn
    /// in <paramref name="look"/>.
    /// </summary>
    public MoviePlayback(Node host, string folder, MovieFolders folders, Func<GameSession, AudioDirector> directorOf, Action<GameLoop> begun, Game.Tools.RecordedLook look)
    {
        ArgumentNullException.ThrowIfNull(host);
        ArgumentNullException.ThrowIfNull(folders);
        ArgumentNullException.ThrowIfNull(directorOf);
        ArgumentNullException.ThrowIfNull(begun);
        ArgumentNullException.ThrowIfNull(look);
        (_host, _directorOf, _begun, _look) = (host, directorOf, begun, look);
        Trace = MovieTrace.Open(folder);
        Check = new MovieCheck(Trace);
        _file = MovieFile.Of(Trace, folders.Repository);
        Console.WriteLine($"MOVIE {Trace.Name}: {Trace.Updates.Count} updates, {Trace.RecordCount} records, layout {Trace.Layout}, " +
            (Trace.StartsFromReset ? "from switching on" : "from a snapshot"));

        _definition = MovieGame.Of(ProjectDefinition.Loaded);
        _saves = Path.Combine(folders.Scratch, "movie-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_saves);
        if (Trace.StartsFromReset)
        {
            // The cartridge's saved games, and the slot its choice of saved game begins on, as the game keeps them.
            var kept = new SaveFile(_saves, _definition.SaveSlots);
            for (int slot = 0; slot < _definition.SaveSlots; slot++)
            {
                if (!CartridgeSave.Holds(_file.KeptMemory, slot))
                    continue;
                CartridgeSave save = CartridgeSave.OfSlot(_file.KeptMemory, slot, Engine.Content.ContentLibrary.ForProject());
                kept.Write(slot + 1, save.Data);
                _ofFile[slot + 1] = (save.FileSettings, save.FileControls);
                Console.WriteLine($"SAVED GAME in slot {slot + 1} of the cartridge: {save.Data.Room} at {save.Data.EntryPoint}, {save.Data.Facts.Count} facts, {save.Data.Explored.Count} cells explored.");
                foreach (string missing in save.NotCarried)
                    Console.WriteLine("  not carried: " + missing);
            }

            kept.ChosenSlot = CartridgeSave.ChosenSlot(_file.KeptMemory) + 1;
            Begin();

            // The cartridge keeps controls and special settings with each file; the game keeps one set (#4647): the
            // file the choice begins on gives them until the movie takes one (TakeFile).
            int chosen = kept.ChosenSlot - 1;
            if (CartridgeSave.Holds(_file.KeptMemory, chosen))
                CartridgeSave.OfSlot(_file.KeptMemory, chosen, Engine.Content.ContentLibrary.ForProject()).ApplySettings(Session.Options, _definition.AllActions);
        }
        else
        {
            Begin();
            IReadOnlyList<string> missed = MovieStart.FromSnapshot(Session, Trace.InitialMemory(), Step, InputOf);
            _playing = Session.Slot;
            Console.WriteLine("BEGUN from the snapshot. Not carried from it yet:");
            foreach (string missing in missed)
                Console.WriteLine("  " + missing);
        }
    }

    /// <summary>The movie's trace.</summary>
    public MovieTrace Trace { get; }

    /// <summary>The comparison of the game with the cartridge, and what of it is not decided yet.</summary>
    public MovieCheck Check { get; }

    /// <summary>The game being played: the one begun last.</summary>
    public GameSession Session => (_loop ?? throw new InvalidOperationException("The game has not been begun.")).Session;

    /// <summary>
    /// Plays the movie: each step of the enumeration plays exactly one update of the game, and says which update of the
    /// movie it was part of, whether it ended it, and, where it did, how the game then differed from the cartridge.
    /// It plays on past a difference for as long as it is enumerated.
    /// </summary>
    public IEnumerable<MovieStep> Play()
    {
        IReadOnlyList<MovieUpdate> updates = Trace.Updates;
        for (int index = 0; index < updates.Count; index++)
        {
            MovieUpdate update = updates[index];
            MovieUpdate? next = index + 1 < updates.Count ? updates[index + 1] : null;
            bool boxContinues = Session.Mode is MessageBoxMode;
            ExpectSounds(update);
            ((MovieGame)_definition).Loads.Expect(updates, index);
            ((MovieGame)_definition).MusicLoads.Expect(updates, index);
            bool choosing = Session.Mode is Menus.FileSelectMode;
            Step(InputOf(update.Buttons, update.Pressed));
            if (choosing && Session.Mode is not (Menus.FileSelectMode or Menus.TitleMode))
                TakeFile(Session.Slot);

            var differences = new List<string>();
            foreach (MovieStep within in PlayMessageBox(update, next, boxContinues, differences))
                yield return within;

            if (next is { ConsoleReset: true })
            {
                // The cartridge's record at a reset is of the console before its start-up has run: it is not
                // compared, and the game is ended and begun again on the same saves.
                Console.WriteLine($"RESET of the console before update {next.Number} (movie frame {next.SourceFrame}).");
                PutFileAway();
                End();
                Begin();
                _soundStates = null;
            }
            else if (update.ExpectedRecord is { } record)
            {
                Trace.ReadTo(record);
                differences.AddRange(Check.Differences(Session, update));
            }

            yield return new MovieStep(update, true, next is null, differences);
        }
    }

    /// <summary>Ends the game and closes the movie, the saves it was played on deleted.</summary>
    public void Dispose()
    {
        End();
        Trace.Dispose();
        Directory.Delete(_saves, recursive: true);
    }

    /// <summary>Begins the game on the movie's saves, as switching the console on does.</summary>
    private void Begin()
    {
        // The options as the game's own start makes them: the game's standard buttons, and its actions on its controls.
        Options options = Options.Load(Path.Combine(_saves, "options.json"), _definition.StandardBindings);
        // Recordings of the cartridge play as the cartridge does (#4375).
        Game.Settings.PlayerSettings.TasSync.Set(options.Settings, true);
        _look.Apply(options.Settings);
        options.AddMissingControls(_definition.StandardControls);
        _controller = new MovieController(_definition, options);
        _loop = new GameLoop { Name = "MovieLoop" };
        _loop.Start(_definition, _controller, Engine.Content.ContentLibrary.ForProject(), Engine.Content.InstalledMods.None, new SaveFile(_saves, _definition.SaveSlots), options);
        _host.AddChild(_loop);
        _loop.SetPhysicsProcess(false);
        _director = _directorOf(_loop.Session);
        _loop.AddChild(_director);
        _director.SetPhysicsProcess(false);
        _begun(_loop);
    }

    /// <summary>Ends the game, as switching the console off does.</summary>
    private void End()
    {
        if (_loop is null)
            return;
        _host.RemoveChild(_loop);
        _loop.Free();
        (_loop, _director, _controller) = (null, null, null);
    }

    /// <summary>Plays one update of the game with <paramref name="input"/>, and gives the sounds' host its turn after it.</summary>
    private void Step(GameInput input)
    {
        Session.Step(input);
        (_director ?? throw new InvalidOperationException("The game has not been begun.")).Step();
    }

    /// <summary>
    /// Makes the player's settings those of the file the movie has just taken, as the cartridge does, which keeps its own
    /// with each (the game keeps one set, #4647): a saved game's, or a new one's, the special settings off, in English, with
    /// the standard controls. What the movie then changes in the options it changes from there.
    /// </summary>
    private void TakeFile(int slot)
    {
        Options options = Session.Options;
        PutFileAway();
        _playing = slot;
        if (!Session.Saves.Has(slot))
        {
            var begun = new Dictionary<string, string>();
            Settings.PlayerSettings.IconCancel.Set(begun, false);
            Settings.PlayerSettings.Moonwalk.Set(begun, false);
            Settings.PlayerSettings.Language.Set(begun, Settings.LanguageSetting.Default);
            _ofFile[slot] = (begun, new Dictionary<string, string>(_definition.StandardControls));
        }

        if (!_ofFile.TryGetValue(slot, out (Dictionary<string, string> Settings, Dictionary<string, string> Controls) file))
            throw new InvalidOperationException($"The movie took the saved game of slot {slot}, whose settings on the cartridge are not known.");
        foreach ((string name, string value) in file.Settings)
            options.Settings[name] = value;
        options.Controls = new Dictionary<string, string>(file.Controls);
        options.ApplyBindings(_definition.AllActions);
    }

    /// <summary>
    /// Keeps the settings of the file being played as they are now, as the cartridge has them with it, for the movie to
    /// take it again: as it takes another file, or the console is reset, whose game begins with settings of its own.
    /// </summary>
    private void PutFileAway()
    {
        if (_playing is not { } slot)
            return;
        Options options = Session.Options;
        _ofFile[slot] = (FileSettings.Where(options.Settings.ContainsKey).ToDictionary(name => name, name => options.Settings[name]), new Dictionary<string, string>(options.Controls));
        _playing = null;
    }

    private GameInput InputOf(int held, int pressed) =>
        (_controller ?? throw new InvalidOperationException("The game has not been begun.")).InputOf(held, pressed);

    /// <summary>
    /// Tells the game's sound program what the recording shows of the update about to be played: the states of the
    /// cartridge's sound handler as it began and as it ended, where the update and the one before it have records and
    /// the trace's layout keeps them.
    /// </summary>
    private void ExpectSounds(MovieUpdate update)
    {
        CapturedSoundProgram program = ((MovieGame)_definition).Program ?? throw new InvalidOperationException("The game has not been begun.");
        int[]? before = _soundStates;
        _soundStates = null;
        if (update.ExpectedRecord is { } record && Trace.Keeps(Cartridge.SoundStates, Cartridge.SoundLibraries + 1))
        {
            Trace.ReadTo(record);
            _soundStates = [.. Enumerable.Range(0, Cartridge.SoundLibraries).Select(library => Trace.Word(Cartridge.SoundStates + library) & 0xFF)];
        }

        program.Expect(before, _soundStates);
    }

    /// <summary>
    /// Plays the frames of a message box the cartridge played inside <paramref name="update"/>, with the movie's own
    /// buttons on each, a step of the enumeration before each, and adds to <paramref name="differences"/> how the game's
    /// box differed from the cartridge's.
    /// </summary>
    private IEnumerable<MovieStep> PlayMessageBox(MovieUpdate update, MovieUpdate? next, bool boxContinues, List<string> differences)
    {
        if (Session.Mode is not MessageBoxMode)
        {
            if (update.MessageBoxStartFrame is { } opened)
                differences.Add($"the cartridge opened a message box on movie frame {opened}; the game opened none");
            else if (update.MessageBoxEndFrame is { } closed)
                differences.Add($"the cartridge closed a message box on movie frame {closed}; the game had none open");
            yield break;
        }

        if (boxContinues && update.MessageBoxStartFrame is not null)
        {
            differences.Add("the cartridge opened a new message box while the game's was still open");
            yield break;
        }

        if (!boxContinues && update.MessageBoxStartFrame is null)
        {
            differences.Add("the game opened a message box; the cartridge opened none in this update");
            yield break;
        }

        int start = boxContinues ? update.SourceFrame : update.MessageBoxStartFrame!.Value;

        // The cartridge's box returns on its last frame; frames of the update past it are hardware lag.
        int limit = update.MessageBoxEndFrame is { } end ? end + 1 : update.EndSourceFrame;
        int frame = start + 1;
        for (; frame < limit && Session.Mode is MessageBoxMode; frame++)
        {
            // The update played before this one ends here.
            yield return new MovieStep(update, false, false, []);
            Step(InputOf(_file.ButtonsOn(frame), _file.ButtonsOn(frame) & ~_file.ButtonsOn(frame - 1)));
        }

        if (update.MessageBoxEndFrame is { } last)
        {
            if (Session.Mode is MessageBoxMode)
                differences.Add($"the cartridge's message box closed on movie frame {last}; the game's is still open after it");
            else if (frame != last + 1)
                differences.Add($"the cartridge's message box closed on movie frame {last}; the game's closed after movie frame {frame - 1}");
            yield break;
        }

        // A box that asks a question reads the controller in an update of its own, which follows.
        if (Session.Mode is not MessageBoxMode)
            differences.Add($"the cartridge's message box is open past movie frame {update.EndSourceFrame - 1}; the game's closed after movie frame {frame - 1}");
        else if (next is not { Kind: MovieUpdate.Continuation })
            differences.Add("the cartridge's message box is open past this update, and the next is not an update that goes on inside it");
    }
}

/// <summary>
/// One update of the game played for a movie (<see cref="MoviePlayback.Play"/>): part of the movie's
/// <paramref name="Update"/>, whether it <paramref name="Ends"/> that update and whether that update is the movie's
/// <paramref name="Last"/>, and, where it ends one, the <paramref name="Differences"/> of the game from the cartridge
/// after it.
/// </summary>
public sealed record MovieStep(MovieUpdate Update, bool Ends, bool Last, IReadOnlyList<string> Differences);
