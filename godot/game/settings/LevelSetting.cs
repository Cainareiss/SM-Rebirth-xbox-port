using Engine.Core;

namespace Game.Settings;

/// <summary>A setting that is a level, from none to <paramref name="most"/>, set a step at a time.</summary>
public sealed class LevelSetting(string name, int fallback, int most, int step) : Setting(name)
{
    /// <summary>The most it is set to.</summary>
    public int Most { get; } = most;

    /// <summary>How far one step moves it.</summary>
    public int Step { get; } = step;

    /// <summary>Its level, as the layers have it.</summary>
    public int In(SettingValues settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        return Math.Clamp(settings.Number(Name, fallback), 0, Most);
    }

    /// <summary>Its level as a share of the most, from none to one.</summary>
    public float Share(SettingValues settings) => In(settings) / (float)Most;

    /// <summary>Sets it in <paramref name="layer"/>, kept between none and the most.</summary>
    public void Set(Dictionary<string, string> layer, int level)
    {
        ArgumentNullException.ThrowIfNull(layer);
        layer[Name] = SettingValues.Written(Math.Clamp(level, 0, Most));
    }
}
