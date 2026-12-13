namespace Rebirth.Values;

/// <summary>A rumble felt in the player's hands.</summary>
[Rebirth.Json.JsonSerializable]
public sealed partial class RumbleData
{
    /// <summary>How hard it is felt.</summary>
    public RumbleStrength Strength { get; set; }

    /// <summary>How many updates it lasts.</summary>
    public int Updates { get; set; }
}
