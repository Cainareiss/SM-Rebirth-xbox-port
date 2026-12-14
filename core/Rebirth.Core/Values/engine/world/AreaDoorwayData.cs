namespace Rebirth.Values;

/// <summary>
/// Where a way's gap lies in the wall along any edge of an area map's small pictures (#4933): from how many pixels along
/// the edge, and how many long. A cell whose doorway is walled up has the gap drawn closed.
/// </summary>
[Rebirth.Json.JsonSerializable]
public sealed partial class AreaDoorwayData
{
    /// <summary>The first pixel of the gap along the edge, from the edge's top or left.</summary>
    public int From { get; set; }

    /// <summary>How many pixels long the gap is.</summary>
    public int Length { get; set; }
}
