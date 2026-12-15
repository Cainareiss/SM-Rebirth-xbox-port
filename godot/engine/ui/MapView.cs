using Engine.Content;
using Engine.Core;
using Engine.World;
using Godot;

namespace Engine.Ui;

/// <summary>
/// Draws an area's map from what progress says is explored and revealed. A minimap, a pause map and a file-select map
/// are all this, with different windows onto the map. It decides nothing about what is explored.
/// </summary>
public partial class MapView : Node2D
{
    /// <summary>How many columns and rows of the map are drawn, around <see cref="Centre"/>; zero in either for the whole map.</summary>
    [Export]
    public Vector2I Window { get; set; }

    /// <summary>The cell the window is centred on.</summary>
    [Export]
    public Vector2I Centre { get; set; }

    /// <summary>What the map shows beyond what the player has explored and their progress reveals; nothing more, unless it is told.</summary>
    public MapReveal Reveals
    {
        get => _reveals;
        set
        {
            if (_reveals == value)
                return;
            _reveals = value;
            QueueRedraw();
        }
    }

    private MapReveal _reveals;

    /// <summary>The tint of a cell that is revealed but not explored, for an area with no pictures of its own for such cells.</summary>
    [Export]
    public Color RevealedTint { get; set; } = new(0.5f, 0.5f, 0.5f);

    /// <summary>The cell the player is in, shown with the area's picture for that where it has one; null to show none so.</summary>
    public Vector2I? Here { get; set; }

    /// <summary>Whether the map's cells are drawn. A view may draw only what lies over them, as where the cells show through an opening and the rest does not.</summary>
    [Export]
    public bool DrawsCells { get; set; } = true;

    /// <summary>Whether the map's labels are drawn: its pictures laid at places of their own, over its cells and under its markers.</summary>
    [Export]
    public bool DrawsLabels { get; set; } = true;

    /// <summary>Whether the map's markers are drawn, which lie over everything else of it.</summary>
    [Export]
    public bool DrawsMarkers { get; set; } = true;

    private Area? _area;
    private Progress? _progress;
    private readonly Dictionary<AreaSheet, SheetPictures> _sheets = [];
    private readonly Dictionary<AreaLabel, Texture2D> _labels = [];
    private readonly Dictionary<AreaLabel, Node2D> _labelWords = [];
    private readonly Dictionary<string, Texture2D> _markers = new(StringComparer.Ordinal);

    /// <summary>The library the pictures were loaded from.</summary>
    private ContentLibrary? _content;

    /// <summary>Shows <paramref name="area"/>'s map as <paramref name="progress"/> has it, with pictures from <paramref name="content"/>.</summary>
    /// <remarks>A label's words are written over it in text nodes (#4829), in <paramref name="text"/>'s language.</remarks>
    public void Present(Area area, Progress progress, ContentLibrary content, Shared.GameText text)
    {
        ArgumentNullException.ThrowIfNull(area);
        ArgumentNullException.ThrowIfNull(progress);
        ArgumentNullException.ThrowIfNull(content);
        ArgumentNullException.ThrowIfNull(text);
        QueueRedraw();
        _progress = progress;
        // The pictures are the map's: a view told of the same one again, as the status bar's is on every update, has them.
        // One with words laid over it lays them again, for their language may have changed.
        if (ReferenceEquals(area, _area) && ReferenceEquals(content, _content) && _labelWords.Count == 0)
            return;
        (_area, _content) = (area, content);
        _sheets.Clear();
        foreach (AreaSheet sheet in area.Cells.Select(cell => cell.Sheet).Concat(area.Markers.Select(marker => marker.Sheet)).Distinct())
        {
            _sheets[sheet] = new SheetPictures(
                content.LoadTexture(sheet.Sheet),
                sheet.UnexploredSheet.Length > 0 ? content.LoadTexture(sheet.UnexploredSheet) : null,
                sheet.HereSheet.Length > 0 ? content.LoadTexture(sheet.HereSheet) : null,
                content.LoadTexture(sheet.FillSheet));
        }

        _labels.Clear();
        foreach (Node2D words in _labelWords.Values)
        {
            RemoveChild(words);
            words.QueueFree();
        }

        _labelWords.Clear();
        foreach (AreaLabel label in area.Labels)
        {
            if (label.Picture.Length > 0)
                _labels[label] = content.LoadTexture(label.Picture);
            if (label.Words.Count == 0)
                continue;
            var words = new Node2D { Name = "LabelWords", Visible = false };
            Ui.PlacedWords.Lay(words, label.Words, content, text);
            AddChild(words);
            _labelWords[label] = words;
        }
        _markers.Clear();
        foreach (string picture in area.Markers.SelectMany(marker => new[] { marker.Picture, marker.ChangedPicture }).Where(picture => picture.Length > 0))
            _markers[picture] = content.LoadTexture(picture);
    }

