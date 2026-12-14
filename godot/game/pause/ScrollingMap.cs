using Engine.Content;
using Engine.Core;
using Engine.Input;
using Engine.Ui;
using Engine.World;
using Godot;

namespace Game;

/// <summary>
/// An area's map as a plane behind a screen's frame, which the directions move: the pause screen's map page and the
/// map of a saved game are both this. The map's cells show only through the opening of the frame; its markers and
/// labels lie over the frame too. It is first laid so that the middle of what shows of it lies about the middle of
/// the screen and a given place of it (where Samus is, or where the game was saved) lies within the page. Its bounds
/// are those of what the area's map shows once it is had, or of what has been explored while it is not, and it can
/// be moved a way only while what shows of it still lies past that edge of the page.
/// </summary>
/// <remarks>
/// Its data gives the size of a "cell" and of the screen ("screen_width", "screen_height"); the "opening" of the
/// frame it shows through ("x", "y", "width", "height", in the frame's own picture); the edges of the part of the
/// screen its bounds are kept to ("left_edge", "right_edge", "top_edge", "bottom_edge"); how it first lies
/// ("centre_column", across which the middle of what shows is put; "centre_line" and "row_middle_above_centre",
/// down; "here_leftmost", "here_rightmost" and "here_top", which the given place must not lie beyond;
/// "lowest_map_top"); the cells its bounds are taken to be while none of it shows ("unrevealed"); and how it is
/// moved, as VARIA's smooth map controls move it (#3032): the most pixels an update it moves each way
/// ("scroll_top_speed"), and every how many updates the speed each way changes ("scroll_speed_every").
/// </remarks>
public partial class ScrollingMap : Node2D
{
    /// <summary>The ways the map can be moved: left and right, across, and up and down.</summary>
    public static readonly (string Name, GameAction Action, Vector2I Step)[] Ways =
    [
        ("left", GameAction.MenuLeft, new Vector2I(-1, 0)), ("right", GameAction.MenuRight, new Vector2I(1, 0)),
        ("up", GameAction.MenuUp, new Vector2I(0, -1)), ("down", GameAction.MenuDown, new Vector2I(0, 1)),
    ];

    /// <summary>The two lines the map moves along, each with its two ways: across, and up and down.</summary>
    private static readonly ((string Name, GameAction Action, Vector2I Step) One, (string Name, GameAction Action, Vector2I Step) Other)[] Lines =
        [(Ways[0], Ways[1]), (Ways[2], Ways[3])];

    private ScrollingMapData? _data;
    private MapView? _cells;
    private MapView? _labels;
    private MapView? _markers;

    /// <summary>The opening the markers show through: the frame's opening over again, so that the markers can be laid apart from the rest of the map.</summary>
    private Control? _markersOpening;
    private Vector2I _plane;
    private int _cell;
    private Rect2I _bounds;

    /// <summary>How many pixels an update the map is moving each way.</summary>
    private readonly Dictionary<string, int> _speeds = Ways.ToDictionary(way => way.Name, _ => 0, StringComparer.Ordinal);

    /// <summary>The updates of moving played, which say on which the speeds change.</summary>
    private int _updates;

    /// <summary>How far the screen's corner lies from the map's, in pixels: what the map has been moved by.</summary>
    public Vector2I Scroll { get; private set; }

