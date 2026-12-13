using Engine.Core;

namespace Game.Settings;

/// <summary>A setting that is a span of time, in hundredths of a second, or not set, as it is by default.</summary>
public sealed class TimeSetting(string name) : Setting(name)
{
    /// <summary>Its hundredths of a second, as the layers have it; null while no layer sets it.</summary>
    public int? In(LayeredSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        return settings.Find(Name) is null ? null : settings.Number(Name, 0);
    }

    /// <summary>Sets it in <paramref name="layer"/> to <paramref name="hundredths"/> of a second.</summary>
    public void Set(Dictionary<string, string> layer, int hundredths)
    {
        ArgumentNullException.ThrowIfNull(layer);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(hundredths);
        layer[Name] = LayeredSettings.Written(hundredths);
    }
}
