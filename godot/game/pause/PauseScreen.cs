using Engine.Actors;
using Engine.Content;
using Engine.Core;
using Engine.Input;
using Engine.Shared;
using Engine.Ui;
using Engine.World;
using Game.Data;
using Game.Settings;
using Godot;

namespace Game;

/// <summary>
/// The pause screen, laid over play. Play goes on while the screen darkens for it and again while the screen
/// brightens after it: through both this steps play itself, without the pause button, and gives way at once to
/// whatever play hands over to, but for a door or the time up begun on the last update of either, which go on as the
/// cartridge's do. Between them every sound stops, the screen is black for an update, the pause
/// screen brightens, is used, and darkens, and the screen is black for an update more. The strip across the top of
/// play stays over it throughout.
/// It has two pages. The map page shows the map of the area Samus is in, through the opening of the page's frame;
/// the directions move it. The equipment page shows what she owns, each thing lit when it is switched on, with a
/// selector on one of them that the directions move, and confirm switches the thing the selector is on once it has
/// moved, so a press on the update it moves switches what it moved onto. Her reserves are there too: whether they
/// refill by themselves, and, when they do not, a line on which confirm starts them pouring into her energy, which
/// then goes on by itself until she is full or they are empty and leaves them empty either way. Angle up turns from
/// the map to the equipment, angle down back, and pause leaves, each once it has been held a while.
/// The pointer (#4627) marks the thing on the equipment page it moves onto, as the directions move the selector there,
/// and switches the one it presses, as confirm does; and pressed on a side of the bar it turns to the page that side
/// names, as L and R do.
/// </summary>
/// <remarks>
/// Its data gives its "backdrop" colour; the picture behind everything for each area ("backdrops"); the pictures
/// of its "frame"; its three "buttons" ("map", "exit", "samus"), each "lit" or "dim"; the "options_page", the pieces
/// the options page is drawn with as a page of this screen (<see cref="Menus.IPageRing.OptionsPictures"/>, #4692): the
/// "frame" and the "title" gap of its name, the colour of its "letters", the equipment page's "box" and the field of
/// its "heading", the "label" "lit" and "dim" (each its "bullet" alone and the colours of its "field" and its
/// "letters"), the "brackets" ("open", "close"), a
/// slider's "knob", and the "selector"; its "fade" (how
/// many "levels" of darkness there are, the updates it waits before each step of a fade ("wait"), and before each step of the
/// fade out of a page ("page_out_wait")); "held_repeat_delay", the updates the buttons held must stay the same
/// before one of them turns the page or leaves, on the update after; its "map", a plane behind the
/// page that the directions move: the size of a "cell" and of the screen ("screen_width", "screen_height"); the
/// "opening" of the frame it shows through ("x", "y", "width", "height", in the backdrop's picture); the edges of the part of the screen its bounds are kept
/// to ("left_edge", "right_edge", "top_edge", "bottom_edge"); how it first lies ("centre_column", across which the
/// middle of what shows is put; "centre_line" and "row_middle_above_centre", down; "here_leftmost",
/// "here_rightmost" and "here_top", which the sign of where Samus is must not lie beyond; "lowest_map_top"); the
/// cells its bounds are taken to be while none of it shows ("unrevealed"); the most pixels an update it moves
/// ("scroll_top_speed") and how often its speed changes ("scroll_speed_every"), as VARIA's smooth map controls
/// move it (#3032); the "highlight" its arrows are coloured by (the "updates" each of its looks lasts, the
/// first of them "first_updates" the first time; it goes round on every update the screen is in use, and sounds
/// each time it comes round); the "arrows" that show which ways it can be moved ("left", "right", "up", "down",
/// each a place and its "pictures", one for each look of the highlight); and "indicator", the timeline of the sign of where Samus is, its pictures placed from
/// the corner of her cell; the "area_folder" of the areas' maps; the "switched_areas" the map page switches between,
/// in order (#4521); its "sounds" ("move", "switch", "mode", "page",
/// "leave", "scroll", "highlight", "pour", and "pour_every", the updates from one pouring sound to the next); and its
/// "equipment" page: the "base" picture, the "hyper" beam's picture, the "controls" (each the "equipment" it
/// switches, the "side" of the page it is on, the "group" it is in ("beams", "suits" or "boots", each a column the
/// selector moves along, in the order given), its picture switched "on" and "off" with where that goes, and the
/// place of its "selector"), the "selector" (the "updates" each of its looks lasts, the first of them
/// "first_updates" each time the page is come to, and its "looks" for "reserves", "beams", "suits" and "boots":
/// for each look a picture and where its corner lies from the selector's place), the suit the selector goes to
/// from the beams when it is sent right
/// ("beams_right_enters"), the "wireframes" of her suit by whether she wears the Varia suit and the high
/// jump boots ("plain", "hi_jump", "varia", "varia_hi_jump"), and her "reserve": the pictures shown with none
/// ("absent", "arrow_none"), and with some the "tank", the "arrow" (dim; "arrow_lit" while the selector is on the
/// pouring line; and "arrow_pulse" while it is on the line of how they refill and they refill by themselves: its
/// place and "pictures", each shown "updates_each" updates of the game's clock in turn), the "bar" (a little tank for each she has:
/// the pictures of a "full" one, of one by how many steps full it is ("fills", from none), and of the "end_cap"
/// after the last; their "places"; the energy a tank holds ("energy_per_tank") and a step is ("energy_per_step");
/// and that a tank fewer than "flicker_below_steps" steps full shows its next step on and off, "flicker_updates"
/// each way), the mode ("auto", "manual"), three "digits"
/// (each a place and ten pictures), the places of the selector on its two lines ("mode_selector",
/// "transfer_selector") and how much pours an update ("pour_per_update").
/// Every picture is given with where its corner goes.
/// </remarks>
public partial class PauseScreen : GameMode, Menus.IPageRing
{
    /// <summary>The data file of what it shows.</summary>
    private const string DataFile = "pause/pause.json";

    /// <summary>
    /// The equipment the equipment page switches: each of its controls' and the reserve tanks, whose mode it sets. What
    /// it has no switch for (the Grapple Beam, the X-ray Scope) is on from its pickup, to be selected from the HUD.
    /// </summary>
    public static IReadOnlyList<string> SwitchedEquipment(ContentLibrary content)
    {
        ArgumentNullException.ThrowIfNull(content);
        var data = new PauseData();
        content.ReadData(DataFile, data.Deserialize);
        return [.. data.Equipment.Controls.Select(control => control.Equipment), Equipment.ReserveTank];
    }

    /// <summary>What the pause is doing.</summary>
    internal enum Phase
    {
        Darkening,
        Preparing,
        FadingIn,
        InUse,
        FadingOut,
        Restoring,
        Brightening,
    }

    /// <summary>How far a turn from one page to the other has got.</summary>
    private enum PageTurn
    {
        None,
        FadingOut,
        Loading,
        FadingIn,
    }

    /// <summary>
    /// What an update of the screen in use comes to: it stays, it is left, the options are put in place over the black
    /// update of a turn to them, or it opens the debug page.
    /// </summary>
    private enum InUse
    {
        Stays,
        Leaves,
        TurnsToOptions,
        OpensDebug,
    }

    /// <summary>Which of the buttons along the bottom are lit besides the way out: as the page turned to has them.</summary>
    private enum Lit
    {
        OnMapPage,
        OnEquipmentPage,
        OnOptionsPage,
        Leaving,
    }

    /// <summary>A page of the ring, as a side of the bar names it: the page its button turns to.</summary>
    private enum Named
    {
        Map,
        Equipment,
        Options,
    }

    /// <summary>
    /// The options page's button on the bar, lit: CONFIG, as a player drew it (#4746), of the game's own art rather than
    /// the cartridge's, which has no button for the options. It is as wide as the map's and the equipment's. Its plate is
    /// a picture and its word is written over it in the letters the player drew (#4829), a bitmap font of the game's own.
    /// </summary>
    private static readonly Texture2D OptionsButton = GD.Load<Texture2D>("res://game/pause/options_button_plate.png");

    /// <summary>The letters CONFIG is written in on its plate.</summary>
    private static readonly LabelSettings OptionsButtonLetters = new() { Font = GD.Load<FontFile>("res://game/pause/config_letters.fnt"), FontSize = 8 };

    /// <summary>Where CONFIG's word begins on its plate.</summary>
    private static readonly Vector2 OptionsButtonWords = new(3, 4);

    /// <summary>One thing the selector can rest on: a piece of equipment, or one of the two lines of her reserves.</summary>
    private sealed record Line(string Equipment, string Group, PlaceData Selector);

    private const string ReserveMode = "reserve_mode", ReserveTransfer = "reserve_transfer", ReserveGroup = "reserves";

