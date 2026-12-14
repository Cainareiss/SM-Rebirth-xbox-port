using Engine.Content;
using Engine.Core;
using Engine.Input;
using Engine.Shared;
using Engine.Ui;
using Engine.World;
using Game.Compatibility;
using Game.Data;
using Godot;

namespace Game;

/// <summary>
/// The passage through a door, update for update as the cartridge makes it: the room being left fades out while its
/// enemies go on, the view is brought square to a screen, the next room is set up and scrolls in while Samus is
/// carried through the doorway at the door's own speed, and it fades in while its enemies and their shots go on.
/// Play is kept beneath it; Samus is not stepped until it is over.
/// </summary>
/// <remarks>
/// Each step below is a count of updates the old transition takes, and says whether the update opens as an update of
/// play does (the liquid, the statues and the update's random number), with the random number alone, or with
/// neither. A power bomb's blast does not go on through a door.
/// <para>
/// The fade is a black cover, and what the cartridge's fade leaves lit is drawn again over it: the room's tiles in
/// the few colours the passage keeps (<see cref="LitColours"/>, written for each set of graphics), which the doors'
/// frames are drawn in, as dark as the world's light leaves the rooms. The room left gives up its terrain as the next is loaded and its screen stays where it was,
/// sliding off as the next room scrolls in round it. Under the cover the rooms and what stands in them are drawn as
/// ever and are not seen. A passage into or out of a room that shows only what stands in it through its doors
/// (<see cref="Door.ShowsTilesThrough"/>, both doors' own) shows no tiles through its scroll.
/// </para>
/// <para>
/// A door entered while an elevator's door is armed is an elevator's. Going down, the ride goes on for a wait of
/// updates before the passage begins. As the next room is set up a ride that was leaving arrives there: its elevator
/// puts Samus above it, and the scroll carries her on from that place.
/// </para>
/// </remarks>
public partial class DoorTransitionMode : GameMode
{
    private enum Stage
    {
        Entering,
        WaitingForSounds,
        FadingOut,
        BeginningDisplay,
        AligningView,
        WaitingForSetup,
        MovingToScrollStart,
        PlacingSamus,
        Loading,
        Scrolling,
        AligningSamus,
        SteppingBlocks,
        WaitingForMusic,
        Finishing,
        FadingIn,
    }

    /// <summary>The last of a fade's counted steps that moves its colours; the step after ends it.</summary>
    private const int FadeLastStep = 13;

    /// <summary>How many updates an elevator going down rides on before its door's passage begins.</summary>
    private const int ElevatorDownWaitUpdates = 48;

    /// <summary>How many updates pass while the next room is taken to be setting up.</summary>
    private const int SetupWaitUpdates = 2;

    /// <summary>How far the view moves on each update of the scroll, in pixels.</summary>
    private const int ViewStep = 4;

    /// <summary>How far below the next room's screen an upward door's scroll leaves the view.</summary>
    private const int UpwardViewSnap = 32;

    /// <summary>Half a block: what a doorway across aligns Samus to.</summary>
    private const int HalfBlock = 8;

    private const int Block = 16;

    private readonly PlayingMode _playing;
    private readonly string _toRoom;
    private readonly string _toExit;
    private readonly Door.Way _way;
    private readonly Vector2I _toScreen;
    private readonly Pixels _samusStep;
    private ScreenFade? _fade;
    private Stage _stage = Stage.Entering;
    private int _fadeSteps;
    private int _wait;
    private int _scrollLeft;
    private PixelPosition _sourceSamus;
    private Vector2I _view;
    private int _stoodAtX;
    private int _stoodAtY;
    private ClosingSoundWork _closing = ClosingSoundWork.Usual;
    private bool _elevatorAsked;
    private int _elevatorWait;
    private readonly IRoomLoadPace _loads;

    /// <summary>How many of the scroll's updates are left before the main loop's turn, and after it before the room's enemies are set up.</summary>
    private int _turnIn;
    private int _enemiesIn;
    private bool _enemiesSetUp;

    /// <summary>
    /// Whether the passage itself has begun: from then until play has control again, what holds still through a
    /// door, as an elevator does, holds still. Before it an elevator going down still rides on.
    /// </summary>
    public bool PassageBegun { get; private set; }

