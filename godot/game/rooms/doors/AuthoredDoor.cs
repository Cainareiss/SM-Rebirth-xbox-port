using Engine.Shared;
using Engine.World;
using Godot;

namespace Game;

/// <summary>
/// A door as its room's scene gives it, apart from the room (<see cref="Door.Authored"/>): what a passage arriving
/// through it must know before its room is made.
/// </summary>
/// <param name="Ref">The door.</param>
/// <param name="LeadsTo">The exit it leads to as authored; null for a way in alone.</param>
/// <param name="ArrivalPoint">Where in its room Samus arriving through it is put.</param>
/// <param name="Travel">The way Samus travels through it, leaving by it.</param>
/// <param name="SamusStep">How far Samus is moved on each update of the scroll as she arrives through it, in pixels.</param>
/// <param name="ShowsTilesThrough">Whether its room's tiles are shown through a passage's scroll.</param>
/// <param name="At">Where it stands in its room, its node's place: whose map cell is the one it joins the next room's
/// at, as the randomizer's maps join rooms (#4928).</param>
/// <param name="Size">How large its doorway is, in pixels.</param>
/// <param name="Caps">The data files of the caps that stand at it (<see cref="RoomExit.HeadsOf"/>), in its room's order; none for a door without one.</param>
public sealed record AuthoredDoor(
    ExitRef Ref,
    ExitRef? LeadsTo,
    PixelPosition ArrivalPoint,
    Door.Way Travel,
    double SamusStep,
    bool ShowsTilesThrough,
    PixelPosition At,
    Vector2I Size,
    IReadOnlyList<string> Caps) : AuthoredExit(Ref, LeadsTo, ArrivalPoint)
{
    /// <summary>The cell of its room's map it stands in, of cells of <paramref name="cellSize"/>: where its node's place is.</summary>
    public Vector2I CellAt(Vector2I cellSize) => new(At.X.Whole / cellSize.X, At.Y.Whole / cellSize.Y);

    /// <summary>
    /// The cell of its room's map it is left from, of cells of <paramref name="cellSize"/>: the one its room is on the side
    /// of, where its doorway may stand in the cell beyond, as Mt. Everest's lower left one does.
    /// </summary>
    public Vector2I LeftFrom(Vector2I cellSize) => new(
        Mathf.FloorToInt((Travel == Door.Way.Left ? At.X.Whole + Size.X : At.X.Whole - (Travel == Door.Way.Right ? 1 : 0)) / (float)cellSize.X),
        Mathf.FloorToInt((Travel == Door.Way.Up ? At.Y.Whole + Size.Y : At.Y.Whole - (Travel == Door.Way.Down ? 1 : 0)) / (float)cellSize.Y));
}