    private readonly PlayingMode _playing;
    private readonly List<Line> _controls = [];
    private PauseData? _data;
    private ScreenFade? _fade;
    private CanvasLayer? _layer;
    private Node2D? _frame;
    private Node2D? _page;
    private Node2D? _marks;
    private ScrollingMap? _map;
    private CinematicSprite? _indicator;
    private Sprite2D? _selector;
    private Sprite2D? _reserveArrow;

    /// <summary>A switch a tap asked for on the equipment page, waiting out its flash (#4838).</summary>
    private readonly TapTake _tapTake = new();

    /// <summary>The sides of the bar the pointer turns the pages by (#4627): the bar's on this screen's pages, and the options page's.</summary>
    private (Control Left, Control Exit, Control Right)? _sides, _optionsSides;
    private int _hudLayer;

    /// <summary>What the pause is doing: play goes on beneath it while it darkens and while it brightens.</summary>
    internal Phase Doing { get; private set; }

    private PageTurn _turn;
    private Lit _lit;
    private int _levels;
    private int _pageDark;
    private int _fadeWaitLeft;
    private Vector2I _here;

    /// <summary>The area whose map the map page shows: Samus's own, or another she has explored (#3032); empty with no map.</summary>
    private string _shownArea = "";

    /// <summary>The area whose map a turn of the map page is switching to; empty while none is.</summary>
    private string _switchingTo = "";
    private readonly Dictionary<string, Sprite2D> _arrows = new(StringComparer.Ordinal);
    private int _look;
    private int _lookLeft;
    private int _selectorLook;
    private int _selectorLeft;
    /// <summary>The held buttons that repeat on this update, which the game keeps from one pause to the next.</summary>
    private IReadOnlySet<GameAction> _repeating => Session.Service<PauseHeldButtons>().Repeating;

    private bool _showsMap = true;
    private string _chosen = "";
    private int? _pourLeft;
    private readonly Dictionary<string, List<(string Equipment, bool Had)>> _columns = new(StringComparer.Ordinal);
    private bool _beamsClosed;

    /// <summary>Who asked for this pause: the player, or something of the room, a map station.</summary>
    private readonly PauseAsker _askedBy;

    /// <summary>Whether the screen opens on the equipment page where it would open on the map, as the HUD's energy asks (#4627).</summary>
    private readonly bool _onEquipment;

    /// <summary>
    /// The pause screen, laid over <paramref name="playing"/>, for a pause <paramref name="askedBy"/> asked for, opening on
    /// the equipment page if <paramref name="onEquipment"/>, and otherwise on the map where the area has one.
    /// </summary>
    public PauseScreen(PlayingMode playing, PauseAsker askedBy, bool onEquipment = false)
    {
        ArgumentNullException.ThrowIfNull(playing);
        (_playing, _askedBy, _onEquipment) = (playing, askedBy, onEquipment);
    }

    /// <inheritdoc/>
    public override GameMode? Keeps => _playing;

    private Player Samus => Session.Player;

    /// <inheritdoc/>
    protected override void Enter()
    {
        _data = new PauseData();
        Session.Content.ReadData(DataFile, _data.Deserialize);
        _fade = new ScreenFade { Name = "Fade", Layer = 20 };
        AddChild(_fade);
        _levels = _data.Fade.Levels;
        _fade.Cover(0, _levels);

        // The darkening goes on from however dark the screen was left. A pause the player asks for sets the pause's
        // own pace from here; one a station asks for goes at the pace the screen's last fade left, as the
        // cartridge's map station's does.
        if (_askedBy == PauseAsker.Player)
        {
            int wait = _data.Fade.Wait;
            Session.Darkness.SetPace(wait, wait);
        }

        Doing = Phase.Darkening;
    }

    /// <summary>
    /// The terms play goes on beneath the darkening and the brightening on, as the cartridge has it: the pause is not
    /// asked for again, and Samus with no energy left does not begin to die until play is its own again, though her
    /// reserves may still save her.
    /// </summary>
    private static readonly PlayTerms BeneathThePause = new() { MayPause = false, PlayerMayDie = false };

    /// <summary>
    /// Whether her reserves saved Samus on the update of play just played beneath the pause. The refill takes the
    /// update from the pause, as it does from anything else the update began: play is its own again.
    /// </summary>
    private bool SavedBeneath => _playing.Room.EnergySettled == EmptyEnergy.Saved;

    /// <inheritdoc/>
    public override GameMode Step(GameInput input)
    {
        switch (Doing)
        {
            case Phase.Darkening:
            {
                // The darkening takes its step whatever the update of play began, and the screen is left that dark:
                // through the refill that takes the update from the pause, or the door or the time up it is handed to.
                GameMode? next = _playing.PlayBeneath(input, BeneathThePause);
                bool black = StepFade(darker: true);
                if (next is MessageBoxMode message)
                    return Beneath(message, black);
                if (SavedBeneath && next is null)
                    return _playing;
                if (black)
                    Session.Darkness.SetPace(0, 0);
                if (next is not null)
                    return black ? AfterDarkening(next) : next;
                if (black)
                    Doing = Phase.Preparing;
                return this;
            }

            case Phase.Preparing:
                // As in the old game, the liquid and the statues still move before this update's random number is drawn.
                Session.Player.NoteHeld(input);
                _playing.Room.OpenUpdate(movesLiquid: true, opensProjectiles: false);
                Session.Sounds.StopAll();
                Prepare();
                BeginFade(dark: Session.Darkness.Levels);
                Doing = Phase.FadingIn;
                return this;

            case Phase.FadingIn:
                // Each update of the old pause screen, and the one that restores play, draws a random number first.
                // On each of them, from its preparing on, what is held is noted for Samus, who plays none of them.
                Session.Player.NoteHeld(input);
                Session.OpenUpdate();
                StepAnimations(inUse: false);
                if (StepFade(darker: false))
                    Doing = Phase.InUse;
                return this;

            case Phase.InUse:
                Session.Player.NoteHeld(input);
                Session.OpenUpdate();

                // The options are turned to as a page, past the map and the equipment. Item select opens the tester's
                // debug page alone, which the options no longer list (#4572); not the settings ("hitting select on the
                // pause screen should not open the settings anymore", the owner's, #4553).
                switch (StepInUse(input))
                {
                    case InUse.Leaves:
                        BeginFade(dark: 0);
                        Doing = Phase.FadingOut;
                        break;
                    case InUse.TurnsToOptions:
                        return OpenOptions();
                    case InUse.OpensDebug:
                        Sound(sounds => sounds.Page);
                        return Menus.OptionsMenuMode.DebugOver(this, _playing.Room.SceneFilePath);
                }

                return this;

            case Phase.FadingOut:
                Session.Player.NoteHeld(input);
                Session.OpenUpdate();
                StepAnimations(inUse: false);
                if (StepFade(darker: true))
                    Doing = Phase.Restoring;
                return this;

            case Phase.Restoring:
                Session.Player.NoteHeld(input);
                Session.OpenUpdate();
                Restore();

                // The pause cut off every sound as it opened: her sounds are asked for again as play is restored.
                Session.Player.ResumeSoundsAfterSilence();

                // Resuming disarms an elevator's door and leaves its ride as it stands: a ride down that reaches its
                // door disarmed begins the door's passage without the wait.
                ElevatorJourney.Of(Session).Disarm();
                BeginFade(dark: Session.Darkness.Levels);
                Doing = Phase.Brightening;
                return this;

            case Phase.Brightening:
            {
                // The brightening takes its step too, whatever the update of play began.
                GameMode? next = _playing.PlayBeneath(input, BeneathThePause);
                bool lit = StepFade(darker: false);
                if (next is MessageBoxMode message)
                    return Beneath(message, lit);
                if (lit)
                {
                    Session.Darkness.SetPace(0, 0);
                    return AfterBrightening(next);
                }

                if (next is not null)
                    return next;
                return SavedBeneath ? _playing : this;
            }

            default:
                throw new InvalidOperationException($"The pause is doing {Doing}, which is nothing it can do.");
        }
    }

    /// <summary>
    /// Back from the options menu, the map shows what it is now set to show, and the equipment page what she now
    /// has, the selector where it lies as the page is come to.
    /// </summary>
    protected internal override void Resume()
    {
        _map?.Reveal(Assists.TesterAssists.Of(Session).Now(Session).MapReveal);
        if (Doing == Phase.InUse && !_showsMap)
        {
            ChooseFirst();
            ShowEquipment();
        }
    }

    /// <summary>Whether the fade a message was opened beneath has run to its end.</summary>
    private bool _fadeDone;

    /// <summary>
    /// A message that play opened beneath the pause's darkening or brightening is laid over the pause, not over play:
    /// the fade goes on by a step on each of the message's updates, as the cartridge's does with the box open, and the
    /// message hands back to the pause, which goes on from where its fade then stands.
    /// </summary>
    private GameMode Beneath(MessageBoxMode message, bool fadeDone)
    {
        message.HandBackTo(this);
        _fadeDone = fadeDone;
        if (fadeDone)
            Session.Darkness.SetPace(0, 0);
        return message;
    }

