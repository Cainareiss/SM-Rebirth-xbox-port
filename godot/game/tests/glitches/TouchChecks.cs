using Engine.Actors;
using Engine.Core;
using Engine.Input;
using Engine.Shared;
using Engine.Tests;
using Engine.Ui;
using Game.Data;
using Godot;

namespace Game.Tests.Glitches;

/// <summary>
/// The controls over play on a touch screen (#4814): MODERN's stick turns Samus without moving her in its inner zone,
/// moves her in its middle and runs her in its outer, and its buttons and CLASSIC's are held by the fingers on them.
/// </summary>
public sealed class TouchChecks
{
    /// <summary>
    /// Asked to face left, held, while standing facing right, she turns as a tap of left turns her, the turn's own drift
    /// and nothing more, and stands: she does not walk.
    /// </summary>
    [Check]
    public void FacingTheWayBehindTurnsHerAsATapDoes()
    {
        (int tapped, _) = Turned(crouched: false, faced: false);
        (int faced, string state) = Turned(crouched: false, faced: true);
        Expect.Equal(tapped, faced, "she stands where a tap of left leaves her");
        Expect.Equal(nameof(StandingState), state, "she stands");
    }

    /// <summary>Asked to face left, held, while crouched facing right, she turns crouched as a tap of left turns her, and stays crouched.</summary>
    [Check]
    public void FacingTheWayBehindCrouchedTurnsHerAsATapDoes()
    {
        (int tapped, _) = Turned(crouched: true, faced: false);
        (int faced, string state) = Turned(crouched: true, faced: true);
        Expect.Equal(tapped, faced, "she crouches where a tap of left leaves her");
        Expect.Equal(nameof(CrouchingState), state, "she crouches");
    }

    /// <summary>
    /// Where Samus stands across, and in what state, after 30 updates turned left from facing right, standing or crouched:
    /// by face left held throughout, or by left tapped on the first; checking she faces left.
    /// </summary>
    private static (int X, string State) Turned(bool crouched, bool faced)
    {
        using GlitchPlay play = Play();
        play.Steps(10);
        if (crouched)
        {
            play.Step(GameAction.Down);
            play.Steps(10);
        }

        for (int update = 0; update < 30; update++)
            play.Step(faced ? [GameAction.FaceLeft] : update == 0 ? [GameAction.Left] : []);
        Expect.Equal(Rebirth.Shared.Facing.Left, play.Samus.Facing, "she faces left");
        return (play.Samus.Position.X.Whole, play.Samus.State.GetType().Name);
    }

    /// <summary>The stick's zones hold, by how far it is pulled: the inner turns and aims, the middle moves, the outer runs.</summary>
    [Check]
    public void TheSticksZonesTurnMoveAndRun()
    {
        Expect.Equal("", Names(TouchStick.HeldPulled(new Vector2(1, 0))), "pulled hardly at all, nothing");
        Expect.Equal("face_left", Names(TouchStick.HeldPulled(new Vector2(-8, 0))), "inner, left");
        Expect.Equal("face_left", Names(TouchStick.HeldPulled(new Vector2(-18, 0))), "inner, left, a fifth further out twice over (#4847, #4852)");
        Expect.Equal("angle_up,face_right", Names(TouchStick.HeldPulled(new Vector2(6, -6))), "inner, up and right");
        Expect.Equal("angle_down,face_left", Names(TouchStick.HeldPulled(new Vector2(-6, 6))), "inner, down and left");
        Expect.Equal("up", Names(TouchStick.HeldPulled(new Vector2(0, -9))), "inner, up");
        Expect.Equal("down", Names(TouchStick.HeldPulled(new Vector2(0, 9))), "inner, down");
        Expect.Equal("left", Names(TouchStick.HeldPulled(new Vector2(-22, 0))), "middle, left");
        Expect.Equal("right,up", Names(TouchStick.HeldPulled(new Vector2(15, -15))), "middle, up and right");
        Expect.Equal("left,run", Names(TouchStick.HeldPulled(new Vector2(-38, 0))), "outer, left");
    }

