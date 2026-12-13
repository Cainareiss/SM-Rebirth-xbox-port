using Engine.Input;
using Engine.World;

namespace Engine.Core;

/// <summary>
/// Where gameplay asks to hear something, and to feel it. A sound is asked for by name, on a named channel, with a
/// priority; music by name. It plays nothing itself and decides nothing itself: the session's <see cref="ISoundFlow"/>
/// says whether each request is let in and when it starts, and the audio director plays what has started. Because the
/// flow is moved on once an update by the game, the few behaviours that wait on sound never depend on a sound device's
/// timing. A rumble, felt in the player's hands as an explosion is heard, is asked for here too; which one is felt is
/// decided here (<see cref="Rumbles"/>), and the game loop has the player feel each that starts.
/// </summary>
public sealed class SoundRequests
{
    /// <summary>Requests that go by <paramref name="flow"/>.</summary>
    public SoundRequests(ISoundFlow flow)
    {
        ArgumentNullException.ThrowIfNull(flow);
        Flow = flow;
    }

    /// <summary>How what is asked for comes to be heard.</summary>
    public ISoundFlow Flow { get; }

    /// <summary>What is asked to be felt, and the rumble felt now.</summary>
    private readonly Rumbles _rumbles = new();

    /// <summary>The music playing, by name, as gameplay sees it; empty for silence.</summary>
    public string Music => Flow.Music;

    /// <summary>The sound effects heard in the music playing, a sound by name; empty for none.</summary>
    public string MusicSoundEffects => Flow.MusicSoundEffects;

    /// <summary>Whether the music playing, and the sound effects heard in it, loop.</summary>
    public bool MusicLoops => Flow.MusicLoops;

    /// <summary>Whether a sound that was asked for is still waiting to be handed on to be heard.</summary>
    public bool HasQueuedSounds => Flow.HasWaitingSounds;

    /// <summary>Whether music that was asked for is still waiting to play.</summary>
    public bool HasQueuedMusic => Flow.HasWaitingMusic;

    /// <summary>Asks for a sound, and says what became of the request.</summary>
    /// <param name="sound">
    /// The sound, by name. A name may say its own priority after a colon ("enemy_cry:low"), as a sound named in a
    /// data file or in a timeline's cue does when its priority is not the usual one; it is then asked with that.
    /// </param>
    /// <param name="channel">The channel it sounds on.</param>
    /// <param name="priority">How readily it gives way when sounds are waiting, for a name that does not say.</param>
    /// <param name="from">
    /// What in the room makes it, which it is heard from; none for a sound of no one place. Nothing of play reads it.
    /// </param>
    public SoundAdmission Request(string sound, string channel = "", SoundPriority priority = SoundPriority.Normal, ISoundSource? from = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(sound);
        int colon = sound.IndexOf(':');
        return colon < 0
            ? Flow.Ask(sound, channel, priority, from)
            : Flow.Ask(sound[..colon], channel, PriorityNamed(sound[(colon + 1)..], sound), from);
    }

    /// <summary>The priority a sound's name says after its colon.</summary>
    private static SoundPriority PriorityNamed(string name, string sound) => name switch
    {
        "when_idle" => SoundPriority.WhenIdle,
        "low" => SoundPriority.Low,
        "normal" => SoundPriority.Normal,
        "high" => SoundPriority.High,
        "essential" => SoundPriority.Essential,
        _ => throw new InvalidOperationException($"The sound \"{sound}\" names a priority that is none: when_idle, low, normal, high or essential."),
    };

    /// <summary>
    /// Asks for every sound to stop, as when the game is paused, with the priority of a sound asked for. The music
    /// plays on.
    /// </summary>
    public void StopAll(SoundPriority priority = SoundPriority.Normal) => Flow.AskSilence(priority);

    /// <summary>Asks for the music to be <paramref name="music"/>, by name; empty for silence.</summary>
    /// <param name="music">The music.</param>
    /// <param name="wait">How many updates it waits before it plays, once its turn has come; none for the shortest wait there is.</param>
    public void RequestMusic(string music, int wait = 0)
    {
        ArgumentNullException.ThrowIfNull(music);
        Flow.AskMusic(music, wait);
    }

    /// <summary>
    /// Asks for a fanfare: a piece heard in the music's place, after which the music there was comes back, when the
    /// session's flow says.
    /// </summary>
    public void RequestFanfare(string fanfare)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(fanfare);
        Flow.AskFanfare(fanfare);
    }

    /// <summary>Says that what a fanfare was asked for is over, as its message closes.</summary>
    public void EndFanfare() => Flow.EndFanfare();

    /// <summary>Asks for the music of a room being set up to be played. The room asks, once its version is chosen.</summary>
    public void EnterRoom(Room room)
    {
        ArgumentNullException.ThrowIfNull(room);
        Flow.EnterRoom(room);
    }

    /// <summary>Whether everything sounding is to fall silent at once; asking takes the request. The audio director asks.</summary>
    public bool TakeStop() => Flow.TakeSilence();

    /// <summary>The sounds that started since they were last taken. The audio director takes them once per update.</summary>
    public IReadOnlyList<AcceptedSound> TakeAccepted() => Flow.TakeStarted();

    /// <summary>Asks for <paramref name="rumble"/> to be felt from this update, unless the one felt now holds (<see cref="Rumbles"/>).</summary>
    public void RequestRumble(Rumble rumble) => _rumbles.Request(rumble);

    /// <summary>The rumble that started since it was last taken; none if none did. The game loop takes it once per update.</summary>
    public Rumble? TakeRumble() => _rumbles.TakeStarted();

    /// <summary>Opens an update, before the mode in control plays it.</summary>
    internal void OpenUpdate(bool musicTurn)
    {
        Flow.OpenUpdate(musicTurn);
        _rumbles.OpenUpdate();
    }

    /// <summary>Closes an update, after the mode in control has played it.</summary>
    internal void CloseUpdate(ClosingSoundWork work) => Flow.CloseUpdate(work);
}