    /// <summary>The fade goes on beneath a message, a step on each of its updates, until it is done.</summary>
    public override void StepCovered()
    {
        if (Doing is not (Phase.Darkening or Phase.Brightening) || _fadeDone)
            return;
        _fadeDone = StepFade(darker: Doing == Phase.Darkening);
        if (_fadeDone)
            Session.Darkness.SetPace(0, 0);
    }

    /// <summary>What goes on of play beneath a message laid over the pause is play's to play.</summary>
    public override void StepBeneath() => _playing.StepBeneath();

    /// <summary>
    /// A message laid over the pause's fade hands back: play finishes what its update had left, or opens its next
    /// message, and the pause goes on as its fade's own update does once play has been played, by how far the fade
    /// has got beneath the message.
    /// </summary>
    public override GameMode TakeBack(GameInput input)
    {
        if (Doing is not (Phase.Darkening or Phase.Brightening))
            return this;
        GameMode back = _playing.TakeBack(input);
        if (back is MessageBoxMode message)
        {
            message.HandBackTo(this);
            return message;
        }

        GameMode? next = ReferenceEquals(back, _playing) ? null : back;
        if (Doing == Phase.Darkening)
        {
            if (SavedBeneath && next is null)
                return _playing;
            if (next is not null)
                return _fadeDone ? AfterDarkening(next) : next;
            if (_fadeDone)
                Doing = Phase.Preparing;
            return this;
        }

        if (_fadeDone)
            return AfterBrightening(next);
        if (next is not null)
            return next;
        return SavedBeneath ? _playing : this;
    }

    /// <summary>
    /// What play began on the update the darkening went black goes on from the black screen, as on the cartridge: a
    /// time up at its fade to black, with no white-out, and a door at the step after its first, so an elevator's door
    /// has no wait. Anything else is handed over as it is.
    /// </summary>
    private GameMode AfterDarkening(GameMode next)
    {
        if (next is TimeUpMode timeUp)
            timeUp.BeginAtBlackOut();
        else if (next is DoorTransitionMode)
            ElevatorJourney.Of(Session).Disarm();
        return next;
    }

    /// <summary>
    /// On the update the brightening is done play is its own again over whatever that update began, as on the
    /// cartridge: a door entered stays entered and is gone through at the end of the next update, and a time up is
    /// asked for again on the next update only on Zebes, as the escape does there. Anything else is handed over.
    /// </summary>
    private GameMode AfterBrightening(GameMode? next)
    {
        if (next is DoorTransitionMode or TimeUpMode)
        {
            // The mode play made has not taken control, and play names what it stood for again.
            next.Free();
            return _playing;
        }

        return next ?? _playing;
    }

    /// <summary>Sets the screen so dark, with the wait before the first step of the fade from there.</summary>
    private void BeginFade(int dark) => Session.Darkness.Restart(dark, Data().Fade.Wait);

    /// <summary>Plays one update of the fade of the whole screen, a level at a time after its wait, and says whether it is done.</summary>
    private bool StepFade(bool darker) => darker ? Session.Darkness.Darken() : Session.Darkness.Brighten();

    /// <summary>Shows the page as dark as its turn has it. The whole screen's darkness is the session's, drawn over it.</summary>
    private void ShowDarkness() => (_fade ?? throw NotShown()).Cover(_pageDark, _levels);

    /// <summary>Builds the pause screen under the black, on its map page, and puts the strip across the top of play over it.</summary>
    private void Prepare()
    {
        PauseData data = Data();
        _layer = new ScreenLayer { Name = "Screen", Layer = 10 };
        AddChild(_layer);
        var backdrop = new ScreenCover { Name = "Backdrop", Color = new Color(data.Backdrop) };
        _layer.AddChild(backdrop);
        _frame = new Node2D { Name = "Frame" };
        _layer.AddChild(_frame);

        // The map lies in the plane of the backdrop's picture, whose opening it shows through, about where Samus is.
        // A room that is in no area has no map to show, and the screen is then its equipment page alone.
        Room room = _playing.Room;
        PauseMapData map = data.Map;
        RoomPlace place = room.Place;
        bool hasMap = place.Area.Length > 0;
        (_shownArea, _switchingTo) = ("", "");
        if (hasMap)
        {
            // On the whole world's map where it lies on one (#4928), as far from her area's own as it lies.
            _here = (Maps.AreaMaps.ShownCell(Session, place)
                + new Vector2I(Samus.Position.X.Whole / room.MapCellSize.X, Samus.Position.Y.Whole / room.MapCellSize.Y)) * map.Cell;
            ShowMap(place.Area);
        }

        _page = new Node2D { Name = "Page" };
        _layer.AddChild(_page);
        _marks = new Node2D { Name = "Marks" };
        _layer.AddChild(_marks);
        if (_playing.Hud is { } hud)
        {
            _hudLayer = hud.Layer;
            hud.Layer = _layer.Layer + 1;
        }

        (_look, _lookLeft) = (0, map.Highlight.FirstUpdates);
        foreach ((string way, _, _) in ScrollingMap.Ways)
        {
            PlacedPicturesData arrow = Arrow(way);
            var sprite = new Sprite2D
            {
                Name = $"Arrow{way}", Centered = false, Position = new Vector2(arrow.X, arrow.Y), Visible = false,
                TextureFilter = CanvasItem.TextureFilterEnum.Nearest,
            };
            _marks.AddChild(sprite);
            _arrows[way] = sprite;
        }

        ShowHighlight();

        // The sign of where Samus is shows its first look from the start.
        _indicator = CinematicSprite.Of(Session.Content, ContentLibrary.Made(DataFile, () => FrameTimeline.From(map.Indicator)), PixelPosition.Origin);
        _indicator.Name = "Here";
        _marks.AddChild(_indicator);
        _indicator.Step();

        bool onMap = hasMap && !_onEquipment;
        _lit = onMap ? Lit.OnMapPage : Lit.OnEquipmentPage;
        ShowFrame();
        ChooseFirst();
        ShowPage(onMap);
    }

    /// <summary>
    /// Lays the map of the area <paramref name="name"/> behind the page, where any map shown before lay, and puts its
    /// backdrop up: Samus's own area's about where she is, another's about its middle (#3032).
    /// </summary>
    private void ShowMap(string name)
    {
        PauseData data = Data();
        PauseMapData map = data.Map;
        CanvasLayer layer = _layer ?? throw NotShown();
        Area area = ReadArea(name);
        PlacedPictureData picture = BackdropOf(name);
        var plane = new Vector2I(picture.X, picture.Y);
        Vector2I here = name == _playing.Room.Place.Area ? _here : ScrollingMap.MiddleOf(map, area, Session.Progress);
        ScrollingMap shown = ScrollingMap.Of(map, area, Session.Progress, Session.Content, Session.Text, plane, plane, here);
        shown.Reveal(Assists.TesterAssists.Of(Session).Now(Session).MapReveal);
        if (_map is { } old)
        {
            int place = old.GetIndex();
            layer.RemoveChild(old);
            old.QueueFree();
            layer.AddChild(shown);
            layer.MoveChild(shown, place);
        }
        else
        {
            layer.AddChild(shown);
        }

        (_map, _shownArea) = (shown, name);
    }

    /// <summary>The map shown for the area <paramref name="name"/>, as the world lies: the whole world's where it lies on one (#4928).</summary>
    private Area ReadArea(string name) => Maps.AreaMaps.Shown(Session, Data().AreaFolder, name);

    /// <summary>
    /// The area whose map the map page switches to from the one it shows (#3032), as VARIA's map switches: the next of
    /// the areas switched between, Zebes's in the cartridge's order, not Ceres (#4521), round to the first after the
    /// last, of which some place has been explored and whose map has cells; empty when there is none but the one shown,
    /// and where the world lies on one map, which shows every area (#4928).
    /// </summary>
    private string NextArea()
    {
        if (Session.Layout.JoinedAt.ContainsKey(_shownArea))
            return "";
        List<string> areas = Data().SwitchedAreas;
        int from = areas.IndexOf(_shownArea);
        for (int step = 1; step < areas.Count; step++)
        {
            string area = areas[(from + step) % areas.Count];
            if (Session.Progress.Explored.Any(found => found.Area == area) && ReadArea(area).Cells.Count > 0)
                return area;
        }

        return "";
    }

