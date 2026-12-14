using Engine.Actors;
using Engine.Ui;
using Engine.Input;
using Engine.Shared;
using Engine.World;

namespace Engine.Core;

/// <summary>
/// Play itself: the mode in which a room is played. It owns the room being played, steps it each update, and hands
/// over to whatever play calls for: a room transition when the player enters an exit, a message, the pause screen, or
/// the mode that follows the player's death. A game says what is stopped while the rest runs by overriding
/// <see cref="WhatIsStopped"/>.
/// </summary>
public partial class PlayingMode : GameMode, IRoomPlay
{
    private readonly string _firstRoom;
    private readonly string _firstEntryPoint;
    private readonly RoomEntry? _firstEntry;
    private Room? _room;
    private string _roomScene = "";

    /// <summary>
    /// The room made ready ahead of its entering (<see cref="PrepareRoom"/>), by its scene: a child of the mode, hidden and
    /// still, until it is entered or another is made ready; none while none is.
    /// </summary>
    private (string Scene, Room Room)? _prepared;

    /// <summary>Play starting in the game definition's first room.</summary>
    public PlayingMode()
    {
        _firstRoom = "";
        _firstEntryPoint = "";
    }

    /// <summary>Play starting in <paramref name="room"/> at <paramref name="entryPoint"/>, as after loading a save.</summary>
    public PlayingMode(string room, string entryPoint)
    {
        _firstRoom = room;
        _firstEntryPoint = entryPoint;
    }

    /// <summary>Play starting in <paramref name="room"/> with the player arriving as <paramref name="entry"/> says.</summary>
    public PlayingMode(string room, RoomEntry entry)
    {
        ArgumentNullException.ThrowIfNull(entry);
        _firstRoom = room;
        _firstEntryPoint = entry.EntryPoint;
        _firstEntry = entry;
    }

    private GameHud? _hud;

    /// <summary>What is shown over play, if the game shows anything.</summary>
    public GameHud? Hud => _hud;

    /// <summary>The room being played.</summary>
    public Room Room => _room ?? throw new InvalidOperationException("Play has no room yet.");

    /// <summary>
    /// Whether the player plays this play, and so is shown the controls on the screen (#4835): a demo, which a recording
    /// plays, says not.
    /// </summary>
    protected virtual bool PlayerPlays => true;

    /// <inheritdoc/>
    protected override void Enter()
    {
        string room = _firstRoom.Length > 0 ? _firstRoom : Session.Definition.FirstRoom;
        string entryPoint = _firstRoom.Length > 0 ? _firstEntryPoint : Session.Definition.FirstEntryPoint;
        if (room.Length == 0)
            throw new InvalidOperationException("The game definition names no first room.");
        _hud = Session.Definition.CreateHud();
        if (_hud is not null)
        {
            _hud.ShowsControls = PlayerPlays;
            AddChild(_hud);
            _hud.Present(Session);
        }

        ChangeRoom(room, _firstEntry ?? new RoomEntry(entryPoint, PixelVelocity.Zero, Facing.Right));
    }

    /// <summary>
    /// Begins making the room at <paramref name="scene"/>, to be arrived in at <paramref name="entryPoint"/>, ready ahead
    /// of <see cref="ChangeRoom"/> to it, as a door's passage begins (#4938): it is made, and put in the tree hidden and
    /// still, and the rest of its preparation is taken a step an update (<see cref="PrepareMore"/>), so that its tiles are
    /// drawn and lit then, not all on the update the room is entered. Nothing of play changes: the room is set up, and
    /// entered, on the same update as ever, and one whose version comes out other by then loads its terrain again as it
    /// is set up.
    /// </summary>
    public void PrepareRoom(string scene, string entryPoint)
    {
        DropPrepared();
        Room room = Session.Definition.CreateRoom(scene, Session.Content);
        room.Visible = false;
        room.ProcessMode = ProcessModeEnum.Disabled;
        AddChild(room);
        _prepared = (scene, room);
        room.BeginPreparing(Session, Session.Player, entryPoint);
    }

    /// <summary>Takes the next step of making the room ready ahead (<see cref="PrepareRoom"/>), if one is being made ready and a step is left.</summary>
    public void PrepareMore() => _prepared?.Room.PrepareNext();

    /// <summary>Lets go of the room made ready, if one is.</summary>
    private void DropPrepared()
    {
        if (_prepared is not { } prepared)
            return;
        _prepared = null;
        RemoveChild(prepared.Room);
        prepared.Room.Free();
    }

