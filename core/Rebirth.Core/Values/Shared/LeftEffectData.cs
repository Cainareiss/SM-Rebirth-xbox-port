namespace Rebirth.Values;

/// <summary>An effect left behind, and where.</summary>
[Rebirth.Json.JsonSerializable]
public sealed partial class LeftEffectData
{
    /// <summary>The data file of the timeline it plays.</summary>
    public string Effect { get; set; } = "";

    /// <summary>Where it is left, from the place of what leaves it.</summary>
    public Point At { get; set; } = new();
}
