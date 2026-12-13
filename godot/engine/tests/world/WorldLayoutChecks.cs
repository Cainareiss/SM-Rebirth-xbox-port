using Engine.Core;
using Engine.Input;
using Engine.World;
using Engine.World.Objects;
using Godot;

namespace Engine.Tests.World;

/// <summary>Checks of the world's index and layout: play asks the layout where an exit leads and what lies where.</summary>
public sealed class WorldLayoutChecks
{
    private static readonly string[] OpenRoom =
    [
        "................", "................", "................", "................", "................", "################",
    ];

    [Check]
    public void AnItemLiesAsTheWorldsLayoutSaysAndNotAsTheRoomSays()
    {
        using var world = new StandInWorld(OpenRoom).StartAt(40, 80);
        world.Assets.With("items/tank.json", """{ "name": "missile tank", "expands": "missiles", "expands_by": 5 }""");
        world.Assets.With("items/boots.json", """{ "name": "boots", "grants_equipment": "boots" }""");
        world.Place(new Item { Name = "Tank", TypeFile = "items/tank.json", RememberedAs = "tank in open room" }, 100, 72);
        world.LayOut(index => index.Laid(index.Authored.Leads, new Dictionary<string, string> { ["tank in open room"] = "items/boots.json" }));

        world.Step(60, GameAction.Right);
        Expect.True(world.Player.Inventory.Owns("boots"));
        Expect.Equal(0, world.Player.Inventory.Capacity("missiles"));
        Expect.True(world.Session.Progress.Has("tank in open room"));
    }

    [Check]
    public void TheWorldsIndexReadsWhereEachExitLeadsAndAWayInLeadsNowhere()
    {
        using var world = new StandInWorld(OpenRoom);
        world.Place(new RoomExit { Name = "East", Size = new Vector2I(16, 80), LeadsToRoom = "Room", LeadsToExit = "West" }, 240, 0);
        world.Place(new RoomExit { Name = "West", Size = Vector2I.Zero }, 0, 0);

        WorldLayout authored = world.Index.Authored;
        Expect.Equal<ExitRef?>(new ExitRef("Room", "West"), authored.LeadsTo(new ExitRef("Room", "East")));
        Expect.Equal<ExitRef?>(null, authored.LeadsTo(new ExitRef("Room", "West")));
        Expect.True(authored.IsAuthored);
    }

    [Check]
    public void AnExitThatLeadsToNoExitOfTheWorldIsRefused()
    {
        using var world = new StandInWorld(OpenRoom);
        world.Place(new RoomExit { Name = "East", Size = new Vector2I(16, 80), LeadsToRoom = "Room", LeadsToExit = "Nowhere" }, 240, 0);
        Expect.Throws<InvalidOperationException>(() => _ = world.Index);
    }

    [Check]
    public void ALayoutMustSayWhereEveryExitLeadsAndWhatLiesAtEveryPlace()
    {
        using var world = new StandInWorld(OpenRoom);
        world.Place(new RoomExit { Name = "East", Size = new Vector2I(16, 80), LeadsToRoom = "Room", LeadsToExit = "West" }, 240, 0);
        world.Place(new RoomExit { Name = "West", Size = Vector2I.Zero }, 0, 0);
        world.Place(new Item { Name = "Tank", TypeFile = "items/tank.json", RememberedAs = "tank in open room" }, 100, 72);
        WorldIndex index = world.Index;

        Expect.Throws<InvalidOperationException>(() => index.Laid(new Dictionary<ExitRef, ExitRef?>(), index.Authored.Items));
        Expect.Throws<InvalidOperationException>(() => index.Laid(index.Authored.Leads, new Dictionary<string, string>()));
        Expect.Throws<InvalidOperationException>(() => index.Laid(
            new Dictionary<ExitRef, ExitRef?> { [new ExitRef("Room", "East")] = new ExitRef("Room", "North"), [new ExitRef("Room", "West")] = null },
            index.Authored.Items));
    }

    [Check]
    public void ALayoutKeptInASaveComesBackAsItWasAndAnAuthoredWorldIsNotKept()
    {
        using var world = new StandInWorld(OpenRoom);
        world.Place(new RoomExit { Name = "East", Size = new Vector2I(16, 80), LeadsToRoom = "Room", LeadsToExit = "West" }, 240, 0);
        world.Place(new RoomExit { Name = "West", Size = Vector2I.Zero }, 0, 0);
        world.Place(new Item { Name = "Tank", TypeFile = "items/tank.json", RememberedAs = "tank in open room" }, 100, 72);
        WorldIndex index = world.Index;
        WorldLayout laid = index.Laid(
            new Dictionary<ExitRef, ExitRef?> { [new ExitRef("Room", "East")] = null, [new ExitRef("Room", "West")] = null },
            new Dictionary<string, string> { ["tank in open room"] = "items/boots.json" });

        world.Session.Saves.Write(1, new SaveData { Layout = SavedLayout.Of(laid) });
        WorldLayout restored = (world.Session.Saves.Read(1).Layout ?? throw new InvalidOperationException("The save kept no layout.")).Restore(index);
        Expect.Equal<ExitRef?>(null, restored.LeadsTo(new ExitRef("Room", "East")));
        Expect.Equal("items/boots.json", restored.ItemAt("tank in open room"));
        Expect.False(restored.IsAuthored);

        world.Session.Saves.Write(2, new SaveData());
        Expect.True(world.Session.Saves.Read(2).Layout is null);
    }
}
