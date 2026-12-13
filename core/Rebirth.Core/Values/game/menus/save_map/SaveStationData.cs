namespace Rebirth.Values;

/// <summary>A place the game is saved at, and where on its area's map it lies, as the rooms' scenes lay the world.</summary>
[Rebirth.Json.JsonSerializable]
public sealed partial class SaveStationData : PlaceData
{
    /// <summary>The place its area's map is first laid about.</summary>
    public PlaceData Anchor { get; set; } = new();
}
