using System.Reflection;
using System.Runtime.InteropServices;
using Engine.Content;
using Engine.Core;
using Engine.Input;
using Engine.Shared;
using Engine.World;
using Godot;

namespace Game.Tests;

/// <summary>A one-off for #3999: screenshots of rooms with the lighting and effects. Not committed.</summary>
public partial class FxShotsDefinition : SuperMetroid
{
    public Func<GameMode>? First { get; set; }

    /// <summary>The language a row's words are in from its first update, where it names one ("_lang-&lt;language&gt;").</summary>
    public string? Words { get; set; }

    public override GameMode CreateFirstMode() => (First ?? throw new InvalidOperationException("No first mode."))();

    public override string Language(SettingValues settings) => Words ?? base.Language(settings);
}

/// <summary>Input that taps actions on given updates, each for two updates.</summary>
public sealed class TapsInput(Dictionary<int, GameAction> taps) : IInputSource
{
    private int _calls;

    public IReadOnlySet<GameAction> TakeActionsDown()
    {
        _calls++;
        return taps.Where(tap => _calls >= tap.Key && _calls < tap.Key + 2).Select(tap => tap.Value).ToHashSet();
    }

    public IReadOnlyList<string> TakeButtonsPressed() => [];
}

/// <summary>
/// The player's devices, read as the game reads them (#4627, #4814), with mouse events given to the window on the updates
/// a row names ("_mouse<update>x<x>y<y>", where the display's pixel x, y is, and after it "p" for a press, "b" for the
/// right button, "u" and "d" for the wheel up and down), and fingers on a touch screen ("_touch<from>to<until>x<x>y<y>",
/// a finger down at x, y on the first update and up on the second), as the system gives them, in the window's own pixels.
/// </summary>
public sealed class MouseInput(DeviceInputSource devices, IReadOnlyList<(int Update, Vector2I At, string Does)> script,
    IReadOnlyList<(int From, int Until, Vector2I At, Vector2I To)> fingers) : IInputSource
{
    private int _calls;

    public IReadOnlySet<GameAction> TakeActionsDown()
    {
        _calls++;
        Window window = devices.GetWindow();
        float scale = (float)window.Size.X / window.ContentScaleSize.X;
        Vector2 offset = (window.Size - (Vector2)window.ContentScaleSize * scale) / 2;
        for (int finger = 0; finger < fingers.Count; finger++)
        {
            // A finger that moves goes there evenly from the update it touches to the one it lets go on, dragged.
            (int from, int until, Vector2I at, Vector2I to) = fingers[finger];
            if (_calls < from || _calls > until)
                continue;
            float gone = until > from ? (_calls - from) / (float)(until - from) : 0;
            Vector2 place = offset + ((Vector2)at + ((Vector2)(to - at) * gone) + new Vector2(0.5f, 0.5f)) * scale;
            if (_calls == from || _calls == until)
                Input.ParseInputEvent(new InputEventScreenTouch { Index = finger, Position = place, Pressed = _calls == from });
            else if (to != at)
                Input.ParseInputEvent(new InputEventScreenDrag { Index = finger, Position = place });
        }

        foreach ((int update, Vector2I at, string does) in script.Where(step => step.Update == _calls))
        {
            Vector2 place = offset + ((Vector2)at + new Vector2(0.5f, 0.5f)) * scale;
            Input.ParseInputEvent(new InputEventMouseMotion { Position = place, GlobalPosition = place });
            MouseButton? button = does switch { "p" => MouseButton.Left, "b" => MouseButton.Right, "u" => MouseButton.WheelUp, "d" => MouseButton.WheelDown, _ => null };
            if (button is { } pressed)
            {
                Input.ParseInputEvent(new InputEventMouseButton { Position = place, GlobalPosition = place, ButtonIndex = pressed, Pressed = true });
                Input.ParseInputEvent(new InputEventMouseButton { Position = place, GlobalPosition = place, ButtonIndex = pressed, Pressed = false });
            }
        }

        return devices.TakeActionsDown();
    }

    public IReadOnlyList<string> TakeButtonsPressed() => devices.TakeButtonsPressed();

    public Engine.Input.Pointer TakePointer() => devices.TakePointer();

    public IReadOnlyList<Touch> TakeTouches() => devices.TakeTouches();

    /// <summary>
    /// The fingers a row's name gives: each touching on one update and letting go on another, where it touched
    /// ("_touch<from>to<until>x<x>y<y>"), or dragged so far a way ("_swipe<from>to<until>x<x>y<y><up|down|left|right><far>").
    /// </summary>
    public static IReadOnlyList<(int From, int Until, Vector2I At, Vector2I To)> FingersOf(string name) =>
        [.. System.Text.RegularExpressions.Regex.Matches(name, "_(touch|swipe)([0-9]+)to([0-9]+)x([0-9]+)y([0-9]+)(?:(up|down|left|right)([0-9]+))?")
            .Select(step =>
            {
                var at = new Vector2I(int.Parse(step.Groups[4].Value), int.Parse(step.Groups[5].Value));
                int far = step.Groups[7].Success ? int.Parse(step.Groups[7].Value) : 0;
                Vector2I way = step.Groups[6].Value switch { "up" => Vector2I.Up, "down" => Vector2I.Down, "left" => Vector2I.Left, "right" => Vector2I.Right, _ => Vector2I.Zero };
                return (int.Parse(step.Groups[2].Value), int.Parse(step.Groups[3].Value), at, at + way * far);
            })];

    /// <summary>The mouse's script a row's name gives.</summary>
    public static IReadOnlyList<(int Update, Vector2I At, string Does)> ScriptOf(string name) =>
        [.. System.Text.RegularExpressions.Regex.Matches(name, "_mouse([0-9]+)x([0-9]+)y([0-9]+)([pbud]?)")
            .Select(step => (int.Parse(step.Groups[1].Value), new Vector2I(int.Parse(step.Groups[2].Value), int.Parse(step.Groups[3].Value)), step.Groups[4].Value))];
}

/// <summary>Input for a spin jump to the right: right held from the fifth update, jump held from the sixtieth, once she has landed and is running.</summary>
public sealed class SpinInput : IInputSource
{
    private int _calls;

    public IReadOnlySet<GameAction> TakeActionsDown()
    {
        var down = new HashSet<GameAction>();
        if (++_calls >= 5)
            down.Add(GameAction.Right);
        if (_calls >= 60)
            down.Add(GameAction.Jump);
        return down;
    }

    public IReadOnlyList<string> TakeButtonsPressed() => [];
}

/// <summary>Input holding every one of a set of actions from an update on.</summary>
public sealed class HoldsInput(int from, params GameAction[] held) : IInputSource
{
    private int _calls;

    public IReadOnlySet<GameAction> TakeActionsDown() => ++_calls >= from ? new HashSet<GameAction>(held) : [];

    public IReadOnlyList<string> TakeButtonsPressed() => [];
}

/// <summary>Input for a shot: nothing, or the weapon held down to charge.</summary>
public sealed class FxInput(bool charge, GameAction? hold = null, bool fires = false, int firesUntil = int.MaxValue) : IInputSource
{
    private int _calls;

    // Charging holds the weapon from the tenth update on; a capture about shots (fires) taps it every eight updates from
    // the tenth; any other fires nothing, so no shot's light is in it.
    // A held action is held from the fifth.
    public IReadOnlySet<GameAction> TakeActionsDown()
    {
        var down = new HashSet<GameAction>();
        if (++_calls >= 5 && hold is { } held)
            down.Add(held);
        if (_calls >= 10 && ((charge && _calls < firesUntil) || (fires && _calls % 8 < 2 && _calls < firesUntil)))
            down.Add(GameAction.Attack);
        return down;
    }

    public IReadOnlyList<string> TakeButtonsPressed() => [];
}

/// <summary>For a probe: records a fact on its first update, then hands over to the mode it is given.</summary>
public partial class FactThen(string fact, Func<GameMode> next) : GameMode
{
    public FactThen() : this("", () => throw new InvalidOperationException("No next mode.")) { }

    public override GameMode Step(GameInput input)
    {
        Session.Progress.Record(fact);
        if (fact == Game.Data.StoryEvents.CeresRidleyEscaped)
        {
            Session.Progress.Record(Game.Data.Bosses.Defeated(Game.Data.Bosses.CeresRidley));
            Session.Progress.Record(Game.Data.StoryEvents.CeresSelfDestructStarted);
            Session.Service<Game.Escape>().Begin(Game.Escape.CeresTime);
        }

        return next();
    }
}

/// <summary>
/// For a probe: lays the world out as the Randomizer mod's map <paramref name="map"/> does (the authored world for a
/// negative one), with every area's map revealed where asked, then hands over to the mode it is given.
/// </summary>
public partial class MapWorldThen(int map, bool revealAll, Func<GameMode> next, bool apart = false, string? everyItem = null) : GameMode
{
    public MapWorldThen() : this(-1, false, () => throw new InvalidOperationException("No next mode.")) { }

    public override GameMode Step(GameInput input)
    {
        Engine.World.WorldIndex index = Session.WorldIndex;
        if (map >= 0)
        {
            Game.Randomizer.MapPool pool = Game.Randomizer.RandomizerFiles.Maps(Session.Content);
            Game.Randomizer.PoolMap drawn = pool.Maps[map];
            IReadOnlyDictionary<string, IReadOnlyList<Vector2I>> shapes = Game.Randomizer.RandomizerFiles.ShapesOf(pool);
            IReadOnlyDictionary<ExitRef, ExitRef?> leads = drawn.LeadsIn(index.Exits.Select(exit => exit.Ref));
            IReadOnlyDictionary<string, Engine.World.RoomPlace> places = Game.Randomizer.RandomizerFiles.PlacesOf(drawn);
            // Laid apart, each area keeps a map of its own, as before a world of MAP was shown as one map (#4928).
            Session.UseLayout(index.Laid(leads, index.Authored.Items, places,
                apart ? new Dictionary<string, Vector2I>() : Game.Randomizer.JoinedMap.Offsets(index, leads, places, shapes), shapes));
        }

        if (everyItem is not null)
        {
            Session.UseLayout(index.Laid(index.Authored.Leads, index.Authored.Items.ToDictionary(item => item.Key, _ => everyItem), index.Authored.Places,
                new Dictionary<string, Vector2I>()));
            // Every item in every state of its room, as a randomizer game begins (GameLoad.OfNewGameAtGunship, #4931).
            Session.Progress.Record(Game.Data.StoryEvents.AllItemsSpawn);
        }

        if (revealAll)
        {
            foreach (string area in index.Rooms.Select(room => Session.Layout.PlaceOf(room).Area).Where(area => area.Length > 0).Distinct())
                Session.Progress.Record(Engine.World.Objects.Station.MapRevealedFact(area));
        }

        return next();
    }
}

/// <summary>For a probe: grants every piece of equipment on its first update, then hands over to the mode it is given.</summary>
/// <summary>Shows the map of the saved game in the session's slot.</summary>
/// <summary>A new game begun at the gunship, as a randomizer game's is (#4925), in the world as the scenes give it.</summary>
public partial class GunshipStartThen : GameMode
{
    public override GameMode Step(GameInput input) =>
        Game.Menus.GameLoad.OfNewGameAtGunship([], Session.WorldIndex.Authored);
}

public partial class SaveMapThen : GameMode
{
    public override GameMode Step(GameInput input) =>
        Game.Menus.SaveMapMode.Of(Session) ?? throw new InvalidOperationException("The first slot holds no game the map marks.");
}

public partial class EquipThen(Func<GameMode> next) : GameMode
{
    public EquipThen() : this(() => throw new InvalidOperationException("No next mode.")) { }

    public override GameMode Step(GameInput input)
    {
        Game.Assists.TesterAssists.GrantEquipment(Session);
        return next();
    }
}

public partial class HyperThen(Func<GameMode> next) : GameMode
{
    public HyperThen() : this(() => throw new InvalidOperationException("No next mode.")) { }

    public override GameMode Step(GameInput input)
    {
        Game.Assists.TesterAssists.GrantEquipment(Session);
        Game.DrainedState.GiveHyperBeam(Session.Player);
        return next();
    }
}

public partial class FxShots : Node
{
    /// <summary>
    /// Hands the focus back to the window it was taken from as the shots' window opened, and sends the shots' window
    /// below every other, where it goes on drawing: a run of shots does not take over the desktop.
    /// </summary>
    private static void StepAside(Vector2I size)
    {
        if (!OperatingSystem.IsWindows())
            return;
        DisplayServer.WindowSetFlag(DisplayServer.WindowFlags.NoFocus, true);
        // Without a border the window is as large as the shots, whatever the desktop's taskbar leaves free.
        DisplayServer.WindowSetFlag(DisplayServer.WindowFlags.Borderless, true);
        DisplayServer.WindowSetSize(size);
        var own = (nint)DisplayServer.WindowGetNativeHandle(DisplayServer.HandleType.WindowHandle);
        nint before = own;
        do
            before = GetWindow(before, NextBelow);
        while (before != 0 && (!IsWindowVisible(before) || IsIconic(before) || GetWindowTextLength(before) == 0));
        if (!SetWindowPos(own, Bottom, 0, 0, 0, 0, KeepPlaceAndSize | KeepFocus))
            throw new InvalidOperationException($"The shots' window could not be sent below the others (error {Marshal.GetLastWin32Error()}).");
        if (before != 0)
            SetForegroundWindow(before);
    }

    private const uint NextBelow = 2;
    private const uint KeepPlaceAndSize = 0x0001 | 0x0002;
    private const uint KeepFocus = 0x0010;
    private static readonly nint Bottom = 1;

    [DllImport("user32.dll")]
    private static extern nint GetWindow(nint window, uint relation);

    [DllImport("user32.dll")]
    private static extern bool IsWindowVisible(nint window);

    [DllImport("user32.dll")]
    private static extern bool IsIconic(nint window);

    [DllImport("user32.dll")]
    private static extern int GetWindowTextLength(nint window);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool SetWindowPos(nint window, nint after, int x, int y, int width, int height, uint flags);

    [DllImport("user32.dll")]
    private static extern bool SetForegroundWindow(nint window);

    /// <summary>The assets the checkout it runs in extracted, beside its scenes, so each checkout shows its own; or the folder "--assets=" names.</summary>
    private static readonly string Assets = ContentLibrary.ProjectFolder;
    // Where the shots go: "--out=<folder>" after "--" on the command line, or the looks folder.
    private static string Out = @"C:/Users/Service Account/Videos/ticket-shots/looks";

    private static readonly (string Name, string Scene, string Entry, int X, int Y, Facing Facing, bool Charge, int Frames)[] Rooms =
    [
        // The smoke a missile and a Super Missile leave behind them (#4992), with the 3D effects and with the pictures.
        ("blast_missile_t4992_equip_shootfrom40to53_f56", "res://game/rooms/crateria/statues_hallway.tscn", "ToGreenPiratesShaft", -1, -1, Facing.Right, false, 56),
        ("blast_super_t4992_equip_shootfrom40to53_f56", "res://game/rooms/crateria/statues_hallway.tscn", "ToGreenPiratesShaft", -1, -1, Facing.Right, false, 56),
        ("trail_t4992_equip_beams-ice_shootfrom40to53", "res://game/rooms/crateria/statues_hallway.tscn", "ToGreenPiratesShaft", -1, -1, Facing.Right, false, 58),
        ("trail_t4992_equip_beams-wave_shootfrom40to53", "res://game/rooms/crateria/statues_hallway.tscn", "ToGreenPiratesShaft", -1, -1, Facing.Right, false, 58),
        ("trail_t4992_equip_beams-ice-wave_shootfrom40to53", "res://game/rooms/crateria/statues_hallway.tscn", "ToGreenPiratesShaft", -1, -1, Facing.Right, false, 58),
        ("trail_t4992_equip_beams-spazer-ice_shootfrom40to53", "res://game/rooms/crateria/statues_hallway.tscn", "ToGreenPiratesShaft", -1, -1, Facing.Right, false, 58),
        ("trail_t4992_equip_beams-spazer-ice-wave_shootfrom40to53", "res://game/rooms/crateria/statues_hallway.tscn", "ToGreenPiratesShaft", -1, -1, Facing.Right, false, 58),
        ("trail_t4992_equip_beams-plasma-ice_shootfrom40to53", "res://game/rooms/crateria/statues_hallway.tscn", "ToGreenPiratesShaft", -1, -1, Facing.Right, false, 58),
        ("trail_t4992_equip_beams-plasma-ice-wave_shootfrom40to53", "res://game/rooms/crateria/statues_hallway.tscn", "ToGreenPiratesShaft", -1, -1, Facing.Right, false, 58),
        ("trail_t4992_equip_beams-none_chargefrom40to130", "res://game/rooms/crateria/statues_hallway.tscn", "ToGreenPiratesShaft", -1, -1, Facing.Right, false, 146),
        ("trail_t4992_equip_beams-wave_chargefrom40to130", "res://game/rooms/crateria/statues_hallway.tscn", "ToGreenPiratesShaft", -1, -1, Facing.Right, false, 146),
        ("trail_t4992_equip_beams-ice-wave_chargefrom40to130", "res://game/rooms/crateria/statues_hallway.tscn", "ToGreenPiratesShaft", -1, -1, Facing.Right, false, 146),
        ("trail_t4992_equip_beams-ice_lights-ice_f90", "res://game/rooms/crateria/landing_site.tscn", "-", 700, 1160, Facing.Right, false, 90),
        ("trail_t4992_equip_beams-wave_lights-wave_f80", "res://game/rooms/crateria/landing_site.tscn", "-", 700, 1160, Facing.Right, false, 80),
        ("trail_t4992_equip_beams-spazer_lights-spazer_f60", "res://game/rooms/crateria/landing_site.tscn", "-", 700, 1160, Facing.Right, false, 60),
        ("trail_t4992_equip_beams-spazer_lights-spazer_f92", "res://game/rooms/crateria/landing_site.tscn", "-", 700, 1160, Facing.Right, false, 92),
        ("trail_t4992_equip_beams-spazer_lights-spazer_f150", "res://game/rooms/crateria/landing_site.tscn", "-", 700, 1160, Facing.Right, false, 150),
        // The pause map's map stations, as the cartridge's pause map marks them (#4801).
        ("pausemap_t4801_mapped", "res://game/rooms/crateria/landing_site.tscn", "-", -1, -1, Facing.Right, false, 150),
        ("pausemap_t4801_allexplored_brinstar", "res://game/rooms/brinstar/big_pink.tscn", "-", -1, -1, Facing.Right, false, 150),
        // Samus's visor light at its default, at its least and at none, which puts her beam out (#4738).
        ("visor_t4738_set-visor_light=70", "res://game/rooms/brinstar/dachora.tscn", "ToDachoraEnergyRefill", -1, -1, Facing.Right, false, 60),
        ("visor_t4738_set-visor_light=5", "res://game/rooms/brinstar/dachora.tscn", "ToDachoraEnergyRefill", -1, -1, Facing.Right, false, 60),
        ("visor_t4738_set-visor_light=0", "res://game/rooms/brinstar/dachora.tscn", "ToDachoraEnergyRefill", -1, -1, Facing.Right, false, 60),
        // What a start after one that ended drawing a shader shows (#4970), in English and French.
        ("shadercrash_t4970", "res://game/rooms/crateria/landing_site.tscn", "-", -1, -1, Facing.Right, false, 40),
        ("shadercrash_t4970_lang-french", "res://game/rooms/crateria/landing_site.tscn", "-", -1, -1, Facing.Right, false, 40),
        // French (#4965): the screens whose words have the least room.
        ("fileselect_t4965_hardsave_lang-french", "res://game/rooms/crateria/landing_site.tscn", "-", -1, -1, Facing.Right, false, 80),
        ("importsave_t4965_srm-smsrm_row1_lang-french", "res://game/rooms/crateria/landing_site.tscn", "-", -1, -1, Facing.Right, false, 40),
        ("difficulty_t4965_lang-french", "res://game/rooms/crateria/landing_site.tscn", "-", -1, -1, Facing.Right, false, 40),
        ("gameover_t4965_lang-french", "res://game/rooms/crateria/landing_site.tscn", "-", -1, -1, Facing.Right, false, 200),
        ("randomizer_t4965_randomizer_lang-french", "res://game/rooms/crateria/landing_site.tscn", "-", -1, -1, Facing.Right, false, 60),
        // DIFFICULTY on the randomizer's page (#5011), in English and where its words are longest.
        ("randomizer_t5011_randomizer_difficulty0", "res://game/rooms/crateria/landing_site.tscn", "-", -1, -1, Facing.Right, false, 60),
        ("randomizer_t5011_randomizer_difficulty1", "res://game/rooms/crateria/landing_site.tscn", "-", -1, -1, Facing.Right, false, 60),
        ("randomizer_t5011_randomizer_difficulty2", "res://game/rooms/crateria/landing_site.tscn", "-", -1, -1, Facing.Right, false, 60),
        ("randomizer_t5011_randomizer_difficulty2_lang-brazilian_portuguese", "res://game/rooms/crateria/landing_site.tscn", "-", -1, -1, Facing.Right, false, 60),
        ("randomizer_t5011_randomizer_difficulty2_lang-french", "res://game/rooms/crateria/landing_site.tscn", "-", -1, -1, Facing.Right, false, 60),
        ("savemap_t4965_lang-french", "res://game/rooms/crateria/landing_site.tscn", "-", -1, -1, Facing.Right, false, 200),
        ("options_t4965_lang-french", "res://game/rooms/crateria/landing_site.tscn", "-", -1, -1, Facing.Right, false, 80),
        ("options_t4965_lang-french_optpage-special", "res://game/rooms/crateria/landing_site.tscn", "-", -1, -1, Facing.Right, false, 80),
        ("options_t4965_lang-french_optpage-buttons", "res://game/rooms/crateria/landing_site.tscn", "-", -1, -1, Facing.Right, false, 80),
        ("pausemap_t4965_mapped_lang-french", "res://game/rooms/crateria/landing_site.tscn", "-", -1, -1, Facing.Right, false, 150),
        ("pauseequip_t4965_equip_lang-french", "res://game/rooms/crateria/landing_site.tscn", "-", -1, -1, Facing.Right, false, 220),
        ("optionsmenuhome_t4965_lang-french_pagenamed-menu_graphics", "res://game/rooms/crateria/landing_site.tscn", "-", -1, -1, Facing.Right, false, 40),
        ("optionsmenuhome_t4965_lang-french_pagenamed-menu_gameplay", "res://game/rooms/crateria/landing_site.tscn", "-", -1, -1, Facing.Right, false, 40),
        ("optionsmenuhome_t4965_lang-french_pagenamed-menu_tas_sync", "res://game/rooms/crateria/landing_site.tscn", "-", -1, -1, Facing.Right, false, 40),
        ("title_t4965_lang-french", "res://game/rooms/crateria/landing_site.tscn", "-", -1, -1, Facing.Right, false, 60),
        ("titlemods_t4965_mods_lang-french", "res://game/rooms/crateria/landing_site.tscn", "-", -1, -1, Facing.Right, false, 300),
        ("landing_t4965_lang-french_msg-gravity_suit", "res://game/rooms/crateria/landing_site.tscn", "-", -1, -1, Facing.Right, false, 90),
        ("landing_t4965_lang-french_msg-reserve_tank", "res://game/rooms/crateria/landing_site.tscn", "-", -1, -1, Facing.Right, false, 90),
        ("landing_t4965_lang-french_msg-save_completed", "res://game/rooms/crateria/landing_site.tscn", "-", -1, -1, Facing.Right, false, 90),
        ("landing_t4965_lang-french_msg-screw_attack", "res://game/rooms/crateria/landing_site.tscn", "-", -1, -1, Facing.Right, false, 90),
        ("landing_t4965_lang-french_ask-save_confirmation", "res://game/rooms/crateria/landing_site.tscn", "-", -1, -1, Facing.Right, false, 90),
        ("intro_t4965_lang-french_at300.600.900.1200.1500.1800.2100.2400.2700.3000.3300.3600.3900.4200.4500.4800.5100.5400.5700.6000.6300", "res://game/rooms/crateria/landing_site.tscn", "-", -1, -1, Facing.Right, false, 6400),
        ("ending_t4945_atrest_lang-spanish", "-", "-", -1, -1, Facing.Right, false, 40000),
        // Frog Speedway's ceiling over Samus, its top-row tiles from column 64 read halfway through by a beam on update 30, as a
        // Wave shot's scan past the ceiling reads them: each shows the respawning shot block's breaking (#4388).
        ("bubble_t4953_300x960", "res://game/rooms/norfair/bubble_mountain.tscn", "ToPurpleShaft", 300, 960, Facing.Right, false, 90),
        ("bubble_t4953_400x960", "res://game/rooms/norfair/bubble_mountain.tscn", "ToPurpleShaft", 400, 960, Facing.Right, false, 90),
        ("bubble_t4953_470x960", "res://game/rooms/norfair/bubble_mountain.tscn", "ToPurpleShaft", 470, 960, Facing.Right, false, 90),
        ("bubble_t4953_470x840", "res://game/rooms/norfair/bubble_mountain.tscn", "ToPurpleShaft", 470, 840, Facing.Right, false, 90),
        ("frog_t4388_halfway", "res://game/rooms/norfair/frog_speedway.tscn", "ToFrogSave", 1080, 160, Facing.Right, false, 34),
        // The choice of saved game with IMPORT on EXIT's row; IMPORT's page as it opens, with the fixture's cartridge memory
        // read (its saved game A on FROM, then TO), and with a file of no saved game (#4944).
        ("fileselect_t4944", "res://game/rooms/crateria/landing_site.tscn", "-", -1, -1, Facing.Right, false, 80),
        ("fileselect_t4944_lang-spanish", "res://game/rooms/crateria/landing_site.tscn", "-", -1, -1, Facing.Right, false, 80),
        ("importsave_t4944_open", "res://game/rooms/crateria/landing_site.tscn", "-", -1, -1, Facing.Right, false, 40),
        ("importsave_t4944_srm-smsrm_row1", "res://game/rooms/crateria/landing_site.tscn", "-", -1, -1, Facing.Right, false, 40),
        ("importsave_t4944_srm-smsrm_row2", "res://game/rooms/crateria/landing_site.tscn", "-", -1, -1, Facing.Right, false, 40),
        ("importsave_t4944_srm-notasave", "res://game/rooms/crateria/landing_site.tscn", "-", -1, -1, Facing.Right, false, 40),
        // The choice of saved game in Spanish and Brazilian Portuguese: TIEMPO's and TEMPO's P and O in the tiny lettering's
        // own look, white with its blue shadow below, as T, I, M and E are (#4902).
        ("fileselect_t4902_lang-spanish", "res://game/rooms/crateria/landing_site.tscn", "-", -1, -1, Facing.Right, false, 80),
        ("fileselect_t4902_lang-brazilian_portuguese", "res://game/rooms/crateria/landing_site.tscn", "-", -1, -1, Facing.Right, false, 80),
        // The Gameplay page from the home screen, TAS SYNC among its rows; and the page TAS SYNC asks on before it is
        // switched on, saying what it does and why (#4828).
        ("optionsmenuhome_t4828_gameplay_pagenamed-menu_gameplay", "res://game/rooms/crateria/landing_site.tscn", "-", -1, -1, Facing.Right, false, 40),
        ("optionsmenuhome_t4828_asks_pagenamed-menu_tas_sync", "res://game/rooms/crateria/landing_site.tscn", "-", -1, -1, Facing.Right, false, 40),
        ("optionsmenuhome_t4828_asks_lang-spanish_pagenamed-menu_tas_sync", "res://game/rooms/crateria/landing_site.tscn", "-", -1, -1, Facing.Right, false, 40),
        ("optionsmenuhome_t4828_asks_lang-brazilian_portuguese_pagenamed-menu_tas_sync", "res://game/rooms/crateria/landing_site.tscn", "-", -1, -1, Facing.Right, false, 40),
        ("optionsmenuhome_t4828_asks_lang-brazilian_portuguese_pagenamed-menu_tas_sync", "res://game/rooms/crateria/landing_site.tscn", "-", -1, -1, Facing.Right, false, 40),
    ];

