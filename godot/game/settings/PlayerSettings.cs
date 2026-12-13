using Engine.Core;
using Engine.Input;

namespace Game.Settings;

/// <summary>The game's own settings, each with its name and default.</summary>
public static class PlayerSettings
{
    /// <summary>The most a level (the darkness, a volume) is set to, and how far a step of it goes.</summary>
    public const int FullLevel = 100, LevelStep = 10;

    /// <summary>Every lighting effect: the rooms' darkness, the light things give off and throw, and their shadows.</summary>
    public static readonly FlagSetting Lights = new("lights", fallback: true);

    /// <summary>
    /// The darkness's usual level, the one every light and glow is given in full at and the darkness is a share of, and
    /// how far a step of it goes: half its most, so a bright screen may be given twice the usual darkness (#4565); in
    /// steps of half a level's, so every darkness it could be set to when the usual was its most can still be set.
    /// </summary>
    public const int UsualDarkness = FullLevel / 2, DarknessStep = LevelStep / 2;

    /// <summary>The darkness a player starts with: lighter than the usual (the owner's, 2026-12-06).</summary>
    public const int DefaultDarkness = 40;

    /// <summary>
    /// How dark the rooms are while the lights are on: from none, the cartridge's, through the lighting's usual darkness
    /// at <see cref="UsualDarkness"/>, to twice it at the most.
    /// </summary>
    public static readonly LevelSetting Darkness = new("darkness", DefaultDarkness, FullLevel, DarknessStep);

    /// <summary>The VISOR LIGHT a player starts with, at which her cone shows in the air as it did before it could be set.</summary>
    public const int DefaultVisorLight = 70;

    /// <summary>
    /// VISOR LIGHT: how strongly Samus's visor cone shows in the room's air, from none up, at
    /// <see cref="DefaultVisorLight"/> as it showed before it could be set. What her beam lights is not changed by it.
    /// </summary>
    public static readonly LevelSetting VisorLight = new("visor_light", DefaultVisorLight, FullLevel, LevelStep / 2);

    /// <summary>Every effect drawn in depth in place of the cartridge's pictures: shots, blasts, liquids and particles.</summary>
    public static readonly FlagSetting Effects3D = new("effects_3d", fallback: true);

    /// <summary>Whether the effects are drawn in depth: 3D EFFECTS on, and the lights on too, which light them (#4517).</summary>
    public static bool InDepth(LayeredSettings settings) => Lights.In(settings) && Effects3D.In(settings);

    /// <summary>
    /// RESOLUTION (#4446) of the 16X9 window on a computer: its height, sixteen wide for every nine high; 720 by default,
    /// 1280x720, as the game opens (#4445). A setting of the machine, not of a game: kept in the home layer alone. Each
    /// shape has its own (<see cref="ResolutionOf"/>, #4643).
    /// </summary>
    public static readonly ChoiceSetting Resolution = new("resolution", ["720", "900", "1080", "1440", "2160"]);

    /// <summary>
    /// RESOLUTION of the 8X7 window (#4643): its height, each a whole multiple of the standard screen's, three times it
    /// to nine, the window the standard screen at that scale; 672 by default, 768x672. The machine's, as <see cref="Resolution"/>.
    /// </summary>
    public static readonly ChoiceSetting CartridgeResolution = new("resolution_8x7", ["672", "896", "1120", "1344", "1568", "1792", "2016"]);

    /// <summary>The RESOLUTION of the shape <see cref="AspectRatio"/> names: each shape keeps its own.</summary>
    public static ChoiceSetting ResolutionOf(LayeredSettings settings) => AspectRatio.In(settings) == CartridgeShape ? CartridgeResolution : Resolution;

    /// <summary>
    /// ASPECT RATIO (#4469): the window's shape on a computer, which the sizes <see cref="Resolution"/> offers take,
    /// as width by height, written as the menus' lettering can show it: 16X9 by default, or 8X7, the cartridge's own
    /// picture (<see cref="CartridgeShape"/>). The machine's, as <see cref="Resolution"/>. 4X3, which it offered before,
    /// showed a one-screen room with black at its sides beside a HUD as wide as the window (#4540); written so, it is
    /// read as 8X7 ("It should be switched to 8:7 for accuract for now, not 4:3. Im not ready to implement stretch",
    /// the owner's, 2026-12-04).
    /// </summary>
    public static readonly ChoiceSetting AspectRatio = new("aspect_ratio", ["16X9", CartridgeShape], new Dictionary<string, string> { ["4X3"] = CartridgeShape });

