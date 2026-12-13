namespace Rebirth.Values;

/// <summary>
/// What a sprite set's mod gives of Samus's colours file (<see cref="SamusColoursData"/>): her body's colours in each
/// colouring, laid over the game's own key by key. It gives nothing else, so whatever else the game's file holds is the
/// game's, however the game changes it after the set was made.
/// </summary>
[Rebirth.Json.JsonSerializable]
public sealed partial class SamusSpriteColoursData
{
    /// <summary>Each colouring's colours of her body, by the place it colours, by the colouring.</summary>
    public Dictionary<string, ColourChangeData> Shades { get; set; } = [];
}