    /// <summary>
    /// On MODERN, a finger on the stick's middle zone moves her left, on its inner zone turns her, and on JUMP jumps; on
    /// CLASSIC, the d-pad held left moves her.
    /// </summary>
    [Check]
    public void FingersOnTheControlsHoldThem()
    {
        using GlitchPlay play = Play();
        play.Session.Options.Settings[Game.Settings.PlayerSettings.TouchControls.Name] = "true";
        play.Session.Options.Settings[Game.Settings.PlayerSettings.TouchScheme.Name] = "MODERN";
        play.Steps(10);

        Control stick = Overlay(play, "Stick");
        Vector2 middle = stick.Size / 2;
        play.TouchAt(stick, middle + new Vector2(-8, 0), 30);
        Expect.Equal(Rebirth.Shared.Facing.Left, play.Samus.Facing, "the inner zone turned her left");
        Expect.Equal(Turned(crouched: false, faced: false).X, play.Samus.Position.X.Whole, "the inner zone turned her as a tap of left does, and did not walk her");
        Expect.True(play.Samus.State is StandingState, $"the inner zone left her standing, in {play.Samus.State.GetType().Name}");

        int turned = play.Samus.Position.X.Whole;
        play.TouchAt(stick, middle + new Vector2(-23, 0), 30);
        Expect.True(play.Samus.Position.X.Whole < turned, "the middle zone moved her left");

        play.Steps(20);
        int y = play.Samus.Position.Y.Whole;
        play.TouchAt(Overlay(play, "JUMP"), Overlay(play, "JUMP").Size / 2, 8);
        Expect.True(play.Samus.Position.Y.Whole < y, $"JUMP jumped her, in {play.Samus.State.GetType().Name}");

        play.Steps(120);
        play.Session.Options.Settings[Game.Settings.PlayerSettings.TouchScheme.Name] = "CLASSIC";
        play.Step();
        Control pad = Overlay(play, "Pad");
        int before = play.Samus.Position.X.Whole;
        play.TouchAt(pad, pad.Size / 2 + new Vector2(20, 0), 30);
        Expect.True(play.Samus.Position.X.Whole > before, "the d-pad held right moved her right");
    }

    /// <summary>
    /// CLASSIC's buttons hold what the player has on their controls of the cartridge's until mapped (#4814): A the jump,
    /// and, mapped to DASH on the Touch Mapping page, A runs; B keeps the cartridge's.
    /// </summary>
    [Check]
    public void ClassicsButtonsHoldWhatTheyAreMappedTo()
    {
        using GlitchPlay play = Play();
        Engine.Core.SettingValues settings = play.Session.Settings;
        Expect.Equal(GameAction.Jump, Game.Settings.PlayerSettings.TouchActionOf(settings, play.Session.Options, Controls.A), "A jumps until mapped");
        play.Session.Options.Settings[Game.Settings.PlayerSettings.TouchMappingName(Controls.A)] = Actions.Run.Name;
        Expect.Equal(Actions.Run, Game.Settings.PlayerSettings.TouchActionOf(settings, play.Session.Options, Controls.A), "A runs, mapped to DASH");
        Expect.Equal(Actions.Run, Game.Settings.PlayerSettings.TouchActionOf(settings, play.Session.Options, Controls.B), "B keeps the cartridge's dash");
    }

    /// <summary>
    /// A finger that came onto the stick still pulls it once it has slid far off it without letting go (#4846): all the
    /// way, so she runs.
    /// </summary>
    [Check]
    public void AFingerSlidOffTheStickStillPullsIt()
    {
        using GlitchPlay play = Play();
        play.Session.Options.Settings[Game.Settings.PlayerSettings.TouchControls.Name] = "true";
        play.Session.Options.Settings[Game.Settings.PlayerSettings.TouchScheme.Name] = "MODERN";
        play.Steps(10);
        Control stick = Overlay(play, "Stick");
        int x = play.Samus.Position.X.Whole;
        play.TouchAt(stick, stick.Size / 2 + new Vector2(-20, 0), 2);
        play.TouchAt(stick, stick.Size / 2 + new Vector2(-200, 0), 40);
        Expect.True(play.Samus.Position.X.Whole < x - 40, $"slid off the stick, the finger still moved her left, from {x} to {play.Samus.Position.X.Whole}");
        Expect.True(play.Samus.Input.IsHeld(Actions.Run), "and all the way: she runs");
    }

    /// <summary>
    /// With the touch controls shown, a fresh jump spinning toward a wall within reach jumps off it, turned from it, with
    /// no press of the way away to ready the spin (#4853); with them off, the same presses spin on, as on the cartridge.
    /// </summary>
    [Check]
    public void WithTouchControlsAJumpSpinningTowardAWallJumpsOffIt()
    {
        using (GlitchPlay touched = SpunAtWall(touch: true))
        {
            Expect.True(touched.Samus is { State: WallJumpingState, Facing: Rebirth.Shared.Facing.Left },
                "with the touch controls, she jumped off the wall, facing from it");
        }

        using GlitchPlay untouched = SpunAtWall(touch: false);
        Expect.False(untouched.Samus.State is WallJumpingState, "without them, she spun on");
    }

