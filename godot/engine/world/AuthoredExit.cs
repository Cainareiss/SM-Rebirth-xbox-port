using Engine.Shared;

namespace Engine.World;

/// <summary>
/// An exit as its room's scene gives it, apart from the room: where it leads there and where someone who arrives
/// through it is put. A game's own kind of exit gives what more of itself a passage needs before the room it leads to
/// is made, in a record of its own on this one.
/// </summary>
/// <param name="Ref">The exit.</param>
/// <param name="LeadsTo">The exit it leads to as authored; null for one that only leads in.</param>
/// <param name="ArrivalPoint">Where in its room someone arriving through it is put.</param>
public record AuthoredExit(ExitRef Ref, ExitRef? LeadsTo, PixelPosition ArrivalPoint);
