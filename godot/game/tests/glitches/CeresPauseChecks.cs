using Engine.Input;
using Engine.Shared;
using Engine.Tests;
using Game.Data;
using Game.Settings;

namespace Game.Tests.Glitches;

/// <summary>Start on Ceres (#4459): the game pauses there, but where play is held to the cartridge's, which gives no pause there.</summary>
public sealed class CeresPauseChecks
{
    /// <summary>How many updates the pause screen is given to come into use.</summary>
    private const int Most = 120;

    [Check]
    public void StartPausesOnCeresButUnderTasSync()
    {
        foreach (bool tasSync in new[] { false, true })
        {
            GlitchRoom room = GlitchRoom.Open("ceres_pause", 16, 16, (_, row) => row == 12) with { Area = Areas.Ceres };
            using var play = new GlitchPlay(room, PixelPosition.FromWhole(128, 171), Facing.Right);
            PlayerSettings.TasSync.Set(play.Session.Options.Settings, tasSync);
            play.Step();
            play.Step(GameAction.Pause);
            bool paused = false;
            for (int update = 0; update < Most && !paused; update++)
            {
                paused = play.Session.Mode is PauseScreen { Doing: PauseScreen.Phase.InUse };
                play.Step();
            }

            Expect.Equal(!tasSync, paused);
        }
    }
}