    /// <summary>The columns and rows of the map in the window being drawn; none for a view of the whole map.</summary>
    private Rect2I? Windowed => Window.X <= 0 || Window.Y <= 0 ? null : new Rect2I(Centre - Window / 2, Window);

    /// <summary>Whether a cell of the map is inside the window being drawn.</summary>
    public bool IsInWindow(Vector2I cell)
    {
        return Windowed is not { } window || window.HasPoint(cell);
    }

    /// <summary>Whether the player has been in a cell: in it as its part of the map keeps it (<see cref="Area.PartAt"/>).</summary>
    public bool IsExplored(AreaCell cell)
    {
        ArgumentNullException.ThrowIfNull(cell);
        return IsExploredAt(cell.Place);
    }

    /// <summary>Whether the player has been in the cell at <paramref name="place"/> of the map, as its part keeps it.</summary>
    private bool IsExploredAt(Vector2I place)
    {
        (Area area, Progress progress) = Shown();
        AreaPart part = area.PartAt(place);
        Vector2I own = part.OwnPlace(place);
        return progress.IsExplored(part.Area, own.X, own.Y);
    }

    /// <summary>
    /// Whether a cell shows: it has been explored, or the map has been revealed and the cell is not secret, or the
    /// view is told to show it regardless (<see cref="Reveals"/>).
    /// </summary>
    public bool Shows(AreaCell cell)
    {
        (Area area, Progress progress) = Shown();
        if (IsExplored(cell) || Reveals == MapReveal.Everything)
            return true;
        string revealedBy = area.PartAt(cell.Place).RevealedBy;
        return !cell.Secret && (Reveals == MapReveal.Charted || (revealedBy.Length > 0 && progress.Has(revealedBy)));
    }

    /// <summary>The cells drawn at the moment.</summary>
    public IReadOnlyList<AreaCell> CellsDrawn() => (Windowed is { } window ? Shown().Area.CellsIn(window) : Shown().Area.Cells).Where(Shows).ToList();

    /// <summary>
    /// The markers drawn at the moment: each by its own rule, on a cell that shows, on a cell that has been explored,
    /// or always; none whose hiding fact is held.
    /// </summary>
    public IReadOnlyList<AreaMarker> MarkersDrawn()
    {
        (Area area, Progress progress) = Shown();
        return (Windowed is { } window ? area.MarkersIn(window) : area.Markers).Where(marker => (marker.Unless.Length == 0 || !progress.Has(marker.Unless)) && marker.When switch
        {
            AreaMarkerShows.Always => true,
            AreaMarkerShows.Explored => IsExploredAt(marker.Place),
            AreaMarkerShows.WithCell => area.CellAt(marker.Place.X, marker.Place.Y) is { } cell && Shows(cell),
            _ => throw new InvalidOperationException($"A marker shows {marker.When}, which is no rule a marker has."),
        }).ToList();
    }

    /// <summary>
    /// The picture of its own <paramref name="marker"/> shows: its changed picture once every fact that changes it is
    /// held, else its picture; empty for one that shows a small picture of the sheet.
    /// </summary>
    public string PictureOf(AreaMarker marker)
    {
        ArgumentNullException.ThrowIfNull(marker);
        Progress progress = Shown().Progress;
        return marker.Facts.Count > 0 && marker.Facts.All(progress.Has) ? marker.ChangedPicture : marker.Picture;
    }

    /// <summary>The labels drawn at the moment: those whose fact is held, whose hiding fact is not, and whose corner is in the window.</summary>
    public IReadOnlyList<AreaLabel> LabelsDrawn()
    {
        (Area area, Progress progress) = Shown();
        return area.Labels
            .Where(label => (label.When.Length == 0 || progress.Has(label.When)) && (label.Unless.Length == 0 || !progress.Has(label.Unless))
                && IsInWindow(new Vector2I(Mathf.FloorToInt((float)label.Place.X / area.TileSize), Mathf.FloorToInt((float)label.Place.Y / area.TileSize))))
            .ToList();
    }

