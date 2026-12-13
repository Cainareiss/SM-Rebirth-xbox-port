using Engine.Actors;
using Engine.Actors.Components;
using Engine.Collision;
using Engine.Shared;
using Godot;

namespace Engine.World.Objects;

/// <summary>
/// A station: it holds the player while it works, then grants or records its result. What it does is a setting: save
/// the game, reveal the area's map, or refill listed inventory amounts. How the player comes to use it is another:
/// standing in it, or running against one of its sides. It may ask first, show itself working, and say when it is
/// done.
/// </summary>
/// <remarks>
/// A station the player runs against is solid: the solid collider of its scene is given the station's own area.
/// </remarks>
public partial class Station : RoomObject
{
    /// <summary>What a station does when it has finished working.</summary>
    public enum Does
    {
        /// <summary>It asks for the game to be saved, resuming at this station.</summary>
        Saves,

        /// <summary>It reveals the map of the room's area.</summary>
        RevealsMap,

        /// <summary>It fills the listed inventory amounts.</summary>
        Refills,
    }

    /// <summary>How the player comes to use a station.</summary>
    public enum Use
    {
        /// <summary>
        /// Standing still with their middle inside it. The station puts the player at the middle of its width and
        /// turns them to face out while it works. Used or refused, it cannot be used again until the room is entered
        /// anew; nor can it when the room was entered at the place its saved games resume at.
        /// </summary>
        StandingIn,

        /// <summary>Running against its left or right side, facing it and aiming straight ahead.</summary>
        RunningAgainst,
    }

    /// <summary>What the station does.</summary>
    [Export]
    public Does Kind { get; set; }

    /// <summary>The inventory amounts a refilling station fills, by name.</summary>
    [Export]
    public string[] Refills { get; set; } = [];

    /// <summary>How the player comes to use it.</summary>
    [Export]
    public Use HowUsed { get; set; }

    /// <summary>The station's width and height, in pixels; its top-left is where it stands.</summary>
    [Export]
    public Vector2I Size { get; set; } = new(32, 48);

    /// <summary>How many updates the station works for.</summary>
    [Export]
    public int WorkUpdates { get; set; } = 60;

    /// <summary>
    /// For a station that saves: the entry point of its room a game saved here resumes at. Empty for the station
    /// itself.
    /// </summary>
    [Export]
    public string ResumesAt { get; set; } = "";

    /// <summary>The message that asks whether to use it, by name, answered yes or no; empty when it does not ask.</summary>
    [Export]
    public string AsksFirst { get; set; } = "";

    /// <summary>The message shown once it has finished, by name; empty for none.</summary>
    [Export]
    public string DoneMessage { get; set; } = "";

    /// <summary>How many updates that message stays up before it can be dismissed.</summary>
    [Export]
    public int MessageHoldUpdates { get; set; }

    /// <summary>
    /// Whether the game pauses, on its pause screen, once that message has been dismissed. The station then keeps
    /// hold of the player until that pause has ended.
    /// </summary>
    [Export]
    public bool PausesAfter { get; set; }

    /// <summary>The data file of the timeline its visuals show at rest; empty for none.</summary>
    [Export(PropertyHint.File)]
    public string RestTimeline { get; set; } = "";

    /// <summary>
    /// The data file of the timeline its visuals show while it works; empty for a station whose display at rest runs
    /// on unbroken through its work.
    /// </summary>
    [Export(PropertyHint.File)]
    public string WorkingTimeline { get; set; } = "";

    /// <summary>
    /// The data file of the timeline its visuals show at rest once it has nothing more to do: a map station whose
    /// area's map is revealed. Empty for the one it shows at rest.
    /// </summary>
    [Export(PropertyHint.File)]
    public string DoneTimeline { get; set; } = "";

    /// <summary>The data file of the timeline of an effect it leaves as it starts to work; empty for none.</summary>
    [Export(PropertyHint.File)]
    public string WorkingEffect { get; set; } = "";

    /// <summary>
    /// The data file of the timeline of the effect it leaves instead when the player uses it from its right side;
    /// empty for the same one.
    /// </summary>
    [Export(PropertyHint.File)]
    public string WorkingEffectOnRight { get; set; } = "";

    /// <summary>Where that effect is left, in pixels from where the station stands.</summary>
    [Export]
    public Vector2I WorkingEffectAt { get; set; }

