using Engine.Shared;

namespace Engine.Actors;

/// <summary>
/// Turning around on the ground, standing or crouched. The player faces the new way from the start and goes on moving
/// the old way, reversing, by the turn's own move values; each update of the turn ends their momentum. When its time
/// is up they stand, or crouch as they were, unless the turn was given something else to lead to. A crouched turn made
/// aiming anywhere but level moves up and down as a turn in the air does (<see cref="AirTurningState.MoveDown"/>):
/// gravity builds on the player's speed down through it, and the ground stops the move but not the speed, which stays
/// with them until something sets it afresh.
/// </summary>
public sealed class TurningState : PlayerState
{
    /// <summary>A throw that goes on carrying the player in this state carries them by the move values the state itself steers by.</summary>
    public override string? MovesWhenThrown => TurningMoves;

    /// <summary>What is left of the turn, counted by its pictures.</summary>
    private PictureCount _left;

    /// <summary>A turn on the ground.</summary>
    /// <param name="crouched">Whether the player turns crouched, and stays so.</param>
    public TurningState(bool crouched = false) => Crouched = crouched;

    /// <summary>A turn on the ground, standing, that leads to <paramref name="then"/> when its time is up and not to standing.</summary>
    public TurningState(PlayerState then)
    {
        ArgumentNullException.ThrowIfNull(then);
        _then = then;
    }

    /// <summary>The state the turn leads to, where that is not standing or the crouch it was made in.</summary>
    private readonly PlayerState? _then;

    /// <summary>Whether the player turns crouched.</summary>
    public bool Crouched { get; }

    /// <summary>
    /// Whether a jump can be asked for during the turn: not in a standing one that leads to standing, begun in one of
    /// the player's jumpless aims (<see cref="PlayerValues.JumplessTurnAims"/>). One that leads to a state of its own takes it.
    /// </summary>
    public bool TakesJump { get; private set; } = true;

    /// <inheritdoc/>
    public override bool CanAttack => false;

    /// <inheritdoc/>
    public override bool HoldsOffInterruptions => true;

    /// <inheritdoc/>
    public override void Enter(Player owner)
    {
        TakesJump = Crouched || _then is not null || !owner.Values.JumplessTurnAims.Contains(owner.Aim);
        owner.TurnAround();
        _left = PictureCount.Begin(owner, owner.TurnPicturesFor(this));
    }

    /// <summary>
    /// Standing, a jump can be asked for, and the new way held keeps the turn. Crouched, anything held keeps it. With
    /// neither, the player stops reversing. A turn that takes no jump is asked for none.
    /// </summary>
    public override PlayerState? Asked(Player owner)
    {
        if (Crouched)
            return owner.Input.AnyHeld ? this : null;
        if (owner.JumpPressed && TakesJump)
            return new JumpingState();
        return owner.Intent != 0 && (owner.Intent > 0) == (owner.Facing == Facing.Right) ? this : null;
    }

    /// <inheritdoc/>
    public override PlayerState? Move(Player owner)
    {
        // The update's movement still carries what the turn began with; the turn ends the momentum afterwards. A turn
        // that leaves the ground is finished all the same, and what follows it finds the ground gone.
        owner.StepDash(building: false);
        owner.Steer(owner.Moves(TurningMoves));
        owner.MoveAcross();
        if (Crouched && owner.Aim != Aim.Forward)
            AirTurningState.MoveDown(owner);
        else
            owner.PressToGround();
        owner.LoseMomentum();
        _left = _left.Stepped(owner);
        return null;
    }

    /// <summary>The turn's time goes on while something moves the player in its place.</summary>
    public override void WhileMovedInItsPlace(Player owner) => _left = _left.Stepped(owner);

    /// <inheritdoc/>
    public override PlayerState? Ended(Player owner)
    {
        if (_left.IsRunning)
            return null;
        owner.ArmJumpBuffer();
        return _then ?? (Crouched ? new CrouchingState() : new StandingState());
    }

    /// <summary>A jump asked for on the last update of the turn is not lost to its end.</summary>
    public override bool EndGivesWayTo(PlayerState asked) => true;

    /// <summary>With the new way let go, the turn goes on, but the player no longer reverses: they are steered.</summary>
    public override PlayerState? Unasked(Player owner)
    {
        owner.Steering = Steering.Steered;
        owner.EndMomentum();
        return null;
    }

    /// <summary>Left and right held together are read as the way turned to, which the player now faces: the turn is kept.</summary>
    public override int ReadsBothAcross(Player owner) => Forward(owner);
}
