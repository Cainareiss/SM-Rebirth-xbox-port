using Engine.Shared;
using Godot;

namespace Engine.World;

/// <summary>
/// A way out of a room: a region at its edge. When the player enters it, the room transition to the room and exit it
/// leads to begins. It has no body and no look, and knows nothing of what may stand in front of it. One with no region
/// and leading nowhere is a way in alone: the place a passage from another room arrives at.
/// </summary>
/// <remarks>
/// Where it leads is authored here, and read only as the world's index is made (<see cref="WorldIndex"/>): play asks
/// the session's layout (<see cref="WorldLayout.LeadsTo"/>), which may join the exits otherwise.
/// </remarks>
[Tool]
public partial class RoomExit : Node2D
{
    /// <summary>The region's width and height, in pixels; its top-left is where this node stands.</summary>
    [Export]
    public Vector2I Size { get; set; } = new(16, 64);

    /// <summary>The scene of the room this exit leads to as authored; empty for a way in alone.</summary>
    [Export(PropertyHint.File, "*.tscn")]
    public string LeadsToRoom { get; set; } = "";

    /// <summary>The name of the exit in that room the player arrives at, as authored.</summary>
    [Export]
    public string LeadsToExit { get; set; } = "";

    /// <summary>Where a player arriving by this exit appears, in pixels from this node.</summary>
    [Export]
    public Vector2I ArrivalOffset { get; set; }

    /// <summary>The region of the room the exit covers.</summary>
    public PixelRect Area => Region.Of(this, Size);

    /// <summary>Where a player arriving by this exit appears.</summary>
    public PixelPosition ArrivalPoint => PixelPosition.FromWhole(Area.Left + ArrivalOffset.X, Area.Top + ArrivalOffset.Y);

    /// <summary>
    /// The barriers of <paramref name="barriers"/> that stand at the exit: those that close behind whoever comes in by it, or,
    /// where none does, those whose corner lies within a tile of <paramref name="tileSize"/> pixels of its doorway across it.
    /// </summary>
    public List<Objects.Barrier> HeadsOf(IEnumerable<Objects.Barrier> barriers, int tileSize)
    {
        List<Objects.Barrier> all = [.. barriers];
        List<Objects.Barrier> closing = [.. all.Where(barrier => barrier.ClosesBehindEntry == Name)];
        return closing.Count > 0 ? closing : [.. all.Where(barrier => StandsAt(barrier, tileSize))];
    }

    /// <summary>Whether <paramref name="barrier"/>'s corner lies within a tile of <paramref name="tileSize"/> pixels of the doorway across it.</summary>
    public bool StandsAt(Objects.Barrier barrier, int tileSize)
    {
        ArgumentNullException.ThrowIfNull(barrier);
        PixelRect doorway = Area;
        PixelRect head = doorway.Height > doorway.Width
            ? new PixelRect(doorway.Left - tileSize, doorway.Top, doorway.Width + 2 * tileSize, doorway.Height)
            : new PixelRect(doorway.Left, doorway.Top - tileSize, doorway.Width, doorway.Height + 2 * tileSize);
        Vector2 corner = ((Node2D)barrier).Position;
        return head.Contains(Mathf.RoundToInt(corner.X), Mathf.RoundToInt(corner.Y));
    }

    /// <summary>Puts <paramref name="barrier"/>'s corner a tile of <paramref name="tileSize"/> pixels from the doorway, on the side of it that the barrier is on.</summary>
    public void PutBeside(Objects.Barrier barrier, int tileSize)
    {
        ArgumentNullException.ThrowIfNull(barrier);
        PixelRect doorway = Area;
        Vector2 at = ((Node2D)barrier).Position;
        ((Node2D)barrier).Position = doorway.Height > doorway.Width
            ? new Vector2(at.X < doorway.Left ? doorway.Left - tileSize : doorway.Left + doorway.Width, doorway.Top)
            : new Vector2(doorway.Left, at.Y < doorway.Top ? doorway.Top - tileSize : doorway.Top + doorway.Height);
    }

    /// <summary>The exit as authored, apart from its room, the scene <paramref name="room"/>.</summary>
    /// <exception cref="InvalidOperationException">It names a room to lead to and no exit there, or an exit and no room.</exception>
    public virtual AuthoredExit Authored(string room)
    {
        if ((LeadsToRoom.Length == 0) != (LeadsToExit.Length == 0))
            throw new InvalidOperationException($"The exit \"{Name}\" in the room \"{room}\" says only half of where it leads: room \"{LeadsToRoom}\", exit \"{LeadsToExit}\".");
        return new AuthoredExit(new ExitRef(room, Name), LeadsTo, ArrivalPoint);
    }

    /// <summary>The exit it leads to as authored; null for a way in alone.</summary>
    protected ExitRef? LeadsTo => LeadsToRoom.Length == 0 ? null : new ExitRef(LeadsToRoom, LeadsToExit);

    /// <inheritdoc/>
    public override void _Draw() => Region.DrawInEditor(this, Size, Colors.Magenta);
}
