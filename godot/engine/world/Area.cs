using Engine.Content;
using Godot;

namespace Engine.World;

/// <summary>
/// An area of the world as its map shows it: its name, the cells of its map and what each shows, its markers, and the
/// sheet of small pictures the map is drawn from. It is read from a data file and never changes; what the player has
/// explored is in progress, not here.
/// </summary>
/// <remarks>
/// <code>
/// { "name": "caves", "revealed_by": "caves map seen",
///   "sheet": "maps/tiles.png", "tile_size": 8,
///   "tiles": { "corridor": { "column": 0, "row": 0 }, "save": { "column": 1, "row": 0 } },
///   "cells": [ { "column": 3, "row": 2, "shows": "corridor" }, { "column": 4, "row": 2, "shows": "corridor", "secret": true } ],
///   "markers": [ { "column": 3, "row": 2, "shows": "save" } ] }
/// </code>
/// A secret cell shows only once explored, never because the map was revealed. A cell may say that the cell above
/// it is explored with it ("explores_above": true). An area may give two more sheets
/// laid out as "sheet" is: "unexplored_sheet", the pictures of cells that show but have not been explored, and
/// "here_sheet", the pictures of the cell the player is in. It may give "labels": pictures of their own laid over
/// the map at a place in its pixels, each an "x", a "y", a "picture" file, and optionally "when", a fact that must
/// be held for it to show, and "unless", a fact that hides it. A marker may have a picture of its own in place of
/// one of the sheet's ("picture" for "shows"), with where its corner lies on the map in pixels ("x", "y"); and any
/// marker may say "when" it shows: "with_cell" (while its cell shows, which is so when it does not say), "explored"
/// (only once its cell has been explored) or "always". A marker with a picture of its own may change it: it lists
/// "facts", and once every one of them is held it shows its "changed_picture", as an item's mark does once the items
/// of its cell are taken. Any marker may name a fact that hides it once held ("unless"), as a locked door's icon is
/// once the door is opened. A marker that lies on an edge of its cell, as a half of a door does, may say which
/// ("edge": "left", "right", "top" or "bottom").
///
/// A map made of rooms placed anew (<see cref="Composed"/>) draws each cell and marker from the sheets of the area it
/// was read from (<see cref="AreaCell.Sheet"/>). A map joined from several areas' maps (<see cref="Joined"/>, #4928) is
/// one map of all of them, each area's share of it a part (<see cref="Parts"/>) that keeps its own explored cells and
/// is revealed by its own fact.
/// </remarks>
public sealed class Area
{
    private readonly Dictionary<Vector2I, AreaCell> _cells = [];

    /// <summary>The markers on each cell, each with its place in <see cref="Markers"/>: a view of a few cells of a large map looks at theirs alone.</summary>
    private readonly Dictionary<Vector2I, List<(int Order, AreaMarker Marker)>> _markersAt = [];

    /// <summary>The part of a joined map each cell and marker lies in, by its place; empty for a map of one part.</summary>
    private readonly Dictionary<Vector2I, AreaPart> _partAt = [];

    private Area()
    {
    }

    /// <summary>The area's name, as rooms and progress give it.</summary>
    public string Name { get; private init; } = "";

    /// <summary>
    /// The fact that, once recorded, reveals every cell that is not secret; empty when nothing reveals the map. A joined
    /// map's cells are revealed each by its own part's (<see cref="PartAt"/>), and the map's own is empty.
    /// </summary>
    public string RevealedBy { get; private init; } = "";

    /// <summary>The areas' shares of the map: one, the area's own, for an area's map; one for each area joined in a joined map.</summary>
    public IReadOnlyList<AreaPart> Parts { get; private init; } = [];

    /// <summary>The width and height of one small picture, in pixels: one cell's on the map.</summary>
    public int TileSize { get; private init; }

    /// <summary>The map's cells, in the order the file gives them.</summary>
    public IReadOnlyList<AreaCell> Cells { get; private init; } = [];

    /// <summary>The map's markers, in the order the file gives them.</summary>
    public IReadOnlyList<AreaMarker> Markers { get; private init; } = [];