    /// <summary>
    /// A map of <paramref name="area"/> as <paramref name="progress"/> has it, laid out as <paramref name="data"/>
    /// says, first laid about <paramref name="here"/>, a place of the map in its pixels.
    /// </summary>
    /// <param name="data">How it is laid out and moved.</param>
    /// <param name="area">The area whose map it is.</param>
    /// <param name="progress">What is explored and revealed of it.</param>
    /// <param name="content">Where its pictures are loaded from.</param>
    /// <param name="frameAt">Where the corner of the frame's picture lies on the screen, which its opening is a part of.</param>
    /// <param name="plane">Where the corner of the map's own plane lies on the screen before it is moved.</param>
    /// <param name="here">The place of the map it is first laid about.</param>
    public static ScrollingMap Of(ScrollingMapData data, Area area, Progress progress, ContentLibrary content, Engine.Shared.GameText text, Vector2I frameAt, Vector2I plane, Vector2I here)
    {
        ArgumentNullException.ThrowIfNull(data);
        ArgumentNullException.ThrowIfNull(area);
        int cell = data.Cell;
        if (area.TileSize != cell)
            throw new InvalidOperationException($"The map is laid out for cells of {cell} pixels, and the map of {area.Name} has cells of {area.TileSize}.");
        var map = new ScrollingMap { Name = "Map", _data = data, _cell = cell, _plane = plane };
        OpeningData opening = data.Opening;
        var window = new Control
        {
            Name = "Opening", ClipContents = true, MouseFilter = Control.MouseFilterEnum.Ignore,
            Position = new Vector2(frameAt.X + opening.X, frameAt.Y + opening.Y), Size = new Vector2(opening.Width, opening.Height),
        };
        map.AddChild(window);

        // Enough cells to cover the screen wherever the map lies under it, and one more each way for a part cell.
        var cells = new Vector2I(data.ScreenWidth / cell + 1, data.ScreenHeight / cell + 1);
        map._cells = new MapView { Name = "Cells", Window = cells, DrawsLabels = false, DrawsMarkers = false };
        window.AddChild(map._cells);
        map._cells.Present(area, progress, content, text);

        // The signs lie within the opening too: nothing of the map is drawn over its frame. The labels lie over the
        // cells, and the markers over the labels, through an opening of their own, so that whoever shows the map can
        // lay something of theirs between the two.
        map._labels = new MapView { Name = "Labels", Window = cells, DrawsCells = false, DrawsMarkers = false };
        window.AddChild(map._labels);
        map._labels.Present(area, progress, content, text);
        map._markersOpening = new Control
        {
            Name = "MarkersOpening", ClipContents = true, MouseFilter = Control.MouseFilterEnum.Ignore, Position = window.Position, Size = window.Size,
        };
        map.AddChild(map._markersOpening);
        map._markers = new MapView { Name = "Markers", Window = cells, DrawsCells = false, DrawsLabels = false };
        map._markersOpening.AddChild(map._markers);
        map._markers.Present(area, progress, content, text);

        map._bounds = BoundsOf(data, area, progress);

        int across = map._bounds.Position.X + map._bounds.Size.X / 2 - data.CentreColumn;
        int hereAcross = here.X - across;
        if (hereAcross > data.HereRightmost)
            across += hereAcross - data.HereRightmost;
        else if (hereAcross <= data.HereLeftmost)
            across -= data.HereLeftmost - hereAcross;
        int middle = map._bounds.Position.Y + map._bounds.Size.Y / 2 + data.RowMiddleAboveCentre;
        int lift = Mathf.FloorToInt((float)(data.CentreLine - middle) / cell) * cell;
        int down = -lift;
        int hereDown = here.Y + lift;
        if (hereDown <= data.HereTop)
            down = Math.Max(down - (data.HereTop - hereDown), -data.LowestMapTop);
        map.Scroll = new Vector2I(across, down);
        map.Place();
        return map;
    }

    /// <summary>
    /// The middle of the bounds of <paramref name="area"/>'s map as <paramref name="progress"/> has it, in its pixels:
    /// where the map of an area Samus is not in is first laid about (#3032).
    /// </summary>
    public static Vector2I MiddleOf(ScrollingMapData data, Area area, Progress progress)
    {
        Rect2I bounds = BoundsOf(data, area, progress);
        return bounds.Position + bounds.Size / 2;
    }

    /// <summary>
    /// The bounds of <paramref name="area"/>'s map, in its pixels: of each of its parts (<see cref="Area.Parts"/>), what it
    /// shows once had, or what has been explored of it while it is not; an area's own map is one part.
    /// </summary>
    private static Rect2I BoundsOf(ScrollingMapData data, Area area, Progress progress)
    {
        ArgumentNullException.ThrowIfNull(data);
        ArgumentNullException.ThrowIfNull(area);
        ArgumentNullException.ThrowIfNull(progress);
        int cell = data.Cell;
        // What has been explored counts wherever it is, a place whose cell shows nothing too, as the cartridge's
        // map counts every explored place.
        var counted = new List<Vector2I>();
        foreach (AreaPart part in area.Parts)
        {
            bool had = part.RevealedBy.Length > 0 && progress.Has(part.RevealedBy);
            counted.AddRange(had
                ? area.Cells.Where(found => !found.Secret && area.PartAt(found.Place) == part).Select(found => found.Place)
                : progress.Explored.Where(found => found.Area == part.Area).Select(found => new Vector2I(found.Column, found.Row) + part.Offset));
        }
        EdgesData none = data.Unrevealed;
        int left = counted.Count > 0 ? counted.Min(found => found.X) : none.Left;
        int right = counted.Count > 0 ? counted.Max(found => found.X) : none.Right;
        int top = counted.Count > 0 ? counted.Min(found => found.Y) : none.Top;
        int bottom = counted.Count > 0 ? counted.Max(found => found.Y) : none.Bottom;
        return new Rect2I(left * cell, top * cell, (right - left) * cell, (bottom - top) * cell);
    }

    /// <summary>Whether the map's cells show; without them only the frame's opening is left.</summary>
    public bool ShowsCells
    {
        get => Cells().Visible;
        set => Cells().Visible = value;
    }

    /// <summary>Whether the map's markers and labels show.</summary>
    public bool ShowsSigns
    {
        get => Labels().Visible;
        set => (Labels().Visible, MarkersOpening().Visible) = (value, value);
    }