    /// <summary>
    /// The passage that follows Samus entering <paramref name="door"/> during <paramref name="playing"/>, the room
    /// it leads to loaded at the pace <paramref name="loads"/> gives. Where it leads is the world's layout's to say,
    /// and what the passage knows of the door it arrives at is that door's own, as the world's index gives it: the
    /// screen the view comes to rest on is the one Samus arrives in, and she is carried at the pace of her arrival.
    /// </summary>
    public DoorTransitionMode(PlayingMode playing, Door door, IRoomLoadPace loads)
    {
        ArgumentNullException.ThrowIfNull(playing);
        ArgumentNullException.ThrowIfNull(door);
        ArgumentNullException.ThrowIfNull(loads);
        _loads = loads;
        _playing = playing;
        GameSession session = playing.Room.Session;
        var from = new ExitRef(playing.Room.SceneFilePath, door.Name);
        ExitRef to = session.Layout.LeadsTo(from)
            ?? throw new InvalidOperationException($"The door {from} leads nowhere in this world, and was entered all the same.");
        if (session.WorldIndex.Exit(to) is not AuthoredDoor arrival)
            throw new InvalidOperationException($"The door {from} leads to {to}, which is no door: this game passes between its rooms only through doors.");

        // The door is gone with its room before the passage is over: what it says is taken now.
        (_toRoom, _toExit, _way) = (to.Room, to.Exit, door.Travel);
        _toScreen = new Vector2I(arrival.ArrivalPoint.X.Whole / Camera.Screen, arrival.ArrivalPoint.Y.Whole / Camera.Screen);
        _showsTilesThrough = door.ShowsTilesThrough && arrival.ShowsTilesThrough;
        _exchangesExploredMaps = door.ExchangesExploredMaps;
        _samusStep = Pixels.FromNumber(arrival.SamusStep);

        // The cartridge keeps her place within her screen across a doorway up or down, as its own doors line up within
        // their screens. A door the world joins to another the game never did (the randomizer's maps) need not line up:
        // through one she is put across at the place the door she arrives by puts her, or she arrived in the rock beside
        // it, as through a Botwoon quicksand into East Sand Hole's sand fall (#4948).
        if (_way is Door.Way.Down or Door.Way.Up && session.WorldIndex.Authored.LeadsTo(from) != to)
            _arrivesAcross = WithinScreen(arrival.ArrivalPoint.X.Whole);
    }

    /// <summary>
    /// Where across her screen she arrives through a door up or down that the world joins otherwise than the game does
    /// (#4948): the place the door she arrives by puts her; none through the doors the game joins, through which she
    /// keeps her place within her screen, as on the cartridge.
    /// </summary>
    private readonly int? _arrivesAcross;

    private readonly bool _exchangesExploredMaps;

    /// <inheritdoc/>
    public override GameMode? Keeps => _playing;

    /// <inheritdoc/>
    protected override void Enter()
    {
        _fade = new ScreenFade { Name = "Fade" };
        AddChild(_fade);
        _fade.Cover(0, FadeLastStep);

        // The display stays where it stood in the room left until the scroll carries it to the next.
        ShownView shown = Session.Shown;
        _fromShift = shown.Shift;
        shown.Hold(_fromShift);

        // What stays lit is drawn over the cover, in the part of the display below the HUD's strip.
        var lit = new ScreenLayer { Name = "Lit", Layer = _fade.Layer + 1 };
        AddChild(lit);
        int strip = (_playing.Hud as Hud)?.StripHeight ?? 0;
        _litArea = new Control
        {
            Name = "Play", Position = new Vector2(-shown.Margin.X, strip - shown.Margin.Y), Size = new Vector2(shown.Size.X, shown.Size.Y - strip),
            ClipContents = true, MouseFilter = Control.MouseFilterEnum.Ignore,
        };
        lit.AddChild(_litArea);
        ShowLitTilesOf(_playing.Room);
        PlaceLit();
    }

    private readonly bool _showsTilesThrough;
    private Control? _litArea;
    private LitTiles? _litTiles;
    private Control? _leftScreen;

    /// <summary>The view at which the scroll into the next room began, which the screen of the room left lies at.</summary>
    private Vector2I _scrollBeganAt;

    /// <summary>How far the display was moved from the camera's view in the room left (<see cref="ShownView.Shift"/>).</summary>
    private Vector2I _fromShift;

    /// <summary>How far it is to be moved in the next room, once the scroll has brought the view to rest there.</summary>
    private Vector2I _toShift;

    /// <summary>How many of the scroll's steps have been taken.</summary>
    private int _scrolled;