    /// <summary>Takes the pause screen away under the black, and puts the strip across the top of play back where it was.</summary>
    private void Restore()
    {
        // What the pages switched on or off is put right about her before play shows again.
        (Session.Player as global::Game.Samus)?.ReconcileAfterPause();

        // The pause is over: a station that held her through it lets her go. So does any other that has hold of her,
        // as the cartridge's unpause lets go of whoever a station holds, whatever paused the game: the station's work
        // goes on without her.
        Session.EndPause();
        if (Session.Player.State is UsingStationState)
            Session.Player.Release();
        if (_playing.Hud is { } hud)
            hud.Layer = _hudLayer;
        CanvasLayer layer = _layer ?? throw NotShown();
        RemoveChild(layer);
        layer.QueueFree();
        (_layer, _frame, _page, _marks, _map, _indicator, _selector, _reserveArrow) = (null, null, null, null, null, null, null, null);
        _arrows.Clear();
    }

    /// <summary>The options menu, laid over the screen as it stands, the room being played named on its debug page.</summary>
    private Menus.OptionsMenuMode OpenOptions() => Menus.OptionsMenuMode.Over(this, _playing.Room.SceneFilePath);

    /// <summary>
    /// Plays one update of the screen in use, and says what it comes to. A page being turned takes nothing from the
    /// player. The map page looks for the turn to the equipment, then to the options, then for leaving, then moves the
    /// map; the equipment page plays its selector and switches first, then looks for the turn to the map and to the
    /// options, and for leaving. The pages turn in a ring, map, equipment, options (#4438): forward with R and back
    /// with L, the turns the cartridge makes kept as it makes them, so that only presses it does nothing with turn to
    /// the options; where the area has no map the ring is the equipment and the options alone.
    /// </summary>
    private InUse StepInUse(GameInput input)
    {
        StepAnimations(inUse: true);
        StepHeldRepeat(input);
        if (_showsMap && _turn == PageTurn.None)
        {
            foreach ((string way, _, _) in ScrollingMap.Ways)
                _arrows[way].Visible = Map().CanScroll(way);
        }

        if (StepPageTurn() is { } turning)
            return turning;
        // Item select mapped to the confirm button is confirm here: the equipment page's switch, the map page's A.
        if (Actions.AsksItemSelectInMenu(input))
            return InUse.OpensDebug;
        bool forward = _repeating.Contains(OnButton(Controls.R)) || PressedOn(input, _sides?.Right);
        bool back = _repeating.Contains(OnButton(Controls.L)) || PressedOn(input, _sides?.Left);
        if (_showsMap)
        {
            if (forward)
                BeginPageTurn(Lit.OnEquipmentPage);
            else if (back)
                BeginPageTurn(Lit.OnOptionsPage);
            bool leaving = Leaves(input);

            // VARIA's switch to the map of another area explored (#3032), on the cartridge's A, which the map page has
            // no other use for. It
            // takes a turn of the page, through which the cartridge takes no press, so it is set aside where play is
            // held to the cartridge's.
            if (!leaving && _turn == PageTurn.None && !CartridgePlay.Holds(Session) && _repeating.Contains(OnButton(Controls.A))
                && NextArea() is { Length: > 0 } next)
            {
                BeginAreaSwitch(next);
                return InUse.Stays;
            }

            if (Map().StepScroll(input))
                Sound(sounds => sounds.Scroll);
            PlaceIndicator();
            return leaving ? InUse.Leaves : InUse.Stays;
        }

        StepEquipment(input);
        if (back && _map is not null)
            BeginPageTurn(Lit.OnMapPage);
        else if (forward || back)
            BeginPageTurn(Lit.OnOptionsPage);
        return Leaves(input) ? InUse.Leaves : InUse.Stays;
    }

    /// <inheritdoc/>
    /// <remarks>The pointer pressed on the middle of the options page's bar, its EXIT and START (#4848).</remarks>
    public bool LeavesFromOptions(GameInput input) => PressedOn(input, _optionsSides?.Exit);

    /// <summary>From the options, R turns forward and L back, with the sound of a page turning.</summary>
    public bool? TurnsFromOptions(GameInput input)
    {
        ArgumentNullException.ThrowIfNull(input);
        bool forward = input.WasPressed(OnButton(Controls.R)) || PressedOn(input, _optionsSides?.Right);
        if (!forward && !input.WasPressed(OnButton(Controls.L)) && !PressedOn(input, _optionsSides?.Left))
            return null;
        Sound(sounds => sounds.Page);
        return forward;
    }

    /// <summary>
    /// The turn from the options, which have darkened as a page does, goes on as a turn of this screen's pages: the page
    /// turned to is put in place over a black update and brightens. Forward is the map, back the equipment, either the
    /// equipment where the area has no map; with neither, the page the options were turned to from.
    /// </summary>
    public GameMode TurnedFromOptions(bool? forward)
    {
        bool toMap = forward is { } way ? way && _map is not null : _showsMap;
        _lit = toMap ? Lit.OnMapPage : Lit.OnEquipmentPage;
        ShowFrame();
        (_turn, _pageDark) = (PageTurn.Loading, _levels);
        ShowDarkness();
        return this;
    }

    /// <inheritdoc/>
    public Menus.PageFade PageFade
    {
        get
        {
            PauseFadeData fade = Data().Fade;
            return new Menus.PageFade(fade.Levels, fade.Wait, fade.PageOutWait);
        }
    }

    /// <summary>
    /// Start on the options leaves for play: the screen is dark from the options' own fade, so the pause goes straight
    /// to restoring play under the dark, the leave's sound heard, and brightens into it (#4571).
    /// </summary>
    public GameMode ResumesPlayFromOptions()
    {
        Sound(sounds => sounds.Leave);
        BeginFade(dark: Session.Darkness.Levels);
        Doing = Phase.Restoring;
        return this;
    }

    /// <summary>
    /// Works out which of the actions held count as repeating this update: those held, and not newly pressed, once
    /// what is held so has stayed the same for more updates than the delay, and on every update after until it changes.
    /// </summary>
    private void StepHeldRepeat(GameInput input) => Session.Service<PauseHeldButtons>().Take(input, Data().HeldRepeatDelay);

    /// <summary>
    /// The action of play on one of the cartridge's buttons. The pages are turned by its own L and R, whatever the player
    /// has put on them, as the cartridge reads those buttons themselves: each carries one action of play, held while it
    /// is held.
    /// </summary>
    private GameAction OnButton(string control) => Actions.Play.Single(action => Session.Options.ControlOf(action.Name) == control);

    /// <summary>
    /// Whether pause, held long enough, or the pointer pressed on the middle of the bar, its EXIT and START (#4848), leaves
    /// the screen; the buttons then show only the way out lit.
    /// </summary>
    private bool Leaves(GameInput input)
    {
        if (!_repeating.Contains(GameAction.Pause) && !PressedOn(input, _sides?.Exit))
            return false;
        Sound(sounds => sounds.Leave);
        _lit = Lit.Leaving;
        ShowFrame();
        return true;
    }

    /// <summary>Begins the turn to the other page: its button is lit at once, and the page showing begins to darken.</summary>
    private void BeginPageTurn(Lit lit)
    {
        Sound(sounds => sounds.Page);
        _lit = lit;
        ShowFrame();
        BeginPageFadeOut();
    }

    /// <summary>
    /// Begins the switch of the map page to the map of <paramref name="area"/> (#3032), as VARIA's is: the cursor's
    /// sound, the page darkening as for a turn, the other map put in its place, and the page brightening again.
    /// </summary>
    private void BeginAreaSwitch(string area)
    {
        Sound(sounds => sounds.Move);
        _switchingTo = area;
        BeginPageFadeOut();
    }

    /// <summary>Begins the darkening of the page showing, as a turn of the page begins.</summary>
    private void BeginPageFadeOut()
    {
        _turn = PageTurn.FadingOut;
        (_pageDark, _fadeWaitLeft) = (0, Data().Fade.PageOutWait);
    }

    /// <summary>
    /// Plays one update of a page being turned, and says what it comes to, or nothing where no page is being turned: the
    /// page showing darkens a level after each wait, the other page is put in place over one black update, and that
    /// brightens a level after each wait. The options are a page put in place as the others are, and brighten by
    /// themselves.
    /// </summary>
    private InUse? StepPageTurn()
    {
        PauseFadeData fade = Data().Fade;
        switch (_turn)
        {
            case PageTurn.None:
                return null;

            case PageTurn.FadingOut:
                if (StepPageFade(darker: true, fade.PageOutWait))
                    _turn = PageTurn.Loading;
                return InUse.Stays;

            case PageTurn.Loading:
                if (_lit == Lit.OnOptionsPage)
                {
                    _turn = PageTurn.None;
                    return InUse.TurnsToOptions;
                }

                if (_switchingTo.Length > 0)
                {
                    ShowMap(_switchingTo);
                    _switchingTo = "";
                    ShowFrame();
                }
                else if (_lit == Lit.OnEquipmentPage)
                {
                    ChooseFirst();
                }

                ShowPage(map: _lit == Lit.OnMapPage);
                _turn = PageTurn.FadingIn;
                _fadeWaitLeft = fade.Wait;
                return InUse.Stays;

            case PageTurn.FadingIn:
                if (StepPageFade(darker: false, fade.Wait))
                    _turn = PageTurn.None;
                return InUse.Stays;

            default:
                throw new InvalidOperationException($"A page of the pause screen is being turned as {_turn}, which is no way to turn one.");
        }
    }