    /// <summary>
    /// Whether that effect holds one of the room's places for what its enemies launch and leave, and so is not left
    /// when none is free (<see cref="Room.Spawn"/>). It does not, unless the station says.
    /// </summary>
    [Export]
    public bool WorkingEffectHoldsPlace { get; set; }

    /// <summary>The sound of it starting to work, by name; empty for none.</summary>
    [Export]
    public string StartSound { get; set; } = "";

    /// <summary>The sound of it finishing, by name; empty for none.</summary>
    [Export]
    public string DoneSound { get; set; } = "";

    /// <summary>How many updates after it has finished that sound is asked for; none for the update it finishes on.</summary>
    [Export]
    public int DoneSoundAfter { get; set; }

    /// <summary>How many updates after it has finished it takes no one: until it has come back to rest.</summary>
    [Export]
    public int RestUpdates { get; set; }

    private Countdown _working = Countdown.Over;

    /// <summary>The updates left before the sound of its finishing is asked for; over when none is waiting.</summary>
    private Countdown _doneSoundWait = Countdown.Over;

    /// <summary>The updates left before it takes anyone again.</summary>
    private Countdown _resting = Countdown.Over;
    private bool _busy;
    private bool _asking;
    private bool _usedThisVisit;

    /// <summary>What it does with the player it holds before it asks, while that goes on; null when nothing does.</summary>
    private IStationPrelude? _prelude;

    /// <summary>The effect its work leaves, kept from the update it took the player on through its prelude.</summary>
    private string _effect = "";

    /// <summary>
    /// Whether one who stands in it stood plainly in it on the update before, as the cartridge's station floor is
    /// touched by their movement and taken by the station on its next update.
    /// </summary>
    private bool _stoodInLastUpdate;

    /// <summary>
    /// The side of a station run against that took hold of the player as their run met it, asking nothing first;
    /// its work begins on its own turn (<see cref="OnStep"/>). Null while it holds no one so.
    /// </summary>
    private Facing? _heldAt;
    private TimelinePlayer? _timeline;

    /// <summary>Whether its first update in the room is still to come: what it showed as the room was set up stands through that one.</summary>
    private bool _beforeFirstUpdate;

    /// <summary>The fact recorded when an area's map is revealed, for <paramref name="area"/>.</summary>
    public static string MapRevealedFact(string area) => $"map revealed: {area}";

    /// <summary>The region of the room the station covers.</summary>
    public PixelRect Area => new(Position.X.Whole, Position.Y.Whole, Size.X, Size.Y);

    /// <inheritdoc/>
    protected override void OnEnterRoom()
    {
        (_busy, _asking, _prelude) = (false, false, null);
        (_doneSoundWait, _resting) = (Countdown.Over, Countdown.Over);
        // A game that resumes at a station begins with the player standing in it.
        _usedThisVisit = HowUsed == Use.StandingIn && Room.Entry is { } entry && entry.EntryPoint == (ResumesAt.Length > 0 ? ResumesAt : Name);
        if (HowUsed == Use.RunningAgainst)
        {
            Collider solid = EntityNode.ColliderOf(this, ColliderRole.Solid)
                ?? throw new InvalidOperationException($"The station \"{Name}\" is run against, and its scene has no solid collider.");
            solid.Rect = new PixelRect(0, 0, Size.X, Size.Y);
        }

        ShowAtRest();
        _beforeFirstUpdate = true;
    }