    /// <summary>
    /// Where the screen of the room left begins against its view, across and down: the display's edge, or for a door
    /// leading that way the view's own, as the room left is not shown past the door.
    /// </summary>
    private Vector2I _leftScreenFrom;

    /// <summary>
    /// How far from where the scroll is set up the screen of the room left lies, by the way through the door: the
    /// cartridge places it so, which lines its tiles up with the next room's through the scroll.
    /// </summary>
    private Vector2I KeptScreenOffset => _way switch
    {
        Door.Way.Right => new Vector2I(-4, 0),
        Door.Way.Left => new Vector2I(4, 0),
        Door.Way.Down => new Vector2I(0, -1),
        Door.Way.Up => new Vector2I(0, 5),
        _ => throw new InvalidOperationException($"Undefined way {_way} through a door."),
    };

    /// <summary>The colours a room's tiles keep lit through this door, as its set of graphics has them.</summary>
    private LitColours LitOf(Room room)
    {
        string file = room.Content.Named("tiles/{graphics}/door_lit.json");
        var lit = new DoorLitData();
        room.Content.ReadData(file, lit.Deserialize);
        return ContentLibrary.Made(file, () => LitColours.From(_showsTilesThrough ? lit.LitBetweenCommonRooms : lit.Lit));
    }

    /// <summary>Draws the lit colours of a room's tiles over the cover, in place of those of the room before it.</summary>
    private void ShowLitTilesOf(Room room)
    {
        Control area = _litArea ?? throw new InvalidOperationException("The door's passage has not taken control.");
        DropLitTiles();
        _litTiles = new LitTiles { Name = "Tiles", Of = room.Terrain, Material = LitOf(room).Material() };
        area.AddChild(_litTiles);
    }

    /// <summary>Does away at once with the lit copy of a room's tiles, whose terrain is about to go or to be handed on.</summary>
    private void DropLitTiles()
    {
        if (_litTiles is null)
            return;
        _litTiles.GetParent().RemoveChild(_litTiles);
        _litTiles.Free();
        _litTiles = null;
    }

    /// <summary>
    /// Keeps the screen of the room being left in sight: the room gives up its terrain, which is drawn in its lit
    /// colours over black in a window the size of the play area, where the screen was. Called before the next room
    /// is loaded.
    /// </summary>
    private void KeepScreenOf(Room left)
    {
        Control area = _litArea ?? throw new InvalidOperationException("The door's passage has not taken control.");
        ShaderMaterial lit = LitOf(left).Material();
        var view = new Vector2(Session.Camera.Left, Session.Camera.Top);
        DropLitTiles();
        Terrain terrain = left.ReleaseTerrain();

        // The window is the whole display, the rows under the status bar with it: they were never seen in the room
        // left, and slide into sight under the play area's top edge as a door leads up. On the side the door leads
        // to it ends with the view, so the next room is seen beside it as the scroll brings it in.
        ShownView shown = Session.Shown;
        Vector2I displayFrom = _fromShift - shown.Margin, displayTo = displayFrom + shown.Size;
        _leftScreenFrom = new Vector2I(_way == Door.Way.Left ? 0 : displayFrom.X, _way == Door.Way.Up ? 0 : displayFrom.Y);
        var leftScreenTo = new Vector2I(_way == Door.Way.Right ? shown.Standard.X : displayTo.X, _way == Door.Way.Down ? shown.Standard.Y : displayTo.Y);
        Vector2 whole = leftScreenTo - _leftScreenFrom;
        _leftScreen = new Control
        {
            Name = "LeftScreen", Size = whole, ClipContents = true, MouseFilter = Control.MouseFilterEnum.Ignore, ZIndex = 1,
        };
        var black = new ColorRect { Name = "Black", Color = Colors.Black, Size = whole, MouseFilter = Control.MouseFilterEnum.Ignore };
        _leftScreen.AddChild(black);
        _leftScreen.AddChild(terrain);

        // Its tiles lie in the window where they lay on the screen: where the terrain lies in its room, against the
        // view the room was left with and the top of the screen.
        terrain.Position = terrain.Position - view - _leftScreenFrom;
        terrain.Material = lit;
        area.AddChild(_leftScreen);
    }

