using Engine.Core;

namespace Game.Settings;

/// <summary>A setting that is on or off.</summary>
public sealed class FlagSetting(string name, bool fallback) : Setting(name)
{
    /// <summary>Whether it is on, as the layers have it.</summary>
    public bool In(SettingValues settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        return settings.Flag(Name, fallback);
    }

    /// <summary>Sets it in <paramref name="layer"/>.</summary>
    public void Set(Dictionary<string, string> layer, bool on)
    {
        ArgumentNullException.ThrowIfNull(layer);
        layer[Name] = SettingValues.Written(on);
    }
}