    /// <summary>
    /// The shape of the cartridge's own picture, the standard screen (256 by 224), as ASPECT RATIO names it: a window
    /// of it shows the standard screen whole and nothing past it, at the scale its height
    /// <see cref="CartridgeResolution"/> names, its pixels square (#4540).
    /// </summary>
    private const string CartridgeShape = "8X7";

    /// <summary>
    /// FULL SCREEN (#4446): the game fills the screen on a computer, in place of a window, at the screen's own resolution
    /// and as <see cref="AspectRatio"/> has it (#4645, <see cref="FullScreenSize"/>). Off by default; the machine's, as
    /// <see cref="Resolution"/>.
    /// </summary>
    public static readonly FlagSetting FullScreen = new("full_screen", fallback: false);

    /// <summary>Each renderer a game may offer, by the name <see cref="RendererChoice"/> gives it: before it, which is made from it.</summary>
    private static readonly Dictionary<string, Renderer> RendererNames = new()
    {
        ["OPENGL"] = Renderer.OpenGl, ["D3D11"] = Renderer.Direct3D11, ["VULKAN"] = Renderer.Vulkan, ["D3D12"] = Renderer.Direct3D12,
    };

    /// <summary>
    /// RENDERER: what the game is drawn with on a computer, from its next start: AUTO by default, the
    /// computer's own (<see cref="Renderer.ForMachine"/>), or one of the renderers its game offers
    /// (<see cref="Renderer.Offered"/>), each by its name in <see cref="RendererNames"/>. The machine's, as
    /// <see cref="Resolution"/>.
    /// </summary>
    public static readonly ChoiceSetting RendererChoice = new("renderer", [Auto, .. RendererNames.Keys]);

    /// <summary>The computer's own renderer, as <see cref="RendererChoice"/> names it.</summary>
    private const string Auto = "AUTO";

    /// <summary>The renderer chosen, or none for the computer's own.</summary>
    public static Renderer? ChosenRenderer(LayeredSettings settings) =>
        RendererChoice.In(settings) is var chosen && chosen != Auto ? RendererNames[chosen] : null;

    /// <summary>The name <see cref="RendererChoice"/> gives <paramref name="renderer"/>, or none for one it does not name.</summary>
    public static string? NameOf(Renderer renderer) => RendererNames.FirstOrDefault(named => named.Value == renderer).Key;

    /// <summary>
    /// Sets in <paramref name="layer"/> the renderer <paramref name="by"/> steps on from the one chosen, among AUTO and
    /// those this computer's game offers, round again past either end.
    /// </summary>
    public static void StepRenderer(LayeredSettings settings, Dictionary<string, string> layer, int by)
    {
        string[] offered = [Auto, .. Renderer.Offered.Select(renderer => NameOf(renderer)!)];
        int at = Array.IndexOf(offered, RendererChoice.In(settings));
        RendererChoice.Set(layer, offered[(((at + by) % offered.Length) + offered.Length) % offered.Length]);
    }

    /// <summary>The window's size the aspect ratio set and its resolution name.</summary>
    public static Godot.Vector2I WindowSize(LayeredSettings settings)
    {
        int height = Whole(ResolutionOf(settings).In(settings));
        string[] ratio = AspectRatio.In(settings).Split('X');
        return new Godot.Vector2I(height * Whole(ratio[0]) / Whole(ratio[1]), height);
    }

    /// <summary>
    /// The window the aspect ratio set asks for filling <paramref name="screen"/> (#4717, #4718): at 16X9 the whole
    /// screen, whatever its shape, the picture showing more either way as a window does; at 8X7 the standard screen at
    /// the largest whole scale the screen holds, so it shows the standard screen whole and nothing past it, as its
    /// windows do, the rest of the screen padded.
    /// </summary>
    public static Godot.Vector2I FullScreenSize(LayeredSettings settings, Godot.Vector2I screen)
    {
        if (AspectRatio.In(settings) != CartridgeShape)
            return screen;
        Godot.Vector2I standard = GameSession.StandardScreen;
        int scale = Math.Max(1, Math.Min(screen.X / standard.X, screen.Y / standard.Y));
        return standard * scale;
    }

    private static int Whole(string number) => int.Parse(number, System.Globalization.CultureInfo.InvariantCulture);

    /// <summary>
    /// TOUCH CONTROLS (#4814): the controls laid over play on a touch screen. The machine's, as the buttons are; until the
    /// player sets it, they are laid over play where the game runs on Android and no controller is connected
    /// (<see cref="TouchControlsShown"/>).
    /// </summary>
    public static readonly FlagSetting TouchControls = new("touch_controls", fallback: false);

