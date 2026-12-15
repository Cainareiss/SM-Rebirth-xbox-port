namespace Engine.Collision;

/// <summary>
/// The ways one move may differ from the plain one. The plain move is stopped by terrain and by solids, climbs
/// slopes one pixel up for each pixel across, and does not follow the ground down.
/// </summary>
public sealed record MoveOptions
{
    /// <summary>The plain move.</summary>
    public static MoveOptions Plain { get; } = new();

    /// <summary>
    /// The plain move of anything that is not the player, an enemy or a creature: stopped by terrain, by the solids
    /// that stand as part of the room and by the room's ways out, and by no other solid. On the cartridge a solid
    /// enemy is solid to the player alone; an enemy meets the room's blocks and nothing else, a doorway's blocks
    /// among them, which only the player passes into.
    /// </summary>
    public static MoveOptions AmongBlocks { get; } = new() { StoppedBySolids = false, StoppedByWaysOut = true };

    /// <summary>How sloped ground is treated.</summary>
    public SlopeTreatment Slopes { get; init; } = SlopeTreatment.Climb;

    /// <summary>The most pixels a mover climbs for each pixel it moves across a slope.</summary>
    public int ClimbPerPixel { get; init; } = 1;

    /// <summary>
    /// The most pixels a mover that started on the ground is brought down, after moving across, to stay on ground that
    /// falls away beneath it; zero leaves it in the air.
    /// </summary>
    public int FollowGroundDown { get; init; }

    /// <summary>How much of its way the move tries against what could stop it.</summary>
    public WayTried Tries { get; init; } = WayTried.EveryPixel;

    /// <summary>
    /// For a move up or down tried only where it ends: whether the tiles its leading edge would end in are tried from
    /// the edge's right end, and not from its left. The first found to stop the move decides where the body rests.
    /// </summary>
    public bool TriesFromRight { get; init; }

    /// <summary>
    /// For a move up or down tried only where it ends, that is stopped by sloped ground which holds things by their
    /// middle: whether the body is brought to rest against the slope's surface, wherever that lies from where the
    /// move began, at the end of its pixel that lies against the slope as against any other terrain; so the
    /// cartridge's enemies rest. A move that does not say so is the player's: stopped going down the body goes the
    /// whole pixels of its move, less what the slope takes back, and keeps its part of a pixel, and stopped going
    /// up it stays where it began. A move that says so also rests, stopped any way by a tile only part of which is
    /// solid, as ground cut in steps is, against that tile's edge and not its solid part's, or where it began when
    /// the tile's edge lies further back: the cartridge's enemies are put against the block they met, whatever its
    /// shape, and never moved back.
    /// </summary>
    public bool RestsAgainstSlopes { get; init; }

    /// <summary>Whether solid colliders stop the move, other than those that stand as part of the room.</summary>
    public bool StoppedBySolids { get; init; } = true;

    /// <summary>
    /// For a move that solids stop: whether a solid collider that does not stand as part of the room lets the move
    /// through, told whether the move goes down. Asked as the solid is met, so a solid that gives way to the mover
    /// may change for it then. None does, where the move gives no such rule.
    /// </summary>
    public Func<Collider, bool, bool>? PassesSolid { get; init; }

    /// <summary>Whether terrain stops the move, and with it the solid colliders that stand as part of the room (<see cref="Collider.StandsAsTerrain"/>).</summary>
    public bool StoppedByTerrain { get; init; } = true;

    /// <summary>
    /// Whether the room's ways out (<see cref="CollisionWorld.WaysOut"/>) stop the move as terrain does, for a move
    /// terrain stops, and with them the blocks held by what lies in them, as an item's is
    /// (<see cref="CollisionWorld.HoldBlock"/>). They do not, unless the move says so: a way out is open to whoever
    /// leaves by it, and an item's block to whoever takes the item.
    /// </summary>
    public bool StoppedByWaysOut { get; init; }
}