    /// <summary>
    /// Puts what is lit where it is now: the tiles of the room in play where its terrain is, as strongly as the cover
    /// covers, and the screen of the room left as far from where it was as the view has scrolled.
    /// </summary>
    private void PlaceLit()
    {
        ScreenFade fade = _fade ?? throw new InvalidOperationException("The door's passage has not taken control.");
        Control area = _litArea ?? throw new InvalidOperationException("The door's passage has not taken control.");
        bool scrolling = _stage is >= Stage.BeginningDisplay and <= Stage.Finishing;
        area.Visible = _showsTilesThrough || !scrolling;

        // What stays lit is drawn on a layer of its own, over the cover, where the world's dark does not reach: it is
        // dimmed as the world is (the experiment of #3999), so the doors' frames stay as dark as they were in the room.
        area.Modulate = Session.Light.Dimming;
        if (_litTiles is not null)
        {
            _litTiles.Follow();

            // Under a cover that is not yet whole the room's own tiles still show: the lit copy comes in with the cover.
            _litTiles.Modulate = new Color(1, 1, 1, (float)fade.Covered / fade.Steps);
        }

        if (_leftScreen is not null)
        {
            Vector2I shift = Session.Shown.Shift;
            _leftScreen.Position = _leftScreenFrom + _scrollBeganAt - _view - shift - area.Position;
            _leftScreen.Visible = _stage < Stage.FadingIn;
        }
    }

