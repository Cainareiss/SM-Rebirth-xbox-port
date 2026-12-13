using Engine.Content;
using Engine.Tests;
using Engine.World;

namespace Game.Tests.Rooms.Doors;

/// <summary>Checks of this game's world as its doors give it: every door says what a passage arriving through it needs.</summary>
public sealed class DoorWorldChecks
{
    [Check]
    public void EveryExitOfTheGameIsADoorAndEveryDoorLeadsToADoor()
    {
        WorldIndex index = WorldIndex.Of(ProjectDefinition.Loaded, new ContentLibrary(ContentLibrary.ProjectFolder));
        List<AuthoredDoor> doors = [.. index.Exits.OfType<AuthoredDoor>()];
        Expect.Equal(index.Exits.Count, doors.Count);
        foreach (AuthoredDoor door in doors)
        {
            if (door.LeadsTo is { } to)
                Expect.True(index.Exit(to) is AuthoredDoor, $"{door.Ref} leads to the door {to}");
        }

        // The foot of every sand fall, and the far side of the Plasma Spark Room's one-way door, is a way in alone,
        // which some door arrives at.
        List<AuthoredDoor> waysIn = [.. doors.Where(door => door.LeadsTo is null)];
        Expect.Equal(13, waysIn.Count);
        foreach (AuthoredDoor wayIn in waysIn)
            Expect.True(doors.Any(door => door.LeadsTo == wayIn.Ref), $"some door arrives at {wayIn.Ref}");
    }
}
