using Engine.Shared;
using Godot;

namespace Engine.World;

/// <summary>
/// The part of the room on the display: the camera's view and, where the display is wider or taller than the standard
/// screen, as much more of the room about it as the display has room for. The view scrolls by the
/// camera, whose view is the standard screen's size whatever the display's; play reads this only for which enemies take
/// their turns and how far shots go, and only where the game lets it go by the display (<see cref="GameSession.PlayView"/>).
/// One per session.
/// </summary>
/// <remarks>
/// It shows the camera's view in the middle of the display, but for where that would show what lies past the room's
/// edges or past screens closed to the view: there it moves over, as far as the camera's view stays on the display,
/// so as to show the room rather than nothing. Where the open stretch is narrower than the display it stands about the
/// stretch's middle, as far as the camera's view stays on it.
/// It follows the camera exactly; only when what it may show changes (a screen opens or closes, the view comes into a
/// row where the screens are closed differently, a door's passage lets it go) does it glide to where it should now
/// stand, from where it stood. A room just entered is shown at once where it should be.
/// </remarks>
public sealed class ShownView
{
    private IScrollCells? _cells;
    private int _columns = 1;
    private int _rows = 1;
    private Vector2I? _held;

    /// <summary>Whether the room is a framed shot, its view always in the display's middle.</summary>
    private bool _viewOnly;

    /// <summary>Whether the room shows nothing lower than the camera's own view can reach.</summary>
    private bool _hidesBelowViewRest;

    /// <summary>The room's screens whose closing wins over another's (<see cref="EnterRoom"/>), by column and row.</summary>
    private HashSet<Vector2I> _priority = [];

    /// <summary>The room's screens closed to the display alone (<see cref="CloseToDisplay"/>), by column and row.</summary>
    private readonly HashSet<Vector2I> _closedToDisplay = [];

    /// <summary>The room's screens shown to the display alone (<see cref="ShowToDisplay"/>), by column and row.</summary>
    private readonly HashSet<Vector2I> _shownToDisplay = [];

    /// <summary>Whether it has been placed since it was last told of a room or of a new size, and may glide.</summary>
    private bool _placed;

    /// <summary>The room's point at the standard screen's corner as it was last shown.</summary>
    private Vector2I _lastCorner;

    /// <summary>The stretch it might show each way when it last followed: across, then down.</summary>
    private (Stretch Across, Stretch Down) _lastStretches;

    /// <summary>Whether it was let go after being held, and is to glide from where it was held.</summary>
    private bool _letGo;

    /// <summary>How far it still stands from where it should, each way, as it glides there.</summary>
    private Vector2I _glide;

    /// <summary>
    /// The part of the room it may show one way, from one pixel to just short of another; whether it reaches the room's
    /// own edge at its start and at its end: past an edge there is nothing of the room to show or to hide; and whether
    /// a closed screen with priority lies just before its start or just after its end, in the lines the display shows.
    /// </summary>
    private readonly record struct Stretch(int Start, int End, bool AtRoomStart, bool AtRoomEnd, bool PriorityBefore = false, bool PriorityAfter = false)
    {
        public int Length => End - Start;
    }

