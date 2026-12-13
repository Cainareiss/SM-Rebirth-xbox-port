using Engine.Content;
using Engine.Shared;
using Godot;

namespace Engine.Core;

/// <summary>
/// What an exported game shows when its assets (made as its definition says, <see cref="GameDefinition.AssetsMaker"/>)
/// are not there, or were made by another version of the maker. It opens the system's own file chooser at once for
/// the file they are made from (a player who leaves it without one may open it again with any button), keeps that file, has the assets made off the main thread, shows how
/// far the making has come as a bar, the step under way and a count that moves with the work, and then tells whoever
/// showed it that the game can begin. With the file kept from an earlier time it asks nothing and makes them at
/// once: a new version of the game makes its assets again by itself. A making that fails is written to the log in
/// full and said on the screen, and the player may choose a file again. What it keeps and makes is the
/// <see cref="InstalledAssets"/>'. Its words are the maker's (<see cref="AssetsMaker.Words"/>), in the player's language.
/// </summary>
public partial class AssetsSetup : Control
{
    private InstalledAssets? _assets;
    private GameText? _words;
    private Action? _made;
    private Label? _lines;
    private ProgressBar? _bar;

    /// <summary>The making under way; null while there is none.</summary>
    private System.Threading.Tasks.Task? _making;

    /// <summary>Whether the file chooser is open.</summary>
    private bool _choosing;

    /// <summary>How far the making last said it had come: written from its threads, read from the main one.</summary>
    private volatile MakingProgress? _progress;

    /// <summary>The step last written to the log.</summary>
    private string _logged = "";

    /// <summary>A setup that makes <paramref name="assets"/>, saying so in <paramref name="words"/>, and then calls <paramref name="made"/>.</summary>
    /// <param name="assets">The game's assets, and how they are made.</param>
    /// <param name="words">The setup's words, as the assets' maker gives them (<see cref="AssetsMaker.Words"/>).</param>
    /// <param name="made">Called on the main thread once the assets are there; the setup has taken itself away by then.</param>
    public static AssetsSetup Of(InstalledAssets assets, GameText words, Action made)
    {
        ArgumentNullException.ThrowIfNull(assets);
        ArgumentNullException.ThrowIfNull(words);
        ArgumentNullException.ThrowIfNull(made);
        return new AssetsSetup { Name = "AssetsSetup", _assets = assets, _words = words, _made = made };
    }

    private InstalledAssets Assets => _assets ?? throw new InvalidOperationException("The assets' setup was given no assets.");

    private GameText Words => _words ?? throw new InvalidOperationException("The assets' setup was given no words.");

    private AssetsMaker Maker => Assets.Maker;

    /// <inheritdoc/>
    public override void _Ready()
    {
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);

        // The words fill the screen above the bar, which lies across its lower part.
        _lines = new Label
        {
            Name = "Words",
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            ClipText = true,
            AnchorRight = 1,
            AnchorBottom = 0.75f,
        };
        _lines.AddThemeFontSizeOverride("font_size", 8);
        AddChild(_lines);
        _bar = new ProgressBar
        {
            Name = "Bar",
            MinValue = 0,
            MaxValue = 1,
            Step = 0,
            ShowPercentage = false,
            Visible = false,
            AnchorLeft = 0.1f,
            AnchorRight = 0.9f,
            AnchorTop = 0.8f,
            AnchorBottom = 0.85f,
        };
        AddChild(_bar);
        if (Assets.HasSource)
        {
            Make();
            return;
        }

