using Godot;

namespace Engine.World;

/// <summary>
/// A marker on an area's map: a sign of something at a cell. It is one of the map's small pictures laid over its
/// cell, or a picture of its own with its corner at a place in the map's pixels.
/// </summary>
/// <param name="Place">The column and row of the cell it marks.</param>
/// <param name="Shows">The small picture of the map's sheet it shows, by name; empty for one with a picture of its own.</param>
/// <param name="Picture">The file of its own picture; empty for one that shows a small picture of the sheet.</param>
/// <param name="At">For one with a picture of its own, where that picture's corner lies on the map, in pixels.</param>
/// <param name="When">When it shows.</param>
/// <param name="Facts">For one with a picture of its own, the facts that change it: once every one is held, it shows <paramref name="ChangedPicture"/>. None for one that never changes.</param>
/// <param name="ChangedPicture">The file of the picture it shows once every one of <paramref name="Facts"/> is held; empty for one that never changes.</param>
/// <param name="Unless">The fact that, once held, hides it; empty for none.</param>
public sealed record AreaMarker(
    Vector2I Place, string Shows, string Picture, Vector2I At, AreaMarkerShows When, IReadOnlyList<string> Facts, string ChangedPicture, string Unless)
{
    /// <summary>The sheets that draw it, where it shows one of their small pictures: those of the area whose map it was read from.</summary>
    public required AreaSheet Sheet { get; init; }

    /// <summary>The edge of its cell it lies on, as a half of a door does; null for one within its cell.</summary>
    public AreaCellEdge? Edge { get; init; }
}