    /// <summary>Plays one update of the fade of a page being turned, and says whether it is done.</summary>
    private bool StepPageFade(bool darker, int wait)
    {
        if (_fadeWaitLeft > 0)
        {
            _fadeWaitLeft--;
        }
        else
        {
            _fadeWaitLeft = wait;
            _pageDark = Math.Clamp(_pageDark + (darker ? 1 : -1), 0, _levels);
            ShowDarkness();
        }

        return _pageDark == (darker ? _levels : 0);
    }

    /// <summary>
    /// Moves on what the screen shows moving, once an update. The highlight goes round only while the screen is in
    /// use, and sounds as it comes round; the arrows hide, to be shown again by the map page in use; the sign of
    /// where Samus is plays on the map page, the selector on the equipment page.
    /// </summary>
    private void StepAnimations(bool inUse)
    {
        foreach (Sprite2D arrow in _arrows.Values)
            arrow.Visible = false;
        if (inUse)
            StepHighlight();
        if (_showsMap)
        {
            _indicator?.Step();
            return;
        }

        StepSelector();
        ShowReserveArrow();

        // A tank of her reserves that is nearly empty flickers, and the page is shown again each time it changes.
        ReserveBarData bar = Data().Equipment.Reserve.Bar;
        if (FlickeringSteps(bar) is not null && Session.Clock.ShortUpdates % bar.FlickerUpdates == 0)
            ShowEquipment();
    }

    /// <summary>Moves the highlight on by an update: each look lasts its own while, and it sounds as it comes round to the first.</summary>
    private void StepHighlight()
    {
        if (--_lookLeft > 0)
            return;
        List<int> updates = Data().Map.Highlight.Updates;
        _look++;
        if (_look == updates.Count)
        {
            _look = 0;
            Sound(sounds => sounds.Highlight);
        }

        _lookLeft = updates[_look];
        ShowHighlight();
    }

    /// <summary>Shows every arrow in the highlight's look.</summary>
    private void ShowHighlight()
    {
        foreach ((string way, Sprite2D arrow) in _arrows)
            arrow.Texture = Session.Content.LoadTexture(Arrow(way).Pictures[_look]);
    }

    /// <summary>Plays one update of the equipment page: the selector moves, and confirm switches or pours.</summary>
    private void StepEquipment(GameInput input)
    {
        if (_controls.Count == 0)
            return;
        string before = _chosen;

        // The pointer marks the thing it moves onto, as the directions move the selector there, and a press switches it
        // too, by the rules of its own column (#4627).
        (int? pointed, bool taken) = input.Pointer.Asks(LineAt(input.Pointer));
        if (pointed is { } line && _controls[line].Equipment != _chosen)
            Select(_controls[line].Equipment);

        // A tap flashes what it takes, and takes it once the flash has played (#4838).
        taken = _tapTake.Taken(taken, input.Pointer.Tapped, () => TapFlash.Over(
            _selector?.GetParent() ?? throw NotShown(), LineArea(_controls[pointed ?? throw new InvalidOperationException("A tap took no line.")])));
        Line chosen = Chosen();
        bool confirm = input.WasPressed(GameAction.Confirm) || taken;
        bool changed = false;
        if (chosen.Group == ReserveGroup)
        {
            // Her reserves answer to confirm before the selector moves off them.
            changed = StepReserves(confirm, chosen);
            MoveSelector(input, Chosen());
        }
        else
        {
            // Anything else is switched after the selector has moved: a press on the update it moves switches what it
            // moved onto, by the rules of the column it came from.
            MoveSelector(input, chosen);
            if (confirm && !(chosen.Group == "beams" && _columns["beams"].All(beam => !beam.Had)))
            {
                Line target = Chosen();
                Sound(sounds => sounds.Switch);
                if (target.Group != ReserveGroup)
                {
                    Switch(target.Equipment, keepsBeamsApart: chosen.Group == "beams");
                    changed = true;
                }
            }
        }

        if (changed)
            _playing.Hud?.Refresh(Session, _playing.Room);
        if (changed || _chosen != before)
            ShowEquipment();
    }

    /// <summary>
    /// Plays one update of her reserves under the selector, and says whether anything of hers changed. On the line of
    /// how they refill, confirm changes it. On the pouring line, confirm starts the pouring, which then goes on every
    /// update the selector is there: a part of her reserves goes into her energy, with a sound every so often, until
    /// she is full or they have run out; either way they are then empty and the selector goes back to the line above.
    /// </summary>
    private bool StepReserves(bool confirm, Line chosen)
    {
        Inventory inventory = Samus.Inventory;
        if (chosen.Equipment == ReserveMode)
        {
            if (!confirm || inventory.Capacity(Amounts.ReserveEnergy) == 0)
                return false;
            Sound(sounds => sounds.Mode);
            inventory.Switch(Equipment.ReserveTank, !inventory.IsOn(Equipment.ReserveTank));
            return true;
        }

        int every = Data().Sounds.PourEvery;
        if (_pourLeft is not { } left)
        {
            if (!confirm)
                return false;
            left = (inventory.Amount(Amounts.ReserveEnergy) + every - 1) / every * every;
        }

        if (left % every == 0)
            Sound(sounds => sounds.Pour);
        _pourLeft = Math.Max(0, left - 1);

        int pour = Data().Equipment.Reserve.PourPerUpdate;
        int energy = inventory.Amount(Inventory.Energy) + pour, most = inventory.Capacity(Inventory.Energy);
        if (energy < most)
        {
            // Her reserves may fall short of a whole pouring; what they lack comes back off her energy.
            int reserves = inventory.Amount(Amounts.ReserveEnergy) - pour;
            if (reserves > 0)
            {
                inventory.Restore(Inventory.Energy, energy);
                inventory.Restore(Amounts.ReserveEnergy, reserves);
                return true;
            }

            energy += reserves;
        }

        inventory.Restore(Inventory.Energy, Math.Min(energy, most));
        inventory.Restore(Amounts.ReserveEnergy, 0);
        _pourLeft = null;
        _chosen = ReserveMode;
        return true;
    }

    /// <summary>
    /// Moves the selector as the directions pressed send it. It goes up and down its own
    /// column, passing what she has not got; off the end of a column, or sent across, it goes where the page has that
    /// column lead: from the beams up to her reserves and right to the suits or, failing them, the boots; from the
    /// suits down to the boots and left to her reserves or the beams; from the boots up to the suits and left to the
    /// last beam or her reserves; from her reserves down to the beams and right to the suits or the boots.
    /// </summary>
    private void MoveSelector(GameInput input, Line chosen)
    {
        bool left = input.WasAsked(GameAction.MenuLeft), right = input.WasAsked(GameAction.MenuRight);
        bool up = input.WasAsked(GameAction.MenuUp), down = input.WasAsked(GameAction.MenuDown);
        Inventory inventory = Samus.Inventory;
        if (chosen.Group == ReserveGroup)
        {
            if (right)
            {
                if (down || !SelectFrom("suits", 0, 1))
                    SelectFrom("boots", 0, 1);
            }
            else if (up)
            {
                if (chosen.Equipment != ReserveMode)
                    Select(ReserveMode);
            }
            else if (down)
            {
                // The pouring line is there only while her reserves do not refill by themselves.
                if (chosen.Equipment == ReserveTransfer || inventory.IsOn(Equipment.ReserveTank))
                {
                    SelectFrom("beams", 0, 1);
                }
                else if (inventory.Amount(Amounts.ReserveEnergy) == 0)
                {
                    // With nothing to pour, the selector only passes the pouring line on its way to the beams.
                    _chosen = ReserveTransfer;
                    SelectFrom("beams", 0, 1);
                }
                else
                {
                    Select(ReserveTransfer);
                }
            }

            return;
        }

        string group = chosen.Group;
        int place = _columns[group].FindIndex(entry => entry.Equipment == chosen.Equipment);
        switch (group)
        {
            case "beams":
                if (right)
                {
                    int entry = up ? 0 : _columns["suits"].FindIndex(suit => suit.Equipment == Data().Equipment.BeamsRightEnters);
                    if (!SelectFrom("suits", entry, 1) && !up)
                        SelectFrom("boots", 0, 1);
                }
                else if (down)
                {
                    SelectFrom(group, place + 1, 1);
                }
                else if (up && !SelectFrom(group, place - 1, -1))
                {
                    SelectReserves();
                }

                break;
            case "suits":
                if (left)
                {
                    if (down || !SelectReserves())
                        SelectFrom("beams", 0, 1);
                }
                else if (up)
                {
                    SelectFrom(group, place - 1, -1);
                }
                else if (down && !SelectFrom(group, place + 1, 1))
                {
                    SelectFrom("boots", 0, 1);
                }

                break;
            case "boots":
                if (left)
                {
                    if (up || !SelectFrom("beams", _columns["beams"].Count - 1, -1))
                        SelectReserves();
                }
                else if (down)
                {
                    SelectFrom(group, place + 1, 1);
                }
                else if (up && !SelectFrom(group, place - 1, -1))
                {
                    SelectFrom("suits", _columns["suits"].Count - 1, -1);
                }

                break;
            default:
                throw new InvalidOperationException($"The pause screen's equipment has no column \"{group}\".");
        }
    }