    /// <inheritdoc/>
    protected override void OnStep()
    {
        Player player = Room.Player;

        // Its first picture is the one its first update shows; its display moves on from the update after.
        if (_beforeFirstUpdate)
            _beforeFirstUpdate = false;
        else
            StepTimeline();

        // The sound of its finishing comes a set time after it, and until it is back at rest it takes no one.
        if (_doneSoundWait.IsRunning)
        {
            _doneSoundWait = _doneSoundWait.Stepped();
            if (_doneSoundWait.IsOver)
                Sound(DoneSound);
        }

        _resting = _resting.Stepped();
        bool resting = _resting.IsRunning;
        // A question still up is answered as it hands back, not here.
        if (_asking)
            return;

        // What it does with the player before it asks goes on until it is done, and then it asks.
        if (_prelude is { } prelude)
        {
            if (!prelude.Continues())
            {
                _prelude = null;
                Ask(_effect, held: true);
            }

            return;
        }

        if (_busy)
        {
            _working = _working.Stepped();
            if (_working.IsRunning)
                return;
            _busy = false;
            _usedThisVisit = true;
            Finish(player);
            ShowAtRest();
            if (DoneSoundAfter > 0)
                _doneSoundWait = Countdown.Of(DoneSoundAfter);
            else
                Sound(DoneSound);
            _resting = Countdown.Of(RestUpdates);
            if (DoneMessage.Length > 0)
                Room.Session.RequestMessage(DoneMessage, holdUpdates: MessageHoldUpdates);
            // A station that pauses the game keeps hold of the player through the pause, and lets them go as it ends.
            // One a pause has let go of meanwhile is not taken from what they now do.
            if (PausesAfter)
                Room.Session.RequestPause(Engine.Core.PauseAsker.Room, whenOver: player.Release);
            else if (player.State is UsingStationState)
                player.Release();
            return;
        }

        if (resting || !CanBeUsed(player))
            return;
        string effect;
        if (HowUsed == Use.StandingIn)
        {
            // Only one who stands plainly is taken: not settling from a landing, and aiming straight ahead as they
            // moved, as the cartridge's station is a block their movement reaches in the pose they had then. It takes
            // them on the update after, as the cartridge's station takes the touch of its floor on its next update.
            bool stoodBefore = _stoodInLastUpdate;
            _stoodInLastUpdate = !_usedThisVisit && player.State is StandingState { IsSettling: false } && player.AimAsUpdateBegan == Aim.Forward
                && Area.Contains(player.Position.X.Whole, player.Position.Y.Whole);
            if (!stoodBefore || _usedThisVisit)
                return;
            _stoodInLastUpdate = false;

            effect = WorkingEffect;
        }
        else
        {
            // One that asks nothing first took hold of the player as their run met it (OnMeetPlayer).
            Facing? met = AsksFirst.Length > 0 ? SideRunAgainst(player) : _heldAt;
            _heldAt = null;
            if (met is not { } side)
                return;
            effect = side == Facing.Right && WorkingEffectOnRight.Length > 0 ? WorkingEffectOnRight : WorkingEffect;
        }

        if (AsksFirst.Length > 0)
        {
            // One that does something with the player before it asks takes hold of them first, and plays its first
            // update of it on the update it took them; it asks on the update it is done.
            if (HowUsed == Use.StandingIn && PreludeFor(player) is { } first)
            {
                Hold(player);
                if (first.Continues())
                {
                    (_prelude, _effect) = (first, effect);
                    return;
                }

                Ask(effect, held: true);
                return;
            }

            Ask(effect, held: false);
            return;
        }

        if (HowUsed == Use.StandingIn)
            Hold(player);
        BeginWork(effect);
    }

    /// <summary>
    /// What the station does with the player it has taken before it asks whether to be used, one update at a time:
    /// nothing, unless a station of the game says. It holds them through it.
    /// </summary>
    protected virtual IStationPrelude? PreludeFor(Player player) => null;

    /// <summary>
    /// Asks whether to be used. The answer is acted on as the question hands back, in the update that asked it and
    /// before the rest of that update is played: a yes takes hold of the player, if the station does not hold them
    /// already, and begins the work there; a no lets go of one it holds.
    /// </summary>
    private void Ask(string effect, bool held)
    {
        _asking = true;
        Room.Session.RequestQuestion(AsksFirst, yes =>
        {
            _asking = false;
            if (!yes)
            {
                _usedThisVisit = true;
                if (held && Room.Player.State is UsingStationState)
                    Room.Player.Release();
                return;
            }

            if (!held)
                Hold(Room.Player);
            BeginWork(effect);
        });
    }

    /// <summary>
    /// A station run against that asks nothing first takes hold of the player as their run meets it, as the
    /// cartridge's access station locks her in its setup, at once; its work waits for its own turn, and while the
    /// room's objects are held still that never comes, and she stays held.
    /// </summary>
    protected override void OnMeetPlayer()
    {
        if (HowUsed != Use.RunningAgainst || AsksFirst.Length > 0 || _heldAt is not null || _busy || _asking || _resting.Stepped().IsRunning)
            return;
        Player player = Room.Player;
        if (!CanBeUsed(player) || SideRunAgainst(player) is not { } side)
            return;
        Hold(player);
        _heldAt = side;
    }