    private int _index = -1;
    private string[] _only = [""];
    private int _frames;

    /// <summary>The state a "tubebreak" row last printed.</summary>
    private string _tubeBreakState = "";
    private int _burstAt = -1;
    private ulong _perfFrom;
    private ulong _perfLast;

    /// <summary>The updates a row "_sweepfilters" draws each preset for, and the presets it goes through, once read.</summary>
    private const int SweepFrames = 8;
    private IReadOnlyList<string>? _sweep;
    private const int ShootFrames = 90;
    private IReadOnlyList<string>? _shoot;
    private GameLoop? _loop;
    private bool _phantoonKilled;

    public override void _Ready()
    {
        try
        {
            if (OS.GetCmdlineUserArgs().FirstOrDefault(arg => arg.StartsWith("--out=", StringComparison.Ordinal)) is { } outArg)
                Out = outArg["--out=".Length..];
            // "--only=<part>,<part>" takes only the captures whose names hold one of those parts.
            if (OS.GetCmdlineUserArgs().FirstOrDefault(arg => arg.StartsWith("--only=", StringComparison.Ordinal)) is { } onlyArg)
                _only = onlyArg["--only=".Length..].Split(',');
            Directory.CreateDirectory(Out);

            // "--window=<width>x<height>" shoots in a window of that size, as the game opens in one; 1920x1080 without it.
            var window = new Vector2I(1920, 1080);
            if (OS.GetCmdlineUserArgs().FirstOrDefault(arg => arg.StartsWith("--window=", StringComparison.Ordinal)) is { } windowArg)
            {
                string[] sides = windowArg["--window=".Length..].Split('x');
                window = new Vector2I(int.Parse(sides[0], System.Globalization.CultureInfo.InvariantCulture), int.Parse(sides[1], System.Globalization.CultureInfo.InvariantCulture));
            }

            StepAside(window);

            // One update of play for each frame drawn, however slowly they are drawn (a hidden desktop draws slowly),
            // so a shot taken at a frame is taken at that update.
            Godot.Engine.MaxPhysicsStepsPerFrame = 1;
            Godot.Engine.MaxFps = Godot.Engine.PhysicsTicksPerSecond;
            Next();
        }
        catch (Exception exception)
        {
            Fail(exception);
        }
    }

    private void Next()
    {
        if (_loop is not null)
        {
            RemoveChild(_loop);
            _loop.QueueFree();
            _loop = null;
        }

        // The devices a row read go with it.
        if (GetNodeOrNull("Devices") is { } readBefore)
        {
            RemoveChild(readBefore);
            readBefore.QueueFree();
        }

        _index++;
        while (_index < Rooms.Length && !_only.Any(part => Rooms[_index].Name.Contains(part, StringComparison.Ordinal)))
            _index++;
        _frames = 0;
        _burstAt = -1;
        if (_index >= Rooms.Length)
        {
            GetTree().Quit(0);
            return;
        }

        var room = Rooms[_index];
        var real = ResourceLoader.Load<SuperMetroid>("res://game/game_definition.tres");
        string entry = room.Entry;
        if (entry == "-")
        {
            string text = Godot.FileAccess.GetFileAsString(room.Scene);
            entry = System.Text.RegularExpressions.Regex.Match(text, "node name=\"(To[A-Za-z0-9]+)\"").Groups[1].Value;
        }

        var probe = new FxShotsDefinition
        {
            First = () =>
            {
                Func<GameMode> play = () => room.X == -2 ? new PlayingMode(room.Scene, new RoomEntry(entry, PixelVelocity.Zero, room.Facing))
                    : room.X < 0 ? new PlayingMode(room.Scene, entry)
                    : new PlayingMode(room.Scene, new RoomEntry(entry, PixelVelocity.Zero, room.Facing) { At = PixelPosition.FromWhole(room.X, room.Y) });
                // A row "optionsmenu" opens the options menu over the room, "optionsmenuhome" from the home screen, at
                // the page "_page<N>" names.
                if (room.Name.StartsWith("optionsmenuhome", StringComparison.Ordinal))
                    return Game.Menus.OptionsMenuMode.AtHome();
                if (room.Name.StartsWith("optionsmenu", StringComparison.Ordinal))
                    return Game.Menus.OptionsMenuMode.Over(play(), room.Scene);
                // A row "load" takes play up as a saved game is, at the entry it names: Samus appears there.
                if (room.Name.StartsWith("load", StringComparison.Ordinal))
                    return new Game.Menus.Arrival(new PlayingMode(room.Scene, entry), Game.Menus.Arrival.OrdinaryWaits, samusAppears: true);
                // A row "titleopening" plays the title from its opening, "title" from where it rests.
                if (room.Name.StartsWith("titleopening", StringComparison.Ordinal))
                    return new Game.Menus.TitleMode(Game.Menus.TitleMode.Beginning.Afresh);
                if (room.Name.StartsWith("title", StringComparison.Ordinal))
                    return new Game.Menus.TitleMode(Game.Menus.TitleMode.Beginning.AtRest);
                if (room.Name.StartsWith("fileselect", StringComparison.Ordinal))
                    return new Game.Menus.FileSelectMode();
                if (room.Name.StartsWith("difficulty", StringComparison.Ordinal))
                    return new Game.Menus.DifficultyMode();
                // A row "randomizer" opens the Randomizer mod's page of features, the mod laid (its row names "_randomizer").
                // A row "importsave" opens IMPORT's page (#4944).
                if (room.Name.StartsWith("importsave", StringComparison.Ordinal))
                    return new Game.Menus.ImportSaveMode();
                if (room.Name.StartsWith("randomizer", StringComparison.Ordinal))
                    return new Game.Menus.RandomizerMode([]);
                if (room.Name.StartsWith("options", StringComparison.Ordinal))
                    return new Game.Menus.OptionsMode();
                if (room.Name.StartsWith("gameover", StringComparison.Ordinal))
                    return new Game.Menus.GameOverMode();
                if (room.Name.StartsWith("savemap", StringComparison.Ordinal))
                    return new SaveMapThen();
                // A row "gunshipstart" begins a new game at the gunship, as a randomizer game does (#4925).
                if (room.Name.StartsWith("gunshipstart", StringComparison.Ordinal))
                    return new GunshipStartThen();
                // A row "intro" plays the opening from its start, a button tapped every fifty updates to turn its pages;
                // "introhold" holds shoot from its first update, to skip it.
                if (room.Name.StartsWith("intro", StringComparison.Ordinal))
                    return new Game.Cinematics.Intro([]);
                // A row "ceresdestruction" plays Ceres's destruction from its start.
                if (room.Name.StartsWith("ceresdestruction", StringComparison.Ordinal))
                    return new Game.Cinematics.CeresDestruction { LandingRoom = "res://game/rooms/crateria/landing_site.tscn", LandingEntry = "AtZebesArrival" };
                // A row "ending" plays the ending from its start, the game cleared in an hour with every item.
                // "endingaccurate" shows ACCURATE TIME's clear time in place of the hour, 1:23:45.
                if (room.Name.StartsWith("endingaccurate", StringComparison.Ordinal))
                    return new Game.Cinematics.Ending { ClearHours = 1, ClearMinutes = 0, ItemsFound = 100, AnimalsEscaped = true, ShownTime = new TimeSpan(1, 23, 45) };
                if (room.Name.StartsWith("ending", StringComparison.Ordinal))
                    return new Game.Cinematics.Ending { ClearHours = 1, ClearMinutes = 0, ItemsFound = 100, AnimalsEscaped = true };
                // A row "_mapworld<N>" plays in the world of the Randomizer mod's map N (#4886), its items as authored, shown as
                // one map (#4928), or with "_apart" each area on a map of its own; with "_revealall", every area's map revealed.
                if (System.Text.RegularExpressions.Regex.Match(room.Name, "_mapworld([0-9]+)") is { Success: true } mapWorld)
                    return new MapWorldThen(int.Parse(mapWorld.Groups[1].Value), room.Name.Contains("_revealall", StringComparison.Ordinal), play,
                        apart: room.Name.Contains("_apart", StringComparison.Ordinal));
                // A row "_everyitem-<type>" plays in the authored world with every item one of items/<type>.json, as a
                // randomizer game may lay any item at any place (#4935).
                if (System.Text.RegularExpressions.Regex.Match(room.Name, "_everyitem-([a-z_]+)") is { Success: true } everyItem)
                    return new MapWorldThen(-1, false, play, everyItem: $"items/{everyItem.Groups[1].Value}.json");
                if (room.Name.Contains("_revealall", StringComparison.Ordinal))
                    return new MapWorldThen(-1, true, play);
                // A row "_powered" plays with the Wrecked Ship's power back: Phantoon beaten.
                // A row "_powerbombs" enters its room carrying every piece of equipment, power bombs among them.
                if (room.Name.Contains("_powerbombs", StringComparison.Ordinal))
                    return new EquipThen(play);
                if (room.Name.Contains("_givehyper", StringComparison.Ordinal))
                    return new HyperThen(play);
                // A row "_allgrey" plays with the four guardians of the Tourian statue grey, so the statue sinks (#4613).
                if (room.Name.Contains("_allgrey", StringComparison.Ordinal))
                    return new FactThen(Game.Data.StoryEvents.KraidStatueGrey, () => new FactThen(Game.Data.StoryEvents.PhantoonStatueGrey,
                        () => new FactThen(Game.Data.StoryEvents.DraygonStatueGrey, () => new FactThen(Game.Data.StoryEvents.RidleyStatueGrey, play))));
                // A row "_zebesawake" plays with Zebes awake.
                if (room.Name.Contains("_eyedead", StringComparison.Ordinal))
                    return new FactThen("tourian_eye_door_eye_door_facing_left", play);
                if (room.Name.Contains("_zebesawake", StringComparison.Ordinal))
                    return new FactThen(Game.Data.StoryEvents.ZebesAwake, play);
                if (room.Name.Contains("_zebesescape", StringComparison.Ordinal))
                    return new FactThen(Game.Data.StoryEvents.EscapeStarted, play);
                // A row "_defeated-<boss>" plays with that boss beaten.
                if (System.Text.RegularExpressions.Regex.Match(room.Name, "_defeated-([a-z_]+?)(?:_|$)") is { Success: true } beaten)
                    return new FactThen(Game.Data.Bosses.Defeated(beaten.Groups[1].Value), play);
                if (room.Name.Contains("_powered", StringComparison.Ordinal))
                    return new FactThen(Game.Data.Bosses.Defeated(Game.Data.Bosses.Phantoon), play);
                return room.Name.StartsWith("escape", StringComparison.Ordinal) ? new FactThen(Game.Data.StoryEvents.CeresRidleyEscaped, play) : play();
            },
        };
        foreach (Godot.Collections.Dictionary property in real.GetPropertyList())
        {
            string name = (string)property["name"];
            if (((PropertyUsageFlags)(int)property["usage"]).HasFlag(PropertyUsageFlags.Storage) && name != "script")
                probe.Set(name, real.Get(name));
        }

        // A row "_lang-<language>" has its words in that language from its first update.
        if (System.Text.RegularExpressions.Regex.Match(room.Name, "_lang-([a-z_]+?)(?=_at|_every|_msg-|_ask-|_set-|_optpage-|_filepage-|_startseq-|_pagenamed-|$)") is { Success: true } words)
            probe.Words = words.Groups[1].Value;

        string temp = Path.Combine(Path.GetTempPath(), "fx-shots", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path.Combine(temp, "saves"));
        Options options = Options.Load(Path.Combine(temp, "options.json"), probe.StandardBindings);
        options.AddMissingControls(probe.StandardControls);
        options.ApplyBindings(probe.AllActions);

        // A row "savemap" shows the map of a game saved at the ship, in the first slot, with the Big Pink save room
        // saved in too, so that Brinstar is named dim beside Crateria lit.
        if (room.Name.StartsWith("savemap", StringComparison.Ordinal))
        {
            var saves = new SaveFile(Path.Combine(temp, "saves"), probe.SaveSlots);
            saves.Write(1, new SaveData
            {
                Room = "res://game/rooms/crateria/landing_site.tscn", EntryPoint = "AtGunship", PlayUpdates = 3600 * 75,
                Amounts = new() { ["energy"] = 99 }, Capacities = new() { ["energy"] = 99 },
                Facts = [SaveData.SavedAtFact("AtBigPinkSave")],
            });
        }

        // A row "_hardsave" has a game on Hard saved in the first slot and one on Normal in the second (#3038).
        if (room.Name.Contains("_hardsave", StringComparison.Ordinal))
        {
            var saves = new SaveFile(Path.Combine(temp, "saves"), probe.SaveSlots);
            foreach ((int slot, bool hard) in new[] { (1, true), (2, false) })
            {
                saves.Write(slot, new SaveData
                {
                    Room = "res://game/rooms/crateria/landing_site.tscn", EntryPoint = "Ship", PlayUpdates = 3600 * 75,
                    Amounts = new() { ["energy"] = 199 }, Capacities = new() { ["energy"] = 299 },
                    Facts = hard ? [Game.Settings.HardModeRules.Fact] : [],
                });
            }
        }

        // A row "_tassync" plays with TAS SYNC on, as a recording does.
        if (room.Name.Contains("_tassync", StringComparison.Ordinal))
            Game.Settings.PlayerSettings.TasSync.Set(options.Settings, true);

        // A row "_nolights" shows with the lights off, "_no3d" with the 3D effects off, and "_dark<N>" at a darkness of N.
        if (room.Name.Contains("_nolights", StringComparison.Ordinal))
            Game.Settings.PlayerSettings.Lights.Set(options.Settings, false);
        if (room.Name.Contains("_fullscreen", StringComparison.Ordinal))
            Game.Settings.PlayerSettings.FullScreen.Set(options.Settings, true);
        if (room.Name.Contains("_no3d", StringComparison.Ordinal))
            Game.Settings.PlayerSettings.Effects3D.Set(options.Settings, false);
        if (System.Text.RegularExpressions.Regex.Match(room.Name, "_dark([0-9]+)") is { Success: true } dark)
            Game.Settings.PlayerSettings.Darkness.Set(options.Settings, int.Parse(dark.Groups[1].Value));
        _loop = new GameLoop { Name = "Loop" };
        GameAction? hold = room.Name.Contains("_right", StringComparison.Ordinal) && room.Name.StartsWith("doorcap", StringComparison.Ordinal) ? GameAction.Right : room.Name.Contains("_left", StringComparison.Ordinal) && room.Name.StartsWith("doorcap", StringComparison.Ordinal) ? GameAction.Left : room.Name.StartsWith("walk_right", StringComparison.Ordinal) ? GameAction.Right : room.Name.StartsWith("walk_left", StringComparison.Ordinal) ? GameAction.Left : room.Name.StartsWith("ride", StringComparison.Ordinal) ? GameAction.Down : room.Name.StartsWith("aim_up", StringComparison.Ordinal) ? GameAction.Up : room.Name.StartsWith("aim_angle", StringComparison.Ordinal) || room.Name.StartsWith("grapple", StringComparison.Ordinal) || room.Name.Contains("_angle", StringComparison.Ordinal) ? Game.Data.Actions.AngleUp : null;
        // A row "titleupdate" plays a game built as version 1.0.0, which GitHub's full releases are newer than (#4586);
        // every other row a game built with no version, which asks GitHub nothing.
        ProjectSettings.SetSetting("application/config/version", room.Name.StartsWith("titleupdate", StringComparison.Ordinal) ? "1.0.0" : "");
        // A row "_mouse..." or "_touch..." reads the devices as the game does, the mouse moved and pressed and the fingers
        // put down as its name says (#4627, #4814).
        DeviceInputSource? devices = null;
        if (room.Name.Contains("_mouse", StringComparison.Ordinal) || room.Name.Contains("_touch", StringComparison.Ordinal) || room.Name.Contains("_swipe", StringComparison.Ordinal))
        {
            devices = new DeviceInputSource { Name = "Devices" };
            AddChild(devices);
            devices.Watch(probe.AllActions, options);
        }

        // A row "_confirmat<N>" presses confirm on its Nth update.
        _loop.Start(probe, devices is not null ? new MouseInput(devices, MouseInput.ScriptOf(room.Name), MouseInput.FingersOf(room.Name))
            : System.Text.RegularExpressions.Regex.Match(room.Name, "_confirmat([0-9]+)") is { Success: true } confirmAt ? new TapsInput(new() { [int.Parse(confirmAt.Groups[1].Value)] = GameAction.Confirm })
            : room.Name.StartsWith("titlemods", StringComparison.Ordinal) ? new TapsInput(ModsTaps(room.Name))
            : System.Text.RegularExpressions.Regex.Match(room.Name, "_chargefrom([0-9]+)to([0-9]+)") is { Success: true } chargeSpan ? new TapsInput(Enumerable.Range(int.Parse(chargeSpan.Groups[1].Value), int.Parse(chargeSpan.Groups[2].Value) - int.Parse(chargeSpan.Groups[1].Value)).ToDictionary(i => i, _ => GameAction.Attack))
            : System.Text.RegularExpressions.Regex.Match(room.Name, "_shootfrom([0-9]+)to([0-9]+)") is { Success: true } shootSpan ? new TapsInput(Enumerable.Range(0, (int.Parse(shootSpan.Groups[2].Value) - int.Parse(shootSpan.Groups[1].Value)) / 12).ToDictionary(i => int.Parse(shootSpan.Groups[1].Value) + i * 12, _ => GameAction.Attack)) : room.Name.Contains("_tapfire", StringComparison.Ordinal) ? new TapsInput(Enumerable.Range(0, 30).ToDictionary(i => 30 + i * 15, _ => GameAction.Attack)) : room.Name.StartsWith("titleupdatedown", StringComparison.Ordinal) ? new TapsInput(new() { [150] = GameAction.MenuDown, [160] = GameAction.MenuDown }) : room.Name.StartsWith("tubebreak", StringComparison.Ordinal) ? new TapsInput(Enumerable.Range(75, 125).ToDictionary(i => i * 2, _ => GameAction.Right)) : room.Name.StartsWith("savetap", StringComparison.Ordinal) ? new TapsInput(new() { [60] = GameAction.Confirm, [90] = GameAction.Confirm, [120] = GameAction.Confirm }) : room.Name.Contains("_shootwalk", StringComparison.Ordinal) ? new HoldsInput(10, GameAction.Right, GameAction.Attack) : room.Name.Contains("_xray", StringComparison.Ordinal) ? new HoldsInput(10, Game.Data.Actions.Run) : room.Name.StartsWith("spin", StringComparison.Ordinal) ? new SpinInput() : room.Name.Contains("_tapdown", StringComparison.Ordinal) ? new TapsInput(new() { [20] = GameAction.Down }) : room.Name.Contains("_tapright", StringComparison.Ordinal) ? new TapsInput(new() { [20] = GameAction.Right }) : room.Name.Contains("_tapconfirm", StringComparison.Ordinal) ? new TapsInput(new() { [20] = GameAction.Confirm }) : room.Name.StartsWith("titledown", StringComparison.Ordinal) ? new TapsInput(new() { [40] = GameAction.MenuDown }) : room.Name.StartsWith("fileselectpick", StringComparison.Ordinal) ? new TapsInput(new() { [70] = GameAction.Confirm }) : room.Name.StartsWith("pauseequip", StringComparison.Ordinal) ? new TapsInput(new Dictionary<int, GameAction>(Enumerable.Range(100, 8).Select(i => KeyValuePair.Create(i, Game.Data.Actions.AngleUp))) { [20] = GameAction.Pause }) : room.Name.StartsWith("pauseselect", StringComparison.Ordinal) ? new TapsInput(new() { [20] = GameAction.Pause, [110] = Game.Data.Actions.ItemSelect }) : room.Name.StartsWith("pauseoptsquit", StringComparison.Ordinal) ? new TapsInput(new Dictionary<int, GameAction>(Enumerable.Range(100, 8).Select(i => KeyValuePair.Create(i, Game.Data.Actions.AngleDown))) { [20] = GameAction.Pause, [200] = GameAction.MenuUp, [230] = GameAction.Confirm }) : room.Name.StartsWith("pauseoptsstart", StringComparison.Ordinal) ? new TapsInput(new Dictionary<int, GameAction>(Enumerable.Range(100, 8).Select(i => KeyValuePair.Create(i, Game.Data.Actions.AngleDown))) { [20] = GameAction.Pause, [220] = GameAction.Pause }) : room.Name.StartsWith("pauseoptsgfx", StringComparison.Ordinal) ? new TapsInput(new Dictionary<int, GameAction>(Enumerable.Range(100, 8).Select(i => KeyValuePair.Create(i, Game.Data.Actions.AngleDown))) { [20] = GameAction.Pause, [170] = GameAction.Confirm }) : room.Name.StartsWith("pauseoptsturn", StringComparison.Ordinal) ? new TapsInput(new Dictionary<int, GameAction>(Enumerable.Range(100, 8).Select(i => KeyValuePair.Create(i, Game.Data.Actions.AngleDown))) { [20] = GameAction.Pause, [230] = Game.Data.Actions.AngleDown }) : room.Name.StartsWith("pauseoptsdisplay", StringComparison.Ordinal) ? new TapsInput(new Dictionary<int, GameAction>(Enumerable.Range(100, 8).Select(i => KeyValuePair.Create(i, Game.Data.Actions.AngleDown))) { [20] = GameAction.Pause, [160] = GameAction.MenuDown, [164] = GameAction.MenuDown, [180] = GameAction.Confirm }) : room.Name.StartsWith("pauseoptsdown", StringComparison.Ordinal) ? new TapsInput(new Dictionary<int, GameAction>(Enumerable.Range(100, 8).Select(i => KeyValuePair.Create(i, Game.Data.Actions.AngleDown))) { [20] = GameAction.Pause, [160] = GameAction.MenuDown, [164] = GameAction.MenuDown, [168] = GameAction.MenuDown }): room.Name.StartsWith("pauseoptsup", StringComparison.Ordinal) ? new TapsInput(new Dictionary<int, GameAction>(Enumerable.Range(100, 8).Select(i => KeyValuePair.Create(i, Game.Data.Actions.AngleDown))) { [20] = GameAction.Pause, [180] = GameAction.MenuUp }) : room.Name.StartsWith("pauseoptsmap", StringComparison.Ordinal) ? new TapsInput(new Dictionary<int, GameAction>(Enumerable.Range(100, 8).Select(i => KeyValuePair.Create(i, Game.Data.Actions.AngleDown)).Concat(Enumerable.Range(0, 8).Select(i => KeyValuePair.Create(150 + 4 * i, GameAction.MenuDown)))) { [20] = GameAction.Pause, [190] = GameAction.Confirm }) : room.Name.StartsWith("pauseopts", StringComparison.Ordinal) ? new TapsInput(new Dictionary<int, GameAction>(Enumerable.Range(100, 8).Select(i => KeyValuePair.Create(i, Game.Data.Actions.AngleDown))) { [20] = GameAction.Pause }) : System.Text.RegularExpressions.Regex.Match(room.Name, "_holdfire([0-9]+)(?:from([0-9]+))?") is { Success: true } holdFire ? new TapsInput(Enumerable.Range(holdFire.Groups[2].Success ? int.Parse(holdFire.Groups[2].Value) : 10, int.Parse(holdFire.Groups[1].Value) - 1).ToDictionary(i => i, _ => GameAction.Attack)) : room.Name.StartsWith("endingstart", StringComparison.Ordinal) ? new TapsInput(new Dictionary<int, GameAction>(Enumerable.Range(2400, 900).Select(i => KeyValuePair.Create(i, GameAction.Attack)).Concat(Enumerable.Range(0, 300).Select(i => KeyValuePair.Create(3600 + i * 30, GameAction.Pause))))) : room.Name.StartsWith("introhold", StringComparison.Ordinal) ? new TapsInput(Enumerable.Range(1, 400).ToDictionary(i => i, _ => GameAction.Attack)) : room.Name.StartsWith("pausemap", StringComparison.Ordinal) ? new TapsInput(room.Name.Contains("_switch", StringComparison.Ordinal) ? new Dictionary<int, GameAction>(Enumerable.Range(110, 6).Select(i => KeyValuePair.Create(i, GameAction.Jump))) { [20] = GameAction.Pause } : new() { [20] = GameAction.Pause }) : room.Name.StartsWith("intro", StringComparison.Ordinal) ? new TapsInput(Enumerable.Range(1, 200).ToDictionary(i => i * 50, _ => GameAction.Jump)) : room.Name.StartsWith("bomb_far", StringComparison.Ordinal) ? new TapsInput(new Dictionary<int, GameAction>(Enumerable.Range(0, 90).Select(i => KeyValuePair.Create(44 + i, GameAction.Right))) { [30] = GameAction.Down, [40] = GameAction.Down, [150] = GameAction.Attack }) : System.Text.RegularExpressions.Regex.Match(room.Name, "^rollright([0-9]+)") is { Success: true } roll ? new TapsInput(new Dictionary<int, GameAction>(Enumerable.Range(44, int.Parse(roll.Groups[1].Value) - 44).Select(i => KeyValuePair.Create(i, GameAction.Right))) { [30] = GameAction.Down, [40] = GameAction.Down }) : System.Text.RegularExpressions.Regex.Match(room.Name, "^bomb_roll([0-9]+)") is { Success: true } bombRoll ? new TapsInput(new Dictionary<int, GameAction>(Enumerable.Range(44, int.Parse(bombRoll.Groups[1].Value) - 44).Select(i => KeyValuePair.Create(i, GameAction.Right))) { [30] = GameAction.Down, [40] = GameAction.Down, [int.Parse(bombRoll.Groups[1].Value) + 4] = GameAction.Attack }) : room.Name.StartsWith("boost_", StringComparison.Ordinal) ? new HoldsInput(14, GameAction.Jump, GameAction.Left) : room.Name.StartsWith("bomb_", StringComparison.Ordinal) ? new TapsInput(new() { [30] = GameAction.Down, [40] = GameAction.Down, [52] = GameAction.Attack }) : new FxInput(room.Charge, hold, fires: room.Name.StartsWith("blast", StringComparison.Ordinal) || room.Name.StartsWith("doorcap", StringComparison.Ordinal) || room.Name.StartsWith("walk_left", StringComparison.Ordinal), room.Name.Contains("_shootonce", StringComparison.Ordinal) ? 20 : room.Name.Contains("_release", StringComparison.Ordinal) ? 100 : int.MaxValue), new ContentLibrary(Assets), ShotMods(room.Name, temp), new SaveFile(Path.Combine(temp, "saves"), probe.SaveSlots), options);
        AddChild(_loop);
        // Samus cannot die in a shot: a room's enemies or its lava would end her before it is taken.
        Game.Assists.TesterAssists.Of(_loop.Session).Settings.Invincible = true;
        if (room.Name.StartsWith("blastlog", StringComparison.Ordinal))
        {
            RenderingServer.FramePreDraw += () =>
            {
                foreach (Engine.Actors.Components.ActorVisual seen in Everything(_loop).OfType<Engine.Actors.Components.ActorVisual>().Where(v => Game.Effects.BlastInDepth.IsBlast(v.Picture, _loop.Session.Content)))
                    GD.Print($"[predraw] f{_frames} {System.IO.Path.GetFileName(seen.Picture)} alpha {seen.Modulate.A:0.0} picture {(seen.ShownPicture is null ? "none" : "shown")} visible {seen.IsVisibleInTree()}");
            };
        }
        if (room.Name.StartsWith("charge", StringComparison.Ordinal) || room.Name.Contains("_equip", StringComparison.Ordinal))
            Game.Assists.TesterAssists.GrantEquipment(_loop.Session);
        _loop.FitToWindow();
    }

