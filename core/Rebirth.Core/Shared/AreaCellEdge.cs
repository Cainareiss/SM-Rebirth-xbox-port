namespace Rebirth.Shared;

/// <summary>The edge of a map cell a marker lies on, as a half of a door does.</summary>
public enum AreaCellEdge
{
    /// <summary>The cell's left wall.</summary>
    Left,

    /// <summary>The cell's right wall.</summary>
    Right,

    /// <summary>The cell's ceiling.</summary>
    Top,

    /// <summary>The cell's floor.</summary>
    Bottom,
}