    /// <summary>The pictures laid over the map at places of their own, in the order the file gives them.</summary>
    public IReadOnlyList<AreaLabel> Labels { get; private init; } = [];

    /// <summary>Reads an area from its data file.</summary>
    /// <summary>The area the data file at <paramref name="path"/> writes.</summary>
    /// <exception cref="ContentException">The file cannot be read, or its values cannot make one.</exception>
    public static Area Read(ContentLibrary content, string path)
    {
        ArgumentNullException.ThrowIfNull(content);
        var data = new AreaData();
        content.ReadData(path, data.Deserialize);
        return ContentLibrary.Made(path, () => From(data));
    }

    /// <summary>The area <paramref name="data"/> writes.</summary>
    /// <exception cref="InvalidDataException">The map cannot be made of it.</exception>
    public static Area From(AreaData data)
    {
        var sheet = new AreaSheet(
            data.Sheet, data.UnexploredSheet ?? "", data.HereSheet ?? "", data.FillSheet, data.TileSize,
            data.Tiles.ToDictionary(tile => tile.Key, tile => new Vector2I(tile.Value.Column, tile.Value.Row), StringComparer.Ordinal),
            data.Doorway is { } doorway ? (doorway.From, doorway.Length) : null);
        return Composed(
            data.Name, data.RevealedBy ?? "", data.TileSize,
            data.Cells.Select(cell => ReadCell(cell, sheet)),
            (data.Markers ?? []).Select(marker => ReadMarker(marker, sheet)),
            (data.Labels ?? []).Select(ReadLabel));
    }

    /// <summary>
    /// The map named <paramref name="name"/>, revealed by <paramref name="revealedBy"/> (empty for nothing), with cells
    /// of <paramref name="tileSize"/> pixels: <paramref name="cells"/>, <paramref name="markers"/> and
    /// <paramref name="labels"/>, each cell and marker drawn from its own sheets, as a map made of rooms from several
    /// areas is.
    /// </summary>
    /// <exception cref="InvalidDataException">
    /// Two cells share a place, a sheet's pictures are not the map's size, or a cell or marker shows a picture its sheet has not.
    /// </exception>
    public static Area Composed(
        string name, string revealedBy, int tileSize, IEnumerable<AreaCell> cells, IEnumerable<AreaMarker> markers, IEnumerable<AreaLabel> labels)
    {
        ArgumentNullException.ThrowIfNull(cells);
        ArgumentNullException.ThrowIfNull(markers);
        ArgumentNullException.ThrowIfNull(labels);
        var area = new Area
        {
            Name = name,
            RevealedBy = revealedBy,
            TileSize = tileSize,
            Cells = cells.ToList(),
            Markers = markers.ToList(),
            Labels = labels.ToList(),
            Parts = [new AreaPart(name, Vector2I.Zero, revealedBy)],
        };
        if (area.TileSize <= 0)
            throw new InvalidDataException($"The area {name} gives its tile size as {tileSize}, where it must be a positive number of pixels.");
        foreach (AreaCell cell in area.Cells)
        {
            if (!area._cells.TryAdd(cell.Place, cell))
                throw new InvalidDataException($"The area {name} gives the cell at column {cell.Place.X}, row {cell.Place.Y} twice.");
        }

        area.PlaceMarkers();
        foreach ((AreaSheet sheet, string shows) in area.Cells.Select(cell => (cell.Sheet, cell.Shows))
                     .Concat(area.Markers.Where(marker => marker.Picture.Length == 0).Select(marker => (marker.Sheet, marker.Shows))))
        {
            if (sheet.TileSize != tileSize)
                throw new InvalidDataException($"The sheet {sheet.Sheet} has pictures of {sheet.TileSize} pixels, where the map {name}'s cells are {tileSize}.");
            if (!sheet.Has(shows))
                throw new InvalidDataException($"The tiles of the sheet {sheet.Sheet} of the area {name} have no picture named \"{shows}\".");
        }

        return area;
    }

