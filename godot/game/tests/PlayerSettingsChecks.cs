using Engine.Core;
using Engine.Tests;
using Game.Settings;

namespace Game.Tests;

/// <summary>Checks of the game's own settings: their defaults, the bounds they are kept in, and how the darkness follows the lights.</summary>
public sealed class PlayerSettingsChecks
{
    [Check]
    public void WithNothingSetTheLightsAndEffectsAreOnAtTheDefaultDarknessAndTheEndingTakesTheTimePlayed()
    {
        var settings = new LayeredSettings(new Dictionary<string, string>());
        Expect.True(PlayerSettings.Lights.In(settings));
        Expect.True(PlayerSettings.Effects3D.In(settings));
        Expect.Equal(40, PlayerSettings.Darkness.In(settings));
        Expect.Equal(0.8f, PlayerSettings.DarknessShare(settings));
        Expect.True(PlayerSettings.EndingTime.In(settings) is null);
    }

    [Check]
    public void WithNothingSetHapticsAreOnUntilTurnedOff()
    {
        var layer = new Dictionary<string, string>();
        var settings = new LayeredSettings(layer);
        Expect.True(PlayerSettings.Haptics.In(settings));
        PlayerSettings.Haptics.Set(layer, false);
        Expect.False(PlayerSettings.Haptics.In(settings));
    }

    [Check]
    public void TheDarknessIsNoneWhileTheLightsAreOffAndItsShareOtherwise()
    {
        var layer = new Dictionary<string, string>();
        var settings = new LayeredSettings(layer);
        PlayerSettings.Darkness.Set(layer, 20);
        Expect.Equal(0.4f, PlayerSettings.DarknessShare(settings));
        PlayerSettings.Darkness.Set(layer, 100);
        Expect.Equal(2f, PlayerSettings.DarknessShare(settings));
        PlayerSettings.Lights.Set(layer, false);
        Expect.Equal(0f, PlayerSettings.DarknessShare(settings));
        Expect.Equal(100, PlayerSettings.Darkness.In(settings));
    }

    [Check]
    public void TheRendererIsTheComputersOwnUntilChosenAndStepsThroughAutoAndTheRenderersOffered()
    {
        var layer = new Dictionary<string, string>();
        var settings = new LayeredSettings(layer);
        Expect.True(PlayerSettings.ChosenRenderer(settings) is null);

        // Stepped on from AUTO, each renderer this computer's game offers is chosen in turn, and then AUTO again.
        foreach (Renderer offered in Renderer.Offered)
        {
            PlayerSettings.StepRenderer(settings, layer, 1);
            Expect.Equal(offered, PlayerSettings.ChosenRenderer(settings));
        }

        PlayerSettings.StepRenderer(settings, layer, 1);
        Expect.True(PlayerSettings.ChosenRenderer(settings) is null);
        PlayerSettings.StepRenderer(settings, layer, -1);
        Expect.Equal(Renderer.Offered[^1], PlayerSettings.ChosenRenderer(settings));
    }

    [Check]
    public void ALevelIsKeptBetweenNoneAndTheMost()
    {
        var layer = new Dictionary<string, string>();
        var settings = new LayeredSettings(layer);
        PlayerSettings.Darkness.Set(layer, PlayerSettings.FullLevel + PlayerSettings.LevelStep);
        Expect.Equal(PlayerSettings.FullLevel, PlayerSettings.Darkness.In(settings));
        PlayerSettings.Darkness.Set(layer, -PlayerSettings.LevelStep);
        Expect.Equal(0, PlayerSettings.Darkness.In(settings));

        // A level written beyond its bounds by hand is read within them.
        layer[PlayerSettings.Darkness.Name] = "250";
        Expect.Equal(PlayerSettings.FullLevel, PlayerSettings.Darkness.In(settings));
    }

    [Check]
    public void TheEndingTimeIsSetInMinutesOrOffAndTheGameLayerOverridesTheHomeLayer()
    {
        var home = new Dictionary<string, string>();
        var game = new Dictionary<string, string>();
        var settings = new LayeredSettings(home, game);
        PlayerSettings.EndingTime.Set(home, 90);
        Expect.Equal(90, PlayerSettings.EndingTime.In(settings));
        PlayerSettings.EndingTime.Set(game, null);
        Expect.True(PlayerSettings.EndingTime.In(settings) is null);
        game.Clear();
        Expect.Equal(90, PlayerSettings.EndingTime.In(settings));
    }
}