    /// <inheritdoc/>
    public override GameMode Step(GameInput input)
    {
        Room room = _playing.Room;
        Samus samus = Session.Player as Samus ?? throw new InvalidOperationException("The player passing through a door is not Samus.");
        ScreenFade fade = _fade ?? throw new InvalidOperationException("The door's passage has not taken control.");
        _closing = _stage is Stage.Loading or Stage.Scrolling ? ClosingSoundWork.None : ClosingSoundWork.Usual;

        // Through the door's waits and its fades she is shown as in play, and what is pressed there is seen as it is
        // in play: a press made on the door's last update still fires a weapon that takes one an update late. What
        // is looked at once she is shown is looked at on each of them: on the door's first, with sounds still let
        // in, the stop of a spin her last played update ended is asked for once more.
        if (_stage is Stage.Entering or Stage.WaitingForSounds or Stage.FadingOut or Stage.FadingIn)
        {
            samus.BeShownUnplayed(input);
            samus.SeeInput(input);
        }

        // From the update that places Samus for the next room's load to the one that finishes the scroll, the
        // clock's short count is started over on every update, so what is timed by it begins together afterwards.
        if (_stage is Stage.PlacingSamus or Stage.Loading or Stage.Scrolling or Stage.AligningSamus or Stage.SteppingBlocks
            or Stage.WaitingForMusic or Stage.Finishing)
            Session.Clock.RestartShort();

        // The next room, begun on the door's first update, is made ready a step an update while the door waits and fades.
        if (_stage is Stage.WaitingForSounds or Stage.FadingOut)
            _playing.PrepareMore();
        switch (_stage)
        {
            case Stage.Entering:
                // An elevator's door, going down: the ride goes on behind the door for its wait, each update played
                // as one of the door's waits for sounds, and the passage begins on the update after.
                if (!_elevatorAsked)
                {
                    _elevatorAsked = true;
                    ElevatorJourney journey = ElevatorJourney.Of(Session);
                    if (journey.DoorArmed && journey.GoesDown)
                        _elevatorWait = ElevatorDownWaitUpdates;
                }

                if (_elevatorWait > 0)
                {
                    _elevatorWait--;
                    room.OpenUpdate(movesLiquid: true, opensProjectiles: false);
                    room.StepForTransition(enemies: true);
                    samus.CountHeldWhileShown(input);
                    break;
                }

                PassageBegun = true;

                // The door's first update: the room's enemies run once more with sounds still let in, and then
                // Samus's sounds and the enemies' are told to stop. From here until the next room has faded in
                // every sound asked for is turned away.
                room.OpenUpdate(movesLiquid: true, opensProjectiles: false);
                room.StepForTransition(enemies: true);
                samus.CountHeldWhileShown(input);
                StopSounds(samus, input);
                CartridgeSounds.Of(Session).DoorTurnsSoundsAway = true;

                // The next room is begun now, and made ready while the door waits and fades, not all as it is entered (#4938).
                _playing.PrepareRoom(_toRoom, _toExit);
                _stage = Stage.WaitingForSounds;
                break;

            case Stage.WaitingForSounds:
                room.OpenUpdate(movesLiquid: true, opensProjectiles: false);
                room.StepForTransition(enemies: true);
                samus.CountHeldWhileShown(input);
                if (!Session.Sounds.HasQueuedSounds)
                    _stage = Stage.FadingOut;
                break;

            case Stage.FadingOut:
                room.OpenUpdate(movesLiquid: true, opensProjectiles: false);
                if (TakeFadeStep(out int moved))
                {
                    fade.Cover(FadeLastStep, FadeLastStep);
                    _stage = Stage.BeginningDisplay;
                }
                else
                {
                    fade.Cover(moved, FadeLastStep);
                    room.StepForTransition(enemies: true);
                    samus.CountHeldWhileShown(input);
                }

                break;

            case Stage.BeginningDisplay:
                // The last update on which the liquid and the statues move, until the next room is loaded.
                room.OpenUpdate(movesLiquid: true, opensProjectiles: false);
                _stage = Stage.AligningView;
                break;

            case Stage.AligningView:
                Session.OpenUpdate();
                if (ViewIsSquare())
                {
                    _wait = SetupWaitUpdates;
                    _stage = Stage.WaitingForSetup;
                }

                break;

            case Stage.WaitingForSetup:
                Session.OpenUpdate();
                if (--_wait == 0)
                    _stage = Stage.MovingToScrollStart;
                break;

            case Stage.MovingToScrollStart:
                // The scroll starts from where she stands now; a door going down alone does not move her yet.
                Session.OpenUpdate();
                _sourceSamus = samus.Position;
                _stage = Stage.PlacingSamus;
                break;

            case Stage.PlacingSamus:
                Session.OpenUpdate();
                _stage = Stage.Loading;
                break;

            case Stage.Loading:
                // The cartridge's main loop turns once as the next room's load ends, and a random number is drawn
                // then; the room's enemies are set up some updates after. Its load lasts some of the scroll's
                // updates, the scroll carrying on by itself meanwhile: how many is the time its hardware takes over
                // that room (IRoomLoadPace). The game's own load is this one update: the number is drawn on it and
                // the enemies set up in it.
                (_turnIn, _enemiesIn) = (_loads.UpdatesBeforeTurn, _loads.UpdatesBeforeEnemies);
                if (_turnIn == 0)
                    Session.OpenUpdate();
                Load(samus);
                _stage = Stage.Scrolling;
                break;

            case Stage.Scrolling:
                // The scroll's own updates open with nothing: no random number is drawn on them, but for the one
                // the main loop's turn falls on where the room's load has lasted into the scroll. The enemies are
                // set up before the update's step of the scroll.
                if (_turnIn > 0)
                {
                    if (--_turnIn == 0)
                    {
                        Session.OpenUpdate();
                        if (_enemiesIn == 0)
                            SetUpEnemies(samus);
                    }
                }
                else if (_enemiesIn > 0 && --_enemiesIn == 0)
                {
                    SetUpEnemies(samus);
                }

                // VARIA's fast doors (#3025) take the scroll's step twice an update, once if the first ends it.
                Scroll(samus);
                bool scrolled = --_scrollLeft == 0;
                if (!scrolled && FastDoors)
                {
                    Scroll(samus);
                    scrolled = --_scrollLeft == 0;
                }

                if (scrolled)
                {
                    if (!_enemiesSetUp)
                        throw new InvalidOperationException($"The load of \"{_toRoom}\" outlasts the door's scroll: its enemies were to be set up {_turnIn} and {_enemiesIn} updates on.");

                    // The view comes to rest on the screen Samus arrives in, a little lower for a door going up, and the
                    // room's objects run once before the fade begins.
                    _view = RestingView;
                    Session.Camera.MoveTo(_view.X, _view.Y);
                    Session.Shown.Hold(_toShift);
                    room.StepForTransition(objects: true);
                    _stage = Stage.AligningSamus;
                }
                else
                {
                    room.ShowNow();
                }

                break;

            case Stage.AligningSamus:
                // A doorway across brings her to the edge of its half block; one up or down, nowhere.
                int x = samus.Position.X.Whole;
                if (_way == Door.Way.Right)
                    samus.Position = new PixelPosition(samus.Position.X.WithWhole(x - x % HalfBlock + HalfBlock - 1), samus.Position.Y);
                else if (_way == Door.Way.Left)
                    samus.Position = new PixelPosition(samus.Position.X.WithWhole(x - x % HalfBlock), samus.Position.Y);
                room.ShowNow();
                _stage = Stage.SteppingBlocks;
                break;

            case Stage.SteppingBlocks:
                room.OpenUpdate(movesLiquid: true, opensProjectiles: false);
                room.StepForTransition(terrain: true);
                _stage = Stage.WaitingForMusic;
                break;

            case Stage.WaitingForMusic:
                // Once no music waits, the room's own is asked for: its set was asked for as it was set up.
                room.OpenUpdate(movesLiquid: true, opensProjectiles: false);
                if (!Session.Sounds.HasQueuedMusic)
                {
                    CartridgeSounds sounds = CartridgeSounds.Of(Session);
                    if (!sounds.DemoPlaying)
                        sounds.AskRoomMusic(room);
                    _stage = Stage.Finishing;
                }

                break;

            case Stage.Finishing:
                // Only now is she moved clear of the doorway's blocks at the screen's edges.
                room.OpenUpdate(movesLiquid: true, opensProjectiles: false);
                samus.Position = new PixelPosition(
                    samus.Position.X.WithWhole(OffFarEdge(OffNearEdge(samus.Position.X.Whole))),
                    samus.Position.Y.WithWhole(OffNearEdge(samus.Position.Y.Whole)));

                // An elevator's door leaves her in the elevator's hands. One going down sets her up for the ride
                // afresh though she rides already: she is turned to face the screen again, which lifts her again,
                // the body she rides in being still the one she boarded with.
                ElevatorJourney ride = ElevatorJourney.Of(Session);
                if (ride.DoorArmed && samus.State is not RidingElevatorState)
                    samus.ChangeState(new RidingElevatorState());
                else if (ride.DoorArmed && ride.GoesDown)
                    samus.TurnToFaceForward();
                room.ShowNow();

                // A door forces the screen fully lit before the room beyond fades in, however dark a pause's fade left it.
                Session.Darkness.Show(0);
                _fadeSteps = 0;
                _stage = Stage.FadingIn;
                break;

            case Stage.FadingIn:
                room.OpenUpdate(movesLiquid: true, opensProjectiles: false);
                room.StepForTransition(terrain: true, enemies: true, enemyProjectiles: true);
                samus.CountHeldWhileShown(input);
                if (TakeFadeStep(out int shown))
                {
                    fade.Cover(0, FadeLastStep);

                    // The view takes her to have stood where the scroll last put her, so it follows the alignment
                    // and the nudge as moves of hers on the first update of play.
                    Session.Camera.TakePlayerToHaveStoodAtX(_stoodAtX);
                    Session.Camera.TakePlayerToHaveStoodAtY(_stoodAtY);

                    // Sounds are let in again, and the spin's, stopped as the door was entered, is asked for anew.
                    CartridgeSounds.Of(Session).DoorTurnsSoundsAway = false;
                    if (samus.SpinSound is { } spinSound)
                        Session.Sounds.Request(spinSound, channel: "samus", priority: SoundPriority.High);
                    Session.Shown.Release();
                    return _playing;
                }

                fade.Cover(FadeLastStep - shown, FadeLastStep);
                break;

            default:
                throw new InvalidOperationException($"Undefined stage {_stage} of a door's passage.");
        }

        PlaceLit();
        return this;
    }

