using Engine.Input;

namespace Engine.Core;

/// <summary>
/// What gameplay has asked the player to feel, and the rumble felt now: the part of <see cref="SoundRequests"/> that
/// decides it. Two rumbles are never felt at once: one asked for while another is felt takes its place if it is harder,
/// or as hard and lasting longer than what is left of it; otherwise it is not felt. Each rumble that starts is taken on
/// the update it is asked for (<see cref="TakeStarted"/>).
/// </summary>
internal sealed class Rumbles
{
    /// <summary>The rumble felt now, and how many updates are left of it, this one among them; none once it is over.</summary>
    private Rumble? _felt;
    private int _left;

    /// <summary>The rumble that started on this update, not yet taken; none if none did.</summary>
    private Rumble? _started;

    /// <summary>Asks for <paramref name="rumble"/> to be felt from this update.</summary>
    public void Request(Rumble rumble)
    {
        ArgumentNullException.ThrowIfNull(rumble);
        if (_felt is { } felt && _left > 0
            && (rumble.Strength < felt.Strength || (rumble.Strength == felt.Strength && rumble.Updates <= _left)))
        {
            return;
        }

        (_felt, _left, _started) = (rumble, rumble.Updates, rumble);
    }

    /// <summary>Opens an update: the rumble felt has one update fewer left.</summary>
    public void OpenUpdate()
    {
        if (_left > 0)
            _left--;
        if (_left == 0)
            _felt = null;
    }

    /// <summary>The rumble that started since it was last taken, which is then taken; none if none did.</summary>
    public Rumble? TakeStarted()
    {
        Rumble? started = _started;
        _started = null;
        return started;
    }
}
