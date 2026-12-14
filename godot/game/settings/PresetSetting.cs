using Engine.Core;

namespace Game.Settings;

/// <summary>A setting that is a file of the player's, by its place in a folder of them, or off.</summary>
public sealed class PresetSetting(string name) : Setting(name)
{
    private const string Off = "off";

    /// <summary>Its file's place in the folder, as the layers have it; null while it is off, as it is by default.</summary>
    public string? In(SettingValues settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        return settings.Find(Name) is { } text && text != Off ? text : null;
    }

    /// <summary>Sets it in <paramref name="layer"/>: to the file at <paramref name="place"/>, or off.</summary>
    public void Set(Dictionary<string, string> layer, string? place)
    {
        ArgumentNullException.ThrowIfNull(layer);
        layer[Name] = place ?? Off;
    }
}
