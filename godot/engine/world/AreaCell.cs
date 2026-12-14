using Godot;

namespace Engine.World;

/// <summary>One cell of an area's map.</summary>
/// <param name="Place">Its column and row on the map.</param>
/// <param name="Shows">The small picture it shows, by name.</param>
/// <param name="Secret">Whether it shows only once explored, never because the map was revealed.</param>
/// <param name="ExploresAbove">
/// Whether the cell above it is explored with it: a cell whose own upper part is no place to be in, as the low piece
/// of a sloped hallway's floor, whose map has its other half in the cell above.
/// </param>
/// <param name="Fill">
/// The colour its picture's fill shows in once explored, where that is not the sheet's own: a room whose heat burns
/// red, a secret green, a cell fully underwater blue (#4524, #4525, #4541); null for the sheet's own.
/// </param>
public sealed record AreaCell(Vector2I Place, string Shows, bool Secret, bool ExploresAbove = false, Color? Fill = null)
{
    /// <summary>The sheets it is drawn from: those of the area whose map it was read from.</summary>
    public required AreaSheet Sheet { get; init; }

    /// <summary>
    /// The edges whose way is walled up (#4933), each drawn with its gap closed (<see cref="AreaSheet.Doorway"/>): a door
    /// that leads nowhere in a world laid out anew. None for a cell as its map's file gives it.
    /// </summary>
    public IReadOnlySet<Rebirth.Shared.AreaCellEdge> Walled { get; init; } = NoEdges;

    /// <summary>No edges: a cell as its map's file gives it.</summary>
    private static readonly IReadOnlySet<Rebirth.Shared.AreaCellEdge> NoEdges = new HashSet<Rebirth.Shared.AreaCellEdge>();

    /// <summary>Whether <paramref name="other"/> is the same cell: in the same place, showing and drawn alike, walled up on the same edges.</summary>
    public bool Equals(AreaCell? other) =>
        other is not null && (Place, Shows, Secret, ExploresAbove, Fill) == (other.Place, other.Shows, other.Secret, other.ExploresAbove, other.Fill)
        && Sheet.Equals(other.Sheet) && Walled.SetEquals(other.Walled);

    /// <inheritdoc/>
    public override int GetHashCode() => HashCode.Combine(Place, Shows, Secret, ExploresAbove, Fill, Sheet, Walled.Count);
}