    /// <summary>
    /// Takes one step of a fade: its first step shows what it starts from, each later one moves one more part, and
    /// the step after its last ends it. When it ends is by the count every fade of the cartridge shares
    /// (<see cref="SharedFadeCount"/>); how far it shows is by its own steps.
    /// </summary>
    /// <returns>Whether the fade ended on this update, moving nothing.</returns>
    private bool TakeFadeStep(out int moved)
    {
        moved = Math.Min(_fadeSteps, FadeLastStep);
        if (Session.Service<SharedFadeCount>().TakeStep(FadeLastStep))
        {
            _fadeSteps = 0;
            return true;
        }

        _fadeSteps++;
        return false;
    }

    /// <summary>
    /// Brings the view a pixel nearer a screen's boundary across the door's way of travel: a view past the middle of
    /// its screen moves on to the next, one before it back to its own. True when it already stood on one.
    /// </summary>
    private bool ViewIsSquare()
    {
        bool alignsAcross = _way is Door.Way.Down or Door.Way.Up;
        Camera camera = Session.Camera;
        int coordinate = alignsAcross ? camera.Left : camera.Top;
        int within = ((coordinate % Camera.Screen) + Camera.Screen) % Camera.Screen;
        if (within == 0)
            return true;

        // A pixel an update, or two with VARIA's fast doors (#3025), never past the screen's edge.
        bool onward = within >= Camera.Screen / 2;
        int step = Math.Min(FastDoors ? 2 : 1, onward ? Camera.Screen - within : within);
        int moved = coordinate + (onward ? step : -step);
        camera.MoveTo(alignsAcross ? moved : camera.Left, alignsAcross ? camera.Top : moved);
        _playing.Room.ShowNow();
        return false;
    }