    /// <summary>
    /// Lays the map's markers over <paramref name="under"/>, which lies over the map: for one who shows something of
    /// their own over the map's cells and labels and under its markers, as the saved game's map shows where the game
    /// was saved. The markers stay within the frame's opening, and go when the map goes.
    /// </summary>
    public void LiftMarkersOver(Node under)
    {
        ArgumentNullException.ThrowIfNull(under);
        Control opening = MarkersOpening();
        opening.GetParent().RemoveChild(opening);
        under.AddSibling(opening);
        TreeExiting += opening.QueueFree;
    }

    /// <summary>Where a place of the map, in its pixels, lies on the screen as the map now lies.</summary>
    public Vector2I OnScreen(Vector2I place) => place - Scroll;

    /// <summary>Whether the map can be moved a way: what shows of it still lies past that edge of the page.</summary>
    public bool CanScroll(string way)
    {
        ScrollingMapData at = Data();
        return way switch
        {
            "left" => _bounds.Position.X - Scroll.X < at.LeftEdge,
            "right" => _bounds.End.X - Scroll.X >= at.RightEdge,
            "up" => _bounds.Position.Y - Scroll.Y < at.TopEdge,
            "down" => _bounds.End.Y - Scroll.Y >= at.BottomEdge,
            _ => throw new InvalidOperationException($"The map cannot be moved \"{way}\"."),
        };
    }

    /// <summary>
    /// Plays one update of the map's moving, as VARIA's smooth map controls move it (#3032), and says whether it came
    /// to an edge with speed to lose there, which sounds. Along each line, across and down, the map first moves by the
    /// speed of each way it can still go, and a way it can no longer go loses its speed; a line it can go neither way
    /// along keeps its speeds. Then, every few updates, along each line the way held, where the map can go that way,
    /// gains a pixel of speed up to the most and the other way loses one, and with neither held both lose one. A
    /// direction held along each line moves it both ways at once, so it moves in eight directions.
    /// </summary>
    public bool StepScroll(GameInput input)
    {
        ArgumentNullException.ThrowIfNull(input);
        ScrollingMapData at = Data();
        Dictionary<string, bool> open = Ways.ToDictionary(way => way.Name, way => CanScroll(way.Name), StringComparer.Ordinal);
        bool bumped = false;
        Vector2I moved = Vector2I.Zero;
        foreach (var (one, other) in Lines)
        {
            if (!open[one.Name] && !open[other.Name])
                continue;
            foreach (var way in new[] { one, other })
            {
                if (open[way.Name])
                    moved += way.Step * _speeds[way.Name];
                else if (_speeds[way.Name] > 0)
                    (_speeds[way.Name], bumped) = (0, true);
            }
        }

        if (moved != Vector2I.Zero)
        {
            Scroll += moved;
            Place();
        }

        if (_updates % at.ScrollSpeedEvery == 0)
        {
            foreach (var (one, other) in Lines)
            {
                bool towardOne = input.IsHeld(one.Action) && open[one.Name], towardOther = input.IsHeld(other.Action) && open[other.Name];
                string gains = towardOne == towardOther ? "" : towardOne ? one.Name : other.Name;
                foreach (var way in new[] { one, other })
                {
                    _speeds[way.Name] = way.Name == gains
                        ? Math.Min(_speeds[way.Name] + 1, at.ScrollTopSpeed)
                        : Math.Max(_speeds[way.Name] - 1, 0);
                }
            }
        }

        _updates++;
        return bumped;
    }

    /// <summary>Puts the map where it has been moved to.</summary>
    private void Place()
    {
        MapView cells = Cells(), labels = Labels(), markers = Markers();
        var first = new Vector2I(Mathf.FloorToInt((float)Scroll.X / _cell), Mathf.FloorToInt((float)Scroll.Y / _cell));
        Vector2I at = first * _cell - Scroll + _plane;

        // Both are drawn within the opening, whose corner their own place is measured from.
        cells.Position = at - (Vector2I)cells.GetParent<Control>().Position;
        labels.Position = cells.Position;
        markers.Position = cells.Position;
        foreach (MapView view in new[] { cells, labels, markers })
        {
            view.Centre = first + view.Window / 2;
            view.QueueRedraw();
        }
    }

    /// <summary>Has the map show so much beyond what has been explored and revealed: its cells, and the labels and markers that show with them.</summary>
    public void Reveal(MapReveal reveals)
    {
        foreach (MapView view in new[] { Cells(), Labels(), Markers() })
            view.Reveals = reveals;
    }

    private MapView Cells() => _cells ?? throw NotMade();

    private MapView Labels() => _labels ?? throw NotMade();

    private MapView Markers() => _markers ?? throw NotMade();

    private Control MarkersOpening() => _markersOpening ?? throw NotMade();

    private ScrollingMapData Data() => _data ?? throw NotMade();

    private static InvalidOperationException NotMade() => new("The map has not been made.");
}
