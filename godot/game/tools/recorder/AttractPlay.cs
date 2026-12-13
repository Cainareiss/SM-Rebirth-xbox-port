using Engine.Audio;
using Engine.Input;
using Godot;

namespace Game.Tools;

/// <summary>
/// The attract sequence, as the recorder plays it (#4071): the game begins as it does when switched on, on an empty
/// folder of saves, and nothing is pressed: the title's opening plays to the title at rest, which, left alone, shows
/// its demos; they go straight through, every set one after another, those of a completed game too, with no return
/// to the title between them (<see cref="AttractMovieGame"/>). Its last update to record is the first black one after
/// the last demo, before the title begins again.
/// </summary>
public sealed class AttractPlay : UnattendedPlay
{
    private readonly Menus.DemoSchedule _schedule;

    /// <summary>
    /// Begins the game under <paramref name="host"/>, its sound played into <paramref name="sound"/>, to show at most
    /// <paramref name="demos"/> demos, drawn in <paramref name="look"/>.
    /// </summary>
    public AttractPlay(Node host, ISoundOutput sound, int demos, RecordedLook look)
        : base(host, sound, AttractMovieGame.Of(ProjectGame(), demos), "attract-movie", look, new NothingPressed(), asCartridge: true) =>
        _schedule = Session.Service<Menus.DemoSchedule>();

    /// <inheritdoc/>
    protected override bool HasShownAll => _schedule.HasShownAll;
}