    /// <summary>
    /// One map, named <paramref name="name"/>, of the maps <paramref name="parts"/> gives, each with its cells, markers and
    /// labels moved by the offset beside it (#4928): every area of a world whose rooms lie on one map, each part keeping
    /// its own explored cells and revealed by its own fact (<see cref="PartAt"/>). It has no fact of its own that reveals it.
    /// </summary>
    /// <exception cref="InvalidDataException">
    /// A map joined is itself joined, the maps' cells are not one size, or two of them have a cell or a marker at one place.
    /// </exception>
    public static Area Joined(string name, IEnumerable<(Area Map, Vector2I Offset)> parts)
    {
        ArgumentNullException.ThrowIfNull(parts);
        (Area Map, Vector2I Offset)[] joined = [.. parts];
        if (joined.Length == 0)
            throw new InvalidDataException($"The map {name} is joined of no maps.");
        int tileSize = joined[0].Map.TileSize;
        var cells = new List<AreaCell>();
        var markers = new List<AreaMarker>();
        var labels = new List<AreaLabel>();
        var partAt = new Dictionary<Vector2I, AreaPart>();
        var made = new List<AreaPart>();
        foreach ((Area map, Vector2I offset) in joined)
        {
            if (map.Parts.Count != 1)
                throw new InvalidDataException($"The map {map.Name} is joined of several already, and cannot be joined in {name}.");
            if (map.TileSize != tileSize)
                throw new InvalidDataException($"The map {map.Name}'s cells are {map.TileSize} pixels, where those of the map {name} are {tileSize}.");
            var part = new AreaPart(map.Name, offset, map.RevealedBy);
            made.Add(part);
            Vector2I pixels = offset * tileSize;
            foreach (AreaCell cell in map.Cells)
            {
                cells.Add(cell with { Place = cell.Place + offset });
                if (!partAt.TryAdd(cell.Place + offset, part))
                    throw new InvalidDataException($"The maps {partAt[cell.Place + offset].Area} and {map.Name} both have a cell at column {cell.Place.X + offset.X}, row {cell.Place.Y + offset.Y} of the map {name}.");
            }

            foreach (AreaMarker marker in map.Markers)
            {
                markers.Add(marker with { Place = marker.Place + offset, At = marker.Picture.Length > 0 ? marker.At + pixels : marker.At });
                if (partAt.TryGetValue(marker.Place + offset, out AreaPart? holder) && holder != part)
                    throw new InvalidDataException($"The map {map.Name} has a marker on the cell of the map {holder.Area} at column {marker.Place.X + offset.X}, row {marker.Place.Y + offset.Y} of the map {name}.");
                partAt[marker.Place + offset] = part;
            }

            labels.AddRange(map.Labels.Select(label => label with { Place = label.Place + pixels }));
        }

        Area area = Composed(name, "", tileSize, cells, markers, labels);
        Area whole = new()
        {
            Name = area.Name,
            RevealedBy = "",
            TileSize = tileSize,
            Cells = area.Cells,
            Markers = area.Markers,
            Labels = area.Labels,
            Parts = made,
        };
        foreach ((Vector2I place, AreaCell cell) in area._cells)
            whole._cells[place] = cell;
        foreach ((Vector2I place, AreaPart part) in partAt)
            whole._partAt[place] = part;
        whole.PlaceMarkers();
        return whole;
    }

    /// <summary>The cells in <paramref name="window"/>, its columns and rows of the map, row by row.</summary>
    public IEnumerable<AreaCell> CellsIn(Rect2I window)
    {
        for (int row = window.Position.Y; row < window.End.Y; row++)
        {
            for (int column = window.Position.X; column < window.End.X; column++)
            {
                if (CellAt(column, row) is { } cell)
                    yield return cell;
            }
        }
    }