    /// <summary>
    /// Whether VARIA's fast doors (#3025) hold: the view squared two pixels an update and the scroll taken twice as
    /// fast. The fades, the door's own opening and closing and the room's load are as they are.
    /// </summary>
    private bool FastDoors => Game.Settings.CartridgePlay.Allows(Session, Game.Settings.PlayerSettings.FastDoors);

    /// <summary>Where the view comes to rest in the next room: on the screen Samus arrives in, a little lower for a door going up.</summary>
    private Vector2I RestingView => new(_toScreen.X * Camera.Screen, _toScreen.Y * Camera.Screen + (_way == Door.Way.Up ? UpwardViewSnap : 0));

    /// <summary>Where the view stands as the next room's scroll is set up, from the screen the door leads to.</summary>
    private Vector2I SetupView => new Vector2I(_toScreen.X * Camera.Screen, _toScreen.Y * Camera.Screen) + _way switch
    {
        Door.Way.Right => new Vector2I(-252, 0),
        Door.Way.Left => new Vector2I(252, 0),
        Door.Way.Down => new Vector2I(0, -224),
        Door.Way.Up => new Vector2I(0, 251),
        _ => throw new InvalidOperationException($"Undefined way {_way} through a door."),
    };

    /// <summary>How many steps the scroll takes, the two of the update that loads the room among them.</summary>
    private int MovingUpdates => _way switch
    {
        Door.Way.Right or Door.Way.Left => 63,
        Door.Way.Down => 56,
        Door.Way.Up => 55,
        _ => throw new InvalidOperationException($"Undefined way {_way} through a door."),
    };

    /// <summary>One update's move of the view along the door's way.</summary>
    private Vector2I ViewStepAlong => _way switch
    {
        Door.Way.Right => new Vector2I(ViewStep, 0),
        Door.Way.Left => new Vector2I(-ViewStep, 0),
        Door.Way.Down => new Vector2I(0, ViewStep),
        Door.Way.Up => new Vector2I(0, -ViewStep),
        _ => throw new InvalidOperationException($"Undefined way {_way} through a door."),
    };

    /// <summary>Samus moved by one update of the scroll, along the door's way at the door's speed.</summary>
    private PixelPosition Stepped(PixelPosition from) => _way switch
    {
        Door.Way.Right => new PixelPosition(from.X + _samusStep, from.Y),
        Door.Way.Left => new PixelPosition(from.X - _samusStep, from.Y),
        Door.Way.Down => new PixelPosition(from.X, from.Y + _samusStep),
        Door.Way.Up => new PixelPosition(from.X, from.Y - _samusStep),
        _ => throw new InvalidOperationException($"Undefined way {_way} through a door."),
    };

    /// <summary>
    /// Sets the next room up with Samus in it, and takes the scroll's first two steps: the one taken while the room
    /// loaded, and this update's own. She arrives where the scroll's setup puts her: the first step of the scroll
    /// taken from where she stood (not for a door going down), her place within her screen kept at the view's setup
    /// place, fractions and all. An elevator that receives a ride puts her above it as the room is set up, and
    /// after the scroll's first step she is put back there, at a whole pixel's height, to be carried on from it.
    /// </summary>
    private void Load(Samus samus)
    {
        PixelPosition moved = _way == Door.Way.Down ? _sourceSamus : Stepped(_sourceSamus);
        Vector2I setup = SetupView;
        var rebased = new PixelPosition(
            moved.X.WithWhole(setup.X + (_arrivesAcross ?? WithinScreen(moved.X.Whole))), moved.Y.WithWhole(setup.Y + WithinScreen(moved.Y.Whole)));
        (_stoodAtX, _stoodAtY) = (rebased.X.Whole, rebased.Y.Whole);

        // A ride that was leaving the room arrives in the next.
        ElevatorJourney journey = ElevatorJourney.Of(Session);
        journey.PassDoor();
        var entry = new RoomEntry(_toExit, samus.Velocity, samus.Facing) { At = rebased, KeepsView = true, EnemiesEnterLater = true };

        // The screen of the room left stays in sight where it was, as the scroll begins.
        string left = _playing.Room.Place.Area;
        if (_showsTilesThrough)
            KeepScreenOf(_playing.Room);
        _scrollBeganAt = setup + KeptScreenOffset;
        _playing.ChangeRoom(_toRoom, entry);

        // A door into another area that exchanges the explored maps does so with the next room loaded, before it plays.
        string entered = _playing.Room.Place.Area;
        if (_exchangesExploredMaps && entered != left)
            KeptExploredMaps.Of(Session).PassDoor(left, entered);
        ShowLitTilesOf(_playing.Room);
        samus.Position = rebased;
        _view = setup;
        _toShift = Session.Shown.ShiftFor(new PixelRect(RestingView.X, RestingView.Y, Session.Camera.Width, Session.Camera.Height), Session.Camera.LowerRest);
        _scrolled = 0;
        _scrollLeft = MovingUpdates;
        _enemiesSetUp = false;
        Scroll(samus);
        if (_turnIn == 0 && _enemiesIn == 0)
            SetUpEnemies(samus);
        Scroll(samus);
        _scrollLeft -= 2;
        _fadeSteps = 0;
        _playing.Room.ShowNow();
    }

