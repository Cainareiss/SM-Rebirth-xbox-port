namespace Game.Randomizer;

/// <summary>
/// How a randomized world lays out its rooms (#4930): one way or none, as ROOM RANDOMIZE chooses. MAP and AREAS are not
/// both had: AREAS shuffles the doors between areas, and on a map MAP drew those are the doors laid touching the room
/// they lead to, so the map would no longer show where they lead.
/// </summary>
public enum RoomRandomizing
{
    /// <summary>The rooms and their doors as authored.</summary>
    None,

    /// <summary>The rooms laid out on a map drawn from the pool (<see cref="MapPool"/>).</summary>
    Map,

    /// <summary>The authored rooms, the doors between their areas shuffled (the game's <c>AreaShuffle</c>).</summary>
    Areas,
}