    public override void _Process(double delta)
    {
        try
        {
            if (_loop is null)
                return;
            if (Rooms[_index].Name.StartsWith("parlor_hard", StringComparison.Ordinal))
            {
                foreach (PointLight2D lamp in Everything(_loop).OfType<PointLight2D>().Where(l => l.Name == "Beam"))
                {
                    (lamp.ShadowFilter, lamp.ShadowFilterSmooth) = (Light2D.ShadowFilterEnum.None, 0);
                    if (_frames == 1)
                    {
                        Vector2 at = lamp.GlobalPosition;
                        var test = new LightOccluder2D { Occluder = new OccluderPolygon2D { Polygon = [at + new Vector2(20, -6), at + new Vector2(24, -6), at + new Vector2(24, 2), at + new Vector2(20, 2)] } };
                        lamp.GetParent().GetParent().AddChild(test);
                        test.GlobalPosition = Vector2.Zero;
                        var plain = new PointLight2D { Texture = Engine.World.LightPictures.Round, TextureScale = 0.3f, Energy = 3, Color = Colors.Red, ShadowEnabled = true };
                        lamp.GetParent().GetParent().AddChild(plain);
                        plain.GlobalPosition = at + new Vector2(0, 40);
                        var test2 = new LightOccluder2D { Occluder = new OccluderPolygon2D { Polygon = [at + new Vector2(20, 34), at + new Vector2(24, 34), at + new Vector2(24, 46), at + new Vector2(20, 46)] } };
                        lamp.GetParent().GetParent().AddChild(test2);
                        test2.GlobalPosition = Vector2.Zero;
                        GD.Print($"[test] occluder parent {test.GetParent().Name} lamp parent {lamp.GetParent().Name}/{lamp.GetParent().GetParent().Name}");
                    }
                }
            }

            // One-offs of 2026-12-04's round: X-ray selected at the third update ("_xray"); Phantoon dealt its fatal hit
            // at the 250th ("_killph"); a Fireflea killed every fifty updates from the 50th, the room's dark printed ("_killff").
            string round = Rooms[_index].Name;
            if (round.Contains("_tapfire", StringComparison.Ordinal) && _frames == 3 && Everything(_loop).OfType<Game.Samus>().FirstOrDefault() is { } armed)
                armed.Select(Game.Data.Amounts.Missiles);
            if (round.Contains("_kraideye", StringComparison.Ordinal) && _frames % 5 == 0)
            {
                const System.Reflection.BindingFlags Inside = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
                var eyes = Everything(_loop).OfType<Game.Enemies.EyeDoorEye>().ToList();
                foreach (var eye in eyes)
                    GD.Print($"[eye] f{_frames} {eye.Name} doing {typeof(Game.Enemies.EyeDoorEye).GetField("_doing", Inside)!.GetValue(eye)} hits {typeof(Game.Enemies.EyeDoorEye).GetField("_hits", Inside)!.GetValue(eye)} lid {typeof(Game.Enemies.EyeDoorEye).GetField("_lidUp", Inside)!.GetValue(eye)} destroyed {eye.IsDestroyed} visible {eye.IsVisibleInTree()} intree {eye.IsInsideTree()} picture {eye.GetChildren().OfType<Engine.Actors.Components.ActorVisual>().FirstOrDefault()?.ShownPicture?.ResourcePath} shown {eye.GetChildren().OfType<Engine.Actors.Components.ActorVisual>().FirstOrDefault()?.IsVisibleInTree()} fact {_loop.Session.Progress.Has(eye.DestroyedFact)}");
                if (eyes.Count == 0)
                    GD.Print($"[eye] f{_frames} none");
                if (_frames % 40 == 0)
                {
                    foreach (var cap in Everything(_loop).OfType<Engine.World.Objects.Barrier>())
                        GD.Print($"[cap] f{_frames} {cap.Name} at {cap.Position} open {cap.IsOpen} sealed {cap.IsSealed} look {typeof(Engine.World.Objects.Barrier).GetField("_showingName", Inside)!.GetValue(cap)} plain {typeof(Engine.World.Objects.Barrier).GetField("_plain", Inside)!.GetValue(cap)}");
                    foreach (var fx in Everything(_loop).OfType<Engine.Actors.Effect>())
                    {
                        var tl = typeof(Engine.Actors.Effect).GetField("_timeline", Inside)!.GetValue(fx);
                        var pl = typeof(Engine.Actors.Effect).GetField("_player", Inside)!.GetValue(fx);
                        GD.Print($"[fx] f{_frames} {fx.Name} at {fx.Position} holds {fx.HoldsPlace} visual {fx.GetChildren().OfType<Engine.Actors.Components.ActorVisual>().FirstOrDefault()?.ShownPicture?.GetSize()} shown {fx.IsVisibleInTree()}");
                        if (_frames == 480 && fx.GetChildren().OfType<Engine.Actors.Components.ActorVisual>().FirstOrDefault()?.ShownPicture is { } tex)
                            tex.GetImage().SavePng($"C:/Users/Service Account/Videos/ticket-shots/looks/t4655_fx_{fx.Name}.png");
                    }
                    foreach (var shown in Everything(_loop).OfType<Engine.Actors.Components.ActorVisual>())
                        if (shown.IsVisibleInTree() && shown.ShownPicture is { } pic && shown.GetParent() is Node2D owner && !(owner is Game.Samus) && !pic.ResourcePath.Contains("hud", StringComparison.Ordinal))
                            GD.Print($"[drawn] f{_frames} {owner.Name} ({owner.GetType().Name}) {owner.GlobalPosition} {pic.ResourcePath}");
                }
            }
            if (System.Text.RegularExpressions.Regex.Match(round, "_hold([0-9]+)_") is { Success: true } holdAt && Everything(_loop).OfType<Game.Samus>().FirstOrDefault() is { } hovering)
            {
                hovering.Position = Engine.Shared.PixelPosition.FromWhole(230, int.Parse(holdAt.Groups[1].Value));
                hovering.Velocity = Engine.Shared.PixelVelocity.Zero;
            }
            if (round.Contains("_mbglass", StringComparison.Ordinal))
            {
                const System.Reflection.BindingFlags Inside = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
                foreach (var glass in Everything(_loop).OfType<Game.Enemies.MotherBrainGlass>())
                    if (_frames % 15 == 0)
                        GD.Print($"[glass] f{_frames} stage {typeof(Game.Enemies.MotherBrainGlass).GetField("_stage", Inside)!.GetValue(glass)} hits {typeof(Game.Enemies.MotherBrainGlass).GetField("_hits", Inside)!.GetValue(glass)} cells {string.Join(" ", glass.GetChildren().OfType<Engine.Collision.Collider>().Where(c => c.Enabled).Select(c => c.Role + ":" + c.RoomRect.Left + "," + c.RoomRect.Top))}");
                foreach (var shot in Everything(_loop).OfType<Engine.Actors.Projectile>())
                    if (shot.Side == Engine.Shared.HitSide.Player)
                        GD.Print($"[shot] f{_frames} {shot.Name} at {shot.Area.Left},{shot.Area.Top} ended {shot.HasEnded}");
            }
            if (round.Contains("_kraideye", StringComparison.Ordinal) && _frames >= 30 && _frames <= 75)
            {
                foreach (var shot in Everything(_loop).OfType<Engine.Actors.Projectile>())
                    GD.Print($"[shot] f{_frames} {shot.Name} area {shot.Area} ended {shot.HasEnded}");
                foreach (var eye in Everything(_loop).OfType<Game.Enemies.EyeDoorEye>())
                    foreach (var c in eye.GetChildren().OfType<Engine.Collision.Collider>())
                        GD.Print($"[eyebox] f{_frames} {c.Name} {c.Role} {c.RoomRect} enabled {c.Enabled}");
            }
            if (round.Contains("_xray", StringComparison.Ordinal) && _frames == 3 && Everything(_loop).OfType<Game.Samus>().FirstOrDefault() is { } scoped)
            {
                scoped.Select(Game.Data.Equipment.XrayScope);
            }
            if (round.Contains("_killph", StringComparison.Ordinal) && Everything(_loop).OfType<Game.Enemies.Phantoon>().FirstOrDefault() is { } ghost)
            {
                const System.Reflection.BindingFlags Inside = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
                string phase = typeof(Game.Enemies.Phantoon).GetField("_phase", Inside)!.GetValue(ghost)!.ToString()!;
                if (_frames % 25 == 0)
                    GD.Print($"[ph] f{_frames} phase {phase} flames {Everything(_loop).OfType<Game.Enemies.PhantoonFlame>().Count()}");
                if (_frames % 25 == 0 && phase is "Dissolving" or "DyingFadeOut" or "FadeInAtStart")
                {
                    var whole = Everything(ghost).OfType<Engine.Actors.Components.VisualGroup>().First();
                    string Field(string name) => typeof(Game.Enemies.Phantoon).GetField(name, Inside)?.GetValue(ghost)?.ToString() ?? "null";
                    var shiftImage = (Image?)typeof(Engine.Actors.Components.VisualGroup).GetField("_shiftImage", Inside)!.GetValue(whole);
                    GD.Print($"[wave] f{_frames} {phase} waving {Field("_waving")} shown {Field("_waveShown")} quarters {Field("_waveQuarters")} lines {Field("_waveLines")} material {whole.Material?.GetType().Name} rows {shiftImage?.GetHeight()} shift100 {shiftImage?.GetPixel(0, 100).R} shift140 {shiftImage?.GetPixel(0, 140).R} gpu {(((ImageTexture?)typeof(Engine.Actors.Components.VisualGroup).GetField("_shiftTexture", Inside)!.GetValue(whole))?.GetImage() is { } back ? back.GetFormat() + " " + back.GetPixel(0, 100).R + " " + back.GetPixel(0, 140).R : "none")} viewport {whole.GetViewportRect().Size} pos {whole.GetGlobalTransformWithCanvas().Origin}");
                }
                if (!_phantoonKilled && phase == "EyeTracks")
                {
                    _phantoonKilled = true;
                    GD.Print($"[ph] f{_frames} killed while its eye tracks");
                    typeof(Game.Enemies.Phantoon).GetMethod("DiesAtOnce", Inside)!.Invoke(ghost, [null]);
                }
            }
            if (round.Contains("_killff", StringComparison.Ordinal) && _frames % 50 == 0 && Everything(_loop).OfType<Game.Enemies.Fireflea>().FirstOrDefault(f => f.IsInsideTree() && f.Visible) is { } fly)
            {
                fly.Die();
                GD.Print($"[ff] f{_frames} killed {fly.Name}; room dark {_loop.Session.Light.RoomDark:0.00} left {_loop.Session.Light.Left:0.00}");
            }
            if (round.Contains("_killff", StringComparison.Ordinal) && _frames % 10 == 0)
                GD.Print($"[ff] f{_frames} room dark {_loop.Session.Light.RoomDark:0.00} left {_loop.Session.Light.Left:0.00}");

            if (Rooms[_index].Name == "floor_cut" && _frames > 2)
            {
                foreach (Engine.World.TurningFloor floor in Everything(_loop).OfType<Engine.World.TurningFloor>())
                {
                    floor.Visible = true;
                    floor.ZIndex = Engine.World.RoomDepth.BehindThings;
                    floor.Turn(0.6, 0.35, new Vector2(64, 64), Vector2.Zero);
                }
            }

            if (Rooms[_index].Name.StartsWith("pit_door", StringComparison.Ordinal) && _frames == 5)
                GD.Print($"[pit] samus {_loop.Session.Player.Position.X.Whole},{_loop.Session.Player.Position.Y.Whole}");

            if (Rooms[_index].Name == "floor_cut" && _frames == 2)
            {
                foreach (Engine.World.TurningFloor floor in Everything(_loop).OfType<Engine.World.TurningFloor>())
                {
                    floor.Visible = true;
                    floor.Turn(0.6, 0.35, new Vector2(64, 64), Vector2.Zero);
                    GD.Print($"[floor] {floor.Name} visible {floor.IsVisibleInTree()} transform {floor.Transform} picture {floor.Picture}");
                }
            }

            if (Rooms[_index].Name.StartsWith("eye", StringComparison.Ordinal))
            {
                foreach (Game.Objects.MorphBallEye eye in Everything(_loop).OfType<Game.Objects.MorphBallEye>())
                {
                    var flags = System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance;
                    Type type = typeof(Game.Objects.MorphBallEye);
                    type.GetField("_beam", flags)!.SetValue(eye, Enum.ToObject(type.GetNestedType("Beam", flags)!, 2));
                    type.GetField("_halfWidth", flags)!.SetValue(eye, 4 * 256);
                    type.GetField("_light", flags)!.SetValue(eye, 1f);
                    type.GetField("_angle", flags)!.SetValue(eye, 20);
                    type.GetMethod("ShowBeam", flags)!.Invoke(eye, null);
                }
            }

            if (Rooms[_index].Name.EndsWith("log", StringComparison.Ordinal))
            {
                Engine.Core.GameSession session = _loop.Session;
                string cells = string.Join(" ", Enumerable.Range(0, 5).Select(row => string.Concat(Enumerable.Range(0, 5).Select(column => (int)session.ScrollCells.Read(column, row)))));
                GD.Print($"[cells] {Rooms[_index].Name} {_frames} {cells}");
                GD.Print($"[fall] {Rooms[_index].Name} {_frames} upd {session.Clock.Updates} samus {session.Player.Position.X.Whole},{session.Player.Position.Y.Whole} view {session.Camera.Left},{session.Camera.Top} display {session.Shown.RectOf(session.Camera).Left},{session.Shown.RectOf(session.Camera).Top}");
            }

            // A capture named "_bdlog" prints each backdrop and colour effect of the room as it stands, every update.
            if (Rooms[_index].Name.Contains("_bdlog", StringComparison.Ordinal))
            {
                foreach (Engine.World.Backdrop backdrop in Everything(_loop).OfType<Engine.World.Backdrop>())
                    GD.Print($"[bd] {_frames} {backdrop.Name} {backdrop.GetType().Name} shown {backdrop.IsVisibleInTree()} self {backdrop.SelfModulate} z {backdrop.ZIndex} {backdrop.Picture}");
                foreach (Engine.World.ColourEffect effect in Everything(_loop).OfType<Engine.World.ColourEffect>())
                    GD.Print($"[ce] {_frames} {effect.Name} active {effect.IsActive} in {effect.IsInsideTree()}");
            }

            // A capture named "_off" is the same without the visor's light, to tell what the light alone lights.
            if (Rooms[_index].Name.EndsWith("_off", StringComparison.Ordinal))
            {
                foreach (Game.VisorLight visor in Everything(_loop).OfType<Game.VisorLight>())
                {
                    visor.ProcessMode = ProcessModeEnum.Disabled;
                    visor.Visible = false;
                }
            }

            // A capture named "_sN" softens the visor's shadows by N.
            if (System.Text.RegularExpressions.Regex.Match(Rooms[_index].Name, "_s([0-9]+)") is { Success: true } soft)
            {
                foreach (PointLight2D lamp in Everything(_loop).OfType<Game.VisorLight>().SelectMany(v => v.GetChildren().OfType<PointLight2D>()))
                    lamp.ShadowFilterSmooth = float.Parse(soft.Groups[1].Value);
            }

            string name = Rooms[_index].Name;
            // A capture named "move_down" or "move_up" moves Samus down or up Parlor's shaft, four pixels an update.
            if ((name.StartsWith("move_down", StringComparison.Ordinal) || name.StartsWith("move_up", StringComparison.Ordinal) || name.StartsWith("torizo_down", StringComparison.Ordinal)) && _frames >= 2)
            {
                Engine.Core.GameSession moving = _loop.Session;
                int y = moving.Player.Position.Y.Whole + (name.StartsWith("move_up", StringComparison.Ordinal) ? -10 : 4);
                moving.Player.Position = Engine.Shared.PixelPosition.FromWhole(name.StartsWith("torizo", StringComparison.Ordinal) ? 960 : 384, Math.Clamp(y, 150, name.StartsWith("torizo", StringComparison.Ordinal) ? 600 : 1180));
            }

            if (name.Contains("noglow"))
            {
                foreach (Engine.Actors.Components.SurfaceEmission glow in Everything(_loop).OfType<Engine.Actors.Components.SurfaceEmission>())
                {
                    glow.ProcessMode = ProcessModeEnum.Disabled;
                    glow.Visible = false;
                }
            }

            if (name.Contains("glowx"))
            {
                foreach (Game.Effects.HeatGlow glow in Everything(_loop).OfType<Game.Effects.HeatGlow>())
                    foreach (Node child in glow.GetChildren())
                    {
                        if (child is Sprite2D shine) shine.Visible = false;
                        if (child is PointLight2D lamp) { lamp.Energy = 40; lamp.Color = new Color(1, 1, 1); }
                    }
            }

            foreach (CanvasItem hidden in Everything(_loop).OfType<CanvasItem>().Where(i =>
                (name.Contains("nolight") && i is Engine.World.TerrainLight)
                || (name.Contains("nohidden") && i is Engine.World.Objects.HiddenArea)
                || (name.Contains("nosamus") && i is Game.Samus)
                || (name.Contains("nobackdrop") && i is Engine.World.Backdrop)
                || (name.Contains("noglow") && i is Engine.Actors.Components.SurfaceEmission)
                || (name.Contains("hide-") && name[(name.IndexOf("hide-", StringComparison.Ordinal) + 5)..].Split('-').Contains(i.GetType().Name))
                || (name.Contains("nofacelight") && i is PointLight2D lamp && lamp.Name == "GlowLight")
                || (name.Contains("nolight_") && i is PointLight2D shotLight && shotLight.GetParent() is Game.Effects.ShotsInDepth)))
                hidden.Visible = false;

            if ((name.StartsWith("elev", StringComparison.Ordinal) || name.StartsWith("ride", StringComparison.Ordinal)) && _frames % 20 == 0)
            {
                foreach (Engine.Actors.Components.SurfaceEmission glow in Everything(_loop).OfType<Engine.Actors.Components.SurfaceEmission>().Where(g => g.GetParent().Name.ToString().StartsWith("Elevator", StringComparison.Ordinal)))
                {
                    var light = glow.GetChildren().OfType<PointLight2D>().First();
                    var seen = glow.GetParent().GetChildren().OfType<Engine.Actors.Components.ActorVisual>().First();
                    GD.Print($"[elev] {name} f{_frames} visible {glow.Visible} light {light.Enabled} e{light.Energy} picture {seen.Picture} shown {seen.IsVisibleInTree()} modulate {glow.SelfModulate} at {glow.GetParent<Node2D>().Position} screen {seen.GetGlobalTransformWithCanvas().Origin} vz {seen.ZIndex}/{seen.ZAsRelative} parentz {glow.GetParent<Node2D>().ZIndex} vmod {seen.Modulate}/{seen.SelfModulate} samus {_loop.Session.Player.Position.X.Whole},{_loop.Session.Player.Position.Y.Whole} samusScreen {Everything(_loop).OfType<Game.Samus>().First().GetGlobalTransformWithCanvas().Origin} mode {_loop.Session.Mode.GetType().Name}");
                }
            }

            if (_frames == 30 && name.StartsWith("cathedral", StringComparison.Ordinal))
            {
                foreach (Game.Effects.HeatGlow glow in Everything(_loop).OfType<Game.Effects.HeatGlow>())
                {
                    GD.Print($"[glow] {glow.Name} visible {glow.IsVisibleInTree()} children {glow.GetChildCount()} z {glow.ZIndex}");
                    foreach (Sprite2D shine in glow.GetChildren().OfType<Sprite2D>())
                        GD.Print($"[glow]   shine {shine.Name} texture {shine.Texture?.GetSize()} global {shine.GetGlobalTransformWithCanvas().Origin} material {glow.Material} parentMat {shine.UseParentMaterial}");
                    foreach (Node child in glow.GetChildren())
                        GD.Print($"[glow]   {child.Name} {child.GetType().Name} {(child is CanvasItem c ? c.IsVisibleInTree() + " " + c.SelfModulate : "")} {(child is PointLight2D l ? l.Energy + " " + l.Enabled : "")}");
                }
                foreach (Engine.World.ColourEffect effect in Everything(_loop).OfType<Engine.World.ColourEffect>())
                    GD.Print($"[glow] effect {effect.Name} active {effect.IsActive}");
            }

            if (_frames == 20)
            {
                foreach (Engine.World.AirLight air in Everything(_loop).OfType<Engine.World.AirLight>())
                    GD.Print($"[air] {air.Name} visible {air.IsVisibleInTree()} z {air.ZIndex}/{air.ZAsRelative} mask {air.LightMask} parent {air.GetParent().Name} index {air.GetIndex(true)} canvas {air.GetGlobalTransformWithCanvas().Origin}");
                foreach (PointLight2D lamp in Everything(_loop).OfType<PointLight2D>().Where(l => l.IsVisibleInTree()))
                    GD.Print($"[lamp] {lamp.Name} of {lamp.GetParent().Name} range {lamp.RangeItemCullMask} shadow {lamp.ShadowItemCullMask} z {lamp.RangeZMin}..{lamp.RangeZMax} energy {lamp.Energy}");
            }

            // A row "_allexplored" has every cell of its room's area explored, so the map draws each cell's own fill (#4524, #4525).
            if (name.Contains("_allexplored", StringComparison.Ordinal) && _frames == 2)
            {
                string explored = Rooms[_index].Scene.Split('/')[^2];
                for (int column = 0; column < 64; column++)
                {
                    for (int row = 0; row < 32; row++)
                        _loop.Session.Progress.MarkExplored(explored, column, row);
                }
            }

            // One-off for #4520: the Parlor's depth in rock, as the light reads it, saved beside the shots.
            if (name.StartsWith("t4535_", StringComparison.Ordinal) && _frames == 60)
            {
                foreach (Engine.Actors.Components.SurfaceEmission glow in Everything(_loop).OfType<Engine.Actors.Components.SurfaceEmission>())
                    GD.Print($"[t4535] {name} {glow.GetParent().GetParent()?.Name}/{glow.GetParent().Name} glow {((ShaderMaterial)glow.Material).GetShaderParameter("glow")} darkness {_loop.Session.Light.Darkness}");
            }

            if (name.StartsWith("title_t4536x", StringComparison.Ordinal) && _frames == 30)
            {
                foreach (Node found in GetTree().Root.FindChildren("*", "PointLight2D", true, false))
                {
                    var lamp = (PointLight2D)found;
                    lamp.RangeItemCullMask = 0xFFFFF;
                    lamp.RangeLayerMin = -100;
                    lamp.RangeLayerMax = 100;
                    lamp.SetProcess(false);
                    lamp.Energy = 4;
                }
            }

            if (name.StartsWith("title_t4536", StringComparison.Ordinal) && _frames == 60)
            {
                foreach (Node found in GetTree().Root.FindChildren("*", "PointLight2D", true, false))
                {
                    var lamp = (PointLight2D)found;
                    GD.Print($"[t4537] {lamp.GetPath()} on {lamp.Enabled} vis {lamp.IsVisibleInTree()} energy {lamp.Energy} colour {lamp.Color} layers {lamp.RangeLayerMin}..{lamp.RangeLayerMax} cull {lamp.RangeItemCullMask} z {lamp.RangeZMin}..{lamp.RangeZMax} canvas {lamp.GetCanvasLayerNode()?.Layer} pos {lamp.GlobalPosition}");
                }
                foreach (Node found in GetTree().Root.FindChildren("Floor", "", true, false))
                    if (found is CanvasItem item) GD.Print($"[t4537] {item.GetPath()} mask {item.LightMask} z {item.ZIndex} material {item.Material}");
            }

            if (name.StartsWith("t4520_parlor_shaft_left", StringComparison.Ordinal) && _frames == 5)
            {
                foreach (Engine.World.Terrain terrain in Everything(_loop).OfType<Engine.World.Terrain>())
                {
                    object shadows = typeof(Engine.World.Terrain).GetField("_shadows", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.GetValue(terrain)!;
                    var depth = (ImageTexture)shadows.GetType().GetProperty("Depth")!.GetValue(shadows)!;
                    string saved = System.IO.Path.Combine(Out, $"t4520_depth_{terrain.GetParent().Name}_{terrain.Name}.png");
                    Error error = depth.GetImage().SavePng(saved);
                    if (error != Error.Ok)
                        throw new InvalidOperationException($"The depth of {terrain.Name} was not saved to {saved}: {error}.");
                    GD.Print($"[4520] saved {saved}");
                }
            }

            // A row "_cap-<amount>" holds 300 more of that amount at its 10th update, so a tank is not her first (#4523, #4569).
            if (System.Text.RegularExpressions.Regex.Match(name, "_cap-([a-z_]+?)(?=_msg-|_at[0-9]|$)") is { Success: true } held && _frames == 10)
            {
                _loop.Session.Player.Inventory.SetCapacity(held.Groups[1].Value, _loop.Session.Player.Inventory.Capacity(held.Groups[1].Value) + 300);
                _loop.Session.Player.Inventory.Fill(held.Groups[1].Value);
            }

            // A row "_ceres" has a place of Ceres explored, as every game has from its start (#4521).
            if (name.Contains("_ceres", StringComparison.Ordinal) && _frames == 2)
                _loop.Session.Progress.MarkExplored("ceres", 1, 1);

            // A row "_mapped" has Crateria's map revealed and the Bombs taken: the map's tiles and both its item marks show (#3032, #3041).
            if (name.Contains("_mapped", StringComparison.Ordinal) && _frames == 2)
            {
                _loop.Session.Progress.Record("map revealed: crateria");
                _loop.Session.Progress.Record("bomb_torizo_chozo_bombs");
                _loop.Session.Progress.MarkExplored("crateria", 33, 2);
                _loop.Session.Progress.MarkExplored("crateria", 31, 2);
                _loop.Session.Progress.MarkExplored("crateria", 31, 5);
                // The map station's cell (#4801).
                _loop.Session.Progress.MarkExplored("crateria", 23, 8);
            }

            // A row "_switch" has Brinstar's map revealed and a place of it explored, for A to switch the pause map to (#3032).
            if (name.Contains("_switch", StringComparison.Ordinal) && !name.Contains("_ceresonly", StringComparison.Ordinal) && _frames == 2)
            {
                _loop.Session.Progress.Record("map revealed: brinstar");
                _loop.Session.Progress.MarkExplored("brinstar", 9, 1);
            }

            // A row "_bigammo" carries more than a hundred Super Missiles, selected, and fewer Missiles and Power Bombs than she can (#3031).
            if (name.Contains("_bigammo", StringComparison.Ordinal) && _frames == 4)
            {
                Game.Samus carrier = Everything(_loop).OfType<Game.Samus>().First();
                carrier.Inventory.SetCapacity(Game.Data.Amounts.SuperMissiles, 105);
                carrier.Inventory.Restore(Game.Data.Amounts.SuperMissiles, 103);
                carrier.Inventory.Restore(Game.Data.Amounts.Missiles, 7);
                carrier.Inventory.Restore(Game.Data.Amounts.PowerBombs, 8);
                carrier.Select(Game.Data.Amounts.SuperMissiles);
            }

            // A row "botwoonhit" keeps Samus's energy full, and hits Botwoon's head on frame 800, while it is out of its
            // hole in front of the room's things, printing its depth and whether it flashes (#4599).
            if (name.StartsWith("botwoonhit", StringComparison.Ordinal) && Everything(_loop).OfType<Game.Enemies.Botwoon>().FirstOrDefault() is { } botwoon && botwoon.GetNodeOrNull<Engine.Actors.Components.ActorVisual>("Visual") is { } head)
            {
                Game.Samus bitten = Everything(_loop).OfType<Game.Samus>().First();
                bitten.Inventory.Fill(Game.Data.Amounts.Energy);
                if (_frames == 800)
                    botwoon.TakeHit(new Engine.Shared.Hit(20, Engine.Shared.HitSide.Player, new Engine.Shared.HitKind(Game.Data.HitKinds.Missile)), botwoon.GetNode<Engine.Collision.Collider>("Hurtbox"));
                if (_frames >= 795)
                    GD.Print($"[botwoon] f{_frames} z{head.ZIndex} flash{botwoon.IsFlashing}");
            }

            // A row "_pocket" has the Wasteland's screens as the triggers into its power bomb pocket leave them (#4610).
            if (name.Contains("_pocket", StringComparison.Ordinal) && _frames == 1)
            {
                Node pocketRoom = Everything(_loop).OfType<Engine.World.Room>().First();
                pocketRoom.GetNode<Engine.World.CameraZone>("Screen0x0").Triggered("open_to_top");
                pocketRoom.GetNode<Engine.World.CameraZone>("Screen1x0").Triggered("close");
            }

            // A row "_killatN" kills the room's enemies on frame N with a beam's hit as large as any health (#4705).
            if (System.Text.RegularExpressions.Regex.Match(name, "_killat([0-9]+)") is { Success: true } killAt && _frames == int.Parse(killAt.Groups[1].Value))
            {
                foreach (Engine.Actors.Enemy killed in Everything(_loop).OfType<Engine.Actors.Enemy>().ToList())
                {
                    if (Engine.World.EntityNode.ColliderOf(killed, Engine.Collision.ColliderRole.Hurtbox) is { } hurtbox)
                        killed.TakeHit(new Engine.Shared.Hit(10000, Engine.Shared.HitSide.Player, new Engine.Shared.HitKind("beam")), hurtbox);
                }
            }

            // A row "_freeze" freezes the room's enemies on frame 2, or "_freezeatN" on frame N, Samus lent the ice beam,
            // which a freeze lasts by (#4614).
            if (name.Contains("_freeze", StringComparison.Ordinal) && _frames == (System.Text.RegularExpressions.Regex.Match(name, "_freezeat([0-9]+)") is { Success: true } freezeAt ? int.Parse(freezeAt.Groups[1].Value) : 2))
            {
                _loop.Session.Player.Inventory.Lend(Game.Data.Equipment.IceBeam);
                foreach (Engine.Actors.Enemy frozen in Everything(_loop).OfType<Engine.Actors.Enemy>())
                    frozen.BeginStatus(Engine.Actors.Enemy.Frozen, 400);
            }

            // A row "_shipsave" has a save in its slot from frame 1, as a game that reaches the ending has, and prints that
            // save's place and whether it is completed, with the mode, every hundred frames (#4619).
            if (name.Contains("_shipsave", StringComparison.Ordinal))
            {
                Engine.Core.GameSession saving = _loop.Session;
                if (_frames == 1)
                    saving.Saves.Write(saving.Slot, Engine.Core.SaveData.Capture(saving, "res://game/rooms/tourian/mother_brain_save.tscn", "AtSaveStation"));
                if (_frames % 100 == 0 && saving.Saves.Has(saving.Slot))
                {
                    Engine.Core.SaveData kept = saving.Saves.Read(saving.Slot);
                    GD.Print($"[shipsave] f{_frames} mode {saving.Mode.GetType().Name} save {kept.Room} at {kept.EntryPoint} completed {kept.Facts.Contains(Game.Data.StoryEvents.GameCompleted)}");
                }
            }

            // A row "_glitch<n>" switches the debug page's glitch beam n on (0 VAR BEAM, 1 CHAINSAW, 2 SPACETIME BEAM,
            // 3 MURDER BEAM), with the charge beam, on frame 1 (#4621, #4622, #4623).
            if (_frames == 1 && System.Text.RegularExpressions.Regex.Match(name, "_glitch([0-3])") is { Success: true } glitch)
            {
                Engine.Actors.Inventory carried = _loop.Session.Player.Inventory;
                Game.Assists.GlitchBeams.Switch(carried, Game.Assists.GlitchBeams.All[int.Parse(glitch.Groups[1].Value)].Beams, true);
                carried.Grant(Game.Data.Equipment.ChargeBeam);
            }

            // A row "_wallsup" raises the giant Metroid room's walls that hold Samus in while it drains her (#4616).
            if (name.Contains("_wallsup", StringComparison.Ordinal) && _frames == 1)
                Everything(_loop).OfType<Engine.World.Room>().First().Terrain.ApplyPatch("walls_up");

            // A row "_shellopen" opens the room's item shells on frame 2, showing the items they hold (#4607).
            if (name.Contains("_shellopen", StringComparison.Ordinal) && _frames == 2)
            {
                foreach (Engine.World.Objects.Barrier shell in Everything(_loop).OfType<Engine.World.Objects.Barrier>().Where(barrier => barrier.Name.ToString().StartsWith("ItemShell", StringComparison.Ordinal)))
                    shell.Open();
            }

            // A row "_whscrolled" has the Watering Hole's bottom screen opened to its top, as its scroll in the shaft above does.
            if (name.Contains("_whscrolled", StringComparison.Ordinal) && _frames == 2)
                _loop.Session.ScrollCells.Write(0, 2, ScreenScroll.OpenAlignedToTop);

            // A row "_laypb<n>" lays a Power Bomb where she stands on frame n.
            if (System.Text.RegularExpressions.Regex.Match(name, "_laypb([0-9]+)") is { Success: true } layPb && _frames == int.Parse(layPb.Groups[1].Value))
            {
                Game.Samus layer = Everything(_loop).OfType<Game.Samus>().First();
                _ = Glitches.Captures.LayPowerBomb(layer, layer.Position);
            }

            // A row "tubebreak" lays a Power Bomb where she stands on frame 4, and prints each change of her state.
            if (name.StartsWith("tubebreak", StringComparison.Ordinal))
            {
                Game.Samus breaker = Everything(_loop).OfType<Game.Samus>().First();
                if (_frames == 4)
                    _ = Glitches.Captures.LayPowerBomb(breaker, breaker.Position);
                string state = breaker.State is Engine.Actors.HeldState tubeHeld ? $"Held({tubeHeld.Was.GetType().Name})" : breaker.State.GetType().Name;
                if (state != _tubeBreakState)
                    GD.Print($"[tubebreak] f{_frames} {state}");
                _tubeBreakState = state;
            }

            if (name.StartsWith("grapple", StringComparison.Ordinal) && _frames == 4)
            {
                Game.Samus grappler = Everything(_loop).OfType<Game.Samus>().First();
                grappler.Inventory.Grant(Game.Data.Equipment.GrappleBeam);
                grappler.Inventory.Switch(Game.Data.Equipment.GrappleBeam, true);
                grappler.Select(Game.Data.Equipment.GrappleBeam);
            }

            if (name.StartsWith("grapple", StringComparison.Ordinal) && _frames == 12)
            {
                Game.Samus grappler = Everything(_loop).OfType<Game.Samus>().First();
                grappler.Grapple!.Fire(grappler);
            }

            if (name.StartsWith("grapple", StringComparison.Ordinal) && _frames % 3 == 0)
            {
                Game.Samus grappler = Everything(_loop).OfType<Game.Samus>().First();
                GD.Print($"[grapple] f{_frames} selected {grappler.Selected} line {grappler.Grapple?.ShownLine} children {grappler.Grapple?.GetChildCount()}");
            }

            // A row "_crocoskel" starts Crocomire's skeleton drifting back behind its wall, as after the bridge gives way.
            if (name.Contains("_crocoskel", StringComparison.Ordinal) && _frames == 2 && Everything(_loop).OfType<Game.Enemies.Crocomire>().FirstOrDefault() is { } croc)
            {
                const System.Reflection.BindingFlags Hidden = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
                System.Reflection.FieldInfo dying = typeof(Game.Enemies.Crocomire).GetField("_dying", Hidden)!;
                dying.SetValue(croc, Enum.Parse(dying.FieldType, "FlowingDownRiver"));
                croc.Position = Engine.Shared.PixelPosition.FromWhole(481, 220);
                typeof(Game.Enemies.Crocomire).GetMethod("ReleaseSamusInView", Hidden)!.Invoke(croc, null);
            }
            if (name.Contains("_crocoskel", StringComparison.Ordinal) && _frames == 30 && Everything(_loop).OfType<Game.Samus>().FirstOrDefault() is { } walker)
                walker.Position = Engine.Shared.PixelPosition.FromWhole(600, walker.Position.Y.Whole);

            if (name.Contains("_crocoskel", StringComparison.Ordinal) && _frames % 10 == 0 && Everything(_loop).OfType<Game.Enemies.Crocomire>().FirstOrDefault() is { } skel && skel.GetParent() is Engine.World.Room skelRoom)
            {
                var session = skelRoom.Session;
                Vector2I corner = session.Shown.CornerOf(session.Camera);
                GD.Print($"[croc] f{_frames} dying {typeof(Game.Enemies.Crocomire).GetField("_dying", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.GetValue(skel)} at {skel.Position.X.Whole},{skel.Position.Y.Whole} samus {skelRoom.Player.Position.X.Whole} corner {corner.X} displayleft {corner.X - session.Shown.Margin.X} size {session.Shown.Size.X}");
            }

            // The Charge Beam's pocket (#4199): once fallen in, Samus is set beside the statue.
            if (name.StartsWith("t4199_pocket", StringComparison.Ordinal) && _frames is 60 or 120 && Everything(_loop).OfType<Game.Samus>().FirstOrDefault() is { } inPocket)
                inPocket.Position = Engine.Shared.PixelPosition.FromWhole(_frames == 60 ? 700 : name.Contains("_passage", StringComparison.Ordinal) ? 264 : 616, _frames == 120 && name.Contains("_passage", StringComparison.Ordinal) ? 1930 : 1900);
            // A row "_where" prints where Samus stands and where the display stands every ten updates.
            if (name.Contains("_where", StringComparison.Ordinal) && _frames % 10 == 0 && Everything(_loop).OfType<Game.Samus>().FirstOrDefault() is { } where && where.GetParent() is Engine.World.Room whereRoom)
            {
                Vector2I corner = whereRoom.Session.Shown.CornerOf(whereRoom.Session.Camera);
                GD.Print($"[where] f{_frames} samus {where.Position.X.Whole},{where.Position.Y.Whole} display {corner.X - whereRoom.Session.Shown.Margin.X},{corner.Y - whereRoom.Session.Shown.Margin.Y} size {whereRoom.Session.Shown.Size}");
            }

            if (name.StartsWith("kraid_", StringComparison.Ordinal) && Everything(_loop).OfType<Game.Enemies.Kraid>().FirstOrDefault() is { } kraid)
            {
                const System.Reflection.BindingFlags Hidden = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
                if (name.Contains("red", StringComparison.Ordinal) && _frames == 300)
                    kraid.Health.Take(850);
                // An eighth of its health gone, as the 100% movie's missiles do not take before it dies: it rises to its full height (#4390).
                if (name.Contains("_eighth", StringComparison.Ordinal) && _frames == 800)
                    kraid.Health.Take(130);
                // #4502: killed once grown; then its nails are counted.
                if (name.Contains("_kill", StringComparison.Ordinal) && _frames == 1150)
                    kraid.Health.Take(kraid.Health.Current - 1);
                if (name.Contains("_kill", StringComparison.Ordinal) && _frames > 1150 && !kraid.IsFinished && kraid.FindChildren("Mouth", owned: false).OfType<Engine.Collision.Collider>().FirstOrDefault() is { } mouth)
                    kraid.TakeHit(new Engine.Shared.Hit(100, Engine.Shared.HitSide.Player, new Engine.Shared.HitKind(Game.Data.HitKinds.Missile)), mouth);
                if (name.Contains("_naillog", StringComparison.Ordinal) && _frames >= 880 && _frames % 20 == 0)
                    GD.Print($"[nails] f{_frames} finished {kraid.IsFinished} nails {string.Join(" ", Everything(_loop).OfType<Game.Enemies.KraidNail>().Select(nail => nail.Name + "@" + nail.Position.X.Whole + "," + nail.Position.Y.Whole + (nail.IsDead ? "(dead)" : "")))} remains {Everything(_loop).OfType<Engine.Actors.Remains>().Count()}");
                if (name.Contains("eyeglow", StringComparison.Ordinal) && _frames == 430)
                {
                    System.Reflection.FieldInfo fight = typeof(Game.Enemies.Kraid).GetField("_fight", Hidden)!;
                    fight.SetValue(kraid, Enum.Parse(fight.FieldType, "BeginEyeGlow"));
                }
                if (name.Contains("hurt", StringComparison.Ordinal) && _frames == Rooms[_index].Frames - 3)
                {
                    typeof(Game.Enemies.Kraid).GetField("_flashStep", Hidden)!.SetValue(kraid, 0);
                    typeof(Game.Enemies.Kraid).GetField("_flashLeft", Hidden)!.SetValue(kraid, 1);
                }
                if (_frames % 4 == 0 && _frames >= 420)
                    GD.Print($"[kraid] f{_frames} eyes {string.Join(" ", kraid.EyesShown.Select(eye => eye.Now.ToHtml(false)))}");
            }

            if ((name.Contains("spit_", StringComparison.Ordinal) || name.StartsWith("bomb_", StringComparison.Ordinal)) && _frames % 3 == 0)
            {
                foreach (Engine.Actors.Projectile spat in Everything(_loop).OfType<Engine.Actors.Projectile>())
                    GD.Print($"[spit] f{_frames} {spat.Name} at {spat.Position} picture {spat.GetChildren().OfType<Engine.Actors.Components.ActorVisual>().FirstOrDefault()?.Picture}");
            }

            if ((name.StartsWith("spark", StringComparison.Ordinal) || name.StartsWith("crystal_", StringComparison.Ordinal) || name.StartsWith("bomb_", StringComparison.Ordinal)) && _frames == 4)
                Game.Assists.TesterAssists.GrantEquipment(_loop.Session);
            if (name.StartsWith("spark", StringComparison.Ordinal) && _frames == 10)
                Everything(_loop).OfType<Game.Samus>().First().ChangeState(new Game.ShinesparkState(lifted: false));
            if (name.StartsWith("crystal_", StringComparison.Ordinal) && _frames == 10)
                Everything(_loop).OfType<Game.Samus>().First().ChangeState(new Game.CrystalFlashState());

            if (name.StartsWith("sparklog", StringComparison.Ordinal) && _frames >= 26 && _frames % 4 == 0)
            {
                foreach (Node2D thing in Everything(_loop).OfType<Node2D>().Where(n => n is Engine.Actors.Effect or Engine.Actors.Projectile or Engine.Actors.Remains))
                    GD.Print($"[spark] f{_frames} {thing.GetType().Name} {thing.Name} picture {thing.GetChildren().OfType<Engine.Actors.Components.ActorVisual>().FirstOrDefault()?.Picture} blast {Game.Effects.BlastInDepth.IsBlast(thing.GetChildren().OfType<Engine.Actors.Components.ActorVisual>().FirstOrDefault()?.Picture ?? "-", _loop.Session.Content)}");
            }

            if (name.StartsWith("crystal_", StringComparison.Ordinal) && _frames % 10 == 0)
            {
                Game.Samus flashing = Everything(_loop).OfType<Game.Samus>().First();
                GD.Print($"[crystal] f{_frames} shade {flashing.BodyGlowShade} shines {flashing.BodyShines} tint {(flashing.BodyGlowShade is { } sh ? flashing.Colours.Tint(sh)?.ToHtml(false) : "-")} light {flashing.GetChildren(true).OfType<Game.BodyGlow>().First().GetChildren().OfType<PointLight2D>().First().Enabled} at {flashing.GetChildren(true).OfType<Game.BodyGlow>().First().GetChildren().OfType<PointLight2D>().First().GlobalPosition} samus {flashing.GlobalPosition} energy {flashing.GetChildren(true).OfType<Game.BodyGlow>().First().GetChildren().OfType<PointLight2D>().First().Energy} scale {flashing.GetChildren(true).OfType<Game.BodyGlow>().First().GetChildren().OfType<PointLight2D>().First().TextureScale}");
            }

            if (name.StartsWith("rollright", StringComparison.Ordinal) && _frames >= 30 && _frames <= 130 && _frames % 2 == 0)
            {
                Game.Samus roller = Everything(_loop).OfType<Game.Samus>().First();
                GD.Print($"[roll] {name} f{_frames} at {roller.Position.X.Whole},{roller.Position.Y.Whole} body {roller.BodyRect}");
            }

            // #4504: the ball put inside Warehouse Zeela's tunnel under the front tiles, before her bomb is laid.
            if (name.Contains("_putin", StringComparison.Ordinal) && _frames == 48 && Everything(_loop).OfType<Game.Samus>().FirstOrDefault() is { } rolled)
                rolled.Position = Engine.Shared.PixelPosition.FromWhole(168, 409);

            // #4504's before: her bombs at the depth they had, among what is launched.
            if (name.Contains("_olddepth", StringComparison.Ordinal))
                foreach (Game.Bomb laid in Everything(_loop).OfType<Game.Bomb>())
                    laid.ZIndex = Engine.World.RoomDepth.Launched;

            // #4501: the picture her spin shows on each update.
            if (name.Contains("_spinlog", StringComparison.Ordinal) && _frames >= 60)
            {
                Game.Samus spinner = Everything(_loop).OfType<Game.Samus>().First();
                string shown = Everything(_loop).OfType<Game.SamusVisual>().First().GetNode<Engine.Actors.Components.ActorVisual>("Picture").Picture;
                GD.Print($"[spinlog] f{_frames} state {spinner.State.GetType().Name} wholly {spinner.IsWhollyInLiquid} picture {System.IO.Path.GetFileName(shown)}");
            }

            // #4505: where the display stands against the room's drawn area, and where the liquid is drawn.
            if (name.Contains("_lavalog", StringComparison.Ordinal) && _frames % 10 == 0 && Everything(_loop).OfType<Game.Samus>().FirstOrDefault() is { } lavaSamus && lavaSamus.GetParent() is Engine.World.Room lavaRoom)
                GD.Print($"[lava] f{_frames} samus {lavaSamus.Position.X.Whole},{lavaSamus.Position.Y.Whole} camera {lavaRoom.Session.Camera.Left},{lavaRoom.Session.Camera.Top} display {lavaRoom.Session.Shown.RectOf(lavaRoom.Session.Camera)} drawn {lavaRoom.DrawnArea} liquid view {typeof(Engine.World.Liquid).GetField("_view", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.GetValue(lavaRoom.Liquid)}");

            // #4503: knocked back from the right; the input holds the jump and left from then on, a damage boost.
            if (name.StartsWith("boost_", StringComparison.Ordinal) && _frames == 10)
                Everything(_loop).OfType<Game.Samus>().First().KnockBack(Facing.Right);
            if (name.StartsWith("boost_", StringComparison.Ordinal) && _frames >= 10 && _frames % 2 == 0)
            {
                Game.Samus booster = Everything(_loop).OfType<Game.Samus>().First();
                string shown = Everything(_loop).OfType<Game.SamusVisual>().First().GetNode<Engine.Actors.Components.ActorVisual>("Picture").Picture;
                GD.Print($"[boost] f{_frames} state {booster.State.GetType().Name} facing {booster.Facing} x {booster.Position.X.Whole} picture {System.IO.Path.GetFileName(shown)}");
            }

            if (name.StartsWith("spin", StringComparison.Ordinal) && _frames % 4 == 0)
            {
                Game.Samus spinner = Everything(_loop).OfType<Game.Samus>().First();
                GD.Print($"[spin] f{_frames} state {spinner.State.GetType().Name} inControl {spinner.State.InControl} screw {spinner.Inventory.IsOn(Game.Data.Equipment.ScrewAttack)} at {spinner.Position.X.Whole},{spinner.Position.Y.Whole}");
            }

            if ((name.StartsWith("bomb_power", StringComparison.Ordinal) || name.StartsWith("bomb_far", StringComparison.Ordinal)) && _frames == 6)
                Everything(_loop).OfType<Game.Samus>().First().Select(Game.Data.Amounts.PowerBombs);
            // A row "_lightlist" prints every light shown, where it stands and what holds it, at frame 30.
            if (name.Contains("_lightlist", StringComparison.Ordinal) && _frames == 30)
            {
                foreach (Light2D shown in Everything(_loop).OfType<Light2D>())
                {
                    if (shown.IsVisibleInTree() && shown.Enabled)
                        GD.Print($"[light] {shown.GetPath()} at {shown.GlobalPosition} colour {shown.Color} energy {shown.Energy}");
                }
            }

            // A row "_off-<node>-<node>" hides those of the room's nodes, by name, as it plays.
            if (System.Text.RegularExpressions.Regex.Match(name, "_off((?:-[A-Za-z]+)+)") is { Success: true } offs)
            {
                foreach (Node node in Everything(_loop))
                {
                    if (node is CanvasItem item && offs.Groups[1].Value.Split('-').Contains(node.Name.ToString()))
                        (item.Visible, item.ProcessMode) = (false, ProcessModeEnum.Disabled);
                }
            }

            // A row "_hide-<layer>-<layer>" hides those of the terrain's own layers, by name, as it plays.
            if (System.Text.RegularExpressions.Regex.Match(name, "_hide((?:-[A-Za-z]+)+)") is { Success: true } hides)
            {
                foreach (Engine.World.Terrain hiding in Everything(_loop).OfType<Engine.World.Terrain>())
                {
                    foreach (Node layer in hiding.GetChildren(true))
                    {
                        if (layer is CanvasItem item && hides.Groups[1].Value.Split('-').Contains(layer.Name.ToString()))
                            item.Visible = false;
                    }
                }
            }

            // A row "_beams-ice-wave" has those of her beams on and no other, "_beams-none" the Power Beam alone.
            if (System.Text.RegularExpressions.Regex.Match(name, "_beams((?:-[a-z]+)+)") is { Success: true } worn && _frames == 6)
            {
                string[] on = worn.Groups[1].Value.Split('-');
                foreach ((string called, string beam) in new[] { ("ice", Game.Data.Equipment.IceBeam), ("wave", Game.Data.Equipment.WaveBeam), ("spazer", Game.Data.Equipment.Spazer), ("plasma", Game.Data.Equipment.PlasmaBeam) })
                    _loop.Session.Player.Inventory.Switch(beam, on.Contains(called));
            }

            // A row "_lights-ice" puts out that beam's special attack.
            if (System.Text.RegularExpressions.Regex.Match(name, "_lights-([a-z]+)") is { Success: true } lightsOf && _frames == 40)
                Everything(_loop).OfType<Game.Samus>().First().PutOutSpecialAttack(lightsOf.Groups[1].Value switch { "ice" => Game.Data.Equipment.IceBeam, "wave" => Game.Data.Equipment.WaveBeam, "spazer" => Game.Data.Equipment.Spazer, string other => throw new ArgumentException($"No special attack is called {other}.") });

            if (name.StartsWith("blast_missile", StringComparison.Ordinal) && _frames == 6)
                Everything(_loop).OfType<Game.Samus>().First().Select(Game.Data.Amounts.Missiles);

            if (name.StartsWith("blast_super", StringComparison.Ordinal) && _frames == 6)
                Everything(_loop).OfType<Game.Samus>().First().Select(Game.Data.Amounts.SuperMissiles);

            if (name.Contains("_faintlog", StringComparison.Ordinal) && _frames == 30)
                foreach (Engine.Actors.Components.SurfaceEmission glow in Everything(_loop).OfType<Engine.Actors.Components.SurfaceEmission>().Where(glow => glow.GetParent() is Engine.World.Objects.Item))
                    GD.Print($"[faint] {glow.GetPath()} vis {glow.Visible} tree {glow.IsVisibleInTree()} z {glow.ZIndex} rel {glow.ZAsRelative} glow {((ShaderMaterial)glow.Material).GetShaderParameter("glow")} shining {((ShaderMaterial)glow.Material).GetShaderParameter("shining")} whole {((ShaderMaterial)glow.Material).GetShaderParameter("whole")} masks {((ShaderMaterial)glow.Material).GetShaderParameter("masks")} kids " + string.Join(",", glow.GetChildren(true).OfType<CanvasItem>().Select(k => $"{k.Name}:{k.Visible}:z{k.ZIndex}:{k.ZAsRelative}")) + " visual kids " + string.Join(",", glow.GetParent().GetNode("Visual").GetChildren(true).OfType<CanvasItem>().Select(k => $"{k.Name}:{k.Visible}:z{k.ZIndex}:{k.ZAsRelative}")));

            if (name.Contains("_redlog", StringComparison.Ordinal) && _frames % 5 == 0)
                GD.Print($"[red] f{_frames} left {_loop.Session.Light.Left:0.000} shining {_loop.Session.Light.Shining.R:0.00} " + string.Join(" | ", Everything(_loop).OfType<Engine.World.BackdropRedGlow>().Select(g => $"{g.GetPath()} vis {g.IsVisibleInTree()} mod {g.SelfModulate.R:0.00} swaps {((ShaderMaterial)g.Material).GetShaderParameter("swap_count")} from {string.Join(",", ((Vector3[])((ShaderMaterial)g.Material).GetShaderParameter("swap_from")).Take((int)((ShaderMaterial)g.Material).GetShaderParameter("swap_count")).Select(v => $"{v.X*255:0}/{v.Y*255:0}/{v.Z*255:0}"))} to {string.Join(",", ((Vector3[])((ShaderMaterial)g.Material).GetShaderParameter("swap_to")).Take((int)((ShaderMaterial)g.Material).GetShaderParameter("swap_count")).Select(v => $"{v.X*255:0}/{v.Y*255:0}/{v.Z*255:0}"))}")));

            if (name.Contains("_lightlog", StringComparison.Ordinal) && (_frames == 60 || _frames == 12))
                foreach (PointLight2D lamp in Everything(_loop).OfType<PointLight2D>().Where(lamp => lamp.Enabled && lamp.IsVisibleInTree()))
                    GD.Print($"[light] {lamp.GetPath()} at {lamp.GetGlobalTransformWithCanvas().Origin} offset {lamp.Offset} colour {lamp.Color} energy {lamp.Energy:0.00} scale {lamp.TextureScale:0.00}");

            // A row "_spitleft" has Ridley launch a fireball at (60, 120) heading left at four pixels an update, on its twentieth update (#4648).
            if (name.Contains("_spitleft", StringComparison.Ordinal) && _frames == 20)
                typeof(Engine.Actors.Enemy).GetMethod("Fire", BindingFlags.NonPublic | BindingFlags.Instance)!.Invoke(Everything(_loop).OfType<Game.Enemies.Ridley>().First(),
                    ["fireball", Engine.Shared.PixelPosition.FromWhole(60, 120), new Engine.Shared.PixelVelocity(Pixels.FromWhole(-4), Pixels.FromWhole(0)), false]);

            if (name.Contains("_fireballlog", StringComparison.Ordinal) && Everything(_loop).OfType<Game.Enemies.RidleyFireball>().Any())
                GD.Print($"[fireball] f{_frames} " + string.Join(" | ", Everything(_loop).OfType<Game.Enemies.RidleyFireball>().Select(f => $"{f.Position} ended {f.HasEnded}")));

            if (name.Contains("_cannonlog", StringComparison.Ordinal))
                GD.Print($"[cannon] f{_frames} samus {Everything(_loop).OfType<Game.Samus>().First().Position} " + string.Join(" | ", Everything(_loop).OfType<Game.Enemies.DraygonCannon>().Select(c => $"{c.Name} hp {c.Health.Current} {c.Playing} broken {c.IsBroken}"))
                    + " shots " + string.Join(",", Everything(_loop).OfType<Engine.Actors.Projectile>().Select(p => $"{p.GetType().Name}@{p.Position}")));

            if (name.Contains("_camlog", StringComparison.Ordinal))
                GD.Print($"[cam] f{_frames} terrain canvas {Everything(_loop).OfType<Engine.World.Terrain>().First().GetGlobalTransformWithCanvas()}");

            if (name.Contains("_shakelog", StringComparison.Ordinal))
            {
                Engine.World.Terrain shaken = Everything(_loop).OfType<Engine.World.Terrain>().First();
                GD.Print($"[shake] f{_frames} tiles {shaken.Position} thrown {shaken.Thrown} " + string.Join(" ", Everything(_loop).OfType<Engine.World.ISetInRock>().Select(set => $"{((Node)set).Name} {((Node2D)set).Position}")));
            }

            if (name.StartsWith("faceblock", StringComparison.Ordinal) && _frames == 2)
                Everything(_loop).OfType<Game.Samus>().First().Inventory.Grant(Game.Data.Equipment.MorphBall);

            if (name.Contains("solidmask", StringComparison.Ordinal) && _frames == 5)
            {
                Engine.World.Terrain terrain = Everything(_loop).OfType<Engine.World.Terrain>().First();
                bool[] solid = terrain.SolidPixels();
                var mask = Image.CreateEmpty(terrain.WidthInPixels, terrain.HeightInPixels, false, Image.Format.L8);
                for (int y = 0; y < terrain.HeightInPixels; y++)
                    for (int x = 0; x < terrain.WidthInPixels; x++)
                        mask.SetPixel(x, y, solid[y * terrain.WidthInPixels + x] ? Colors.White : Colors.Black);
                mask.SavePng(Path.Combine(Out, name + "_mask.png"));
                var lines = new List<string>();
                foreach (Engine.World.TerrainShadows shadows in Everything(_loop).OfType<Engine.World.TerrainShadows>())
                    foreach (LightOccluder2D occluder in shadows.GetChildren().OfType<LightOccluder2D>())
                        lines.Add($"{occluder.Occluder.CullMode} {shadows.Transform.Origin} " + string.Join(";", occluder.Occluder.Polygon.Select(v => $"{v.X},{v.Y}")));
                File.WriteAllLines(Path.Combine(Out, name + "_occluders.txt"), lines);
            }

            if (name.Contains("steamlog", StringComparison.Ordinal))
            {
                foreach (Game.Effects.SteamJet steam in Everything(_loop).OfType<Game.Effects.SteamJet>())
                {
                    var jet = steam.GetChildren().OfType<CpuParticles2D>().First();
                    var seen = steam.GetParent().GetChildren().OfType<Engine.Actors.Components.ActorVisual>().First();
                    if (jet.Emitting)
                        GD.Print($"[steam] f{_frames} upd {_loop.Session.Clock.Updates} {steam.GetParent().Name} picture {seen.Picture} screen {jet.GetGlobalTransformWithCanvas().Origin} dir {jet.Direction}");
                }
            }

            if (name.StartsWith("walk_left_log", StringComparison.Ordinal))
            {
                var light = _loop.Session.Light;
                string doors = string.Join(" | ", Everything(_loop).OfType<Engine.Actors.Components.SurfaceEmission>().Select(g =>
                {
                    var seen = g.GetParent().GetChildren().OfType<Engine.Actors.Components.ActorVisual>().First();
                    return $"{g.GetParent().Name} vis {g.Visible} mod {g.SelfModulate.R:0.00} dark {(g.GetParent() as Engine.Actors.Components.IDarkened)?.IsDark} pic {System.IO.Path.GetFileName(seen.Picture)} seen {seen.IsVisibleInTree()} vmod {seen.Modulate.R:0.00} canvas {seen.GetGlobalTransformWithCanvas().Origin}";
                }));
                GD.Print($"[door] f{_frames} mode {_loop.Session.Mode.GetType().Name} shining {light.Shining.R:0.00} :: {doors}");
            }

            if (name.StartsWith("face_", StringComparison.Ordinal) && _frames % 8 == 0)
            {
                foreach (PointLight2D lamp in Everything(_loop).OfType<PointLight2D>().Where(l => l.Name == "GlowLight"))
                    GD.Print($"[face] {name} f{_frames} {lamp.GetParent().Name} on {lamp.Enabled} e{lamp.Energy:0.00} colour {lamp.Color} tex {lamp.Texture?.GetSize()} at {lamp.GlobalPosition} visible {lamp.IsVisibleInTree()} mask {lamp.RangeItemCullMask}");
            }

            if (name.StartsWith("doorcap", StringComparison.Ordinal))
            {
                foreach (Engine.Actors.Components.SurfaceEmission glow in Everything(_loop).OfType<Engine.Actors.Components.SurfaceEmission>().Where(g => g.GetParent().Name.ToString().Contains("Cap", StringComparison.Ordinal)))
                {
                    var light = glow.GetChildren().OfType<PointLight2D>().First();
                    var seen = glow.GetParent().GetChildren().OfType<Engine.Actors.Components.ActorVisual>().First();
                    GD.Print($"[cap] {name} f{_frames} {glow.GetParent().Name} dark {(glow.GetParent() as Engine.Actors.Components.IDarkened)?.IsDark} pic {System.IO.Path.GetFileName(seen.Picture)} glow {glow.Visible} light {light.Enabled} at {light.Position} offset {light.Offset} map {seen.ShownEmission is not null} mirrored {seen.ShownMirrored} capAt {glow.GetParent<Node2D>().Position} visualPos {seen.Position} middle {seen.ShownMiddle} covers {(glow.GetParent().GetChildren().OfType<Engine.Actors.Components.BlocksLight>().FirstOrDefault() is { } b ? b.Covers.ToString() : "none")}");
                }
            }

            if (name.StartsWith("blastlog", StringComparison.Ordinal))
            {
                foreach (Engine.Actors.Components.ActorVisual seen in Everything(_loop).OfType<Engine.Actors.Components.ActorVisual>().Where(v => v.Picture.Contains("_explosion_", StringComparison.Ordinal) || v.Picture.StartsWith("effects/dud_shot/", StringComparison.Ordinal)))
                    GD.Print($"[blast] {name} f{_frames} {seen.GetParent().GetType().Name} pic {System.IO.Path.GetFileName(seen.Picture)} spriteAlpha {seen.Modulate.A:0.0}");
                foreach (Game.Effects.ShotsInDepth depth in Everything(_loop).OfType<Game.Effects.ShotsInDepth>())
                    foreach (PointLight2D lamp in depth.GetChildren().OfType<PointLight2D>().Where(l => l.Enabled))
                        GD.Print($"[blastlight] {name} f{_frames} at {lamp.GlobalPosition} colour {lamp.Color} energy {lamp.Energy} scale {lamp.TextureScale:0.00}");
            }

            if (name.StartsWith("spores", StringComparison.Ordinal))
            {
                Engine.Core.GameSession s2 = _loop.Session;
                // A spores row moves Samus: down the room four pixels an update after the tenth.
                if (_frames >= 10 && name.Contains("_move", StringComparison.Ordinal))
                    s2.Player.Position = Engine.Shared.PixelPosition.FromWhole(760, Math.Min(150 + (_frames - 10) * 6, 1500));
                foreach (Game.Effects.FallingSpores spores in Everything(_loop).OfType<Game.Effects.FallingSpores>())
                {
                    var field = typeof(Game.Effects.FallingSpores).GetField("_petals", BindingFlags.NonPublic | BindingFlags.Instance)!;
                    var petals = (System.Collections.IList)field.GetValue(spores)!;
                    Engine.Shared.PixelRect shownRect = s2.Shown.RectOf(s2.Camera);
                    int[] quarters = new int[4];
                    int inView = 0;
                    foreach (object petal in petals)
                    {
                        Vector2 at = (Vector2)petal.GetType().GetField("At")!.GetValue(petal)!;
                        if (at.X < shownRect.Left || at.X >= shownRect.Right || at.Y < shownRect.Top || at.Y >= shownRect.Bottom)
                            continue;
                        inView++;
                        quarters[Math.Clamp((int)((at.Y - shownRect.Top) / shownRect.Height * 4), 0, 3)]++;
                    }
                    if (_frames % 6 == 0)
                        GD.Print($"[spores] {name} f{_frames} view {shownRect.Left},{shownRect.Top} petals {petals.Count} inView {inView} quarters {string.Join("/", quarters)}");
                }
            }

            if (name.StartsWith("landing_map", StringComparison.Ordinal) && _frames == 20)
            {
                foreach (Engine.World.FrontAirLight air in Everything(_loop).OfType<Engine.World.FrontAirLight>())
                {
                    var look = (ShaderMaterial)air.Material;
                    Node2D roomNode = (Node2D)air.GetParent().GetParent();
                    Transform2D shownT = air.GetViewport().GetFinalTransform() * air.GetCanvasTransform() * air.GetGlobalTransform();
                    var depthImage = ((Texture2D)look.GetShaderParameter("depth")).GetImage();
                    for (int y = 560; y <= 640; y += 8)
                        GD.Print($"[depthrow] y{y} " + string.Join(" ", Enumerable.Range(0, 12).Select(c => (int)(depthImage.GetPixel(8 + c * 16, y).R * 255))));
                    GD.Print($"[map] shown_at {look.GetShaderParameter("shown_at")} scale {look.GetShaderParameter("shown_scale")} display {look.GetShaderParameter("display_size")} window {air.GetWindow().Size} viewportRect {air.GetViewport().GetVisibleRect()} final {air.GetViewport().GetFinalTransform()} canvas {air.GetCanvasTransform()} airGlobal {air.GetGlobalTransform().Origin} terrainPos {((Node2D)air.GetParent()).Position} room {roomNode.Name} roomWithCanvas {roomNode.GetGlobalTransformWithCanvas().Origin}");
                }
            }

            if (name.Contains("_gtlog", StringComparison.Ordinal) && _frames % 100 == 0)
            {
                foreach (Game.Enemies.Torizo torizo in Everything(_loop).OfType<Game.Enemies.Torizo>())
                    GD.Print($"[gt] f{_frames} torizo {torizo.Position.X.Whole},{torizo.Position.Y.Whole} visible {torizo.Visible} samus {_loop.Session.Player.Position.X.Whole},{_loop.Session.Player.Position.Y.Whole} energy {_loop.Session.Player.GetType().Name}");
            }

            // A row "_neartorizo" has Samus set beside the Torizo, at his height, on its 120th update: on the floor he fights on.
            if (name.Contains("_neartorizo", StringComparison.Ordinal) && _frames == 120)
            {
                foreach (Game.Enemies.Torizo torizo in Everything(_loop).OfType<Game.Enemies.Torizo>().Take(1))
                    _loop.Session.Player.Position = Engine.Shared.PixelPosition.FromWhole(torizo.Position.X.Whole - 70, torizo.Position.Y.Whole);
            }

            // A row "_mbbomb" has one of Mother Brain's bombs, with seven flames each way, thrown by her from where her head
            // throws them on its second update, as her second phase does: it bounces, bursts and sends its fire along the floor.
            if (name.Contains("_mbbomb", StringComparison.Ordinal) && _frames == 2)
            {
                Engine.World.Room bombRoom = Everything(_loop).OfType<Engine.World.Room>().First();
                var motherBrain = new MotherBrainValues();
                bombRoom.Content.ReadData("bosses/mother_brain.json", motherBrain.Deserialize);
                Engine.Actors.ShotType bombType = Engine.Actors.ShotType.From(
                    motherBrain.Shots?["bomb"] ?? throw new InvalidOperationException("Mother Brain's data gives her no bomb."), bombRoom.Content);
                var bomb = (Game.Enemies.MotherBrainBomb)bombType.Launch(Engine.Shared.PixelPosition.FromWhole(72, 120), new Engine.Shared.PixelVelocity(Pixels.FromNumber(0.875), Pixels.FromWhole(1)), Engine.Shared.HitSide.Enemies, Everything(_loop).OfType<Game.Enemies.MotherBrain>().First(), null);
                if (!bombRoom.Spawn(bomb))
                    throw new InvalidOperationException("The room had no place free for the bomb.");
                bomb.Flames = 7;
            }

            // A row "_mbbomb" saves a shot on each of the six updates after her bomb's fire first shows, as the burst
            // comes at no set update.
            if (name.Contains("_mbbomb", StringComparison.Ordinal))
            {
                if (_burstAt < 0 && Everything(_loop).OfType<Game.Enemies.RidleyFireball>().Any())
                    _burstAt = _frames;
                if (_burstAt >= 0 && _frames - _burstAt is >= 1 and <= 6)
                    SaveShot($"{name}_burst{_frames - _burstAt}");
            }

            // A row "_window<width>x<height>" makes the window that size at update 20, as ASPECT RATIO and RESOLUTION do in play.
            if (System.Text.RegularExpressions.Regex.Match(name, "_window([0-9]+)x([0-9]+)") is { Success: true } window && _frames == 20)
                GetWindow().Size = new Vector2I(int.Parse(window.Groups[1].Value), int.Parse(window.Groups[2].Value));

            // Probe for #4540: a row "_resize43" turns the window to 960x720 at update 20, as ASPECT RATIO 4X3 does in play.
            if (name.Contains("_resize43", StringComparison.Ordinal) && _frames == 20)
            {
                GetWindow().Size = new Vector2I(960, 720);
                GD.Print($"[t4540] f{_frames} window {GetWindow().Size} content {GetWindow().ContentScaleSize}");
            }
            if (name.Contains("_resize43", StringComparison.Ordinal) && _frames is 21 or 40)
                GD.Print($"[t4540] f{_frames} window {GetWindow().Size} content {GetWindow().ContentScaleSize} mode {GetWindow().ContentScaleMode} aspect {GetWindow().ContentScaleAspect}");

            // A row "_phantoondies" kills Phantoon once his eye first tracks Samus, as a fatal shot does, and saves a shot
            // every 8 updates of his death's first part from then.
            if (name.Contains("_phantoondies", StringComparison.Ordinal) && Everything(_loop).OfType<Game.Enemies.Phantoon>().FirstOrDefault() is { } phantoon)
            {
                const System.Reflection.BindingFlags Hidden = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
                string phase = typeof(Game.Enemies.Phantoon).GetField("_phase", Hidden)!.GetValue(phantoon)!.ToString()!;
                if (_burstAt < 0 && phase == "EyeTracks")
                {
                    phantoon.Health.Take(phantoon.Health.Current);
                    typeof(Game.Enemies.Phantoon).GetMethod("DiesAtOnce", Hidden)!.Invoke(phantoon, [null]);
                    _burstAt = _frames;
                }
                if (_burstAt >= 0 && (_frames - _burstAt) % 8 == 4 && _frames - _burstAt < 200)
                {
                    GD.Print($"[phantoon] f{_frames} dying+{_frames - _burstAt} phase {phase}");
                    SaveShot($"{name}_dying{_frames - _burstAt:000}");
                }
            }

            // A row "_wakebomb" has the Bomb Torizo's hand taken away on its second update, as taking its item does: he wakes.
            if (name.Contains("_wakebomb", StringComparison.Ordinal) && _frames == 2)
            {
                foreach (Game.Enemies.BombTorizoHand hand in Everything(_loop).OfType<Game.Enemies.BombTorizoHand>().ToList())
                    ((Engine.World.Room)hand.GetParent()).Remove(hand);
            }

            // Every hot liquid's lamp marked where it stands, while it is on: a magenta square over it.
            foreach (PointLight2D lamp in Everything(_loop).OfType<Game.Effects.BoilingLiquid>().Where(_ => name.Contains("_lamps", StringComparison.Ordinal)).SelectMany(b => b.GetChildren().OfType<PointLight2D>()))
            {
                if (lamp.GetNodeOrNull<ColorRect>("Marker") is not { } marker)
                {
                    marker = new ColorRect { Name = "Marker", Size = new Vector2(4, 4), Position = new Vector2(-2, -2), Color = new Color(1, 0, 1), ZIndex = 4000, ZAsRelative = false, LightMask = 0 };
                    lamp.AddChild(marker);
                }

                marker.Visible = lamp.Enabled;
            }

            // A row "_opendoors" has every door cap of the room opened on its first update, nothing fired.
            if (name.Contains("_opendoors", StringComparison.Ordinal) && _frames == 1)
            {
                foreach (Engine.World.Objects.Barrier cap in Everything(_loop).OfType<Engine.World.Objects.Barrier>())
                    cap.Open();
            }

            // A row "_mblate" starts Mother Brain's seeming death, then ends her second health as that part begins.
            if (name.Contains("_mblate", StringComparison.Ordinal))
            {
                var mb = Everything(_loop).OfType<Game.Enemies.MotherBrain>().First();
                var flags = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public;
                if (_frames == 2)
                {
                    foreach (var glass in Everything(_loop).OfType<Game.Enemies.MotherBrainGlass>().ToList())
                        glass.GetType().GetMethod("Vanish", flags)!.Invoke(glass, null);
                    // As the game does once her glass is gone: her turrets and Rinkas stop too (#4712, #4713).
                    typeof(Game.Enemies.MotherBrain).GetMethod("SeemToDie", flags)!.Invoke(mb, null);
                }
                string stage = typeof(Game.Enemies.MotherBrain).GetProperty("CurrentStage", flags)!.GetValue(mb)!.ToString()!;
                if (stage == "SecondPhase")
                    typeof(Game.Enemies.MotherBrain).GetProperty("HeadHealth", flags)!.SetValue(mb, 0);
                if (_frames % 30 == 0)
                    GD.Print($"[mblate] f{_frames} stage {stage} late {typeof(Game.Enemies.MotherBrain).GetProperty("LateStage", flags)?.GetValue(mb)} rainbow {typeof(Game.Enemies.MotherBrain).GetProperty("RainbowStage", flags)?.GetValue(mb)} energy {_loop.Session.Player.Inventory.Amount(Game.Data.Amounts.Energy)}");
            }

            // A row "_mbfake" starts, on its second update, Mother Brain's seeming death, and logs her stage each update.
            if (name.Contains("_mbfake", StringComparison.Ordinal))
            {
                var mb = Everything(_loop).OfType<Game.Enemies.MotherBrain>().First();
                var flags = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public;
                if (_frames == 2)
                {
                    foreach (var glass in Everything(_loop).OfType<Game.Enemies.MotherBrainGlass>().ToList())
                        glass.GetType().GetMethod("Vanish", flags)!.Invoke(glass, null);
                    // As the game does once her glass is gone: her turrets and Rinkas stop too (#4712, #4713).
                    typeof(Game.Enemies.MotherBrain).GetMethod("SeemToDie", flags)!.Invoke(mb, null);
                }
                GD.Print($"[mbfake] f{_frames} stage {typeof(Game.Enemies.MotherBrain).GetProperty("CurrentStage", flags)!.GetValue(mb)} descent {typeof(Game.Enemies.MotherBrain).GetField("_descent", flags)!.GetValue(mb)} ascent {typeof(Game.Enemies.MotherBrain).GetField("_ascent", flags)!.GetValue(mb)}");
            }

            // A row "_storeshine" stores a shine in Samus on its second update.
            if (name.Contains("_storeshine", StringComparison.Ordinal) && _frames == 2)
                ((Game.Samus)_loop.Session.Player).StoreShine();

            // A row "_mbflash" starts, on its second update, the escape's red flashes Mother Brain's death starts in her room.
            if (name.Contains("_mbflash", StringComparison.Ordinal) && _frames == 2)
            {
                foreach (Engine.World.ColourEffect flash in Everything(_loop).OfType<Engine.World.ColourEffect>().Where(effect => effect.Name.ToString().Contains("RedFlashing", StringComparison.Ordinal)))
                    flash.Triggered("start");
            }

            // A row "_noflames" hides every swooper's flames each update, so what of its body glows shows alone.
            if (name.Contains("_noflames", StringComparison.Ordinal))
            {
                foreach (Game.Enemies.SwooperFlames flames in Everything(_loop).OfType<Game.Enemies.SwooperFlames>())
                    flames.Visible = false;
            }

            // A row "_hyper" gives Samus the hyper beam on its second update.
            if (name.Contains("_hyper", StringComparison.Ordinal) && _frames == 2)
                Game.DrainedState.GiveHyperBeam(_loop.Session.Player);

            // A row "_breakcannons" breaks every Draygon cannon on its second update.
            if (name.Contains("_breakcannons", StringComparison.Ordinal) && _frames == 2)
            {
                foreach (Game.Enemies.DraygonCannon cannon in Everything(_loop).OfType<Game.Enemies.DraygonCannon>())
                    typeof(Game.Enemies.DraygonCannon).GetMethod("Break", BindingFlags.NonPublic | BindingFlags.Instance)!.Invoke(cannon, null);
            }

            // A row "_xray" gives Samus the X-ray scope and puts her in it on its tenth update.
            if (name.Contains("_xray", StringComparison.Ordinal) && _frames == 10)
            {
                Game.Samus looking = Everything(_loop).OfType<Game.Samus>().First();
                looking.Inventory.Grant(Game.Data.Equipment.XrayScope);
                looking.ChangeState(new Game.XrayState());
            }

            // A row "_perf" prints how long its last thirty frames took, on average, as its shot is taken.
            if (name.Contains("_perf", StringComparison.Ordinal))
            {
                ulong now = Time.GetTicksUsec();
                if (_frames <= 6 || name.Contains("_perfall", StringComparison.Ordinal))
                    GD.Print($"[perf] {name} frame {_frames} {(now - _perfLast) / 1000.0:0.0} ms");
                _perfLast = now;
                if (_frames > 0 && _frames % 30 == 0)
                {
                    GD.Print($"[perf] {name} f{_frames} {(now - _perfFrom) / 30000.0:0.00} ms a frame");
                    var on = Everything(_loop).OfType<PointLight2D>().Where(l => l.Enabled && l.IsVisibleInTree()).ToList();
                    GD.Print($"[perf] lights {on.Count} shadowed {on.Count(l => l.ShadowEnabled)} by {string.Join(" ", on.Where(l => l.ShadowEnabled).GroupBy(l => l.GetParent().GetType().Name).Select(g => g.Key + "=" + g.Count()))} occluders {Everything(_loop).OfType<LightOccluder2D>().Count(o => o.IsVisibleInTree())} by {string.Join(" ", Everything(_loop).OfType<LightOccluder2D>().Where(o => o.IsVisibleInTree()).GroupBy(o => o.GetParent().GetType().Name + "/" + o.GetParent().Name).OrderByDescending(g => g.Count()).Take(6).Select(g => g.Key + "=" + g.Count()))}");
                    _perfFrom = now;
                }
                else if (_frames == 0)
                    _perfFrom = now;
            }

            // A row "_set-<name>=<value>+<name>=<value>" sets those settings in the home layer on its first update.
            // A value's "~" stands for "/", which a file name cannot hold.
            if (System.Text.RegularExpressions.Regex.Match(name, "_set-([a-zA-Z0-9_=+.~-]+?)(?=_at|$)") is { Success: true } set && _frames == 1)
            {
                foreach (string pair in set.Groups[1].Value.Split('+'))
                    _loop.Session.Options.Settings[pair.Split('=')[0]] = pair.Split('=')[1].Replace('~', '/');
                Game.Settings.ShownSettings.Apply(_loop.Session);
            }

            // A row "_sweepfilters" chooses every preset the mods give in turn, from its 30th update, SweepFrames updates each,
            // and says of each, as it leaves it, whether the picture is drawn through it or why not, as the FILTER page's
            // STATUS says, and how bright the picture drawn is and how much of it is black. "[sweep] begin" is printed as a
            // preset is chosen, so that whatever Godot says of its shaders as they are first drawn lies between its lines.
            if (name.Contains("_sweepfilters", StringComparison.Ordinal) && _frames >= 30 && (_frames - 30) % SweepFrames == 0)
            {
                _sweep ??= Game.Filters.FilterPresets.All(_loop.Session.Content);
                int at = (_frames - 30) / SweepFrames;
                Game.Settings.ShownSettings shown = _loop.Session.Service<Game.Settings.ShownSettings>();
                if (at > 0 && at <= _sweep.Count)
                {
                    Image seen = GetViewport().GetTexture().GetImage();
                    double light = 0;
                    int black = 0, samples = 0;
                    for (int y = 0; y < seen.GetHeight(); y += 8)
                    {
                        for (int x = 0; x < seen.GetWidth(); x += 8)
                        {
                            Color pixel = seen.GetPixel(x, y);
                            light += (pixel.R + pixel.G + pixel.B) / 3;
                            black += pixel.R + pixel.G + pixel.B < 0.02f ? 1 : 0;
                            samples++;
                        }
                    }

                    string status = shown.Filter(_loop.Session) is not null ? "ON" : $"CAN'T USE ({shown.FilterFailure})";
                    GD.Print($"[sweep] {at}/{_sweep.Count} {_sweep[at - 1]}: {status}; light {light / samples:0.000}, black {(double)black / samples:0.00}");
                }

                if (at < _sweep.Count)
                {
                    GD.Print($"[sweep] begin {_sweep[at]}");
                    _loop.Session.Options.Settings[Game.Settings.PlayerSettings.Filter.Name] = _sweep[at];
                    Game.Settings.ShownSettings.Apply(_loop.Session);
                }
            }

            // A row "_shootfilters" chooses each preset the checkout's test-temp/shaders/shoot.txt lists, a line each, from its
            // 30th update, ShootFrames updates each, and shoots the picture drawn through it as it leaves it.
            if (name.Contains("_shootfilters", StringComparison.Ordinal) && _frames >= 30 && (_frames - 30) % ShootFrames == 0)
            {
                _shoot ??= [.. File.ReadAllLines(Path.GetFullPath(Path.Combine(ProjectSettings.GlobalizePath("res://"), "..", "test-temp", "shaders", "shoot.txt"))).Where(line => line.Length > 0)];
                int at = (_frames - 30) / ShootFrames;
                Game.Settings.ShownSettings shown = _loop.Session.Service<Game.Settings.ShownSettings>();
                if (at > 0 && at <= _shoot.Count)
                {
                    string status = shown.Filter(_loop.Session) is not null ? "ON" : $"CAN'T USE ({shown.FilterFailure})";
                    string file = $"{name}_{at:00}_{Path.GetFileNameWithoutExtension(_shoot[at - 1])}";
                    SaveShot(file);
                    GD.Print($"[shoot] {_shoot[at - 1]}: {status} -> {file}.png");

                    // "_passpictures" saves each picture the filter's passes drew into as well.
                    if (name.Contains("_passpictures", StringComparison.Ordinal))
                    {
                        foreach (SubViewport drawn in Everything(_loop).OfType<SubViewport>().Where(each => each.GetParent() is Game.Filters.RetroArchFilter))
                        {
                            Image picture = drawn.GetTexture().GetImage();
                            picture.Convert(Image.Format.Rgba8);
                            picture.SavePng(Path.Combine(Out, $"{file}_{drawn.Name}.png"));
                            if (drawn.GetNodeOrNull<ColorRect>("Drawn") is { Material: ShaderMaterial { Shader: { } written } })
                                File.WriteAllText(Path.Combine(Out, $"{file}_{drawn.Name}.gdshader"), written.Code);
                        }
                    }
                }

                if (at < _shoot.Count)
                {
                    _loop.Session.Options.Settings[Game.Settings.PlayerSettings.Filter.Name] = _shoot[at];
                    Game.Settings.ShownSettings.Apply(_loop.Session);
                }
            }

            // A row "_fogfar<N>" has the fog drift N times as fast from its second update, so that seconds of it carry the fog
            // as far as minutes of play do (#4850).
            if (System.Text.RegularExpressions.Regex.Match(name, "_fogfar([0-9]+)") is { Success: true } fogFar && _frames == 2)
            {
                foreach (CanvasItem fogged in Everything(_loop).OfType<CanvasItem>().Where(item => item.Material is ShaderMaterial { Shader.Code: var code } && code.Contains("fbm(", StringComparison.Ordinal)))
                {
                    var look = (ShaderMaterial)fogged.Material;
                    look.SetShaderParameter("drift", (Vector2)look.GetShaderParameter("drift") * int.Parse(fogFar.Groups[1].Value));
                }
            }

            // A row "shadercrash" lays over everything the screen a start after a shader's crash begins with, with the facts
            // of #4960's phone (#4970).
            if (name.StartsWith("shadercrash", StringComparison.Ordinal) && _frames == 2)
            {
                var crash = new ShaderCrash(Path.Combine(Path.GetTempPath(), "shadercrash-shot", "drawing.txt"));
                crash.Keep(new Dictionary<string, string>
                {
                    [ShaderCrash.Step] = "63", [ShaderCrash.Steps] = "87", [ShaderCrash.Shader] = "FlareInDepth", [ShaderCrash.Version] = "2.0.0-unstable.6",
                    [ShaderCrash.Shaders] = "0123456789ab", [ShaderCrash.Card] = "Imagination Technologies PowerVR B-Series BXM-8-256",
                    [ShaderCrash.Driver] = "OpenGL ES 3.2 build 1.15@6133110", [ShaderCrash.Renderer] = "gl_compatibility on opengl3",
                    [ShaderCrash.Device] = "moto g56 5G", [ShaderCrash.System] = "Android 15",
                });
                var over = new CanvasLayer { Layer = 200 };
                over.AddChild(new ColorRect { Color = Colors.Black, AnchorRight = 1, AnchorBottom = 1 });
                over.AddChild(ShaderCrashScreen.Of(_loop.Session.Text, crash, () => { }));
                _loop.AddChild(over);
            }

            // A row "_msg-<message>" asks for that message on its 20th update.
            if (System.Text.RegularExpressions.Regex.Match(name, "_msg-([a-z_]+?)(?=_set-|_at[0-9]|$)") is { Success: true } asked && _frames == 20)
                _loop.Session.RequestMessage(asked.Groups[1].Value);
            // A row "fileselect..._filepage-<question>" turns the choice of saved game to that question (copyto, copyconfirm,
            // copydone, clearconfirm, cleardone) on its 40th update, asking about the first saved game and the second.
            if (System.Text.RegularExpressions.Regex.Match(name, "_filepage-([a-z]+)") is { Success: true } filePage && _frames == 40)
            {
                Game.Menus.FileSelectMode select = Everything(_loop).OfType<Game.Menus.FileSelectMode>().First();
                Type asking = typeof(Game.Menus.FileSelectMode).GetNestedType("Asking", BindingFlags.NonPublic)!;
                typeof(Game.Menus.FileSelectMode).GetField("_from", BindingFlags.NonPublic | BindingFlags.Instance)!.SetValue(select, 0);
                typeof(Game.Menus.FileSelectMode).GetField("_to", BindingFlags.NonPublic | BindingFlags.Instance)!.SetValue(select, 1);
                object filePageAsked = Enum.Parse(asking, filePage.Groups[1].Value, ignoreCase: true);
                typeof(Game.Menus.FileSelectMode).GetMethod("Show", BindingFlags.NonPublic | BindingFlags.Instance, [asking])!.Invoke(select, [filePageAsked]);
            }

            // A row "options..._optpage-<page>" turns the cartridge's options to that page (special, buttons) on its 40th update.
            if (System.Text.RegularExpressions.Regex.Match(name, "_optpage-([a-z]+)") is { Success: true } optPage && _frames == 40)
            {
                Game.Menus.OptionsMode options = Everything(_loop).OfType<Game.Menus.OptionsMode>().First();
                Type pages = typeof(Game.Menus.OptionsMode).GetNestedType("Page", BindingFlags.NonPublic)!;
                object shown = Enum.Parse(pages, optPage.Groups[1].Value, ignoreCase: true);
                typeof(Game.Menus.OptionsMode).GetMethod("Show", BindingFlags.NonPublic | BindingFlags.Instance, [pages])!.Invoke(options, [shown]);
            }

            // A row "_startseq-<Node>" starts the room's sequence of that name on its 20th update.
            if (System.Text.RegularExpressions.Regex.Match(name, "_startseq-([A-Za-z]+)") is { Success: true } sequence && _frames == 20)
            {
                (GetTree().Root.FindChild(sequence.Groups[1].Value, true, false) as Engine.World.RoomSequence
                    ?? throw new InvalidOperationException($"The room has no sequence {sequence.Groups[1].Value}.")).Start();
            }

            // A row "_escapetimer" begins Ceres's escape countdown on its 20th update, its timer showing.
            if (name.Contains("_escapetimer", StringComparison.Ordinal) && _frames == 20)
                _loop.Session.Service<Game.Escape>().Begin(Game.Escape.CeresTime);

            // A row "_ask-<message>" asks that question on its 20th update.
            if (System.Text.RegularExpressions.Regex.Match(name, "_ask-([a-z_]+?)(?=_at[0-9]|$)") is { Success: true } question && _frames == 20)
                _loop.Session.RequestQuestion(question.Groups[1].Value, _ => { });

            // A row "..._halfway" has a beam read halfway through the room's top-row tiles from column 64 to 72 on its 30th update (#4388).
            if (name.Contains("_halfway", StringComparison.Ordinal) && _frames == 30)
            {
                Engine.World.Room halfwayRoom = Everything(_loop).OfType<Engine.World.Room>().First();
                for (int column = 64; column <= 72; column++)
                    halfwayRoom.Terrain.TakeHitHalfway(new Hit(1, HitSide.Player, new HitKind(Game.Data.HitKinds.Beam)), column, 1);
            }

            // A row "importsave..._srm-<file>" has IMPORT's page read the issue-307 fixture's cartridge memory ("smsrm", its
            // Super Metroid.srm) or a file of no saved game ("notasave", a picture) on its 20th update, and "_row<N>" puts
            // its cursor on row N (from 0) on its 30th (#4944).
            if (System.Text.RegularExpressions.Regex.Match(name, "_srm-([a-z]+)") is { Success: true } srm && _frames == 20)
            {
                Game.Menus.ImportSaveMode import = Everything(_loop).OfType<Game.Menus.ImportSaveMode>().First();
                string fixture = srm.Groups[1].Value == "smsrm"
                    ? ProjectSettings.GlobalizePath("res://") + "../csharp/test-fixtures/issue-307-underwater-jump/Super Metroid.srm"
                    : ProjectSettings.GlobalizePath("res://game/icon/adaptive_background_432.png");
                typeof(Game.Menus.ImportSaveMode).GetMethod("Read", BindingFlags.NonPublic | BindingFlags.Instance)!.Invoke(import, [fixture]);
            }

            if (name.StartsWith("importsave", StringComparison.Ordinal) && System.Text.RegularExpressions.Regex.Match(name, "_row([0-9])") is { Success: true } importRow && _frames == 30)
            {
                Game.Menus.ImportSaveMode import = Everything(_loop).OfType<Game.Menus.ImportSaveMode>().First();
                typeof(Game.Menus.ImportSaveMode).GetField("_row", BindingFlags.NonPublic | BindingFlags.Instance)!.SetValue(import, int.Parse(importRow.Groups[1].Value));
                typeof(Game.Menus.ImportSaveMode).GetMethod("PlaceCursor", BindingFlags.NonPublic | BindingFlags.Instance)!.Invoke(import, []);
            }

            // A row "optionsmenu..._page<N>" opens the options menu's page N (from 1, after the first page, which lists them) on
            // its first update, its row "_row<M>" (from 1); a row "pauseopts..._page<N>" on its 180th, the options laid over
            // the pause screen by then.
            if (System.Text.RegularExpressions.Regex.Match(name, "^(optionsmenu|pauseopts)[a-z]*_page([0-9]+)(?:_row([0-9]+))?") is { Success: true } page
                && _frames == (page.Groups[1].Value == "pauseopts" ? 180 : 1))
            {
                Game.Menus.OptionsMenuMode menu = Everything(_loop).OfType<Game.Menus.OptionsMenuMode>().First();
                int row = page.Groups[3].Success ? int.Parse(page.Groups[3].Value) - 1 : 0;
                typeof(Game.Menus.OptionsMenuMode).GetMethod("ShowPage", BindingFlags.NonPublic | BindingFlags.Instance)!.Invoke(menu, [int.Parse(page.Groups[2].Value), row]);
            }

            // A row "randomizer..._rooms<N>" puts the cursor on ROOM RANDOMIZE on its 30th update and steps its choice N times
            // (#4930); "_difficulty<N>" does so on DIFFICULTY (#5011).
            if (System.Text.RegularExpressions.Regex.Match(name, "^randomizer.*_(rooms|difficulty)([0-9]+)") is { Success: true } choice && _frames == 30)
            {
                Game.Menus.RandomizerMode features = Everything(_loop).OfType<Game.Menus.RandomizerMode>().First();
                typeof(Game.Menus.RandomizerMode).GetMethod("MoveTo", BindingFlags.NonPublic | BindingFlags.Instance)!.Invoke(features, [choice.Groups[1].Value == "rooms" ? 1 : 2]);
                for (int step = 0; step < int.Parse(choice.Groups[2].Value); step++)
                    typeof(Game.Menus.RandomizerMode).GetMethod("StepChoice", BindingFlags.NonPublic | BindingFlags.Instance)!.Invoke(features, [1]);
            }

            // A row "optionsmenu..._pagenamed-<page>" opens the options menu's page of that name on its first update (#4927).
            if (System.Text.RegularExpressions.Regex.Match(name, "^optionsmenu.*_pagenamed-(.+)$") is { Success: true } named && _frames == 1)
            {
                Game.Menus.OptionsMenuMode menu = Everything(_loop).OfType<Game.Menus.OptionsMenuMode>().First();
                object at = typeof(Game.Menus.OptionsMenuMode).GetMethod("PageNamed", BindingFlags.NonPublic | BindingFlags.Instance)!.Invoke(menu, [named.Groups[1].Value])!;
                typeof(Game.Menus.OptionsMenuMode).GetMethod("ShowPage", BindingFlags.NonPublic | BindingFlags.Instance)!.Invoke(menu, [(int)at, 0]);
            }

            // A row "optionsmenu..._search-<letters>" asks for the Filter page's search on its 10th update and types the
            // letters, and Enter, as real key presses on its 20th (#4927).
            if (System.Text.RegularExpressions.Regex.Match(name, "^optionsmenu.*_search-([a-z]+)") is { Success: true } searched)
            {
                Game.Menus.OptionsMenuMode menu = Everything(_loop).OfType<Game.Menus.OptionsMenuMode>().First();
                if (_frames == 10)
                    typeof(Game.Menus.OptionsMenuMode).GetMethod("AskPresetSearch", BindingFlags.NonPublic | BindingFlags.Instance)!.Invoke(menu, []);
                if (_frames == 20)
                {
                    foreach (char letter in searched.Groups[1].Value)
                    {
                        foreach (bool down in new[] { true, false })
                            Input.ParseInputEvent(new InputEventKey { Keycode = Key.A + (letter - 'a'), PhysicalKeycode = Key.A + (letter - 'a'), Unicode = letter, Pressed = down });
                    }

                    foreach (bool down in new[] { true, false })
                        Input.ParseInputEvent(new InputEventKey { Keycode = Key.Enter, PhysicalKeycode = Key.Enter, Pressed = down });
                    Input.FlushBufferedEvents();
                }

                // "_pick" then presses the first preset listed on its 40th update, as confirm does, and shows what it set.
                if (name.Contains("_pick", StringComparison.Ordinal) && _frames == 40)
                {
                    var rows = (Game.Menus.OptionsRow[])typeof(Game.Menus.OptionsMenuMode).GetProperty("Rows", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(menu)!;
                    rows[1].Changes!(1);
                    Game.Settings.ShownSettings.Apply(_loop.Session);
                    ((Game.Menus.IOptionsLook)typeof(Game.Menus.OptionsMenuMode).GetField("_look", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(menu)!).ShowValues();
                }
            }

            // A row "titlemods..._type-<letters>" types the letters on the keyboard, and Enter, as real key presses through
            // Godot's input, 30 updates after its last tap, and says what the page of mods made of them (#4859).
            if (System.Text.RegularExpressions.Regex.Match(name, "_type-([a-z]+)") is { Success: true } typed && name.StartsWith("titlemods", StringComparison.Ordinal))
            {
                int at = ModsTaps(name).Keys.Max() + 30;
                if (_frames == at)
                {
                    foreach (char letter in typed.Groups[1].Value)
                    {
                        foreach (bool down in new[] { true, false })
                            Input.ParseInputEvent(new InputEventKey { Keycode = Key.A + (letter - 'a'), PhysicalKeycode = Key.A + (letter - 'a'), Unicode = letter, Pressed = down });
                    }

                    foreach (bool down in new[] { true, false })
                        Input.ParseInputEvent(new InputEventKey { Keycode = Key.Enter, PhysicalKeycode = Key.Enter, Pressed = down });
                    Input.FlushBufferedEvents();
                }

                if (_frames == at + 1 || _frames == at + 10)
                {
                    Game.Menus.ModsMode mods = Everything(_loop).OfType<Game.Menus.ModsMode>().First();
                    object? entry = typeof(Game.Menus.ModsMode).GetField("_entry", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(mods);
                    object? search = typeof(Game.Menus.ModsMode).GetField("_search", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(mods);
                    GD.Print($"[type] f{_frames} entry {(entry is LineEdit line ? $"open, text \"{line.Text}\", focused {line.HasFocus()}, in {line.GetViewport().GetType().Name} {line.GetViewport().Name}, its focus {line.GetViewport().GuiGetFocusOwner()?.Name}, its input off {line.GetViewport().GuiDisableInput}, path {line.GetPath()}" : "closed")}, search \"{search}\"");
                }
            }

            // A row "_opengate" works every gate in the room on its twentieth update, as its switch would.
            if (name.Contains("_opengate", StringComparison.Ordinal) && _frames == 20)
            {
                foreach (Game.Objects.Gate gate in Everything(_loop).OfType<Game.Objects.Gate>())
                {
                    if (gate.IsOpen)
                        gate.Close();
                    else
                        gate.Open();
                }
            }

            // A row "_drops" lays a big energy, a small energy, a missile and a power bomb before Samus on its fifth update.
            if (name.Contains("_drops", StringComparison.Ordinal) && _frames == 5)
            {
                Engine.World.Room dropRoom = Everything(_loop).OfType<Engine.World.Room>().First();
                var standing = _loop.Session.Player.Position;
                string[] kinds = ["big_energy", "small_energy", "missile", "power_bomb"];
                for (int k = 0; k < kinds.Length; k++)
                    dropRoom.Spawn(Engine.Actors.Pickup.Of(Engine.Actors.PickupType.Read(dropRoom.Content, $"pickups/{kinds[k]}.json"), standing + Engine.Shared.PixelOffset.FromWhole(30 + k * 24, -8)));
            }

            // A row "_noenemies" takes the room's enemies away on its first frame, so nothing stands in Samus's way.
            if (name.Contains("_noenemies", StringComparison.Ordinal) && _frames == 1)
            {
                foreach (Engine.Actors.Enemy enemy in Everything(_loop).OfType<Engine.Actors.Enemy>().ToList())
                    enemy.Room.Remove(enemy);
            }

            // A row "_speedbreak<N>" breaks every Speed Booster block of the room at frame N, as a boost through them would (#4739).
            if (System.Text.RegularExpressions.Regex.Match(name, "_speedbreak([0-9]+)") is { Success: true } speedBreak && _frames == int.Parse(speedBreak.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture))
            {
                Engine.World.Room broken = Everything(_loop).OfType<Engine.World.Room>().First();
                broken.Terrain.TakeHit(new Hit(1, HitSide.Player, new HitKind("speed_boost")), new PixelRect(0, 0, 4096, 4096), atOnce: true);
            }

            // A row "_fire-<EnemyClass>-<shot>" has the first enemy of that class fire that shot toward Samus every 20 frames.
            if (System.Text.RegularExpressions.Regex.Match(name, "_fire-([A-Za-z]+)-([a-z_]+)") is { Success: true } firing && _frames % 20 == 10)
            {
                foreach (Engine.Actors.Enemy shooter in Everything(_loop).OfType<Engine.Actors.Enemy>().Where(e => e.GetType().Name == firing.Groups[1].Value).OrderBy(e => Math.Abs(e.Position.X.Whole - _loop.Session.Player.Position.X.Whole) + Math.Abs(e.Position.Y.Whole - _loop.Session.Player.Position.Y.Whole)).Take(1))
                {
                    var samusAt = _loop.Session.Player.Position;
                    int across = samusAt.X.Whole < shooter.Position.X.Whole ? -2 : 2;
                    typeof(Engine.Actors.Enemy).GetMethod("Fire", BindingFlags.NonPublic | BindingFlags.Instance)!
                        .Invoke(shooter, [firing.Groups[2].Value, shooter.Position, new Engine.Shared.PixelVelocity(Pixels.FromWhole(across), Pixels.Zero), false]);
                }
            }

            // A row "_at" and frames joined by dots ("_at300.400.450") saves a shot at each of those frames as it plays,
            // named for the frame, as well as its last: one play of the scene for every frame looked at.
            _frames++;
            if (_frames < Rooms[_index].Frames && System.Text.RegularExpressions.Regex.Match(name, "_at([0-9.]+)") is { Success: true } shotsAt
                && shotsAt.Groups[1].Value.Split('.', StringSplitOptions.RemoveEmptyEntries).Contains(_frames.ToString(System.Globalization.CultureInfo.InvariantCulture)))
                SaveShot($"{name}_f{_frames}");
            // A row "_every" and a count ("_every20") saves a shot every that many frames, to find a moment (#4709).
            else if (_frames < Rooms[_index].Frames && System.Text.RegularExpressions.Regex.Match(name, "_every([0-9]+)") is { Success: true } shotsEvery
                && _frames % int.Parse(shotsEvery.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture) == 0)
                SaveShot($"{name}_f{_frames:00000}");
            // A row "_from" and a frame ("_from360") saves a shot at every frame from that one on, for a video.
            else if (_frames < Rooms[_index].Frames && System.Text.RegularExpressions.Regex.Match(name, "_from([0-9]+)") is { Success: true } shotsFrom
                && _frames >= int.Parse(shotsFrom.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture))
                SaveShot($"{name}_f{_frames:00000}");
            // A row "_atrest" is shot as soon as the ending's last words are typed whole, whatever frame that is (#4945).
            bool endingAtRest = name.Contains("_atrest", StringComparison.Ordinal) && _loop.Session.Mode is Game.Cinematics.Ending { IsAtRest: true };
            if (_frames < Rooms[_index].Frames && !endingAtRest)
                return;

            // What is on the display as the shot is taken: every thing of the room with a picture shown within it.
            {
                var display = _loop.Session.Shown.RectOf(_loop.Session.Camera);
                var seen = Everything(_loop).OfType<Engine.Actors.Components.ActorVisual>()
                    .Where(v => v.IsVisibleInTree() && v.ShownPicture is not null && v.GetParent() is Node2D thing && thing is not Game.Samus
                        && display.Contains((int)thing.Position.X, (int)thing.Position.Y))
                    .Select(v => $"{v.GetParent().Name}:{System.IO.Path.GetFileNameWithoutExtension(v.Picture)}@{(int)((Node2D)v.GetParent()).Position.X},{(int)((Node2D)v.GetParent()).Position.Y}").Distinct();
                GD.Print($"[seen] {name} display {display.Left},{display.Top} view {_loop.Session.Camera.Left},{_loop.Session.Camera.Top} {string.Join(" ", seen)}");
            }
            foreach (Engine.World.TerrainShadows shadows in Everything(_loop).OfType<Engine.World.TerrainShadows>())
            {
                if (shadows.Depth is not { } depth)
                    continue;
                Image map = depth.GetImage();
                GD.Print($"[depth] {map.GetWidth()}x{map.GetHeight()} row 130: " + string.Join(",", Enumerable.Range(232, 24).Select(x => (int)(map.GetPixel(x, 130).R * 255))));
                foreach (Engine.World.TerrainLight lit in Everything(shadows.GetParent()).OfType<Engine.World.TerrainLight>())
                    GD.Print($"[light] {lit.Name} size {((ShaderMaterial)lit.Material).GetShaderParameter("room_size")} depth {((ShaderMaterial)lit.Material).GetShaderParameter("depth")}");
                GD.Print($"[terrain] light mask {((Node2D)shadows.GetParent()).LightMask} position {((Node2D)shadows.GetParent()).Position}");
            }

            foreach (CanvasItem item in Everything(_loop).OfType<CanvasItem>().Where(i => i.IsVisibleInTree() && (i.LightMask & 1) != 0 && i is not Light2D && i is not LightOccluder2D))
                GD.Print($"[lit] {item.GetType().Name} {item.GetPath()} z {item.ZIndex}");

            if (Rooms[_index].Name.StartsWith("escape", StringComparison.Ordinal))
            {
                GD.Print($"[escape] fact {_loop.Session.Progress.Has(Game.Data.StoryEvents.CeresRidleyEscaped)}");
                foreach (Engine.Actors.Components.ActorVisual door in Everything(_loop).OfType<Engine.Actors.Components.ActorVisual>().Where(v => v.GetParent().Name.ToString().StartsWith("CeresDoor", StringComparison.Ordinal)))
                {
                    var look = door.Material as ShaderMaterial;
                    GD.Print($"[escape] {door.GetParent().Name} picture {door.Picture} material {(look is null ? "none" : look.GetShaderParameter("swap_count").ToString())} light {door.LightMask}");
                }
            }

            if (Rooms[_index].Name.StartsWith("parlor", StringComparison.Ordinal))
            {
                foreach (PointLight2D lamp in Everything(_loop).OfType<PointLight2D>().Where(l => l.Name == "Beam"))
                    GD.Print($"[beam] enabled {lamp.Enabled} shadow {lamp.ShadowEnabled} cull {lamp.ShadowItemCullMask} range {lamp.RangeItemCullMask} at {lamp.GlobalPosition} tex {lamp.Texture?.GetSize()} scale {lamp.TextureScale} offset {lamp.Offset}");
                GD.Print($"[occ-count] {Everything(_loop).OfType<LightOccluder2D>().Count()}");
                foreach (LightOccluder2D occluder in Everything(_loop).OfType<LightOccluder2D>().Where(_ => false))
                {
                    Transform2D shownAt = occluder.GetViewport().GetFinalTransform() * occluder.GetCanvasTransform() * occluder.GetGlobalTransform();
                    if (occluder.Occluder is { } polygon)
                        GD.Print("[occ] " + occluder.GetParent().Name + " " + occluder.OccluderLightMask + " " + string.Join(";", polygon.Polygon.Select(p => { Vector2 s = shownAt * p; return $"{s.X:0},{s.Y:0}"; })));
                }
            }

            if (Rooms[_index].Name == "door_off" || (Rooms[_index].Name.StartsWith("elev", StringComparison.Ordinal) || Rooms[_index].Name.StartsWith("ride", StringComparison.Ordinal)))
            {
                foreach (Engine.Actors.Components.SurfaceEmission glow in Everything(_loop).OfType<Engine.Actors.Components.SurfaceEmission>())
                {
                    var light = glow.GetChildren().OfType<PointLight2D>().FirstOrDefault();
                    GD.Print($"[glow] {glow.GetParent().Name} visible {glow.Visible} inTree {glow.IsVisibleInTree()} z {glow.ZIndex} light {(light is null ? "none" : $"{light.Enabled} e{light.Energy} tex{light.Texture?.GetSize()} at {light.GlobalPosition} mask {light.RangeItemCullMask} visible {light.IsVisibleInTree()}")} dark {(glow.GetParent() as Engine.Actors.Components.IDarkened)?.IsDark}");
                }
            }

            SaveShot(Rooms[_index].Name);
            Next();
        }
        catch (Exception exception)
        {
            Fail(exception);
        }
    }

    /// <summary>Saves what the display shows now as the shot <paramref name="file"/>.</summary>
    private void SaveShot(string file)
    {
        Image image = GetViewport().GetTexture().GetImage();
        if (image.GetWidth() < 1000)
            image.Resize(image.GetWidth() * 4, image.GetHeight() * 4, Image.Interpolation.Nearest);
        string path = Path.Combine(Out, $"{file}.png");
        image.SavePng(path);
        GD.Print($"[shot] {path} {image.GetWidth()}x{image.GetHeight()} weather {(_loop!.Session.Weather.Raining ? "raining" : "dry")}");
        // A row that chooses a filter says whether the picture is drawn through it, or why not, as the FILTER page's STATUS does.
        if (Game.Settings.PlayerSettings.Filter.In(_loop.Session.Settings) is { } preset)
        {
            Game.Settings.ShownSettings shown = _loop.Session.Service<Game.Settings.ShownSettings>();
            GD.Print($"[filter] {preset}: {(shown.Filter(_loop.Session) is not null ? "ON" : $"CAN'T USE ({shown.FilterFailure})")}");
        }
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

    private void Fail(Exception exception)
    {
        Console.Error.WriteLine(exception.ToString());
        GetTree().Quit(1);
    }

    /// <summary>
    /// The taps of a row "titlemods": MODS chosen on the title, and once its page is shown, for a row "_then_&lt;taps&gt;",
    /// each letter in turn, 30 updates apart: 'd' down, 'c' confirm, and 'w' a wait of 120 more, while a repository is read.
    /// </summary>
    private static Dictionary<int, GameAction> ModsTaps(string row)
    {
        var taps = new Dictionary<int, GameAction> { [30] = GameAction.MenuDown, [34] = GameAction.MenuDown, [40] = GameAction.Confirm };
        int at = 130;
        foreach (char tap in System.Text.RegularExpressions.Regex.Match(row, "_then_([dcw]+)") is { Success: true } then ? then.Groups[1].Value : "")
        {
            if (tap == 'w')
            {
                at += 120;
                continue;
            }

            taps[at] = tap == 'd' ? GameAction.MenuDown : GameAction.Confirm;
            at += 30;
        }

        return taps;
    }

    /// <summary>
    /// The mods a row plays with: for a row "_mods", two installed in a folder of the shot's own (#4860), one of look alone
    /// and one that changes play; for a row "_oldexample", the project's example mod at an older version, from the project's
    /// repository; for a row "_modwords", the example mod, whose English words give the title's PLAY as
    /// START and nothing else; for a row "_redux", the project's Super Metroid Redux, its options as it is installed
    /// (#4859); for a row "_previews", a mod with tags, a long description and two preview pictures made here, one half the
    /// screen and one the whole (#4859); for a row "_randomizer", the project's Randomizer (#4882); for every other, none.
    /// </summary>
    private static InstalledMods ShotMods(string row, string temp)
    {
        if (row.Contains("_randomizer", StringComparison.Ordinal))
            return Glitches.ProjectMods.InstallInto(Path.Combine(temp, InstalledMods.Folder), [new Glitches.ProjectMod("randomizer")]);
        // A row "_shaderimport" has what is in the checkout's test-temp/shaders imported as the MODS page's IMPORT makes it
        // (#4884, #4885): each zip there as a RetroArch shader pack, named for the zip, and each .slang and .glsl as a
        // single shader. A row "_spriteimport" has each PNG in test-temp/sprites imported as IMPORT makes a sprite sheet
        // into a mod (#4757), named for the file. A row may have both.
        bool shaderImport = row.Contains("_shaderimport", StringComparison.Ordinal), spriteImport = row.Contains("_spriteimport", StringComparison.Ordinal);
        if (shaderImport || spriteImport)
        {
            var imported = new InstalledMods(Path.Combine(temp, InstalledMods.Folder), ProjectDefinition.Loaded.IsLookOrSound);
            static IEnumerable<string> Downloaded(string under) => Directory.EnumerateFiles(
                Path.GetFullPath(Path.Combine(ProjectSettings.GlobalizePath("res://"), "..", "test-temp", under))).Order(StringComparer.Ordinal);
            foreach (string file in shaderImport ? Downloaded("shaders") : [])
            {
                using FileStream bytes = File.OpenRead(file);
                if (file.EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
                    imported.Install(folder => Game.Filters.ShaderImport.MakeOfPack(new System.IO.Compression.ZipArchive(bytes), Path.GetFileNameWithoutExtension(file), folder));
                else if (Game.Filters.ShaderImport.IsShader(file))
                    imported.Install(folder => Game.Filters.ShaderImport.MakeOfShader(File.ReadAllBytes(file), Path.GetFileName(file), folder));
            }

            foreach (string file in spriteImport ? Downloaded("sprites").Where(file => file.EndsWith(".png", StringComparison.OrdinalIgnoreCase)) : [])
            {
                byte[] bytes = File.ReadAllBytes(file);
                imported.Install(folder => Game.Sprites.SamusSpriteImport.MakeMod(bytes, Path.GetFileNameWithoutExtension(file), new ContentLibrary(Assets), folder));
            }

            return imported;
        }

        if (row.Contains("_redux", StringComparison.Ordinal))
            return Glitches.ProjectMods.InstallInto(Path.Combine(temp, InstalledMods.Folder), [new Glitches.ProjectMod("redux", "physics", "weapon_cooldown")]);
        if (row.Contains("_previews", StringComparison.Ordinal))
        {
            var previewed = new InstalledMods(Path.Combine(temp, InstalledMods.Folder), ProjectDefinition.Loaded.IsLookOrSound);
            static byte[] Picture(int width, int height, Color one, Color other)
            {
                Image image = Image.CreateEmpty(width, height, false, Image.Format.Rgba8);
                for (int y = 0; y < height; y++)
                {
                    for (int x = 0; x < width; x++)
                        image.SetPixel(x, y, (x / 16 + y / 16) % 2 == 0 ? one : other);
                }

                return image.SavePngToBuffer();
            }

            string description = string.Join(" ", Enumerable.Repeat("A description long enough to need a page of its own, and more than one page of it, so that MORE shows the rest.", 4));
            previewed.Install(folder =>
            {
                File.WriteAllBytes(InstalledMods.PlaceIn(folder, "previews/half.png"), Picture(128, 112, new Color(0.9f, 0.4f, 0.1f), new Color(0.2f, 0.1f, 0.4f)));
                File.WriteAllBytes(InstalledMods.PlaceIn(folder, "previews/whole.png"), Picture(256, 224, new Color(0.1f, 0.6f, 0.3f), new Color(0.05f, 0.05f, 0.1f)));
                File.WriteAllText(InstalledMods.PlaceIn(folder, InstalledMods.ManifestFile), new Rebirth.Values.ModManifestData
                {
                    Id = "checkers",
                    Name = "Checkers",
                    Version = "1.0",
                    Author = "Someone",
                    GameVersions = "1.5",
                    Description = description,
                    Tags = ["look", "checkers"],
                    Previews = ["previews/half.png", "previews/whole.png"],
                }.Serialize());
            });
            return previewed;
        }

        if (!row.Contains("_mods", StringComparison.Ordinal) && !row.Contains("_modwords", StringComparison.Ordinal) && !row.Contains("_oldexample", StringComparison.Ordinal))
            return InstalledMods.None;
        var mods = new InstalledMods(Path.Combine(temp, InstalledMods.Folder), ProjectDefinition.Loaded.IsLookOrSound);
        static System.IO.Compression.ZipArchive Zip(string manifest, string file, string content)
        {
            var bytes = new MemoryStream();
            using (var zip = new System.IO.Compression.ZipArchive(bytes, System.IO.Compression.ZipArchiveMode.Create, leaveOpen: true))
            {
                using (var writer = new StreamWriter(zip.CreateEntry(InstalledMods.ManifestFile).Open()))
                    writer.Write(manifest);
                using (var writer = new StreamWriter(zip.CreateEntry(file).Open()))
                    writer.Write(content);
            }

            return new System.IO.Compression.ZipArchive(bytes, System.IO.Compression.ZipArchiveMode.Read);
        }

        if (row.Contains("_oldexample", StringComparison.Ordinal))
        {
            mods.Install(folder => InstalledMods.Unpack(Zip("{\"id\": \"example\", \"name\": \"Example\", \"version\": \"0.9.0\", \"author\": \"MrJackSpade\", \"game_versions\": \"1.5.0-test\", \"source\": \"MrJackSpade/SuperMetroidDecomp\"}", "languages/english.json", "{}"), folder));
            return mods;
        }

        if (row.Contains("_modwords", StringComparison.Ordinal))
        {
            mods.Install(folder => InstalledMods.Unpack(Zip("{\"id\": \"example\", \"name\": \"Example\", \"version\": \"1\", \"author\": \"MrJackSpade\", \"game_versions\": \"1.5\"}", "languages/english.json", "{\"title_menu_play\": \"START\"}"), folder));
            return mods;
        }

        mods.Install(folder => InstalledMods.Unpack(Zip("{\"id\": \"shiny-samus\", \"name\": \"Shiny Samus\", \"version\": \"1.2\", \"author\": \"Someone\", \"description\": \"Samus's suit shines as polished metal, in every room and every light.\", \"game_versions\": \"[1.4.0, 2.0.0)\"}", "languages/unused.txt", ""), folder));
        mods.Install(folder => InstalledMods.Unpack(Zip("{\"id\": \"moon-physics\", \"name\": \"Moon Physics\", \"version\": \"0.3\", \"author\": \"Another\", \"description\": \"Samus jumps higher and falls slower, as on the moon.\", \"game_versions\": \"1.4\", \"source\": \"someone/moon-physics\"}", "samus/unused.json", "{}"), folder));
        mods.Switch("moon-physics", on: false);
        return mods;
    }
}
