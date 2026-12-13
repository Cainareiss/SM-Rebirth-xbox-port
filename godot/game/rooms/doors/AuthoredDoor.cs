using Engine.Shared;
using Engine.World;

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
public sealed record AuthoredDoor(
    ExitRef Ref,
    ExitRef? LeadsTo,
    PixelPosition ArrivalPoint,
    Door.Way Travel,
    double SamusStep,
    bool ShowsTilesThrough) : AuthoredExit(Ref, LeadsTo, ArrivalPoint);
