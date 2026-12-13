using Engine.Audio;
using Engine.Input;
using Godot;

namespace Game.Tools;

/// <summary>
/// The ending by itself, as the recorder plays it: the game begins on the ending, the game cleared in an hour with
/// every item and the animals saved (<see cref="EndingGame"/>), and nothing is pressed. Its last update to record is
/// the one that brings the ending to rest on its sign-off, which then waits for a button no one presses.
/// </summary>
public sealed class EndingPlay : UnattendedPlay
{
    /// <summary>
    /// Begins the ending under <paramref name="host"/>, its sound played into <paramref name="sound"/>, drawn in
    /// <paramref name="look"/>.
    /// </summary>
    public EndingPlay(Node host, ISoundOutput sound, RecordedLook look)
        : base(host, sound, SuperMetroid.Hosting<EndingGame>(ProjectGame()), "ending-movie", look, new NothingPressed(), asCartridge: true)
    {
    }

    /// <inheritdoc/>
    protected override bool HasShownAll => Session.Mode is not Cinematics.Ending ending || ending.IsAtRest;
}
