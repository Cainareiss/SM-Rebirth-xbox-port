using Engine.Audio;
using Engine.Content;
using Engine.Core;
using Engine.Input;
using Godot;

namespace Game.Tools;

/// <summary>
/// A game the recorder plays with no one at it (<see cref="IRecordedPlay"/>): begun as it is when switched on for the
/// first time, on an empty folder of saves with the game's standard buttons, and pressed by its kind's own input:
/// nothing ever (<see cref="NothingPressed"/>), or a script. What it shows first, and when it has shown all there is to
/// record, are its kind's own too: the attract sequence (<see cref="AttractPlay"/>), the ending (<see cref="EndingPlay"/>)
/// or the showcase of the look's settings (<see cref="ShowcasePlay"/>).
/// </summary>
public abstract class UnattendedPlay : IRecordedPlay
{
    private readonly GameLoop _loop;
    private readonly AudioDirector _director;
    private readonly string _saves;

    /// <summary>
    /// Begins <paramref name="definition"/> under <paramref name="host"/>, its sound played into <paramref name="sound"/>,
    /// its saves in a folder of its own named for <paramref name="kind"/>, drawn in <paramref name="look"/>, pressed by
    /// <paramref name="input"/>, held to the cartridge's play (TAS SYNC) when <paramref name="asCartridge"/>.
    /// </summary>
    protected UnattendedPlay(Node host, ISoundOutput sound, SuperMetroid definition, string kind, RecordedLook look, IInputSource input, bool asCartridge)
    {
        ArgumentNullException.ThrowIfNull(host);
        ArgumentNullException.ThrowIfNull(sound);
        ArgumentNullException.ThrowIfNull(definition);
        ArgumentException.ThrowIfNullOrWhiteSpace(kind);
        ArgumentNullException.ThrowIfNull(look);
        ArgumentNullException.ThrowIfNull(input);

        // A game as switched on for the first time: an empty folder of saves, and the game's standard buttons.
        _saves = Path.Combine(Path.GetTempPath(), $"{kind}-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_saves);
        Options options = Options.Load(Path.Combine(_saves, "options.json"), definition.StandardBindings);
        // Recordings of the cartridge play as the cartridge does (#4375).
        Game.Settings.PlayerSettings.TasSync.Set(options.Settings, asCartridge);
        look.Apply(options.Settings);
        options.AddMissingControls(definition.StandardControls);
        options.ApplyBindings(definition.AllActions);

        _loop = new GameLoop { Name = "UnattendedLoop" };
        _loop.Start(definition, input, ContentLibrary.ForProject(), Engine.Content.InstalledMods.None, new SaveFile(_saves, definition.SaveSlots), options);
        host.AddChild(_loop);
        // The recorder plays the game and its sound itself, so that it stops on the very update there is no more to record.
        _loop.SetPhysicsProcess(false);
        _director = new AudioDirector(_loop.Session, sound);
        _loop.AddChild(_director);
        _director.SetPhysicsProcess(false);
        _loop.FitToWindow();
    }

    /// <summary>The game definition the project runs, as its settings name it.</summary>
    /// <exception cref="InvalidOperationException">The project's settings name no game definition.</exception>
    protected static GameDefinition ProjectGame() =>
        ResourceLoader.Load<GameDefinition>(ProjectSettings.GetSetting(GameLoop.GameDefinitionSetting).AsString())
            ?? throw new InvalidOperationException($"The project setting \"{GameLoop.GameDefinitionSetting}\" names no game definition.");

    /// <inheritdoc/>
    public GameSession Session => _loop.Session;

    /// <inheritdoc/>
    public string Place => "";

    /// <inheritdoc/>
    public string Account => "";

    /// <summary>Whether the update just played was the last to record.</summary>
    protected abstract bool HasShownAll { get; }

    /// <inheritdoc/>
    public bool Step()
    {
        _loop.Step();
        _director.Step();
        return HasShownAll;
    }

    /// <summary>Deletes the saves it was played on.</summary>
    public void Dispose()
    {
        Directory.Delete(_saves, recursive: true);
        GC.SuppressFinalize(this);
    }
}