    /// <summary>Leaves the room being played, if any, and sets up the room at <paramref name="scene"/> for the player's arrival: the one made ready for it, if one is.</summary>
    public void ChangeRoom(string scene, RoomEntry entry)
    {
        if (_room is not null)
        {
            _room.Teardown();
            RemoveChild(_room);
            _room.Free();
        }

        if (_prepared is { } prepared && prepared.Scene == scene)
        {
            _prepared = null;
            _room = prepared.Room;
            _room.ProcessMode = ProcessModeEnum.Inherit;
            _room.Visible = true;
        }
        else
        {
            DropPrepared();
            _room = Session.Definition.CreateRoom(scene, Session.Content);
            AddChild(_room);
        }

        _roomScene = scene;
        _room.Setup(Session, Session.Player, entry, asksForMusic: true);
        _hud?.Refresh(Session, _room);

        // What the room left drew is let go of, and so is what its C# objects made and held: those are freed only as
        // the collector reaches them, which on a device that makes little garbage can be never, so they are collected
        // here, as play changes rooms (#4103), in the background, not stopping the update it is asked on (#4938).
        Session.Content.LetGoOfUnusedPictures();
        GC.Collect(GC.MaxGeneration, GCCollectionMode.Forced, blocking: false);
    }

    /// <summary>The input of the update that was suspended for a message, which the rest of it is played with.</summary>
    private GameInput _suspendedInput = GameInput.None;

    /// <summary>Whether the update just played handed over to a message.</summary>
    private bool _handedToMessage;

    /// <summary>The first of the messages now covering play: the only one of them that may have cut off the sounds.</summary>
    private MessageBoxMode? _firstMessage;

    /// <summary>
    /// An update that hands over to a message gives the sounds no turn: the message gives that turn on the update
    /// it hands back.
    /// </summary>
    public override ClosingSoundWork SoundWorkAtClose => _handedToMessage ? ClosingSoundWork.None : ClosingSoundWork.Usual;

    /// <summary>The terms the update being played is played on, and its input.</summary>
    private PlayTerms _terms = PlayTerms.Usual;
    private GameInput _input = GameInput.None;

    /// <summary>
    /// The input the update being played, or the last one played, is played with: with what the pointer pressed of the
    /// HUD's controls held (<see cref="GameHud.WithControlsHeld"/>), as a pause made for the update reads it.
    /// </summary>
    public GameInput UpdateInput => _input;

    /// <summary>Whether, as the player's energy was settled, the update was already going to take play elsewhere.</summary>
    private bool _leadsElsewhere;

    /// <inheritdoc/>
    public override GameMode Step(GameInput input) => Play(input, PlayTerms.Usual);

    /// <summary>
    /// Plays one whole update of play for a mode laid over it, on <paramref name="terms"/>. Returns the mode play
    /// hands over to, which takes control in place of the mode laid over it, or null when play goes on beneath.
    /// </summary>
    public GameMode? PlayBeneath(GameInput input, PlayTerms terms)
    {
        ArgumentNullException.ThrowIfNull(terms);
        GameMode next = Play(input, terms);
        return ReferenceEquals(next, this) ? null : next;
    }

    /// <summary>Whatever lasts beyond the room and runs beside it plays its update: the session's services.</summary>
    void IRoomPlay.AfterView(Room room)
    {
        foreach (ISessionService service in Session.Services)
            service.Step(Session);
    }

    /// <summary>
    /// A player whose energy is gone does not begin to die on an update that takes play elsewhere: one on which a
    /// service wants control or the pause is asked for, as the room itself holds it off for an exit entered. Play
    /// beneath another mode holds off what its terms say.
    /// </summary>
    (bool MayDie, bool MayBeSaved) IRoomPlay.EmptyEnergyTerms(Room room)
    {
        _leadsElsewhere = (_terms.ServicesMayTakeOver && Session.Services.Any(service => service.WantsToTakeOver)) || PauseIsAsked();
        return (_terms.PlayerMayDie && !_leadsElsewhere, _terms.PlayerMayBeSaved);
    }

    /// <summary>
    /// Whether this update's input asks for the pause and play may give it: the player's state lets it be asked for
    /// (<see cref="PlayerState.LetsPause"/>), they have entered no exit on this update, which is gone through instead, and the game lets the pause be asked for here.
    /// </summary>
    private bool PauseIsAsked() =>
        _terms.MayPause && _input.WasPressed(GameAction.Pause) && Session.Player.State.LetsPause && Room.ExitEntered is null &&
        Session.Definition.PauseMayBeAsked(Session, Room);

    /// <summary>Plays one update of play on the terms given, and returns the mode in control next.</summary>
    private GameMode Play(GameInput input, PlayTerms terms)
    {
        _handedToMessage = false;

        // What the controls on the screen hold is held for the whole update (#4627, #4814).
        input = _hud?.WithControlsHeld(input) ?? input;
        (_terms, _input) = (terms, input);

        // The player's state plays its part in the update's beginning first: what it gives way to is the state the
        // whole update is played in, the pause and what the update holds still decided by it. Only the room's
        // opening may still wait, where the state that gave way says it does.
        bool opensStill = Room.Player.GiveWayAsUpdateBegins();

        // A pause asked for outside an update of play, or one an update could not give, comes before play goes on.
        if (terms.MayPause && Session.TakePauseRequest() is { } askedBy)
            return Session.Definition.CreatePauseMode(this, askedBy);
        Room.Step(input, WhatIsStopped(), this, opensStill);

        // A message asked for by the time the room's objects have played is shown at once: the rest of the update,
        // the room's and play's own, is played on the update the message hands back.
        if (Room.UpdateIsSuspended)
        {
            _suspendedInput = input;
            return NextMessage(input, followsAnother: false)
                ?? throw new InvalidOperationException("The room suspended its update for a message, and none is waiting.");
        }

        return AfterRoom(input);
    }

