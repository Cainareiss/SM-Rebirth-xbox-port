namespace Rebirth.Values;

/// <summary>An area's map: its cells, its markers and its labels, and the sheets of their pictures.</summary>
[Rebirth.Json.JsonSerializable]
public sealed partial class AreaData
{
    /// <summary>The area's name.</summary>
    public string Name { get; set; } = "";

    /// <summary>What reveals its map.</summary>
    public string? RevealedBy { get; set; }

    /// <summary>The sheet of its small pictures.</summary>
    public string Sheet { get; set; } = "";

    /// <summary>The sheet of its small pictures unexplored.</summary>
    public string? UnexploredSheet { get; set; }

    /// <summary>The sheet of the small pictures of where Samus is.</summary>
    public string? HereSheet { get; set; }

    /// <summary>The sheet of its fills.</summary>
    public string FillSheet { get; set; } = "";

    /// <summary>The size of a small picture, in pixels.</summary>
    public int TileSize { get; set; }

    /// <summary>Where a way's gap lies along each edge of its small pictures; none for pictures whose ways are never walled up.</summary>
    public AreaDoorwayData? Doorway { get; set; }

    /// <summary>Where each small picture lies in the sheet, by its name.</summary>
    public Dictionary<string, TilePlaceData> Tiles { get; set; } = [];

    /// <summary>Its cells.</summary>
    public List<AreaCellData> Cells { get; set; } = [];

    /// <summary>Its markers.</summary>
    public List<AreaMarkerData>? Markers { get; set; }

    /// <summary>Its labels.</summary>
    public List<AreaLabelData>? Labels { get; set; }
}