    /// <summary>
    /// For 300 ms (18 updates) after the touch controls' wall jump, the way away from the wall is held for her though the
    /// way toward it is held (#4854): she goes on away from it. Then the player's own hold steers her again.
    /// </summary>
    [Check]
    public void TheTouchWallJumpHoldsTheWayAwayFor300Ms()
    {
        using GlitchPlay play = SpunAtWall(touch: true);
        int launched = play.Samus.Position.X.Whole;
        for (int update = 0; update < 18; update++)
        {
            play.Step(GameAction.Right, GameAction.Jump);
            Expect.True(play.Samus.Input.IsHeld(GameAction.Left) && !play.Samus.Input.IsHeld(GameAction.Right),
                $"update {update + 1} after the launch, the way away is held for her");
        }

        Expect.True(play.Samus.Position.X.Whole < launched - 8, $"she went on away from the wall: from {launched} to {play.Samus.Position.X.Whole}");
        play.Step(GameAction.Right, GameAction.Jump);
        Expect.True(play.Samus.Input.IsHeld(GameAction.Right) && !play.Samus.Input.IsHeld(GameAction.Left), "after 300 ms, the player's hold steers her");
    }

    /// <summary>
    /// Samus run at a wall, spun into a jump toward it, and, once near it, her jump pressed again with the way toward it
    /// held throughout: the play as the press has been played, with the touch controls or without.
    /// </summary>
    private static GlitchPlay SpunAtWall(bool touch)
    {
        const int Wall = 24 * 16;
        var play = new GlitchPlay(GlitchRoom.Open("wall", 32, 16, (column, row) => row == 12 || column == 24), PixelPosition.FromWhole(256, 171), Rebirth.Shared.Facing.Right);
        Game.Settings.PlayerSettings.TasSync.Set(play.Session.Options.Settings, false);
        play.Session.Options.Settings[Game.Settings.PlayerSettings.TouchControls.Name] = touch ? "true" : "false";
        play.Steps(5);
        for (int update = 0; update < 60 && play.Samus.Position.X.Whole < Wall - 70; update++)
            play.Step(GameAction.Right);
        // Spun into the wall: carried until it stops her.
        for (int update = 0; update < 60 && play.Samus.Position.X.Whole < Wall - 12; update++)
            play.Step(GameAction.Right, GameAction.Jump);
        play.Step(GameAction.Right);
        Expect.True(play.Samus.State is SpinJumpingState, $"she spins at the wall, in {play.Samus.State.GetType().Name} at {play.Samus.Position}");
        play.Step(GameAction.Right, GameAction.Jump);
        return play;
    }

    /// <summary>
    /// MODERN's SHOT uses what is in her hand (#4858): with the X-ray scope, the run, so that held at rest it opens the
    /// scope; with the beam, the shot.
    /// </summary>
    [Check]
    public void ModernShotHoldsTheXrayScopeWhileItIsInHand()
    {
        using GlitchPlay play = Play();
        play.Session.Options.Settings[Game.Settings.PlayerSettings.TouchControls.Name] = "true";
        play.Steps(5);
        Control shot = Overlay(play, "SHOT");
        play.TouchAt(shot, shot.Size / 2, 1);
        Expect.True(play.Samus.Input.IsHeld(GameAction.Attack) && !play.Samus.Input.IsHeld(Actions.Run), "with the beam in hand, SHOT shoots");

        play.Steps(20);
        play.Samus.Inventory.Grant(Equipment.XrayScope);
        play.Samus.Select(Equipment.XrayScope);
        play.Steps(2);
        play.TouchAt(shot, shot.Size / 2, 1);
        Expect.True(play.Samus.Input.IsHeld(Actions.Run) && !play.Samus.Input.IsHeld(GameAction.Attack), "with the scope in hand, SHOT holds the run");
        play.TouchAt(shot, shot.Size / 2, 10);
        Expect.True(play.Samus.State is XrayState, $"held, it opened the scope, in {play.Samus.State.GetType().Name}");
    }

    /// <summary>Until the player sets the scheme, the touch controls are MODERN (#4839).</summary>
    [Check]
    public void ModernIsTheSchemeUntilSet() =>
        Expect.Equal(TouchOverlay.Modern, Game.Settings.PlayerSettings.TouchScheme.In(new Engine.Core.SettingValues(new Dictionary<string, string>())));

    /// <summary>Play on a floor, Samus standing on it facing right.</summary>
    private static GlitchPlay Play() =>
        new(GlitchRoom.Open("touch", 32, 16, (_, row) => row == 12), PixelPosition.FromWhole(256, 171), Rebirth.Shared.Facing.Right);

    /// <summary>The control over play named <paramref name="name"/>.</summary>
    private static Control Overlay(GlitchPlay play, string name)
    {
        GameHud hud = (play.Session.Mode as PlayingMode ?? throw new CheckFailedException("The game is not in play.")).Hud
            ?? throw new CheckFailedException("Play shows no HUD.");
        return hud.GetNode<Control>($"TouchOverlay/{name}");
    }

    /// <summary>The names of <paramref name="actions"/>, in order of their names.</summary>
    private static string Names(IEnumerable<GameAction> actions) => string.Join(",", actions.Select(action => action.Name).Order(StringComparer.Ordinal));
}
