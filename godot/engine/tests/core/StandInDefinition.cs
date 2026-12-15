using Engine.Core;
using Engine.Shared;
using Engine.World.Objects;

namespace Engine.Tests.Core;

/// <summary>The engine's stand-in game for its own checks: it starts in a <see cref="StandInMode"/>.</summary>
public partial class StandInDefinition : GameDefinition
{
    /// <summary>How many updates the first mode runs before handing over.</summary>
    public int UpdatesBeforeHandOver { get; set; } = 3;

    /// <summary>The stand-in game plays by the camera's view alone.</summary>
    public override bool PlaysByDisplay(GameSession session) => false;

    /// <summary>The stand-in game plays everything at full volume.</summary>
    public override (float Music, float Sounds) Volumes(GameSession session) => (1, 1);

    /// <summary>Whether rumbles are felt: on unless a check turns it off.</summary>
    public bool Rumbles { get; set; } = true;

    /// <inheritdoc/>
    public override bool FeelsRumbles(GameSession session) => Rumbles;

    /// <summary>Whether sounds are heard by place: on unless a check turns it off.</summary>
    public bool Stereo { get; set; } = true;

    /// <inheritdoc/>
    public override bool PlacesSounds(GameSession session) => Stereo;

    /// <summary>Every file of a mod is only look or sound to the stand-in's game, which has no play a mod could change.</summary>
    public override bool IsLookOrSound(string path) => true;

    /// <summary>The stand-in's play is never held.</summary>
    public override bool HoldsPlayToItsOwn(GameSession session) => false;

    /// <summary>The stand-in game is shown in a window of the standard screen's size.</summary>
    public override (Godot.Vector2I Size, bool FullScreen) DisplayWindow(GameSession session) => (GameSession.StandardScreen, false);

    /// <summary>The stand-in game's window is always the one of the standard screen's size.</summary>
    public override void SwitchFullScreen(GameSession session)
    {
    }

    /// <summary>The stand-in game's picture is shown as it is.</summary>
    public override PictureFilter? FiltersPicture(GameSession session) => null;

    /// <summary>The stand-in game draws nothing of its own that a lost context could be laid to.</summary>
    public override void ContextLost(GameSession session)
    {
    }

    /// <inheritdoc/>
    public override Renderer? ChosenRenderer(SettingValues settings) => null;

    /// <summary>The stand-in game's diagnostic run plays the stand-in game itself.</summary>
    public override GameDefinition CreateDiagnosticGame() => this;

    /// <summary>The stand-in game's diagnostic run is over at once.</summary>
    public override bool HasDiagnosed(GameSession session) => true;

    /// <summary>The stand-in game announces every item as its type has it.</summary>
    public override ItemAnnouncement AnnouncesItem(GameSession session, ItemType type) => ItemAnnouncement.Of(type);

    /// <summary>The stand-in game plays by the input as it is.</summary>
    public override Engine.Input.GameInput InputOfPlay(GameSession session, Engine.Input.GameInput input) => input;

    /// <summary>The stand-in game's message boxes do as their style says.</summary>
    public override bool MessagesCutSoundsOff(GameSession session) => true;

    /// <summary>Every message is shown as its picture.</summary>
    public override Engine.Ui.WrittenMessage? WritesMessage(GameSession session, string message, Engine.Ui.MessageLettering lettering) => null;

    /// <summary>The language the stand-in game's words are in.</summary>
    public string Words { get; set; } = "english";

    /// <inheritdoc/>
    public override string Language(SettingValues settings) => Words;

    /// <summary>The stand-in game's words are laid out as themselves.</summary>
    public override string LayoutLanguage(GameText words) => Words;

    /// <summary>Whether the first mode is laid over another stand-in mode, which it keeps.</summary>
    public bool FirstLaidOverAnother { get; set; }

    /// <summary>The rumbles the first mode asks for, by the number of its update that asks, from one.</summary>
    public IReadOnlyDictionary<int, Engine.Input.Rumble> RumblesAsked { get; set; } = new Dictionary<int, Engine.Input.Rumble>();

    /// <inheritdoc/>
    public override GameMode CreateFirstMode() => new StandInMode
    {
        Name = "First", UpdatesBeforeHandOver = UpdatesBeforeHandOver, LaidOver = FirstLaidOverAnother ? new StandInMode { Name = "Beneath" } : null,
        RumblesAsked = RumblesAsked,
    };

    /// <inheritdoc/>
    public override Engine.Actors.Player CreatePlayer() => new StandInPlayer { Name = "Player" };

    /// <summary>The number the stand-in game's random sequence starts from.</summary>
    public uint RandomSeed { get; set; } = 1;

    /// <inheritdoc/>
    public override GameMode CreatePauseMode(PlayingMode playing, PauseAsker askedBy) => new PausedMode(playing);

    /// <inheritdoc/>
    public override Engine.World.IScrollCells CreateScrollCells(GameSession session) => new RoomScrollCells();

    /// <inheritdoc/>
    public override ISoundFlow CreateSoundFlow(Engine.Content.ContentLibrary content) => new ImmediateSoundFlow();

    /// <inheritdoc/>
    public override Engine.Shared.IRandomSequence CreateRandomSequence() => new PlainRandomSequence(RandomSeed);

    /// <inheritdoc/>
    public override Engine.Actors.ISpeedReadings CreateSpeedReadings() => new PlainSpeedReadings();

    /// <inheritdoc/>
    public override Engine.Actors.IBodyReadings CreateBodyReadings() => new PlainBodyReadings();

    /// <inheritdoc/>
    public override Dictionary<string, List<string>> StandardBindings => [];

    /// <inheritdoc/>
    public override IReadOnlyDictionary<string, string> StandardControls => new Dictionary<string, string>();

    /// <inheritdoc/>
    public override bool PauseMayBeAsked(GameSession session, Engine.World.Room room) => true;

    /// <inheritdoc/>
    public override GameMode CreateModeForNewGame(GameSession session) => new PlayingMode();

    /// <inheritdoc/>
    public override GameMode CreateDeathMode(PlayingMode playing) => new StandInLoading();

    /// <inheritdoc/>
    public override bool RemainsLeaveDrop(int place) => true;

    /// <inheritdoc/>
    public override Engine.Actors.PickupType? DropLeft(GameSession session, Engine.Actors.PickupType rolled) => rolled;

    /// <inheritdoc/>
    public override int DamageToEnemies(GameSession session, Engine.Shared.Hit hit) => hit.Damage;

    /// <inheritdoc/>
    public override bool StatusLasts(GameSession session, string status) => true;

    /// <inheritdoc/>
    public override IReadOnlyList<ISessionService> CreateServices() => [];

    /// <inheritdoc/>
    public override Engine.Collision.MoveOptions BodyMoves(GameSession session, Engine.Collision.MoveOptions plain) => plain;

    /// <summary>The stand-in game is never exported, so it never makes assets: its checks bring their own.</summary>
    public override Engine.Content.AssetsMaker AssetsMaker =>
        throw new InvalidOperationException("The stand-in game is never exported and makes no assets.");

    /// <summary>The stand-in game has no passage between its rooms: the engine carries none, and its checks try none.</summary>
    public override GameMode CreateRoomTransition(PlayingMode playing, Engine.World.RoomExit exit) =>
        throw new InvalidOperationException("The stand-in game has no way from one room to the next.");
}
