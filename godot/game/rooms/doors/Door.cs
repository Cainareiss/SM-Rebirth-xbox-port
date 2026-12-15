using Engine.World;
using Engine.Shared;
using Godot;

namespace Game;

/// <summary>
/// A door of this game: a way out of a room that knows what the cartridge's door knows of the passage through it,
/// each fact of its own side alone. Samus is carried through by <see cref="DoorTransitionMode"/>, which reads the
/// door she leaves by as it stands and the door she arrives at as the world's index gives it (<see cref="AuthoredDoor"/>),
/// so that a door may lead to any other the world's layout joins it to. One with no region and leading nowhere is a
/// way in alone, as the foot of a sand fall is.
/// </summary>
[Tool]
public partial class Door : RoomExit
{
    /// <summary>The way Samus travels through a door.</summary>
    public enum Way
    {
        /// <summary>To the right.</summary>
        Right,

        /// <summary>To the left.</summary>
        Left,

        /// <summary>Downward.</summary>
        Down,

        /// <summary>Upward.</summary>
        Up,
    }

    /// <summary>The way Samus travels through it, leaving by it.</summary>
    [Export]
    public Way Travel { get; set; }

    /// <summary>How far Samus is moved along the way of travel on each update of the scroll as she arrives through it, in pixels.</summary>
    [Export]
    public double SamusStep { get; set; }

    /// <summary>
    /// Whether its room's tiles are shown through the scroll of a passage through it, in the colours the passage leaves
    /// lit: so for every door but those of a room that shows only what stands in it through its doors. A passage shows
    /// tiles only when both its doors do.
    /// </summary>
    [Export]
    public bool ShowsTilesThrough { get; set; } = true;

    /// <summary>
    /// Whether leaving by it into another area exchanges the explored maps the cartridge keeps
    /// (<see cref="Compatibility.KeptExploredMaps"/>): so for every door but the escape's from the Climb down into
    /// Tourian, which leaves the live map as it is.
    /// </summary>
    [Export]
    public bool ExchangesExploredMaps { get; set; } = true;

    /// <summary>The width and height of a tile of this game's rooms, in pixels.</summary>
    private const int TileSize = 16;

    /// <inheritdoc/>
    public override AuthoredExit Authored(string room)
    {
        AuthoredExit exit = base.Authored(room);
        return new AuthoredDoor(exit.Ref, exit.LeadsTo, exit.ArrivalPoint, Travel, SamusStep, ShowsTilesThrough,
            PixelPosition.FromWhole(Mathf.RoundToInt(Position.X), Mathf.RoundToInt(Position.Y)), Size,
            [.. HeadsOf(GetParent().GetChildren().OfType<Engine.World.Objects.Barrier>(), TileSize).Select(cap => cap.DataFile)]);
    }
}