    /// <summary>
    /// The line the pointer stands on, by its place among the lines shown, if it is one the selector can be moved onto:
    /// within what the selector draws about it, in the first look of its column's selector, and for a line of her
    /// reserves, whose selector is a mark beside it, the line's own words as well; where two such places meet, the one
    /// whose middle it is nearest.
    /// </summary>
    private int? LineAt(Pointer pointer)
    {
        if (_selector?.GetParent() is not Node2D equipment || pointer.On(equipment) is not { } at)
            return null;
        int? nearest = null;
        float nearestFar = float.MaxValue;
        for (int line = 0; line < _controls.Count; line++)
        {
            Line shown = _controls[line];
            if (!CanSelect(shown))
                continue;
            Rect2 area = LineArea(shown);
            float far = at.DistanceSquaredTo(area.GetCenter());
            if (area.HasPoint(at) && far < nearestFar)
                (nearest, nearestFar) = (line, far);
        }

        return nearest;
    }

    /// <summary>
    /// Where <paramref name="line"/> stands on the equipment page: within what the selector draws about it, in the first
    /// look of its column's selector, and for a line of her reserves its own words as well.
    /// </summary>
    private Rect2 LineArea(Line line)
    {
        List<PlacedPictureData> looks = Data().Equipment.Selector.Looks.TryGetValue(line.Group, out List<PlacedPictureData>? found) ? found
            : throw new ContentException(DataFile, $"gives the selector no looks in the column \"{line.Group}\".");
        PlacedPictureData look = looks[0];
        Rect2I drawn = ContentLibrary.PixelsOf(Session.Content.LoadTexture(look.Picture)).GetUsedRect();
        var area = new Rect2(new Vector2(line.Selector.X + look.X, line.Selector.Y + look.Y) + drawn.Position, drawn.Size);
        return line.Group == ReserveGroup ? area.Merge(PlaceOf(ReserveWords(line))) : area;
    }

    /// <summary>The words of a line of her reserves: how they refill, as they now do, or the pouring line's.</summary>
    private PlacedPictureData ReserveWords(Line line)
    {
        ReserveData reserve = Data().Equipment.Reserve;
        return line.Equipment == ReserveTransfer ? reserve.Tank : Samus.Inventory.IsOn(Equipment.ReserveTank) ? reserve.Auto : reserve.Manual;
    }

    /// <summary>Where a picture the data places lies: its corner and its size.</summary>
    private Rect2 PlaceOf(PlacedPictureData placed) => new(At(placed), Session.Content.LoadTexture(placed.Picture).GetSize());

    /// <summary>
    /// Whether the selector can be moved onto <paramref name="line"/>, as the directions move it: not onto the beams while
    /// the hyper beam closes them, nor onto the pouring line with nothing to pour.
    /// </summary>
    private bool CanSelect(Line line) => line.Group switch
    {
        "beams" => !_beamsClosed,
        ReserveGroup => line.Equipment != ReserveTransfer || Samus.Inventory.Amount(Amounts.ReserveEnergy) > 0,
        _ => true,
    };

    /// <summary>
    /// Whether the pointer was pressed on <paramref name="side"/> of the bar, where it shows one; a tap there flashes it
    /// (#4838), on what the bar stands on, as the bar is shown anew as the page turns.
    /// </summary>
    private static bool PressedOn(GameInput input, Control? side)
    {
        if (!input.Pointer.Pressed || side is not { } shown || !shown.IsVisibleInTree() || !input.Pointer.IsOver(shown, new Rect2(Vector2.Zero, shown.Size)))
            return false;
        if (input.Pointer.Tapped && shown.GetParent() is Node2D bar)
            TapFlash.Over(bar.GetParent(), new Rect2(bar.Position + shown.Position, shown.Size));
        return true;
    }

    /// <summary>
    /// Puts the selector on the first thing she has in a column, looking from a place in it up or down, and says
    /// whether there was one. The beams are closed while she has the hyper beam. Looking down the suits past one she
    /// has not got never finds the last of them, as the old game's search does not.
    /// </summary>
    private bool SelectFrom(string group, int start, int step)
    {
        List<(string Equipment, bool Had)> column = _columns[group];
        if (group == "beams" && _beamsClosed)
            return false;
        for (int place = start; place >= 0 && place < column.Count; place += step)
        {
            if (!column[place].Had)
            {
                if (group == "suits" && step > 0 && place + step >= column.Count - 1)
                    return false;
                continue;
            }

            Select(column[place].Equipment);
            return true;
        }

        return false;
    }

    /// <summary>Puts the selector on the first line of her reserves, if she has any, and says whether she has.</summary>
    private bool SelectReserves()
    {
        if (Samus.Inventory.Capacity(Amounts.ReserveEnergy) == 0)
            return false;
        Select(ReserveMode);
        return true;
    }

    /// <summary>Puts the selector on a line, with the sound of it moving.</summary>
    private void Select(string line)
    {
        _chosen = line;
        Sound(sounds => sounds.Move);
    }

    /// <summary>The line the selector is on.</summary>
    private Line Chosen() => _controls.Find(line => line.Equipment == _chosen)
        ?? throw new InvalidOperationException($"The pause screen's selector is on \"{_chosen}\", which the page does not show.");

    /// <summary>Puts the selector where it lies as the equipment page is come to: on her reserves if she has any, else on the first thing she has.</summary>
    private void ChooseFirst()
    {
        Inventory inventory = Samus.Inventory;
        _chosen = ReserveMode;
        if (inventory.Capacity(Amounts.ReserveEnergy) > 0)
            return;
        // As in the old game it may start on a beam she has though the hyper beam closes the beams.
        foreach (EquipmentControlData control in Data().Equipment.Controls)
        {
            if (!inventory.Owns(control.Equipment))
                continue;
            _chosen = control.Equipment;
            return;
        }
    }

    /// <summary>Whether she has what a control switches, and it can be switched: the beams cannot while she has the hyper beam.</summary>
    private bool Has(EquipmentControlData control)
    {
        Inventory inventory = Samus.Inventory;
        PauseEquipmentData page = Data().Equipment;
        bool closed = inventory.IsOn(Equipment.HyperBeam) && control.Side == page.HyperSide && control.Beam;
        return inventory.Owns(control.Equipment) && !closed;
    }

    /// <summary>Shows the backdrop of the area, the page's frame and its buttons, lit as they now are.</summary>
    private void ShowFrame()
    {
        PauseData data = Data();
        Node2D frame = _frame ?? throw NotShown();
        foreach (Node child in frame.GetChildren())
        {
            frame.RemoveChild(child);
            child.QueueFree();
        }

        if (_shownArea.Length > 0)
            Show(BackdropOf(_shownArea), parent: frame);

        // As the screen is left only the way out is lit; until then each side names the page its button turns to.
        _sides = null;
        if (_lit == Lit.Leaving)
        {
            foreach (PlacedPictureData picture in data.Frame)
                Show(picture, parent: frame);
            foreach ((string name, PauseButtonData button) in data.Buttons)
            {
                Show(button, name == "exit" ? button.Lit : button.Dim, frame);
                if (name == "exit")
                    ShowWords(frame, At(button), button.LitWords);
            }
            return;
        }

        (Named left, Named right) = Sides(_lit);
        _sides = ShowBar(frame, Vector2.Zero, left, right);
    }

    /// <summary>
    /// The pages L and R turn to from the page <paramref name="lit"/> names: from the map, L back to the options and R
    /// on to the equipment; from the equipment, L back to the map (or the options where there is no map) and R on to
    /// the options; from the options, L back to the equipment and R on to the map, or to the equipment where there is
    /// none (#4438).
    /// </summary>
    private (Named Left, Named Right) Sides(Lit lit) => lit switch
    {
        Lit.OnMapPage => (Named.Options, Named.Equipment),
        Lit.OnEquipmentPage => (_map is not null ? Named.Map : Named.Options, Named.Options),
        Lit.OnOptionsPage => (Named.Equipment, _map is not null ? Named.Map : Named.Equipment),
        _ => throw new InvalidOperationException($"The pause screen's bar names no pages to turn to as {lit}."),
    };

