using Godot;

namespace Engine.World;

/// <summary>
/// The sheets of small pictures one area's map is drawn from: the explored pictures, and those of cells not yet
/// explored, of the cell the player is in and of where each picture shows its fill, all laid out alike. Each cell and
/// marker of a map says which sheets draw it (<see cref="AreaCell.Sheet"/>), so that a map made of rooms from several
/// areas draws each in its own. Two are the same when they name the same pictures of the same size.
/// </summary>
public sealed class AreaSheet : IEquatable<AreaSheet>
{
    private readonly IReadOnlyDictionary<string, Vector2I> _tiles;

    /// <summary>
    /// The sheets, and where on them each small picture is, by its name; and where a way's gap lies along each edge of a
    /// small picture (<paramref name="doorway"/>), null for pictures whose ways are never walled up.
    /// </summary>
    /// <exception cref="InvalidDataException">The tile size is not a positive number of pixels, or the gap does not lie within an edge with wall before it.</exception>
    public AreaSheet(
        string sheet, string unexploredSheet, string hereSheet, string fillSheet, int tileSize, IReadOnlyDictionary<string, Vector2I> tiles,
        (int From, int Length)? doorway = null)
    {
        ArgumentNullException.ThrowIfNull(tiles);
        if (tileSize <= 0)
            throw new InvalidDataException($"The sheet {sheet} gives its tile size as {tileSize}, where it must be a positive number of pixels.");
        if (doorway is { } gap && (gap.From < 1 || gap.Length < 1 || gap.From + gap.Length > tileSize))
            throw new InvalidDataException($"The sheet {sheet} gives its doorway as {gap.Length} pixels from {gap.From}, which is not within an edge of {tileSize} with wall before it.");
        (Sheet, UnexploredSheet, HereSheet, FillSheet, TileSize, _tiles, Doorway) = (sheet, unexploredSheet, hereSheet, fillSheet, tileSize, tiles, doorway);
    }

    /// <summary>
    /// Where a way's gap lies in the wall along each edge of a small picture: from how many pixels along it, and how many
    /// long (#4933); null for pictures whose ways are never walled up. A cell walled up on an edge (<see cref="AreaCell.Walled"/>)
    /// has the gap drawn closed, with the wall's pixel before it.
    /// </summary>
    public (int From, int Length)? Doorway { get; }

    /// <summary>The picture, in the assets tree, holding the map's small pictures in a grid.</summary>
    public string Sheet { get; }

    /// <summary>The picture holding the small pictures of cells not yet explored; empty when those are the explored ones, dimmed.</summary>
    public string UnexploredSheet { get; }

    /// <summary>The picture holding the small pictures of the cell the player is in; empty when that cell is not shown differently.</summary>
    public string HereSheet { get; }

    /// <summary>
    /// The picture holding where each small picture shows its fill, white there and clear elsewhere: a cell whose fill
    /// shows in a colour of its own (<see cref="AreaCell.Fill"/>) has it laid over its picture in that colour.
    /// </summary>
    public string FillSheet { get; }

    /// <summary>The width and height of one small picture, in pixels.</summary>
    public int TileSize { get; }

    /// <inheritdoc/>
    public bool Equals(AreaSheet? other) =>
        other is not null && (Sheet, UnexploredSheet, HereSheet, FillSheet, TileSize, Doorway) == (other.Sheet, other.UnexploredSheet, other.HereSheet, other.FillSheet, other.TileSize, other.Doorway);

    /// <inheritdoc/>
    public override bool Equals(object? obj) => Equals(obj as AreaSheet);

    /// <inheritdoc/>
    public override int GetHashCode() => HashCode.Combine(Sheet, UnexploredSheet, HereSheet, FillSheet, TileSize, Doorway);

    /// <summary>Whether the sheets have a small picture named <paramref name="shows"/>.</summary>
    public bool Has(string shows) => _tiles.ContainsKey(shows);

    /// <summary>Where on the sheets the small picture named <paramref name="shows"/> is, in pixels.</summary>
    /// <exception cref="KeyNotFoundException">The sheets have no picture of that name.</exception>
    public Rect2I PictureOf(string shows)
    {
        Vector2I tile = _tiles[shows];
        return new Rect2I(tile.X * TileSize, tile.Y * TileSize, TileSize, TileSize);
    }
}