    /// <summary>The markers on the cells in <paramref name="window"/>, its columns and rows of the map, in the map's order.</summary>
    public IEnumerable<AreaMarker> MarkersIn(Rect2I window)
    {
        var found = new List<(int Order, AreaMarker Marker)>();
        for (int row = window.Position.Y; row < window.End.Y; row++)
        {
            for (int column = window.Position.X; column < window.End.X; column++)
            {
                if (_markersAt.TryGetValue(new Vector2I(column, row), out List<(int Order, AreaMarker Marker)>? here))
                    found.AddRange(here);
            }
        }

        found.Sort((one, other) => one.Order.CompareTo(other.Order));
        return found.Select(each => each.Marker);
    }

    private void PlaceMarkers()
    {
        for (int order = 0; order < Markers.Count; order++)
        {
            if (!_markersAt.TryGetValue(Markers[order].Place, out List<(int Order, AreaMarker Marker)>? here))
                _markersAt.Add(Markers[order].Place, here = []);
            here.Add((order, Markers[order]));
        }
    }

    /// <summary>The cell at a column and row of the map, when the map has one there.</summary>
    public AreaCell? CellAt(int column, int row) => _cells.TryGetValue(new Vector2I(column, row), out AreaCell? cell) ? cell : null;

    /// <summary>
    /// The part of the map the cell or marker at <paramref name="place"/> lies in: the map's one part, for an area's own;
    /// for a joined map, the part whose cell or marker it is.
    /// </summary>
    /// <exception cref="InvalidOperationException">The map is joined and has no cell or marker there.</exception>
    public AreaPart PartAt(Vector2I place)
    {
        if (Parts.Count == 1)
            return Parts[0];
        return _partAt.TryGetValue(place, out AreaPart? part)
            ? part
            : throw new InvalidOperationException($"The joined map {Name} has no cell or marker at column {place.X}, row {place.Y}.");
    }

    /// <summary>Reads one marker: one that shows a small picture of the sheet, or one with a picture of its own and its place.</summary>
    private static AreaMarker ReadMarker(AreaMarkerData data, AreaSheet sheet)
    {
        var place = new Vector2I(data.Column, data.Row);
        AreaMarkerShows when = data.When ?? AreaMarkerShows.WithCell;
        if ((data.Picture is null) == (data.Shows is null))
            throw new InvalidDataException($"The marker at column {data.Column}, row {data.Row} must give either the small picture it \"shows\" or a \"picture\" of its own.");
        if ((data.Facts is null) != (data.ChangedPicture is null))
            throw new InvalidDataException($"The marker at column {data.Column}, row {data.Row} changes its picture, and must give both the \"facts\" that change it and the \"changed_picture\".");
        if (data.Facts is not null && data.Picture is null)
            throw new InvalidDataException($"The marker at column {data.Column}, row {data.Row} changes its picture, and must have a \"picture\" of its own to change.");
        IReadOnlyList<string> facts = data.Facts ?? [];
        string unless = data.Unless ?? "";
        return data.Picture is { } picture
            ? new AreaMarker(place, "", picture, new Vector2I(data.X ?? throw NoPlace(data), data.Y ?? throw NoPlace(data)), when, facts, data.ChangedPicture ?? "", unless)
            {
                Sheet = sheet, Edge = data.Edge,
            }
            : new AreaMarker(place, data.Shows ?? "", "", Vector2I.Zero, when, [], "", unless) { Sheet = sheet, Edge = data.Edge };

        static InvalidDataException NoPlace(AreaMarkerData data) =>
            new($"The marker at column {data.Column}, row {data.Row} has a picture of its own and does not say where it lies.");
    }

    /// <summary>Reads one label.</summary>
    private static AreaLabel ReadLabel(AreaLabelData data) => new(
        new Vector2I(data.X, data.Y), data.Picture, data.When ?? "", data.Unless ?? "", data.Words);

    /// <summary>Reads one cell, drawn from <paramref name="sheet"/>.</summary>
    private static AreaCell ReadCell(AreaCellData data, AreaSheet sheet) =>
        new(new Vector2I(data.Column, data.Row), data.Shows, data.Secret ?? false,
            data.ExploresAbove ?? false, data.Fill is { } fill ? Ui.ColourChange.ReadColour(fill) : null) { Sheet = sheet };
}