        // The chooser opens at once, over the screen that says what it is for, once the window is up to show it.
        Say(Words.Get(SetupWords.NotInstalled), Words.Get(SetupWords.Asks));
        Callable.From(Choose).CallDeferred();
    }

    /// <summary>Shows what the player is asked for, once they have left the chooser without a file.</summary>
    private void Ask() => Say(Words.Get(SetupWords.NotInstalled), Words.Get(SetupWords.Asks), Words.Get(SetupWords.PressAnyButton));

    /// <summary>Shows lines of words, a blank line between each two.</summary>
    private void Say(params string[] lines)
    {
        if (_lines is not null)
            _lines.Text = string.Join("\n\n", lines.Where(line => line.Length > 0));
    }

    /// <inheritdoc/>
    public override void _Input(InputEvent @event)
    {
        if (_making is not null || _choosing)
            return;
        bool pressed = @event is InputEventKey { Pressed: true, Echo: false } or InputEventJoypadButton { Pressed: true }
            or InputEventScreenTouch { Pressed: true } or InputEventMouseButton { Pressed: true };
        if (pressed)
            Choose();
    }

    /// <summary>Opens the system's file chooser for the file the assets are made from.</summary>
    private void Choose()
    {
        _choosing = true;
        Error shown = DisplayServer.FileDialogShow(
            Words.Get(SetupWords.Asks), "", "", false, DisplayServer.FileDialogMode.OpenFile, [.. Maker.Filters, InstalledAssets.ZipFilter], Callable.From<bool, string[], int>(Chosen));
        if (shown != Error.Ok)
        {
            _choosing = false;
            Fail(Words.Get(SetupWords.ChooserFailed, ("error", shown.ToString())));
        }
    }

    /// <summary>Takes the file the player chose, or their leaving the chooser without one, keeps it and starts the making.</summary>
    private void Chosen(bool chose, string[] files, int filter)
    {
        _choosing = false;
        if (!chose || files.Length == 0)
        {
            Ask();
            return;
        }

        // The chooser may name the file by an address only the engine's own file access can open, so it is read here
        // and kept as a plain file.
        GD.Print($"Making the assets from \"{files[0]}\".");
        byte[] chosen = Godot.FileAccess.GetFileAsBytes(files[0]);
        if (chosen.Length == 0)
        {
            Fail(Words.Get(SetupWords.Unreadable, ("error", Godot.FileAccess.GetOpenError().ToString())));
            return;
        }

        byte[] source;
        try
        {
            source = Assets.SourceIn(chosen, Words);
        }
        catch (WrongSourceException wrong)
        {
            Fail(wrong.Message);
            return;
        }

        Assets.Keep(source);
        Make();
    }

    /// <summary>Starts the making from the kept file, off the main thread.</summary>
    private void Make()
    {
        InstalledAssets assets = Assets;
        GameText words = Words;
        _progress = null;
        _making = System.Threading.Tasks.Task.Run(() => assets.Make(words, new Steps(this)));
    }

    /// <inheritdoc/>
    public override void _Process(double delta)
    {
        if (_making is not { } making)
            return;
        if (!making.IsCompleted)
        {
            ShowProgress(_progress);
            return;
        }

        _making = null;
        if (_bar is not null)
            _bar.Visible = false;
        if (making.Exception is { } failure)
        {
            Console.Error.WriteLine(failure.ToString());
            GD.PrintErr(failure.ToString());
            Fail((failure.InnerException ?? failure).Message);
            return;
        }

        GD.Print("The game's assets are made.");
        Action made = _made ?? throw new InvalidOperationException("The assets' setup was given nothing to do once they are made.");
        GetParent().RemoveChild(this);
        QueueFree();
        made();
    }

    /// <summary>Shows how far the making has come: the bar, the step under way and its count.</summary>
    private void ShowProgress(MakingProgress? progress)
    {
        string what = Words.Get(SetupWords.Making);
        if (progress is null)
        {
            Say(what);
            return;
        }

        if (progress.Doing != _logged)
        {
            // Each step goes to the log as well, where a making that stalls or fails can be followed.
            _logged = progress.Doing;
            GD.Print($"Making the assets: {progress.Doing} ({progress.Done:P0})");
        }

        if (_bar is not null)
        {
            _bar.Visible = true;
            _bar.Value = progress.Done;
        }

        Say(what, progress.Doing, $"{progress.Done:P0}   {progress.Detail}");
    }

    /// <summary>Says a failure on the screen and in the log, and lets the player choose a file again.</summary>
    private void Fail(string what)
    {
        GD.PrintErr($"The assets could not be made: {what}");
        Say(Words.Get(SetupWords.Failed), what, Words.Get(SetupWords.ChooseAgain));
    }

    /// <summary>Keeps how far the making last said it had come, for the main thread to show.</summary>
    private sealed class Steps(AssetsSetup setup) : IProgress<MakingProgress>
    {
        /// <inheritdoc/>
        public void Report(MakingProgress value) => setup._progress = value;
    }
}
