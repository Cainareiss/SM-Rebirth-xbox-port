using Engine.Core;

namespace Game.Settings;

/// <summary>A setting that is a number of minutes, or off.</summary>
public sealed class MinutesSetting(string name) : Setting(name)
{
    private const string Off = "off";

    /// <summary>Its minutes, as the layers have it; null while it is off, as it is by default.</summary>
    public int? In(SettingValues settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        return settings.Find(Name) is { } text && text != Off ? settings.Number(Name, 0) : null;
    }

    /// <summary>Sets it in <paramref name="layer"/>: to so many minutes, or off.</summary>
    public void Set(Dictionary<string, string> layer, int? minutes)
    {
        ArgumentNullException.ThrowIfNull(layer);
        layer[Name] = minutes is { } set ? SettingValues.Written(set) : Off;
    }
}
