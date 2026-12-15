using Engine.Collision;
using Engine.Core;
using Engine.Input;
using Engine.Shared;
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
        world.LayOut(index => index.Laid(index.Authored.Leads, new Dictionary<string, string> { ["tank in open room"] = "items/boots.json" }, index.Authored.Places, new Dictionary<string, Vector2I>()));

        world.Step(60, GameAction.Right);
        Expect.True(world.Player.Inventory.Owns("boots"));
        Expect.Equal(0, world.Player.Inventory.Capacity("missiles"));
        Expect.True(world.Session.Progress.Has("tank in open room"));
    }

    [Check]
    public void AnExitTheLayoutLeadsNowhereIsWalledUpWithTheTileAboveAndLosesItsHead()
    {
        using var world = new StandInWorld(
            "################", "................", "................", "................", "................", "################").StartAt(40, 72);
        world.Place(new RoomExit { Name = "East", Size = new Vector2I(16, 64), LeadsToRoom = "Room", LeadsToExit = "West" }, 240, 16);
        world.Place(new RoomExit { Name = "West", Size = Vector2I.Zero }, 0, 16);
        world.Place(new Barrier { Name = "Cap", DataFile = "objects/cap.json" }, 224, 16);
        world.LayOut(index => index.Laid(
            new Dictionary<ExitRef, ExitRef?> { [new ExitRef("Room", "East")] = null, [new ExitRef("Room", "West")] = null },
            index.Authored.Items, index.Authored.Places, new Dictionary<string, Vector2I>()));
        world.Setup();

        Expect.True(world.Room.Terrain.IsSolidIn(new PixelRect(240, 16, 16, 64), SlopeTreatment.Wall), "the doorway is the wall above it");
        Expect.False(world.Room.Terrain.IsSolidIn(new PixelRect(224, 16, 16, 64), SlopeTreatment.Wall), "where its head stood is open");
        Expect.Equal(0, world.Room.GetChildren().OfType<Barrier>().Count());
        Expect.False(world.Room.Exits.Any(exit => exit.Name == "East"), "it is no exit of the room");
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
    public void ALayoutMustSayWhereEveryExitLeadsWhatLiesAtEveryPlaceAndWhereEveryRoomLies()
    {
        using var world = new StandInWorld(OpenRoom);
        world.Place(new RoomExit { Name = "East", Size = new Vector2I(16, 80), LeadsToRoom = "Room", LeadsToExit = "West" }, 240, 0);
        world.Place(new RoomExit { Name = "West", Size = Vector2I.Zero }, 0, 0);
        world.Place(new Item { Name = "Tank", TypeFile = "items/tank.json", RememberedAs = "tank in open room" }, 100, 72);
        WorldIndex index = world.Index;

        Expect.Throws<InvalidOperationException>(() => index.Laid(new Dictionary<ExitRef, ExitRef?>(), index.Authored.Items, index.Authored.Places, new Dictionary<string, Vector2I>()));
        Expect.Throws<InvalidOperationException>(() => index.Laid(index.Authored.Leads, new Dictionary<string, string>(), index.Authored.Places, new Dictionary<string, Vector2I>()));
        Expect.Throws<InvalidOperationException>(() => index.Laid(
            new Dictionary<ExitRef, ExitRef?> { [new ExitRef("Room", "East")] = new ExitRef("Room", "North"), [new ExitRef("Room", "West")] = null },
            index.Authored.Items, index.Authored.Places, new Dictionary<string, Vector2I>()));
        Expect.Throws<InvalidOperationException>(() => index.Laid(index.Authored.Leads, index.Authored.Items, new Dictionary<string, RoomPlace>(), new Dictionary<string, Vector2I>()));
        // An area joined in one map must be one some room is in (#4928).
        Expect.Throws<InvalidOperationException>(() => index.Laid(index.Authored.Leads, index.Authored.Items, index.Authored.Places,
            new Dictionary<string, Vector2I> { ["nowhere"] = Vector2I.Zero }));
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
            new Dictionary<string, string> { ["tank in open room"] = "items/boots.json" },
            new Dictionary<string, RoomPlace> { ["Room"] = new("lake", new Vector2I(3, 9)) },
            new Dictionary<string, Vector2I> { ["lake"] = new(4, -2) },
            new Dictionary<string, IReadOnlyList<Vector2I>> { ["Room"] = [new(0, 0), new(2, 1)] },
            new Dictionary<ExitRef, ExitHead> { [new ExitRef("Room", "East")] = new("objects/door.json", "opened: Room|East", "alarm") });

        world.Session.Saves.Write(1, new SaveData { Layout = SavedLayout.Of(laid) });
        WorldLayout restored = (world.Session.Saves.Read(1).Layout ?? throw new InvalidOperationException("The save kept no layout.")).Restore(index);
        Expect.Equal<ExitRef?>(null, restored.LeadsTo(new ExitRef("Room", "East")));
        Expect.Equal("items/boots.json", restored.ItemAt("tank in open room"));
        Expect.Equal(new RoomPlace("lake", new Vector2I(3, 9)), restored.PlaceOf("Room"));
        Expect.False(restored.IsAuthored);
        // Where the area is joined in one map of the world comes back too (#4928).
        Expect.Equal(new Vector2I(4, -2), restored.JoinedAt["lake"]);
        // So do the cells a room takes that are not its own (#4956).
        Expect.Equal("(0, 0),(2, 1)", string.Join(",", index.ShapeOf("Room", restored.Shapes)));
        Expect.Equal(new ExitHead("objects/door.json", "opened: Room|East", "alarm"), restored.Heads[new ExitRef("Room", "East")]);

        world.Session.Saves.Write(2, new SaveData());
        Expect.True(world.Session.Saves.Read(2).Layout is null);
    }
}