    /// <summary>The scheme of the controls laid over play (#4814): MODERN, the default (#4839), a stick, shoot and jump; or CLASSIC, the cartridge's controller.</summary>
    public static readonly ChoiceSetting TouchScheme = new("touch_scheme", ["MODERN", "CLASSIC"]);

    /// <summary>
    /// The action of play CLASSIC's button for the cartridge's control <paramref name="control"/> holds (#4814): the one
    /// the player mapped it to on the TOUCH MAPPING page, the machine's as the buttons are, or, while it is not mapped, the
    /// one the player has on that control; none where there is neither.
    /// </summary>
    public static GameAction? TouchActionOf(LayeredSettings settings, Options options, string control)
    {
        ArgumentNullException.ThrowIfNull(settings);
        ArgumentNullException.ThrowIfNull(options);
        return settings.Find(TouchMappingName(control)) is { } mapped ? new GameAction(mapped)
            : Data.Actions.Play.Where(action => options.ControlOf(action.Name) == control).Select(action => (GameAction?)action).FirstOrDefault();
    }

    /// <summary>The name in the layers of what CLASSIC's button for <paramref name="control"/> is mapped to.</summary>
    public static string TouchMappingName(string control) => "touch_" + control;

    /// <summary>
    /// Whether the controls are laid over play now: as <see cref="TouchControls"/> is set, or, while the player has not
    /// set it, on Android with no controller connected.
    /// </summary>
    public static bool TouchControlsShown(LayeredSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        return settings.Find(TouchControls.Name) is null
            ? Godot.OS.HasFeature("android") && Engine.Input.Controllers.Read().Count == 0
            : TouchControls.In(settings);
    }

    /// <summary>The RetroArch shader preset the picture is drawn through (#4288), by its place in the filters' folder (<see cref="Filters.FilterPresets"/>). Off by default.</summary>
    public static readonly PresetSetting Filter = new("filter");

    /// <summary>
    /// Play held to the cartridge's frame for frame, for recorded movies (#4375): play goes by the cartridge's own view,
    /// and the options that change what happens in play are set aside (<see cref="CartridgePlay"/>). Off by default.
    /// </summary>
    public static readonly FlagSetting TasSync = new("tas_sync", fallback: false);

    /// <summary>
    /// The cartridge's ICON CANCEL, a special setting it keeps with each file (#4460): on, a new room finds Samus with the
    /// beam alone selected; off, an item chosen stays chosen through a door. Off by default, as on a new file.
    /// </summary>
    public static readonly FlagSetting IconCancel = new("icon_cancel", fallback: false);

    /// <summary>The cartridge's MOONWALK, a special setting it keeps with each file (#4460): walking backwards while aiming. Off by default, as on a new file.</summary>
    public static readonly FlagSetting Moonwalk = new("moonwalk", fallback: false);

    /// <summary>
    /// The LANGUAGE of the game's words (#4460), which the cartridge keeps with each file: the name of its file of words,
    /// one of the files of the languages folder (#4834). English by default, as on a new file.
    /// </summary>
    public static readonly LanguageSetting Language = new("language");

    /// <summary>AUTO RUN (#4290): Samus runs without the run held, as in the Game Boy Advance games. Off by default.</summary>
    public static readonly FlagSetting AutoRun = new("auto_run", fallback: false);

    /// <summary>
    /// HAPTICS: the big explosions are felt, a rumble of the controller played on, or of a phone or handheld itself
    /// (<see cref="SuperMetroid.FeelsRumbles"/>). On by default.
    /// </summary>
    public static readonly FlagSetting Haptics = new("haptics", fallback: true);

    /// <summary>BACKGROUND INPUT (#4720): the controller is read while the game's window is not in focus. Off by default (the owner's, 2026-12-08).</summary>
    public static readonly FlagSetting BackgroundInput = new("background_input", fallback: false);

    /// <summary>
    /// DEADZONE (#4747): how far, of its whole reach, a controller's stick or trigger is pushed before what it is bound to
    /// is held, in hundredths. Godot's own for an action by default, 0.2 (<c>InputMap.AddAction</c>'s), as the owner asked.
    /// </summary>
    public static readonly LevelSetting Deadzone =
        new("deadzone", (int)MathF.Round(Engine.Input.StickReading.Standard.Deadzone * FullLevel), FullLevel, LevelStep / 2);