    /// <summary>
    /// Sets up the enemies of the room the door led to, which was set up without them: they enter it now. A ride
    /// that was leaving the room left arrives with them: its elevator puts Samus above it, and the scroll carries
    /// her on from that place.
    /// </summary>
    private void SetUpEnemies(Samus samus)
    {
        _playing.Room.BringInEnemies();
        if (ElevatorJourney.Of(Session).TakeSetDownPlace() is { } place)
            samus.Position = new PixelPosition(samus.Position.X.WithWhole(place.X.Whole), Pixels.FromWhole(place.Y.Whole));
        _enemiesSetUp = true;
    }

    /// <summary>One update of the scroll: the view and Samus each move along the door's way.</summary>
    private void Scroll(Samus samus)
    {
        _view += ViewStepAlong;
        Session.Camera.MoveTo(_view.X, _view.Y);

        // The display goes from where it stood in the room left to where it will stand in the next, step by step
        // with the scroll.
        _scrolled++;
        Session.Shown.Hold(_fromShift + (_toShift - _fromShift) * _scrolled / MovingUpdates);
        samus.Position = Stepped(samus.Position);
        if (_way is Door.Way.Right or Door.Way.Left)
            _stoodAtX = samus.Position.X.Whole;
        else
            _stoodAtY = samus.Position.Y.Whole;
    }

    private static int WithinScreen(int pixel) => ((pixel % Camera.Screen) + Camera.Screen) % Camera.Screen;

    /// <summary>A place in the second block of its screen is moved on past that block's end.</summary>
    private static int OffNearEdge(int pixel) =>
        WithinScreen(pixel) / Block == 1 ? pixel - pixel % Block + Block - 1 + HalfBlock : pixel;

    /// <summary>A place in the fifteenth block of its screen is moved back before that block's start.</summary>
    private static int OffFarEdge(int pixel) =>
        WithinScreen(pixel) / Block == 14 ? pixel - pixel % Block - HalfBlock : pixel;

    /// <summary>
    /// The music waiting gets no turn on the updates that carry the next room's load on: the scroll's, and the one
    /// that aligns Samus.
    /// </summary>
    public override bool GivesMusicItsTurn => _stage is not (Stage.Scrolling or Stage.AligningSamus);

    /// <summary>The sounds waiting get no turn on an update that leaves the next room's load running: the load's own, and the scroll's.</summary>
    public override ClosingSoundWork SoundWorkAtClose => _closing;

    /// <summary>
    /// Tells Samus's sounds and the enemies' to stop as the door is entered: her spin's alone while she spins, and
    /// otherwise all of hers unless the attack is held or a charge has begun to sound. The attack is as
    /// <paramref name="input"/> holds it, the input of this update, the door's first. No number of sounds waiting
    /// turns these away.
    /// </summary>
    private void StopSounds(Samus samus, GameInput input)
    {
        if (samus.State is SpinJumpingState or Engine.Actors.WallJumpingState)
            Session.Sounds.Request(Sounds.SpinJumpStop, channel: "samus", priority: SoundPriority.Essential);
        else if (!input.IsHeld(GameAction.Attack) && !samus.ChargeIsSounding)
            Session.Sounds.Request(Sounds.SamusStop, channel: "samus", priority: SoundPriority.Essential);
        Session.Sounds.Request(Sounds.EnemyStop, channel: "enemies", priority: SoundPriority.Essential);
    }
}