    /// <summary>
    /// Which side of the station the player has run against, or null when they have not: on the ground, having
    /// moved through this update as one who has run into a wall (<see cref="Player.MovedAgainstWall"/>), facing the
    /// station and against it, aiming straight ahead.
    /// </summary>
    private Facing? SideRunAgainst(Player player)
    {
        if (!player.MovedAgainstWall || player.Aim != Aim.Forward)
            return null;
        PixelRect area = Area, body = player.BodyRect;
        if (body.Bottom <= area.Top || area.Bottom <= body.Top)
            return null;
        if (body.Right == area.Left && player.Facing == Facing.Right)
            return Facing.Left;
        if (body.Left == area.Right && player.Facing == Facing.Left)
            return Facing.Right;
        return null;
    }

    /// <summary>
    /// Takes hold of the player; one who stands in the station is put at the middle of its width, facing out. One who
    /// runs against it is held as they stood against it, and goes on so as they are let go.
    /// </summary>
    private void Hold(Player player)
    {
        bool standsIn = HowUsed == Use.StandingIn;
        // Only the whole of their place across is moved, to its middle: what they had of a pixel is kept, across and down.
        if (standsIn)
            player.Position = new PixelPosition(player.Position.X.WithWhole(Position.X.Whole + Size.X / 2), player.Position.Y);
        player.UseStation(facingOut: standsIn, overWhatTheyDo: !standsIn);
    }

    private void BeginWork(string effect)
    {
        // A save is made as the work begins, as the cartridge writes it as its question is answered: what the work
        // then shows and sounds comes after it, and a game ended meanwhile is saved all the same.
        if (Kind == Does.Saves)
            Room.Session.RequestSave(Room.SceneFilePath, ResumesAt.Length > 0 ? ResumesAt : Name);
        _busy = true;
        _working = Countdown.Of(WorkUpdates);
        if (WorkingTimeline.Length > 0)
            Show(WorkingTimeline);
        Sound(StartSound);
        if (effect.Length > 0)
            Room.Spawn(Effect.Of(FrameTimeline.Read(Room.Content, effect), Position + PixelOffset.FromWhole(WorkingEffectAt.X, WorkingEffectAt.Y),
                holdsPlace: WorkingEffectHoldsPlace));
    }


    /// <summary>
    /// Whether the station has anything to do for the player: a refill station does nothing for one who is full, and
    /// a map station nothing once its area's map is revealed.
    /// </summary>
    private bool CanBeUsed(Player player) => Kind switch
    {
        Does.Refills => Refills.Any(amount => !player.Inventory.IsFull(amount)),
        Does.RevealsMap => !MapIsRevealed,
        _ => true,
    };

    /// <summary>Whether the map of the area the room lies in has been revealed.</summary>
    private bool MapIsRevealed => Room.Place.Area.Length > 0 && Room.Session.Progress.Has(MapRevealedFact(Room.Place.Area));

    /// <summary>Shows the station at rest: as one with nothing more to do, where it has a look for that and it is so.</summary>
    private void ShowAtRest() =>
        Show(DoneTimeline.Length > 0 && Kind == Does.RevealsMap && MapIsRevealed ? DoneTimeline : RestTimeline);

    /// <summary>Grants or records the station's result.</summary>
    private void Finish(Player player)
    {
        switch (Kind)
        {
            case Does.Saves:
                // Saved as its work began.
                break;
            case Does.RevealsMap:
                if (Room.Place.Area.Length == 0)
                    throw new InvalidOperationException($"The map station \"{Name}\" is in a room that is in no area.");
                Room.Session.Progress.Record(MapRevealedFact(Room.Place.Area));
                break;
            case Does.Refills:
                foreach (string amount in Refills)
                    player.Inventory.Fill(amount);
                break;
            default:
                throw new InvalidOperationException($"Undefined station kind {Kind}.");
        }
    }

    /// <summary>Starts its visuals on a timeline; empty leaves them as they are.</summary>
    private void Show(string timeline)
    {
        if (timeline.Length == 0)
            return;
        _timeline = new TimelinePlayer(FrameTimeline.Read(Room.Content, timeline));
        ShowStep();
    }

    private void StepTimeline()
    {
        if (_timeline is null)
            return;
        _timeline.Step();
        ShowStep();
    }

    private void ShowStep()
    {
        if (_timeline is null)
            return;
        foreach (ActorVisual visual in GetChildren().OfType<ActorVisual>())
            visual.Show(_timeline.Shown);
    }

    private void Sound(string sound)
    {
        if (sound.Length > 0)
            Room.Session.Sounds.Request(sound, channel: "objects", from: this);
    }
}
