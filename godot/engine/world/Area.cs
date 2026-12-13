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
/// was read from (<see cref="AreaCell.Sheet"/>).
/// </remarks>
public sealed class Area
{
    private readonly Dictionary<Vector2I, AreaCell> _cells = [];

    private Area()
    {
    }

    /// <summary>The area's name, as rooms and progress give it.</summary>
    public string Name { get; private init; } = "";

    /// <summary>The fact that, once recorded, reveals every cell that is not secret; empty when nothing reveals the map.</summary>
    public string RevealedBy { get; private init; } = "";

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
            data.Tiles.ToDictionary(tile => tile.Key, tile => new Vector2I(tile.Value.Column, tile.Value.Row), StringComparer.Ordinal));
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
        };
        if (area.TileSize <= 0)
            throw new InvalidDataException($"The area {name} gives its tile size as {tileSize}, where it must be a positive number of pixels.");
        foreach (AreaCell cell in area.Cells)
        {
            if (!area._cells.TryAdd(cell.Place, cell))
                throw new InvalidDataException($"The area {name} gives the cell at column {cell.Place.X}, row {cell.Place.Y} twice.");
        }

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

    /// <summary>The cell at a column and row of the map, when the map has one there.</summary>
    public AreaCell? CellAt(int column, int row) => _cells.TryGetValue(new Vector2I(column, row), out AreaCell? cell) ? cell : null;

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