    /// <inheritdoc/>
    public override void _Draw()
    {
        if (_area is null)
            return;
        if (DrawsCells)
        {
            foreach (AreaCell cell in CellsDrawn())
            {
                SheetPictures pictures = _sheets[cell.Sheet];
                if (Here == cell.Place && pictures.Here is not null)
                    DrawCell(cell, pictures.Here, Colors.White);
                else if (IsExplored(cell))
                {
                    DrawCell(cell, pictures.Explored, Colors.White);
                    // A cell whose fill shows in a colour of its own has it laid over the sheet's (#4524, #4525).
                    if (cell.Fill is { } fill)
                        DrawCell(cell, pictures.Fill, fill);
                }
                else if (pictures.Unexplored is not null)
                    DrawCell(cell, pictures.Unexplored, Colors.White);
                else
                    DrawCell(cell, pictures.Explored, RevealedTint);
            }
        }

        // By kind: the labels lie over the cells, and the markers over the labels.
        Vector2I first = Window.X <= 0 || Window.Y <= 0 ? Vector2I.Zero : Centre - Window / 2;
        IReadOnlyList<AreaLabel> drawn = DrawsLabels ? LabelsDrawn() : [];
        foreach ((AreaLabel label, Node2D words) in _labelWords)
        {
            words.Visible = drawn.Contains(label);
            words.Position = label.Place - first * _area.TileSize;
        }

        foreach (AreaLabel label in drawn)
        {
            if (_labels.TryGetValue(label, out Texture2D? picture))
                DrawTexture(picture, label.Place - first * _area.TileSize);
        }

        if (!DrawsMarkers)
            return;
        foreach (AreaMarker marker in MarkersDrawn())
        {
            if (marker.Picture.Length > 0)
                DrawTexture(_markers[PictureOf(marker)], marker.At - first * _area.TileSize);
            else
                DrawSmallPicture(marker.Place, marker.Sheet, marker.Shows, _sheets[marker.Sheet].Explored, Colors.White);
        }
    }

    /// <summary>
    /// Draws <paramref name="cell"/>'s small picture from <paramref name="picture"/>, one of its sheets', with each of its
    /// walled-up edges' gap closed (#4933): the wall's pixel just before the gap, in the same picture, drawn over it.
    /// </summary>
    /// <exception cref="InvalidOperationException">The cell is walled up on an edge and its sheet gives no doorway.</exception>
    private void DrawCell(AreaCell cell, Texture2D picture, Color tint)
    {
        DrawSmallPicture(cell.Place, cell.Sheet, cell.Shows, picture, tint);
        if (cell.Walled.Count == 0)
            return;
        (int from, int length) = cell.Sheet.Doorway
            ?? throw new InvalidOperationException($"The cell at column {cell.Place.X}, row {cell.Place.Y} is walled up, and its sheet {cell.Sheet.Sheet} gives no doorway to close.");
        Area area = Shown().Area;
        int size = area.TileSize, last = size - 1;
        Vector2I first = Window.X <= 0 || Window.Y <= 0 ? Vector2I.Zero : Centre - Window / 2;
        Vector2 at = (cell.Place - first) * size;
        Vector2 corner = cell.Sheet.PictureOf(cell.Shows).Position;
        foreach (Rebirth.Shared.AreaCellEdge edge in cell.Walled)
        {
            (Vector2 wall, Rect2 gap) = edge switch
            {
                Rebirth.Shared.AreaCellEdge.Left => (new Vector2(0, from - 1), new Rect2(0, from, 1, length)),
                Rebirth.Shared.AreaCellEdge.Right => (new Vector2(last, from - 1), new Rect2(last, from, 1, length)),
                Rebirth.Shared.AreaCellEdge.Top => (new Vector2(from - 1, 0), new Rect2(from, 0, length, 1)),
                Rebirth.Shared.AreaCellEdge.Bottom => (new Vector2(from - 1, last), new Rect2(from, last, length, 1)),
                _ => throw new InvalidOperationException($"A cell is walled up on {edge}, which is no edge of a cell."),
            };
            DrawTextureRectRegion(picture, new Rect2(at + gap.Position, gap.Size), new Rect2(corner + wall, Vector2.One), tint);
        }
    }

    /// <summary>Draws one of the map's small pictures, from one of <paramref name="sheet"/>'s pictures, over a cell's place in the window.</summary>
    private void DrawSmallPicture(Vector2I place, AreaSheet sheet, string shows, Texture2D picture, Color tint)
    {
        Area area = Shown().Area;
        Vector2I first = Window.X <= 0 || Window.Y <= 0 ? Vector2I.Zero : Centre - Window / 2;
        Vector2I at = (place - first) * area.TileSize;
        DrawTextureRectRegion(picture, new Rect2(at, new Vector2(area.TileSize, area.TileSize)), sheet.PictureOf(shows), tint);
    }

    /// <summary>The pictures of one area's sheets, loaded: explored, unexplored and here where given, and the fill.</summary>
    private sealed record SheetPictures(Texture2D Explored, Texture2D? Unexplored, Texture2D? Here, Texture2D Fill);

    /// <summary>The area and progress being shown.</summary>
    private (Area Area, Progress Progress) Shown() =>
        _area is not null && _progress is not null ? (_area, _progress) : throw new InvalidOperationException("The map view has been given no map to show.");
}
