using Engine.Shared;
using Godot;

namespace Engine.Core;

/// <summary>
/// The screen a start after one that ended drawing a shader begins with (#4970): what is known of it
/// (<see cref="ShaderCrash"/>), for the player to picture and send, over CONTINUE, which tries the shaders again. The
/// facts are written to the log as well, with the whole of what the system says of the end. Continuing always goes on,
/// whatever the facts are, and takes them away first: only another crash brings the screen back (the owner's,
/// 2026-12-15).
/// </summary>
public partial class ShaderCrashScreen : Control
{
    /// <summary>The names of the screen's words: what happened and what is asked, the facts, what stands for one not known, and CONTINUE.</summary>
    public const string AskWords = "shader_crash", FactsWords = "shader_crash_facts", UnknownWords = "shader_crash_unknown", ContinueWords = "shader_crash_continue";

    /// <summary>The place in the facts' words of why the system says the program ended.</summary>
    private const string Reason = "reason";

    /// <summary>How large the words are written: small enough that everything needed is in one picture of the screen.</summary>
    private const int FontSize = 8;

    private GameText? _words;
    private ShaderCrash? _crash;
    private Action? _continued;

    private readonly Label _continue = new()
    {
        Name = "Continue", HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
        AnchorLeft = 0.3f, AnchorRight = 0.7f, AnchorTop = 0.89f, AnchorBottom = 0.98f,
    };

    /// <summary>The screen over what <paramref name="crash"/> holds, in <paramref name="words"/>, going on to <paramref name="continued"/> once it has taken itself away.</summary>
    public static ShaderCrashScreen Of(GameText words, ShaderCrash crash, Action continued)
    {
        ArgumentNullException.ThrowIfNull(words);
        ArgumentNullException.ThrowIfNull(crash);
        ArgumentNullException.ThrowIfNull(continued);
        return new ShaderCrashScreen { Name = "ShaderCrashScreen", _words = words, _crash = crash, _continued = continued };
    }

    private GameText Words => _words ?? throw new InvalidOperationException("The screen was given no words.");

    private ShaderCrash Crash => _crash ?? throw new InvalidOperationException("The screen was given no crash.");

    /// <inheritdoc/>
    public override void _Ready()
    {
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        IReadOnlyDictionary<string, string> facts = Crash.Left() ?? ShaderCrash.Facts.ToDictionary(fact => fact, _ => "");
        string? ended = Ended();
        GD.PrintErr("The last start ended while it was drawing a shader before play:");
        foreach (string fact in ShaderCrash.Facts)
            GD.PrintErr($"  {fact}: {facts[fact]}");
        GD.PrintErr($"  ended: {ended ?? "the system does not say"}");

        string unknown = Words.Get(UnknownWords);
        string Known(string? fact) => string.IsNullOrWhiteSpace(fact) ? unknown : fact;
        (string, string)[] shown = [.. ShaderCrash.Facts.Select(fact => (fact, Known(facts[fact]))), (Reason, Known(ended?.Split('\n')[0]))];
        var lines = new Label
        {
            Name = "Words", Text = $"{Words.Get(AskWords)}\n\n{Words.Get(FactsWords, shown)}", AutowrapMode = TextServer.AutowrapMode.WordSmart, ClipText = true,
            VerticalAlignment = VerticalAlignment.Center, AnchorLeft = 0.04f, AnchorRight = 0.96f, AnchorTop = 0.02f, AnchorBottom = 0.87f,
        };
        lines.AddThemeFontSizeOverride("font_size", FontSize);
        lines.AddThemeConstantOverride("line_spacing", 0);
        AddChild(lines);

        AddChild(new ColorRect
        {
            Name = "ContinueGround", Color = new Color(1, 1, 1, 0.18f), AnchorLeft = _continue.AnchorLeft, AnchorRight = _continue.AnchorRight,
            AnchorTop = _continue.AnchorTop, AnchorBottom = _continue.AnchorBottom,
        });
        _continue.Text = Words.Get(ContinueWords);
        _continue.AddThemeFontSizeOverride("font_size", FontSize);
        AddChild(_continue);
    }

    /// <summary>
    /// Why the system says the last run ended (<see cref="LastExit"/>). Where it cannot be asked, that failure is what is
    /// shown and logged in its place: it never keeps the screen, and so the game, from the player.
    /// </summary>
    private static string? Ended()
    {
        try
        {
            return LastExit.Told();
        }
        catch (Exception failure)
        {
            GD.PrintErr(failure.ToString());
            return $"{failure.GetType().Name}: {failure.Message}";
        }
    }

    /// <summary>
    /// CONTINUE is taken by Enter or Space, a controller's face buttons or Start, and a click or a touch on it: no other
    /// key, as one of them pictures the screen.
    /// </summary>
    public override void _Input(InputEvent @event)
    {
        bool taken = @event switch
        {
            InputEventKey { Pressed: true, Echo: false, Keycode: Key.Enter or Key.KpEnter or Key.Space } => true,
            InputEventJoypadButton { Pressed: true, ButtonIndex: JoyButton.A or JoyButton.B or JoyButton.X or JoyButton.Y or JoyButton.Start } => true,
            InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left } click => _continue.GetGlobalRect().HasPoint(click.Position),
            InputEventScreenTouch { Pressed: true } touch => _continue.GetGlobalRect().HasPoint(touch.Position),
            _ => false,
        };
        if (taken)
            Continue();
    }

    /// <summary>Takes the facts and the screen away, and goes on.</summary>
    internal void Continue()
    {
        Action continued = _continued ?? throw new InvalidOperationException("The screen was given nothing to go on to.");
        Crash.Clear();
        GetParent().RemoveChild(this);
        QueueFree();
        continued();
    }
}