    /// <inheritdoc/>
    public Node2D OptionsBar()
    {
        int top = Data().Frame.Min(picture => picture.Y);
        var bar = new Node2D { Name = "Bar", Position = new Vector2(0, top) };
        (Named left, Named right) = Sides(Lit.OnOptionsPage);
        _optionsSides = ShowBar(bar, new Vector2(0, -top), left, right);
        return bar;
    }

    /// <inheritdoc/>
    public OptionsPageData OptionsPictures => Data().OptionsPage;

    /// <inheritdoc/>
    public Color Backdrop => new(Data().Backdrop);

    /// <summary>
    /// Shows the bar in <paramref name="parent"/>, moved by <paramref name="offset"/>: the way out lit, and at the
    /// side of L and of R the page each turns to, lit; and says where its three parts lie, which the pointer presses
    /// (#4627, #4848): its left, L and the page beside it, up to that page's button's end; its right, from the other
    /// side's button to R; and its middle between them, EXIT and START.
    /// </summary>
    private (Control Left, Control Exit, Control Right) ShowBar(Node2D parent, Vector2 offset, Named left, Named right)
    {
        PauseData data = Data();
        foreach (PlacedPictureData picture in data.Frame)
            Place(parent, picture.Picture, At(picture) + offset);
        Place(parent, Button("exit").Lit, At(Button("exit")) + offset);
        ShowWords(parent, At(Button("exit")) + offset, Button("exit").LitWords);
        ShowSide(parent, At(Button("map")) + offset, left);
        ShowSide(parent, At(Button("samus")) + offset, right);

        Rect2 bar = data.Frame.Select(picture => new Rect2(At(picture), Session.Content.LoadTexture(picture.Picture).GetSize()))
            .Aggregate((all, picture) => all.Merge(picture));
        float leftEnd = Button("map").X + Session.Content.LoadTexture(Button("map").Lit).GetWidth(), rightStart = Button("samus").X;
        Control Part(string name, float from, float to)
        {
            var part = new Control
            {
                Name = name, Position = new Vector2(from, bar.Position.Y) + offset, Size = new Vector2(to - from, bar.Size.Y),
                MouseFilter = Control.MouseFilterEnum.Ignore,
            };
            parent.AddChild(part);
            return part;
        }

        return (Part($"{left}Side", bar.Position.X, leftEnd), Part("ExitSide", leftEnd, rightStart), Part($"{right}Side", rightStart, bar.End.X));
    }

    /// <summary>
    /// Shows at <paramref name="at"/>, a side of the bar, the lit button of the page <paramref name="named"/>: the map's,
    /// the equipment's, or the options page's CONFIG (<see cref="OptionsButton"/>).
    /// </summary>
    private void ShowSide(Node2D parent, Vector2 at, Named named)
    {
        if (named == Named.Options)
        {
            Place(parent, OptionsButton, at);
            parent.AddChild(new Label
            {
                Name = "Config", Text = Session.Text.Get("pause_config"), LabelSettings = OptionsButtonLetters, Position = at + OptionsButtonWords,
                TextureFilter = CanvasItem.TextureFilterEnum.Nearest, MouseFilter = Control.MouseFilterEnum.Ignore,
            });
        }
        else
        {
            PauseButtonData button = Button(named == Named.Map ? "map" : "samus");
            Place(parent, button.Lit, at);
            ShowWords(parent, at, button.LitWords);
        }
    }

    private static Vector2 At(PlaceData placed) => new(placed.X, placed.Y);

    /// <summary>The bar's button named <paramref name="name"/>.</summary>
    private PauseButtonData Button(string name) => Data().Buttons.TryGetValue(name, out PauseButtonData? button)
        ? button
        : throw new ContentException(DataFile, $"gives its bar no button \"{name}\".");

    /// <summary>The backdrop of the area <paramref name="name"/>.</summary>
    private PlacedPictureData BackdropOf(string name) => Data().Backdrops.TryGetValue(name, out PlacedPictureData? backdrop)
        ? backdrop
        : throw new ContentException(DataFile, $"gives no backdrop for the area \"{name}\".");

    /// <summary>The map's arrow of the way <paramref name="way"/>.</summary>
    private PlacedPicturesData Arrow(string way) => Data().Map.Arrows.TryGetValue(way, out PlacedPicturesData? arrow)
        ? arrow
        : throw new ContentException(DataFile, $"gives the map no arrow \"{way}\".");

    /// <summary>Puts <paramref name="picture"/> in <paramref name="parent"/> with its corner at <paramref name="at"/>.</summary>
    private void Place(Node2D parent, string picture, Vector2 at) => Place(parent, Session.Content.LoadTexture(picture), at);

    /// <summary>Puts <paramref name="texture"/> in <paramref name="parent"/> with its corner at <paramref name="at"/>.</summary>
    private static void Place(Node2D parent, Texture2D texture, Vector2 at) => parent.AddChild(new Sprite2D
    {
        Texture = texture, Centered = false, Position = at, TextureFilter = CanvasItem.TextureFilterEnum.Nearest,
    });

    /// <summary>Shows one of the two pages.</summary>
    private void ShowPage(bool map)
    {
        PauseData data = Data();
        Node2D page = _page ?? throw NotShown();
        _showsMap = map;
        foreach (Node child in page.GetChildren())
        {
            page.RemoveChild(child);
            child.QueueFree();
        }

        (_selector, _reserveArrow) = (null, null);
        (_marks ?? throw NotShown()).Visible = map;
        if (_map is not null)
            _map.Visible = map;
        if (map)
        {
            PlaceIndicator();
            return;
        }

        // The selector begins again on its first look each time the page is come to.
        (_selectorLook, _selectorLeft) = (0, data.Equipment.Selector.FirstUpdates);
        ShowEquipment();
    }

    /// <summary>The map behind the page.</summary>
    private ScrollingMap Map() => _map ?? throw new InvalidOperationException("The pause screen has no map: the room is in no area.");

    /// <summary>Puts the sign of where Samus is over her cell of the map, where the map now lies; it shows only on the map of her own area.</summary>
    private void PlaceIndicator()
    {
        if (_indicator is not { } indicator)
            return;
        indicator.Visible = _shownArea == _playing.Room.Place.Area;
        Vector2I here = Map().OnScreen(_here);
        indicator.Place = PixelPosition.FromWhole(here.X, here.Y);
        indicator.ShowPlace();
    }

