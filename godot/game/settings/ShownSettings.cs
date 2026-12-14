using Engine.Core;
using Engine.World;
using Game.Filters;
using Godot;

namespace Game.Settings;

/// <summary>
/// What the game's own settings do that is not one line where they are asked: the session's looks shown as they set
/// them, every update of play and at once as the options menu changes them, and the filter the picture is drawn through,
/// which is the tube's of old while the mode in control is shown on one (<see cref="IShownOnCrt"/>). It keeps the filters
/// it makes, and frees one it makes no more. A preset whose filter lost Godot's rendering context is not made again on
/// this device (<see cref="UndrawablePresets"/>, #4934).
/// </summary>
public sealed class ShownSettings(UndrawablePresets undrawable) : ISessionService
{
    /// <summary>The preset the filter was last made for, and the filter made, if it could be.</summary>
    private string? _preset;
    private RetroArchFilter? _filter;

    /// <summary>The tube's filter while a mode is shown on it.</summary>
    private CrtFilter? _crt;

    /// <summary>The preset whose filter the picture was last given to be drawn through; none for none or the tube's.</summary>
    private string? _drawn;

    /// <summary>Why the preset the settings name cannot be drawn through, if it cannot; the picture is then shown as it is.</summary>
    public string? FilterFailure { get; private set; }

    /// <summary>
    /// The filter the picture is drawn through: the preset the settings name, made once as it is chosen. A preset that
    /// cannot be read or drawn leaves the picture as it is, its reason logged and kept (<see cref="FilterFailure"/>).
    /// </summary>
    public PictureFilter? Filter(GameSession session)
    {
        ArgumentNullException.ThrowIfNull(session);
        if (session.Mode is IShownOnCrt { ShownOnCrt: true } tube)
        {
            _crt ??= new CrtFilter { Name = "Crt" };
            _crt.Reflect(tube.Reflection);
            _drawn = null;
            return _crt;
        }

        // The tube's filter is let go as soon as nothing is shown on it, the picture setting it aside as it is asked.
        _crt?.QueueFree();
        _crt = null;
        string? preset = PlayerSettings.Filter.In(session.Settings);
        if (preset != _preset)
            Make(session, preset);
        _drawn = _filter is null ? null : _preset;
        return _filter;
    }

    /// <summary>Makes the filter of <paramref name="preset"/>, or none for none, in place of the one made before.</summary>
    private void Make(GameSession session, string? preset)
    {
        _preset = preset;
        _filter?.QueueFree();
        _filter = null;
        FilterFailure = null;
        if (preset is null)
            return;
        if (undrawable.Has(preset))
        {
            FilterFailure = $"Godot's rendering context was lost drawing it on this device ({undrawable.File}).";
            GD.PushError($"The filter \"{preset}\" cannot be used: {FilterFailure}");
            return;
        }

        try
        {
            _filter = RetroArchFilter.Load(FilterPresets.PathOf(session.Content, preset));
        }
        catch (Exception exception) when (exception is GlslException or FormatException or IOException or Engine.Content.ContentException)
        {
            FilterFailure = exception.Message;
            GD.PushError($"The filter \"{preset}\" cannot be used: {exception}");
        }
    }

    /// <summary>
    /// Godot's rendering context was lost drawing the picture (#4934): a preset's filter drawing it was work the device
    /// could not do, and it is kept among those this device cannot draw.
    /// </summary>
    public void ContextLost()
    {
        if (_drawn is null)
            return;
        undrawable.Add(_drawn);
        GD.PrintErr($"The filter \"{_drawn}\" was drawing the picture as the rendering context was lost: it is not drawn on this device again.");
    }

    /// <summary>
    /// Shows the session's looks as the settings have them, the lighting and the effects in depth each on or off and the
    /// darkness at its share, reads the controller while the window is not in focus only as BACKGROUND INPUT has it
    /// (#4720), reads the controllers by the DEADZONE and the DIAGONAL (#4747) as the options say (Options.Stick):
    /// the sticks, and every axis read as a button, and lays the mods switched on over the assets (#4860), those that
    /// change play set aside while it is held to the cartridge's. Where that changes what is laid, Samus takes up her
    /// pictures again at once where she is in play, and the filter is made again from the mod that now gives its preset.
    /// </summary>
    public static void Apply(GameSession session)
    {
        ArgumentNullException.ThrowIfNull(session);
        LayeredSettings settings = session.Settings;
        session.Light.Switch(Look.Lighting, PlayerSettings.Lights.In(settings));
        session.Light.Switch(Look.InDepth, PlayerSettings.InDepth(settings));
        session.Light.Darkness = PlayerSettings.DarknessShare(settings);
        Input.IgnoreJoypadOnUnfocusedApplication = !PlayerSettings.BackgroundInput.In(settings);
        session.Options.Stick = PlayerSettings.StickReading(settings);
        if (!session.LayMods())
            return;
        session.Service<ShownSettings>().ForgetFilter();
        if (session.RoomInPlay is not null && session.Player is Samus samus)
            samus.TakeUpSprite();
    }

    /// <summary>Lets go of the filter made, so that it is made again as next asked for, from the mods laid now.</summary>
    private void ForgetFilter()
    {
        _preset = null;
        _filter?.QueueFree();
        _filter = null;
        _drawn = null;
        FilterFailure = null;
    }

    /// <summary>The looks are shown as the game begun again has them set.</summary>
    public void BeginAgain()
    {
    }

    /// <summary>Shows the looks as they are set.</summary>
    public void Step(GameSession session) => Apply(session);

    /// <inheritdoc/>
    public bool WantsToTakeOver => false;

    /// <inheritdoc/>
    public GameMode? TakesOver(PlayingMode playing) => null;
}