    /// <summary>A view for a display <paramref name="standard"/> in size, as the camera's view is, until it is told another.</summary>
    public ShownView(Vector2I standard)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(standard.X);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(standard.Y);
        Standard = standard;
        Size = standard;
    }

    /// <summary>The size of the standard screen, which the camera's view and every screen of the game is laid out on.</summary>
    public Vector2I Standard { get; }

    /// <summary>The size of the display, in the game's pixels: at least the standard screen's each way.</summary>
    public Vector2I Size { get; private set; }

    /// <summary>
    /// How far in from the display's corner the standard screen lies, which stands in the display's middle: the
    /// display's corner lies this far above and left of the standard screen's.
    /// </summary>
    public Vector2I Margin => (Size - Standard) / 2;

    /// <summary>
    /// How many pixels a shift moves the display toward where it should stand in an update, each way: what a glide
    /// covers.
    /// </summary>
    public int GlideStep { get; init; } = 4;

    /// <summary>
    /// How far, each way, the room is shown moved from where the camera alone puts it: the room's point at the standard
    /// screen's corner is the camera's corner and this. None when the camera's view is in the display's middle.
    /// </summary>
    public Vector2I Shift { get; private set; }

    /// <summary>The room's point that lies at the standard screen's top-left corner.</summary>
    public Vector2I CornerOf(Camera camera)
    {
        ArgumentNullException.ThrowIfNull(camera);
        return new Vector2I(camera.Left, camera.Top) + Shift;
    }

    /// <summary>The part of the room on the display.</summary>
    public PixelRect RectOf(Camera camera)
    {
        Vector2I corner = CornerOf(camera) - Margin;
        return new PixelRect(corner.X, corner.Y, Size.X, Size.Y);
    }

    /// <summary>Takes up a display of another size, which is shown at once where it should be.</summary>
    public void Resize(Vector2I size)
    {
        if (size.X < Standard.X || size.Y < Standard.Y)
            throw new ArgumentOutOfRangeException(nameof(size), size, $"A display is at least the standard screen, {Standard}, each way.");
        Size = size;
        Shift = Clamp(Shift);
        _placed = false;
    }

    /// <summary>
    /// Takes up a room as the camera does: its screens, and what says how each lets the view in. A room that is
    /// <paramref name="viewOnly"/> is a framed shot: the camera's view is always shown in the display's middle, wherever
    /// the room's edges are; whoever frames it covers what lies beside it. A room that
    /// <paramref name="hidesBelowViewRest"/> shows nothing lower than the camera's own view can reach.
    /// </summary>
    public void EnterRoom(IScrollCells cells, int columns, int rows, bool viewOnly, bool hidesBelowViewRest, IEnumerable<Vector2I> priority)
    {
        ArgumentNullException.ThrowIfNull(cells);
        ArgumentNullException.ThrowIfNull(priority);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(columns);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(rows);
        (_cells, _columns, _rows, _viewOnly, _hidesBelowViewRest) = (cells, columns, rows, viewOnly, hidesBelowViewRest);
        _priority = [.. priority];
        _closedToDisplay.Clear();
        _shownToDisplay.Clear();
        _placed = false;
    }

    /// <summary>
    /// Closes the room's screen at <paramref name="screen"/> (column and row) to the display alone, until it is opened
    /// to it again: the display keeps out of it as out of a screen closed to the view, while the camera, and play, go by
    /// the room's own screens. For what the cartridge never shows, which a wider display would; the camera's own view
    /// in it is shown, as the cartridge shows it. A room entered has none.
    /// </summary>
    public void CloseToDisplay(Vector2I screen) => _closedToDisplay.Add(screen);

    /// <summary>Opens a screen closed to the display alone (<see cref="CloseToDisplay"/>) to it again: it glides to show it, as when a screen opens.</summary>
    public void OpenToDisplay(Vector2I screen) => _closedToDisplay.Remove(screen);

    /// <summary>
    /// Shows the room's screen at <paramref name="screen"/> (column and row) to the display alone, whatever the room's
    /// own screens say of it, while the camera, and play, go by them: for a room whose camera keeps to one screen at
    /// the room's edge, where the display would otherwise stand about that screen and show nothing past the edge
    /// (#4412). It is shown whatever the reach the display is followed with says too (#4597). A room entered has none.
    /// </summary>
    public void ShowToDisplay(Vector2I screen) => _shownToDisplay.Add(screen);

    /// <summary>
    /// Holds the room shown so far from where the camera alone puts it, whatever the room and the camera say, until let
    /// go: for whoever moves the display itself, as a door's passage scrolls it from one room into the next.
    /// </summary>
    public void Hold(Vector2I shift)
    {
        _held = Clamp(shift);
        Shift = Clamp(shift);
    }

    /// <summary>Whether whoever moves the display itself holds it now, as a door's passage does.</summary>
    public bool IsHeld => _held is not null;

    /// <summary>Lets the display go back to standing where the room and the camera say, gliding there from where it was held.</summary>
    public void Release()
    {
        _held = null;
        _letGo = true;
    }

    /// <summary>
    /// Places the display for this update, from where the camera stands, showing no more across or down than
    /// <paramref name="reach"/> allows, where there is one: what the camera could show from where the player can get.
    /// </summary>
    public void Follow(Camera camera, ViewReach? reach)
    {
        ArgumentNullException.ThrowIfNull(camera);
        PixelRect view = camera.View;
        var at = new Vector2I(view.Left, view.Top);
        (Stretch across, Stretch down) = Stretches(view, camera.LowerRest, _placed ? RectOf(camera) : Centred(view));
        int top = Camera.ScreenOf(view.Top), bottom = Camera.ScreenOf(view.Top + view.Height - 1);
        int left = Camera.ScreenOf(view.Left), right = Camera.ScreenOf(view.Left + view.Width - 1);
        if (reach?.Across(view) is { } reachedAcross)
            across = Within(across, WithShown(reachedAcross, across, top, bottom, across: true), view.Left, view.Left + view.Width);
        if (reach?.Down(view) is { } reachedDown)
            down = Within(down, WithShown(reachedDown, down, left, right, across: false), view.Top, view.Top + view.Height);
        if (_held is { } held)
        {
            Shift = held;
        }
        else if (!_placed)
        {
            (Shift, _glide) = (Clamp(Settled(view, across, down)), Vector2I.Zero);
        }
        else
        {
            Vector2I target = Settled(view, across, down);

            // Let go, it glides from where it was held. Where what it may show has changed it goes on from where it stood,
            // and glides to where it should now stand.
            if (_letGo)
                _glide = Shift - target;
            if (!_letGo && across != _lastStretches.Across)
                _glide = _glide with { X = _lastCorner.X - at.X - target.X };
            if (!_letGo && down != _lastStretches.Down)
                _glide = _glide with { Y = _lastCorner.Y - at.Y - target.Y };
            _glide = new Vector2I(Glide(_glide.X), Glide(_glide.Y));
            Shift = Clamp(target + _glide);
        }

        (_lastCorner, _lastStretches, _letGo, _placed) = (at + Shift, (across, down), false, true);
    }

    /// <summary>
    /// The shift that shows the most of the room about a camera's view at <paramref name="view"/>, as a room's first
    /// look would, for a camera whose view may rest <paramref name="lowerRest"/> below a screen's top.
    /// </summary>
    public Vector2I ShiftFor(PixelRect view, int lowerRest)
    {
        (Stretch across, Stretch down) = Stretches(view, lowerRest, Centred(view));
        return Clamp(Settled(view, across, down));
    }

    /// <summary>
    /// What the reach allows one way, <paramref name="reached"/>, taken out to every screen shown to the display alone
    /// (<see cref="ShowToDisplay"/>) that lies in <paramref name="stretch"/>, in the lines from <paramref name="from"/> to
    /// <paramref name="to"/> the view is in: such a screen is shown whatever the reach says, as it is whatever the room's
    /// screens say. Cut by the reach, the Watering Hole's bottom chamber stood the display about the chamber, and showed
    /// nothing left of the room (#4597).
    /// </summary>
    private (int Start, int End) WithShown((int Start, int End) reached, Stretch stretch, int from, int to, bool across)
    {
        (int start, int end) = reached;
        foreach (Vector2I screen in _shownToDisplay)
        {
            (int along, int line) = across ? (screen.X, screen.Y) : (screen.Y, screen.X);
            int screenStart = along * Camera.Screen, screenEnd = screenStart + Camera.Screen;
            if (line < from || line > to || screenStart < stretch.Start || screenEnd > stretch.End)
                continue;
            (start, end) = (Math.Min(start, screenStart), Math.Max(end, screenEnd));
        }

        return (start, end);
    }

    /// <summary>A stretch kept within what the reach allows, the view always within it; cut by the reach, it no longer reaches the room's edge there.</summary>
    private static Stretch Within(Stretch stretch, (int Start, int End) reached, int viewStart, int viewEnd)
    {
        int start = Math.Min(Math.Max(stretch.Start, reached.Start), viewStart), end = Math.Max(Math.Min(stretch.End, reached.End), viewEnd);
        return new Stretch(
            start, end, stretch.AtRoomStart && start == stretch.Start, stretch.AtRoomEnd && end == stretch.End,
            stretch.PriorityBefore && start == stretch.Start, stretch.PriorityAfter && end == stretch.End);
    }

    /// <summary>
    /// Where it should stand about a camera's view at <paramref name="view"/>: as <see cref="Along"/> says each way.
    /// </summary>
    private Vector2I Settled(PixelRect view, Stretch across, Stretch down)
    {
        if (_viewOnly)
            return Vector2I.Zero;
        return new Vector2I(
            Along(view.Left, view.Width, Size.X, Margin.X, across, hidesPastEnd: false),
            Along(view.Top, view.Height, Size.Y, Margin.Y, down, hidesPastEnd: _hidesBelowViewRest));
    }

    /// <summary>
    /// The stretch it might show across and down about a camera's view at <paramref name="view"/>. Down, it ends with
    /// the last open screen; in a room that hides what lies below the camera's rest, the last of the column the camera
    /// checks as it goes down, and where the camera's own view can
    /// reach in that screen: no lower than <paramref name="lowerRest"/> below its top, or not below its top at all for
    /// one that aligns the view to its top.
    /// </summary>
    private (Stretch Across, Stretch Down) Stretches(PixelRect view, int lowerRest, PixelRect shown)
    {
        int top = Camera.ScreenOf(view.Top), bottom = Camera.ScreenOf(view.Top + view.Height - 1);
        int left = Camera.ScreenOf(view.Left), right = Camera.ScreenOf(view.Left + view.Width - 1);
        int checkedColumn = Math.Clamp(Camera.ScreenOf(view.Left + Camera.Screen / 2), 0, _columns - 1);

        // A closed screen with priority beside a stretch counts in the lines the display shows, not the camera's view.
        int shownTop = Camera.ScreenOf(shown.Top), shownBottom = Camera.ScreenOf(shown.Bottom - 1);
        int shownLeft = Camera.ScreenOf(shown.Left), shownRight = Camera.ScreenOf(shown.Right - 1);
        Stretch across = Run(view.Left, view.Left + view.Width, left, right, _columns, column => AnyOpen(column, top, bottom, across: true),
            last => (last + 1) * Camera.Screen, column => AnyPriority(column, shownTop, shownBottom, across: true));
        // In a room that hides what lies below the camera's rest, a screen counts down only in the column the camera
        // itself checks as it goes down: the view goes no lower than that column lets it, whatever the columns beside
        // it under the view let them (#4091).
        Stretch down = Run(view.Top, view.Top + view.Height, top, bottom, _rows,
            row => _hidesBelowViewRest ? IsOpen(checkedColumn, row) : AnyOpen(row, left, right, across: false),
            last => !_hidesBelowViewRest ? (last + 1) * Camera.Screen
                : last * Camera.Screen + (Cells.Read(checkedColumn, last) == ScreenScroll.OpenAlignedToTop ? 0 : lowerRest) + view.Height,
            row => AnyPriority(row, shownLeft, shownRight, across: false));
        return (across, down);
    }

    /// <summary>The display as it would stand with the camera's view in its middle.</summary>
    private PixelRect Centred(PixelRect view) => new(view.Left - Margin.X, view.Top - Margin.Y, Size.X, Size.Y);

    /// <summary>
    /// Whether any screen of a column (<paramref name="across"/>) or a row, between two rows or columns, is closed now
    /// and has priority.
    /// </summary>
    private bool AnyPriority(int line, int from, int to, bool across)
    {
        for (int other = from; other <= to; other++)
        {
            var screen = across ? new Vector2I(line, other) : new Vector2I(other, line);
            if (_priority.Contains(screen) && Cells.Read(screen.X, screen.Y) == ScreenScroll.Closed)
                return true;
        }

        return false;
    }

    /// <summary>
    /// Whether the room's screen at <paramref name="column"/> and <paramref name="row"/> lies in the room and is open to
    /// the display: open to the view, and not closed to the display alone; or shown to the display alone.
    /// </summary>
    private bool IsOpen(int column, int row) =>
        column >= 0 && row >= 0 && column < _columns && row < _rows
        && (_shownToDisplay.Contains(new Vector2I(column, row))
            || (Cells.Read(column, row) != ScreenScroll.Closed && !_closedToDisplay.Contains(new Vector2I(column, row))));

    private IScrollCells Cells => _cells ?? throw new InvalidOperationException("The shown view has been given no room's screens.");

    /// <summary>Whether any of the screens from <paramref name="from"/> to <paramref name="to"/> across the other way at <paramref name="line"/> is open.</summary>
    private bool AnyOpen(int line, int from, int to, bool across)
    {
        int last = across ? _rows - 1 : _columns - 1;
        for (int other = Math.Max(from, 0); other <= Math.Min(to, last); other++)
        {
            if (IsOpen(across ? line : other, across ? other : line))
                return true;
        }

        return false;
    }

    /// <summary>
    /// The stretch, one way, that the display may show: the screens the view is in that are open, and each open one
    /// beside them, with the view itself always within it, ending where <paramref name="endOf"/> says of the last of
    /// them. A screen the view is in that is closed (the camera drifting clear of one) adds nothing beyond the view.
    /// </summary>
    private static Stretch Run(int viewStart, int viewEnd, int first, int last, int count, Func<int, bool> open, Func<int, int> endOf, Func<int, bool> priority)
    {
        int from = -1, to = -1;
        for (int screen = Math.Max(first, 0); screen <= Math.Min(last, count - 1); screen++)
        {
            if (!open(screen))
                continue;
            from = from < 0 ? screen : from;
            to = screen;
        }

        if (from < 0)
            return new Stretch(viewStart, viewEnd, false, false);
        while (from > 0 && open(from - 1))
            from--;
        while (to < count - 1 && open(to + 1))
            to++;
        return new Stretch(Math.Min(from * Camera.Screen, viewStart), Math.Max(endOf(to), viewEnd), from == 0, to == count - 1, priority(from - 1), priority(to + 1));
    }

    /// <summary>
    /// The shift one way. The display stands with the view in its middle, moved to keep within the stretch it may show.
    /// In a stretch narrower than the display it stands about the stretch's middle, but against a closed screen with
    /// priority on one side and not the other, so that what it shows of closed screens is the other side's. Where
    /// <paramref name="hidesPastEnd"/>, as down in a room that hides what lies below the camera's rest, what such a stretch
    /// leaves over never goes past its end: it goes past the room's own end where the stretch reaches that and not the
    /// room's start, where there is nothing of the room, and otherwise before the stretch (#4091). Never so far that the
    /// view is off it.
    /// </summary>
    private static int Along(int viewStart, int viewLength, int shownLength, int margin, Stretch stretch, bool hidesPastEnd)
    {
        int start = viewStart - margin;
        if (stretch.Length >= shownLength)
            start = Math.Clamp(start, stretch.Start, stretch.End - shownLength);
        else if (hidesPastEnd && stretch.AtRoomEnd && !stretch.AtRoomStart)
            start = stretch.Start;
        else if (hidesPastEnd)
            start = stretch.End - shownLength;
        else if (stretch.PriorityBefore && !stretch.PriorityAfter)
            start = stretch.Start;
        else if (stretch.PriorityAfter && !stretch.PriorityBefore)
            start = stretch.End - shownLength;
        else
            start = stretch.Start - (shownLength - stretch.Length) / 2;
        start = Math.Clamp(start, viewStart + viewLength - shownLength, viewStart);
        return start - viewStart + margin;
    }

    /// <summary>A shift kept to the ones that leave the camera's view on the display.</summary>
    private Vector2I Clamp(Vector2I shift) => new(
        Math.Clamp(shift.X, Margin.X - (Size.X - Standard.X), Margin.X),
        Math.Clamp(shift.Y, Margin.Y - (Size.Y - Standard.Y), Margin.Y));

    /// <summary>What is left of a glide after an update's step of it.</summary>
    private int Glide(int left) => left - Math.Clamp(left, -GlideStep, GlideStep);
}