    /// <summary>
    /// A message hands control back. The next message waiting opens as the one before it hands back, and what is
    /// left of the suspended update waits for it too; with none waiting, the player asks again for the sounds the
    /// messages cut off, if they did, and the rest of the suspended update is played now, with the input it began with.
    /// </summary>
    public override GameMode TakeBack(GameInput input)
    {
        if (NextMessage(input, followsAnother: true) is { } next)
            return next;
        if (_firstMessage is { CutSoundsOff: true })
            Session.Player.ResumeSoundsAfterSilence();
        _firstMessage = null;
        if (!Room.UpdateIsSuspended)
            return this;
        Room.FinishSuspendedUpdate();
        return AfterRoom(_suspendedInput);
    }

    /// <summary>While a message covers play, the room's update opens when the message says so: its liquid, its sequences' and its projectiles' openings, and nothing of the session's.</summary>
    public override void StepBeneath() => Room.OpenUpdate(movesLiquid: true, opensProjectiles: true, opensSession: false);

    /// <summary>The message box for the next question or message waiting, or null when none is.</summary>
    private MessageBoxMode? NextMessage(GameInput input, bool followsAnother)
    {
        MessageBoxMode? box = null;
        if (Session.TakeQuestion() is { } question)
            box = new MessageBoxMode(this, question.Message, question.Answered) { AfterYes = question.AfterYes, HeldBefore = input, FollowsAnother = followsAnother };
        else if (Session.TakeMessage() is { } message)
            box = new MessageBoxMode(this, message.Message) { Fanfare = message.Fanfare, HoldUpdates = message.HoldUpdates, HeldBefore = input, FollowsAnother = followsAnother };
        if (box is not null)
            _handedToMessage = true;
        if (box is not null && !followsAnother)
            _firstMessage = box;
        return box;
    }

    /// <summary>What play does of an update once the room has played all of its own.</summary>
    private GameMode AfterRoom(GameInput input)
    {
        // An update that withheld what follows from the player's energy running out does not count toward the play time.
        if (_terms.CountsPlayTime && Room.EnergySettled != EmptyEnergy.Withheld)
            Session.Progress.CountPlayUpdate(Session.Definition.MostPlayUpdates);

        if (Session.TakeSaveRequest() is { } save)
        {
            // That the game has been saved at this place is itself remembered, and is in the save.
            Session.Progress.Record(SaveData.SavedAtFact(save.EntryPoint));
            Session.Saves.Write(Session.Slot, SaveData.Capture(Session, save.Room.Length > 0 ? save.Room : _roomScene, save.EntryPoint));
        }
        _hud?.Refresh(Session, Room);

        // A player who began to die on this update is the game's from the next: it plays their death over this play.
        if (Room.EnergySettled == EmptyEnergy.Dying)
            return Session.Definition.CreateDeathMode(this);

        // What saved a player whose energy was gone takes the place of whatever else the update began: a service that
        // wanted control wants it still and is asked again, and the pause is not given.
        bool saved = Room.EnergySettled == EmptyEnergy.Saved;
        if (_terms.ServicesMayTakeOver && !saved)
        {
            foreach (ISessionService service in Session.Services)
            {
                if (service.WantsToTakeOver && service.TakesOver(this) is { } mode)
                    return mode;
            }
        }

        // A message asked for after the room's objects had played is shown with nothing of the update left to play.
        if (NextMessage(input, followsAnother: false) is { } box)
            return box;

        // An exit entered is gone through, and the pause is not given on the update that entered it.
        if (Room.ExitEntered is { } exit)
            return Session.Definition.CreateRoomTransition(this, exit);
        // A pause something of the room asked for on this update, as a station does, has control from the next, as
        // the player's has: the update that asked for it is played out first, and the messages asked for with it
        // shown.
        if (!saved && _terms.MayPause && Session.TakePauseRequest() is { } askedByRoom)
            return Session.Definition.CreatePauseMode(this, askedByRoom);
        if (!saved && PauseIsAsked())
            return Session.Definition.CreatePauseMode(this, PauseAsker.Player);
        return this;
    }

    /// <summary>
    /// The groups of things in the room that do not run this update: what the state the player is in holds still
    /// (<see cref="Player.Stops"/>) and what the room's playing sequences do
    /// (<see cref="RoomSequence.Stops"/>), unless a game's own play says otherwise.
    /// </summary>
    protected virtual Stopped WhatIsStopped() => Session.Player.Stops | Room.StoppedBySequences;
}
