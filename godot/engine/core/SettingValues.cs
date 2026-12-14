using System.Globalization;

namespace Engine.Core;

/// <summary>
/// A game's own settings, each a value by name as text, read through the readers that give a default for a name none
/// is set for. They are one set, the options' (<see cref="Options.Settings"/>), kept on disk and shared by every saved
/// game: no game holds settings of its own, and loading or beginning one changes none (#4647).
/// </summary>
public sealed class SettingValues
{
    private readonly Dictionary<string, string> _values;

    /// <summary>The settings <paramref name="values"/> holds, read as they change.</summary>
    public SettingValues(Dictionary<string, string> values)
    {
        ArgumentNullException.ThrowIfNull(values);
        _values = values;
    }

    /// <summary>The value set for <paramref name="name"/>; null when none is.</summary>
    public string? Find(string name)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        return _values.GetValueOrDefault(name);
    }

    /// <summary>A setting that is on or off, <paramref name="fallback"/> when none is set.</summary>
    /// <exception cref="InvalidDataException">The value held is not "true" or "false".</exception>
    public bool Flag(string name, bool fallback) => Find(name) switch
    {
        null => fallback,
        "true" => true,
        "false" => false,
        { } other => throw new InvalidDataException($"The setting \"{name}\" is \"{other}\", which is neither \"true\" nor \"false\"."),
    };

    /// <summary>A setting that is a whole number, <paramref name="fallback"/> when none is set.</summary>
    /// <exception cref="InvalidDataException">The value held is not a whole number.</exception>
    public int Number(string name, int fallback) => Find(name) switch
    {
        null => fallback,
        { } text when int.TryParse(text, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out int value) => value,
        { } other => throw new InvalidDataException($"The setting \"{name}\" is \"{other}\", which is not a whole number."),
    };

    /// <summary>A flag as a setting is written.</summary>
    public static string Written(bool value) => value ? "true" : "false";

    /// <summary>A whole number as a setting is written.</summary>
    public static string Written(int value) => value.ToString(CultureInfo.InvariantCulture);
}
