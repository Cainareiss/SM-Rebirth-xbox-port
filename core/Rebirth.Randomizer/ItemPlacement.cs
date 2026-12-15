using Rebirth.Json;

namespace Game.Randomizer;

/// <summary>
/// How a randomized world's items are placed (<see cref="ItemFiller"/>): Map Rando's item progression settings, each item
/// by its type's data file.
/// </summary>
[JsonSerializable]
[JsonNaming(JsonCase.Snake)]
public sealed partial class ItemPlacement
{
    /// <summary>How many times over their even share of the places the items not placed before are placed at each step: Map Rando's progression rate, Uniform 1 and Fast 2.</summary>
    public double Rate { get; set; }

    /// <summary>The items likelier to come early among those placed to open more of the world.</summary>
    public List<string> Early { get; set; } = [];

    /// <summary>The items likelier to come late among them.</summary>
    public List<string> Late { get; set; } = [];

    /// <summary>The item placed to open more only when there is no other.</summary>
    public string Last { get; set; } = "";

    /// <summary>The items one of which is placed as soon as there is room, whether or not it opens anything.</summary>
    public List<string> EarlyFillers { get; set; } = [];

    /// <summary>The items placed for nothing but to fill a place, with <see cref="Last"/> and <see cref="EarlyFillers"/>; any other fills one only where none of these is left.</summary>
    public List<string> Fillers { get; set; } = [];

    /// <summary>Two items of which the first comes before the second.</summary>
    public List<string> InOrder { get; set; } = [];

    /// <summary>Two items that trade places in the order half the time, at each step anew.</summary>
    public List<string> Traded { get; set; } = [];

    /// <summary>The share of the ammunition found that the logic counts on (<see cref="Holdings"/>).</summary>
    public double AmmunitionCounted { get; set; }
}
