namespace Game.Data;

/// <summary>
/// Samus's gunship at the Landing Site, as a place a game is in: where a game saved in it resumes, where the save made
/// at the end resumes, and where a randomizer game begins (#4925).
/// </summary>
public static class Gunship
{
    /// <summary>The room the gunship stands in.</summary>
    public const string Room = "res://game/rooms/crateria/landing_site.tscn";

    /// <summary>The entry point of a game in the gunship: Samus comes up out of it.</summary>
    public const string EntryPoint = "AtGunship";
}