    /// <summary>
    /// DIAGONAL (#4747): how wide each of a stick's diagonals is, in degrees, from none to 90; by default as wide as each
    /// direction, an eighth of the round, so a stick pushed mostly one way reads as that way (the owner's, 2026-12-08:
    /// "full Y with only a tiny bit of X goes diag").
    /// </summary>
    public static readonly LevelSetting Diagonal = new("diagonal", (int)Engine.Input.StickReading.Standard.Diagonal, 90, LevelStep / 2);

    /// <summary>How the sticks are read, as <see cref="Deadzone"/> and <see cref="Diagonal"/> have it.</summary>
    public static Engine.Input.StickReading StickReading(LayeredSettings settings) =>
        new(Deadzone.In(settings) / (float)FullLevel, Diagonal.In(settings));

    /// <summary>The control STYLE (#4295): CLASSIC, the default, GBA or MODERN (<see cref="Settings.ControlStyle"/>).</summary>
    public static readonly ChoiceSetting ControlStyle = new("control_style", ["CLASSIC", "GBA", "MODERN"]);

    /// <summary>
    /// ACCURATE TIME (#3035): the ending's clear time shows every update the game was under way (doors, pauses and
    /// messages among them), to the second, in place of the cartridge's hours and minutes of play. Off by default.
    /// </summary>
    public static readonly FlagSetting AccurateTime = new("accurate_time", fallback: false);

    /// <summary>VARIA's fast doors (#3025): a door's view squared and its scroll taken twice as fast. Off by default.</summary>
    public static readonly FlagSetting FastDoors = new("fast_doors", fallback: false);

    /// <summary>VARIA's fast elevators (#3027): an elevator rides at more than twice its speed. Off by default.</summary>
    public static readonly FlagSetting FastElevators = new("fast_elevators", fallback: false);

    /// <summary>VARIA's no item fanfare (#3026): a short sound in place of an item's fanfare (the class NoItemFanfare). Off by default.</summary>
    public static readonly FlagSetting NoItemFanfare = new("no_item_fanfare", fallback: false);

    /// <summary>VARIA's respin (#3028): a fresh press of jump in a plain jump or a fall starts a spin. Off by default.</summary>
    public static readonly FlagSetting Respin = new("respin", fallback: false);

    /// <summary>VARIA's speedkeep (#3029): a landing with speed across runs on at that speed. Off by default.</summary>
    public static readonly FlagSetting Speedkeep = new("speedkeep", fallback: false);

    /// <summary>VARIA's infinite Space Jump (#3030): no window of falling speed for the Space Jump. Off by default.</summary>
    public static readonly FlagSetting InfiniteSpaceJump = new("infinite_space_jump", fallback: false);

    /// <summary>
    /// The charge as a saw (#4687, a player's ask): while the charge's glow is shown at the end of the arm cannon, it
    /// strikes what it touches as the charged spin does. Off by default.
    /// </summary>
    public static readonly FlagSetting ChargeSaw = new("charge_saw", fallback: false);

    /// <summary>
    /// Hard mode (#3038): chosen as a new file is made and kept with it, never a row of the options menu
    /// (<see cref="HardModeRules"/>). Off by default.
    /// </summary>
    public static readonly FlagSetting HardMode = new("hard_mode", fallback: false);

    /// <summary>How loud the music plays, from none to full (#3033).</summary>
    public static readonly LevelSetting MusicVolume = new("music_volume", FullLevel, FullLevel, LevelStep);

    /// <summary>How loud the sound effects play, from none to full (#3033).</summary>
    public static readonly LevelSetting SoundVolume = new("sound_volume", FullLevel, FullLevel, LevelStep);

    /// <summary>
    /// STEREO: a sound made by something in the room (an enemy, a door, a block breaking) is heard from its side of the
    /// display, where the cartridge plays every sound from where its own data puts it. On by default.
    /// </summary>
    public static readonly FlagSetting Stereo = new("stereo", fallback: true);

    /// <summary>
    /// ITEM DESCRIPTIONS (#4787): an item's message is its name over the manual's description of it; off, it is the
    /// cartridge's own words (<see cref="Menus.ItemMessages"/>). On by default.
    /// </summary>
    public static readonly FlagSetting ItemDescriptions = new("item_descriptions", fallback: true);

    /// <summary>The time the ending takes the game to have been cleared in, in place of the time played; off for the time played.</summary>
    public static readonly MinutesSetting EndingTime = new("ending_time");

    /// <summary>The darkness as a share of the usual (<see cref="UsualDarkness"/>), up to two: none while the lights are off.</summary>
    public static float DarknessShare(LayeredSettings settings) =>
        Lights.In(settings) ? Darkness.In(settings) / (float)UsualDarkness : 0;
}
