using Engine.Core;
using Engine.Shared;
using Engine.Tests;
using Game.Settings;
using Godot;

namespace Game.Tests.Glitches;

/// <summary>
/// TAS SYNC (#4375): with it on, play goes by the cartridge's own view; with it off, by all a wide display shows, so
/// enemies take their turns and shots fly there too.
/// </summary>
public sealed class PlayViewChecks
{
    [Check]
    public void PlayGoesByTheWideDisplayUnlessTasSyncIsOn()
    {
        GlitchRoom room = GlitchRoom.Open("play_view", 64, 16, (_, row) => row == 12);
        using var play = new GlitchPlay(room, PixelPosition.FromWhole(512, 171), Facing.Right);
        play.Step();
        GameSession session = play.Session;
        session.Shown.Resize(new Vector2I(400, 224));
        PixelRect view = session.Camera.View;

        // The harness plays as the cartridge does, TAS SYNC on.
        Expect.True(PlayerSettings.TasSync.In(session.Settings), "recordings are played with TAS SYNC on");
        Expect.True(session.PlayView == view, "with TAS SYNC on, play goes by the camera's view");

        PlayerSettings.TasSync.Set(session.Options.Settings, false);
        PixelRect wide = session.PlayView;
        Expect.True(wide.Left <= view.Left && wide.Right >= view.Right && wide.Top <= view.Top && wide.Bottom >= view.Bottom,
            "the view of play holds the camera's view");
        Expect.True(wide.Width > view.Width, "with TAS SYNC off, play goes by the wider display");

        // A game layer's TAS SYNC wins over the home layer's.
        PlayerSettings.TasSync.Set(session.Options.Settings, true);
        Expect.True(session.PlayView == view, "a game set to TAS SYNC plays by the camera's view");
    }
}
