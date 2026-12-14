using Godot;

namespace Engine.World;

/// <summary>
/// One area's share of a map (<see cref="Area.Parts"/>): the area whose explored cells progress keeps it among, where its
/// cells lie on the map, and the fact that reveals them. An area's own map is one part of its own, where it lies; a map
/// joined from several areas' (<see cref="Area.Joined"/>, #4928) is one part for each, each where it lies on the whole.
/// </summary>
/// <param name="Area">The area, by its name, as rooms and progress give it.</param>
/// <param name="Offset">How far its cells lie on the map from where they lie on its own: none on its own map.</param>
/// <param name="RevealedBy">The fact that, once recorded, reveals every cell of it that is not secret; empty when nothing does.</param>
public sealed record AreaPart(string Area, Vector2I Offset, string RevealedBy)
{
    /// <summary>Where the cell at <paramref name="place"/> on the map lies on the part's own area's map, as progress keeps it explored.</summary>
    public Vector2I OwnPlace(Vector2I place) => place - Offset;
}