    /// <summary>Shows the equipment page as her inventory now stands, with the selector where it is.</summary>
    private void ShowEquipment()
    {
        PauseEquipmentData page = Data().Equipment;
        Node2D shown = _page ?? throw NotShown();
        if (shown.GetNodeOrNull<Node2D>("Equipment") is { } old)
        {
            shown.RemoveChild(old);
            old.QueueFree();
        }

        var equipment = new Node2D { Name = "Equipment" };
        shown.AddChild(equipment);
        Inventory inventory = Samus.Inventory;
        Show(page.Base, parent: equipment);
        _controls.Clear();

        // Her reserves: with none, their place says so; with some, how they refill and how much they hold.
        ReserveData reserve = page.Reserve;
        int held = inventory.Amount(Amounts.ReserveEnergy);
        if (inventory.Capacity(Amounts.ReserveEnergy) == 0)
        {
            Show(reserve.Absent, parent: equipment);
        }
        else
        {
            bool auto = inventory.IsOn(Equipment.ReserveTank);
            Show(auto ? reserve.Auto : reserve.Manual, parent: equipment);
            Show(reserve.Tank, parent: equipment);
            // How much they hold, a figure at each of its places, the most significant first.
            List<PlaceData> places = reserve.FigurePlaces;
            PixelFont figures = PixelFont.Read(Session.Content, reserve.Figures);
            int divisor = 1;
            for (int place = 1; place < places.Count; place++)
                divisor *= 10;
            foreach (PlaceData place in places)
            {
                equipment.AddChild(new PixelText
                {
                    Name = "Figure", Font = figures, Text = (held / divisor % 10).ToString(System.Globalization.CultureInfo.InvariantCulture),
                    Position = At(place),
                });
                divisor /= 10;
            }

            // The bar: the full tanks, the one part filled, the empty ones, and the cap after the last.
            ReserveBarData bar = reserve.Bar;
            List<PlaceData> barPlaces = bar.Places;
            List<string> fills = bar.Fills;
            int perTank = bar.EnergyPerTank, perStep = bar.EnergyPerStep;
            int tank = 0;
            for (; tank < held / perTank; tank++)
                Show(barPlaces[tank], bar.Full, equipment);
            if (held % perTank != 0)
            {
                // One that is nearly empty shows its next step for a while and hides it for as long, by the game's clock.
                int steps = held % perTank / perStep;
                if (FlickeringSteps(bar) is { } flickering)
                    steps = flickering;
                Show(barPlaces[tank++], fills[steps], equipment);
            }

            for (; tank < inventory.Capacity(Amounts.ReserveEnergy) / perTank; tank++)
                Show(barPlaces[tank], fills[0], equipment);
            Show(barPlaces[tank], bar.EndCap, equipment);

            _controls.Add(new Line(ReserveMode, ReserveGroup, reserve.ModeSelector));
            if (!auto)
                _controls.Add(new Line(ReserveTransfer, ReserveGroup, reserve.TransferSelector));
        }

        // The hyper beam stands in the place of the beams, which cannot then be switched.
        bool hyper = inventory.IsOn(Equipment.HyperBeam);
        if (hyper)
            Show(page.Hyper, parent: equipment);
        _beamsClosed = hyper;
        _columns.Clear();
        foreach (EquipmentControlData control in page.Controls)
        {
            string name = control.Equipment, group = control.Group;
            if (!_columns.TryGetValue(group, out List<(string Equipment, bool Had)>? column))
                _columns[group] = column = [];
            // A beam the hyper beam closes is not shown and no search finds it, but the selector may start on it.
            bool owns = inventory.Owns(name);
            column.Add((name, owns));
            if (!owns)
                continue;
            if (Has(control))
            {
                bool on = inventory.IsOn(name);
                Show(control, on ? control.On : control.Off, equipment);
                ShowWords(equipment, At(control), on ? control.OnWords : control.OffWords);
            }
            _controls.Add(new Line(name, group, control.Selector));
        }

        string wireframe = (inventory.IsOn(Equipment.VariaSuit), inventory.IsOn(Equipment.HiJumpBoots)) switch
        {
            (false, false) => "plain",
            (false, true) => "hi_jump",
            (true, false) => "varia",
            (true, true) => "varia_hi_jump",
        };
        Show(page.Wireframes.TryGetValue(wireframe, out PlacedPictureData? shownWireframe)
            ? shownWireframe
            : throw new ContentException(DataFile, $"gives no wireframe \"{wireframe}\"."), parent: equipment);

        // The arrow of her reserves and the selector lie over the rest, and are shown anew as they change.
        _reserveArrow = new Sprite2D { Name = "ReserveArrow", Centered = false, TextureFilter = CanvasItem.TextureFilterEnum.Nearest };
        equipment.AddChild(_reserveArrow);
        _selector = new Sprite2D { Name = "Selector", Centered = false, TextureFilter = CanvasItem.TextureFilterEnum.Nearest };
        equipment.AddChild(_selector);

        // A line that is no longer shown, as the pouring line is not once her reserves refill by themselves, gives the selector to the first.
        if (_controls.Count > 0 && _controls.All(line => line.Equipment != _chosen))
            _chosen = _controls[0].Equipment;
        ShowReserveArrow();
        ShowSelector();
    }

    /// <summary>
    /// How many steps full the part-filled tank of her reserves shows now, when it is one that flickers: its next
    /// step for a while, then not for as long, by the game's clock. Null when no tank flickers.
    /// </summary>
    private int? FlickeringSteps(ReserveBarData bar)
    {
        Inventory inventory = Samus.Inventory;
        if (inventory.Capacity(Amounts.ReserveEnergy) == 0)
            return null;
        int rest = inventory.Amount(Amounts.ReserveEnergy) % bar.EnergyPerTank, perStep = bar.EnergyPerStep;
        int steps = rest / perStep;
        if (rest == 0 || rest % perStep == 0 || steps >= bar.FlickerBelowSteps)
            return null;
        // The flicker and the arrow's pulse go by the short count, which a door's scroll starts over.
        return Session.Clock.ShortUpdates / bar.FlickerUpdates % 2 == 0 ? steps + 1 : steps;
    }

    /// <summary>
    /// Shows the arrow of her reserves: as the page has it with none; pulsing while the selector is on the line of
    /// how they refill and they refill by themselves; lit while it is on the pouring line; dim otherwise.
    /// </summary>
    private void ShowReserveArrow()
    {
        if (_reserveArrow is not { } arrow)
            return;
        ReserveData reserve = Data().Equipment.Reserve;
        Inventory inventory = Samus.Inventory;
        PlaceData placed;
        string picture;
        if (inventory.Capacity(Amounts.ReserveEnergy) == 0)
        {
            placed = reserve.ArrowNone;
            picture = reserve.ArrowNone.Picture;
        }
        else if (_chosen == ReserveMode && inventory.IsOn(Equipment.ReserveTank))
        {
            ReserveArrowPulseData pulse = reserve.ArrowPulse;
            placed = pulse;
            picture = pulse.Pictures[Session.Clock.ShortUpdates / pulse.UpdatesEach % pulse.Pictures.Count];
        }
        else
        {
            PlacedPictureData shown = _chosen == ReserveTransfer ? reserve.ArrowLit : reserve.Arrow;
            placed = shown;
            picture = shown.Picture;
        }

        arrow.Visible = picture.Length > 0;
        if (!arrow.Visible)
            return;
        arrow.Texture = Session.Content.LoadTexture(picture);
        arrow.Position = new Vector2(placed.X, placed.Y);
    }

    /// <summary>Moves the selector's look on by an update, while there is anything for it to be on.</summary>
    private void StepSelector()
    {
        if (_controls.Count == 0 || --_selectorLeft > 0)
            return;
        List<int> updates = Data().Equipment.Selector.Updates;
        _selectorLook = (_selectorLook + 1) % updates.Count;
        _selectorLeft = updates[_selectorLook];
        ShowSelector();
    }

    /// <summary>Shows the selector on the line it is on, in the look it has come to for that line's column.</summary>
    private void ShowSelector()
    {
        if (_selector is not { } selector)
            return;
        selector.Visible = _controls.Count > 0;
        if (!selector.Visible)
            return;
        Line chosen = Chosen();
        if (!Data().Equipment.Selector.Looks.TryGetValue(chosen.Group, out List<PlacedPictureData>? looks))
            throw new ContentException(DataFile, $"gives the selector no looks in the column \"{chosen.Group}\".");
        PlacedPictureData look = looks[_selectorLook];
        selector.Texture = Session.Content.LoadTexture(look.Picture);
        selector.Position = new Vector2(chosen.Selector.X + look.X, chosen.Selector.Y + look.Y);
    }

    /// <summary>
    /// Switches a piece of equipment on or off. Switched from the beams' own column, the spazer and the plasma beam
    /// do not go together: one on turns the other off. Switched on the update the selector came onto it from another
    /// column, they are left as they are.
    /// </summary>
    private void Switch(string equipment, bool keepsBeamsApart)
    {
        Inventory inventory = Samus.Inventory;
        bool on = !inventory.IsOn(equipment);
        inventory.Switch(equipment, on);
        if (!on || !keepsBeamsApart)
            return;
        if (equipment == Equipment.Spazer && inventory.IsOn(Equipment.PlasmaBeam))
            inventory.Switch(Equipment.PlasmaBeam, false);
        else if (equipment == Equipment.PlasmaBeam && inventory.IsOn(Equipment.Spazer))
            inventory.Switch(Equipment.Spazer, false);
    }

    /// <summary>Shows a picture the data places; an empty picture shows nothing.</summary>
    private void Show(PlacedPictureData placed, Node2D? parent = null)
    {
        Show(placed, placed.Picture, parent);
        ShowWords(parent ?? _page ?? throw NotShown(), At(placed), placed.Words);
    }

    /// <summary>Writes <paramref name="words"/> in <paramref name="parent"/>, each placed from <paramref name="at"/> (#4829).</summary>
    private void ShowWords(Node2D parent, Vector2 at, List<PlacedWordsData> words)
    {
        if (words.Count == 0)
            return;
        var written = new Node2D { Name = "Words", Position = at };
        PlacedWords.Lay(written, words, Session.Content, Session.Text);
        parent.AddChild(written);
    }

    /// <summary>Shows <paramref name="picture"/> at a place the data gives; an empty picture shows nothing.</summary>
    private void Show(PlaceData placed, string picture, Node2D? parent = null)
    {
        if (picture.Length == 0)
            return;
        (parent ?? _page ?? throw NotShown()).AddChild(new Sprite2D
        {
            Texture = Session.Content.LoadTexture(picture), Centered = false, Position = new Vector2(placed.X, placed.Y),
            TextureFilter = CanvasItem.TextureFilterEnum.Nearest,
        });
    }

    private void Sound(Func<PauseSoundsData, string> sound) => Session.Sounds.Request(sound(Data().Sounds), channel: "menu");

    private PauseData Data() => _data ?? throw NotShown();

    private static InvalidOperationException NotShown() => new("The pause screen has not been shown.");
}
