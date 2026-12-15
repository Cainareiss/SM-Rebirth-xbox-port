using Engine.Actors;
using Engine.Content;
using Engine.Input;
using Engine.Shared;
using Engine.Tests;
using Engine.World;
using Engine.World.Objects;
using Game.Randomizer;
using Godot;

namespace Game.Tests.Randomizer;

/// <summary>
/// Checks of the randomizer, with the repository's Randomizer mod laid over the game's assets: its logic reads, the
/// authored world can be finished by it, and the worlds it makes are finishable and keep the world's own items.
/// </summary>
public sealed class RandomizerChecks
{
    private static readonly string ModFolder = Path.GetFullPath(Path.Combine(ProjectSettings.GlobalizePath("res://"), "..", "Mods", "randomizer", "1.5.0"));

    [Check]
    public void TheModGivesTheRandomizerAndTheGameAloneDoesNot()
    {
        var content = new ContentLibrary(ContentLibrary.ProjectFolder);
        Expect.False(RandomizerFiles.AreIn(content));
        content.LayOver([ModFolder]);
        Expect.True(RandomizerFiles.AreIn(content));
    }

    /// <summary>
    /// DIFFICULTY is one choice, which begins on EASY (#5011): each difficulty counts on everything the one before it
    /// does and more, on a shorter runway, and leaves the player less energy and less time to spare.
    /// </summary>
    [Check]
    public void EachDifficultyCountsOnAllTheOneBeforeItDoesAndMore()
    {
        RandomizerSettings settings = RandomizerFiles.Settings(RandomizerContent());
        Expect.Equal(RandomizerDifficulty.Easy, settings.Difficulty);
        foreach ((RandomizerDifficulty easier, RandomizerDifficulty harder) in new[] { (RandomizerDifficulty.Easy, RandomizerDifficulty.Medium), (RandomizerDifficulty.Medium, RandomizerDifficulty.Hard) })
        {
            settings.Difficulty = easier;
            RandomizerSkill less = settings.Skill;
            settings.Difficulty = harder;
            RandomizerSkill more = settings.Skill;
            Expect.True(less.Techniques.All(more.Knows) && more.Techniques.Count > less.Techniques.Count, $"{harder} counts on {easier}'s techniques and more");
            Expect.True(less.Notables.All(more.Allows) && more.Notables.Count > less.Notables.Count, $"{harder} counts on {easier}'s strats and more");
            Expect.True(more.Runway < less.Runway && more.EnergyShare < less.EnergyShare && more.EscapeTimerMultiplier < less.EscapeTimerMultiplier, $"{harder} leaves less to spare than {easier}");
        }
    }

    /// <summary>
    /// The difficulty chosen is what the logic judges by (#5011): holding every item but the gravity suit, which EASY never
    /// counts on the player doing without in Maridia, the player is counted on to reach more places at MEDIUM, and at
    /// HARD no fewer than at MEDIUM.
    /// </summary>
    [Check]
    public void AHarderDifficultyCountsOnReachingMoreWithoutTheGravitySuit()
    {
        (RandomizerSettings settings, Logic logic, WorldIndex index, Func<string, ItemGrant> typeOf) = Randomizer();
        Holdings held = Holdings.Starting(settings.Starting).With(index.ItemTypes.Values.Select(typeOf).Where(item => item.GrantsEquipment != "gravity_suit"));
        Expect.False(held.Owns("gravity_suit"));
        var world = new LogicWorld(logic, exit => index.Authored.LeadsTo(exit));
        int easy = Reached(RandomizerDifficulty.Easy), medium = Reached(RandomizerDifficulty.Medium), hard = Reached(RandomizerDifficulty.Hard);
        Expect.True(easy < medium && medium <= hard, $"the places reached: {easy} at EASY, {medium} at MEDIUM, {hard} at HARD");

        int Reached(RandomizerDifficulty difficulty)
        {
            settings.Difficulty = difficulty;
            return Traversal.Of(world, held, settings).Places.Count;
        }
    }

    /// <summary>
    /// Holding every item, a player the settings judge reaches every room of the logic and what finishes the game: the
    /// ground an assumed fill stands on. (Holding nothing, the authored world is not finishable by the logic's
    /// techniques, as Map Rando's Basic counts on none that beat Spore Spawn with missiles.)
    /// </summary>
    [Check]
    public void HoldingEveryItemThePlayerReachesEveryRoomAndTheEnd()
    {
        (RandomizerSettings settings, Logic logic, WorldIndex index, Func<string, ItemGrant> typeOf) = Randomizer();
        Holdings everything = Holdings.Starting(settings.Starting).With(index.ItemTypes.Values.Select(typeOf));
        Reached reached = Traversal.Of(new LogicWorld(logic, exit => index.Authored.LeadsTo(exit)), everything, settings);
        Expect.True(reached.Finishes, "the end is reached");
        Expect.Equal(logic.Rooms.Count, reached.Rooms.Count);
    }

    [Check]
    public void AWorldOfItemsPlacedAnewIsFinishableAndHoldsTheWorldsOwnItems()
    {
        (RandomizerSettings settings, Logic logic, WorldIndex index, Func<string, ItemGrant> typeOf) = Randomizer();
        Generation made = WorldRandomizer.Generate(new Features(Items: true, Rooms: RoomRandomizing.None), settings, logic, index, new MapPool(), RandomizerFiles.Escape(RandomizerContent()), typeOf, seed: 1);
        WorldLayout layout = made.Layout ?? throw new CheckFailedException("No world of items placed anew was made.");
        Expect.Equal(string.Join(",", index.ItemTypes.Values.Order(StringComparer.Ordinal)), string.Join(",", layout.Items.Values.Order(StringComparer.Ordinal)));
        Expect.True(layout.Items.Any(item => index.ItemTypes[item.Key] != item.Value), "some item lies elsewhere");
        Expect.True(index.Exits.All(exit => layout.LeadsTo(exit.Ref) == exit.LeadsTo), "every door leads as authored");
        Expect.True(Solver.Rounds(new LogicWorld(logic, layout.LeadsTo), layout.Items, typeOf, settings) is not null, "the world is finishable");
    }

    /// <summary>
    /// The doors between areas shuffled, with the items placed anew: each door between areas leads both ways to another
    /// of its kind facing the other way, none of an area kept as it is, and the world is finishable. (With the items as
    /// authored, the logic's techniques cannot finish the world, as above.)
    /// </summary>
    [Check]
    public void AWorldOfAreasJoinsEachDoorBetweenAreasToAnotherOfItsKindBothWays()
    {
        (RandomizerSettings settings, Logic logic, WorldIndex index, Func<string, ItemGrant> typeOf) = Randomizer();
        Generation made = WorldRandomizer.Generate(new Features(Items: true, Rooms: RoomRandomizing.Areas), settings, logic, index, new MapPool(), RandomizerFiles.Escape(RandomizerContent()), typeOf, seed: 2);
        WorldLayout layout = made.Layout ?? throw new CheckFailedException("No world of shuffled areas was made.");
        List<AuthoredDoor> moved = [.. index.Exits.OfType<AuthoredDoor>().Where(door => layout.LeadsTo(door.Ref) != door.LeadsTo && door.LeadsTo is { } to && index.Exit(to).LeadsTo == door.Ref)];
        Expect.True(moved.Count > 0, "some door between areas leads elsewhere");
        foreach (AuthoredDoor door in moved)
        {
            var to = (AuthoredDoor)index.Exit(layout.LeadsTo(door.Ref) ?? throw new CheckFailedException($"{door.Ref} leads nowhere."));
            Expect.Equal<ExitRef?>(door.Ref, layout.LeadsTo(to.Ref));
            Expect.True(Opposite(door.Travel) == to.Travel, $"{door.Ref} meets {to.Ref}, which faces the other way");
            Expect.False(settings.KeptAreas.Contains(index.PlaceOf(door.Ref.Room).Area), $"{door.Ref} is of an area kept as it is");
        }

        Expect.True(Solver.Rounds(new LogicWorld(logic, layout.LeadsTo), layout.Items, typeOf, settings) is not null, "the world is finishable");
    }

    /// <summary>
    /// A world of MAP clamps Samus's place within her screen arriving through a sand entry, as Map Rando does (#4948):
    /// Botwoon's right quicksand, joined to East Sand Hole's sand fall as a randomizer map joins them, lets her through 80
    /// pixels into its screen, where East Sand Hole has rock between its shafts; she arrives at 101, the least of Map
    /// Rando's range for the entry, in the sand fall, and falls to its floor, not stuck in the rock beside it, out of sight.
    /// </summary>
    [Check]
    public void AWorldOfMapClampsSamusArrivingThroughASandEntry()
    {
        const string tank = "res://game/rooms/maridia/botwoon_energy_tank.tscn", hole = "res://game/rooms/maridia/east_sand_hole.tscn";
        using var play = new Glitches.GlitchPlay(tank, PixelPosition.FromWhole(848, 200), Facing.Right);
        WorldIndex index = play.Session.WorldIndex;
        var leads = new Dictionary<ExitRef, ExitRef?>(index.Authored.Leads)
        {
            [new ExitRef(tank, "ToBotwoonQuicksandRight")] = new ExitRef(hole, "FromEastAqueductQuicksandToEastSandHole"),
        };
        var oneMap = new Dictionary<string, Vector2I> { [index.Authored.Places[hole].Area] = Vector2I.Zero };
        play.Session.UseLayout(index.Laid(leads, index.Authored.Items, index.Authored.Places, oneMap));

        int? arrivedAcross = null;
        for (int update = 0; update < 1500 && arrivedAcross is null; update++)
        {
            play.Step();
            if (play.Session.Mode is Engine.Core.PlayingMode playing && playing.Room.SceneFilePath == hole)
                arrivedAcross = play.Samus.Position.X.Whole;
        }

        Expect.True(arrivedAcross is not null, "she comes into East Sand Hole through Botwoon's right quicksand");
        Expect.Equal(0x65, arrivedAcross!.Value);
        play.Steps(200);
        Expect.True(play.Samus.Position.Y.Whole > 400, $"she falls to the floor of East Sand Hole, not held at {play.Samus.Position}");
    }

    /// <summary>
    /// A door the world's layout joins to another than its scenes do carries Samus there: Main Hall's door to the Acid
    /// Statue room, joined to a door of Brinstar that Samus leaves by going right, brings her into that door's room at
    /// that door, the passage taking what it knows of the door from the door she arrives at.
    /// </summary>
    [Check]
    public void ADoorJoinedAnewCarriesSamusToTheDoorTheLayoutJoinsItTo()
    {
        using var play = new Glitches.GlitchPlay("res://game/rooms/norfair/main_hall.tscn", PixelPosition.FromWhole(8, 648), Facing.Right, (0, 512));
        WorldIndex index = play.Session.WorldIndex;
        var hall = new ExitRef("res://game/rooms/norfair/main_hall.tscn", "ToAcidStatue");
        ExitRef statue = index.Exit(hall).LeadsTo ?? throw new CheckFailedException("Main Hall's door leads nowhere.");
        AuthoredDoor other = index.Exits.OfType<AuthoredDoor>()
            .Where(door => door.Travel == Door.Way.Right && door.SamusStep > 0 && door.LeadsTo is { } to && index.Exit(to).LeadsTo == door.Ref
                && index.PlaceOf(door.Ref.Room).Area == "brinstar" && index.PlaceOf(to.Room).Area == "brinstar")
            .OrderBy(door => door.Ref.Written, StringComparer.Ordinal).First();
        ExitRef otherTo = other.LeadsTo!.Value;
        var leads = new Dictionary<ExitRef, ExitRef?>(index.Authored.Leads)
        {
            [hall] = other.Ref, [other.Ref] = hall, [statue] = otherTo, [otherTo] = statue,
        };
        play.Session.UseLayout(index.Laid(leads, index.Authored.Items, index.Authored.Places, new Dictionary<string, Vector2I>()));

        Samus samus = play.Samus;
        samus.ChangeState(new RunningState());
        GameAction[] held = [GameAction.Left, GameAction.Right];
        for (int update = 0; update < 500 && !(play.Session.Mode is Engine.Core.PlayingMode playing && playing.Room.SceneFilePath == other.Ref.Room); update++)
            play.Step(held);
        Expect.Equal(other.Ref.Room, play.Room.SceneFilePath);
        PixelRect doorway = play.Room.Exits.Single(exit => exit.Name == other.Ref.Exit).Area;
        Expect.True(Math.Abs(samus.Position.X.Whole - doorway.Left) < 64, $"she comes in by {other.Ref}, at {samus.Position} beside its doorway {doorway}");
    }

    /// <summary>
    /// In a randomizer game Samus comes into Spore Spawn's room from above while he lives, is in view there, and goes
    /// back out by the door she came in by, as Map Rando has it, whose patch lets go the camera the cartridge holds down
    /// on his chamber: held there she was out of sight, and her shots, gone as they left the view, opened no door.
    /// </summary>
    [Check]
    public void SamusComesIntoSporeSpawnsRoomFromAboveWhileHeLivesAndGoesBackOut()
    {
        const string above = "res://game/rooms/brinstar/spore_spawn_super.tscn", room = "res://game/rooms/brinstar/spore_spawn.tscn";
        using var play = new Glitches.GlitchPlay(above, PixelPosition.FromWhole(64, 139), Facing.Left);
        play.Session.Progress.Record(Data.StoryEvents.AllItemsSpawn);
        Expect.True(GoesThrough(GameAction.Left, room), "she comes into Spore Spawn's room from above");
        play.Steps(120);
        Expect.True(play.Session.Camera.View.Overlaps(play.Samus.BodyRect), $"she is in view: at {play.Samus.Position}, the view {play.Session.Camera.View}");
        Expect.True(GoesThrough(GameAction.Right, above), $"she goes back out by the door she came in by, not held at {play.Samus.Position}");

        // Shoots the door's cap and runs through the doorway.
        bool GoesThrough(GameAction way, string to)
        {
            for (int update = 0; update < 600; update++)
            {
                if (play.Session.Mode is Engine.Core.PlayingMode playing && playing.Room.SceneFilePath == to)
                    return true;
                play.Step(update % 20 == 0 ? [way, GameAction.Attack] : [way]);
            }

            return false;
        }
    }

    /// <summary>
    /// In a randomizer game Samus is in view however she comes to a boss that lives: a map may bring her in by any door of
    /// its room, and Map Rando lets go the cameras the cartridge holds away from those it never has her come in by.
    /// </summary>
    [Check]
    public void SamusIsInViewComingInByAnyDoorOfABossesRoom()
    {
        string[] rooms =
        [
            "brinstar/kraid", "brinstar/spore_spawn", "crateria/bomb_torizo", "maridia/botwoon", "maridia/draygon", "norfair/crocomire",
            "norfair/golden_torizo", "norfair/ridley", "wrecked_ship/phantoon",
        ];
        var unseen = new List<string>();
        foreach (string name in rooms)
        {
            string room = PoolMap.SceneOf(name);
            using var play = new Glitches.GlitchPlay(room, PixelPosition.FromWhole(128, 128), Facing.Right);
            play.Session.Progress.Record(Data.StoryEvents.AllItemsSpawn);
            foreach (AuthoredDoor door in play.Session.WorldIndex.Exits.OfType<AuthoredDoor>().Where(door => door.Ref.Room == room))
            {
                play.RestartThrough(door.Ref.Exit, door.Travel == Door.Way.Right ? Facing.Left : Facing.Right);
                play.Steps(5);
                if (!play.Session.Camera.View.Overlaps(play.Samus.BodyRect))
                    unseen.Add($"{door.Ref} at {play.Samus.Position}, the view {play.Session.Camera.View}");
            }
        }

        Expect.Equal("", string.Join("; ", unseen));
    }

    /// <summary>
    /// An elevator whose door the world's layout leads nowhere stays at rest (#4941): in the Morph Ball Room, its shaft's
    /// door walled up, Samus stands on the elevator and presses up, as the owner did, and is not carried up into the
    /// walled shaft, where no door would ever take her out.
    /// </summary>
    [Check]
    public void AnElevatorWhoseDoorTheLayoutLeadsNowhereStaysAtRest()
    {
        const string room = "res://game/rooms/brinstar/morph_ball.tscn";
        using var play = new Glitches.GlitchPlay(room, PixelPosition.FromWhole(1360, 680), Facing.Right);
        WorldIndex index = play.Session.WorldIndex;
        var shaft = new ExitRef(room, "ToElevatorToBlueBrinstar");
        ExitRef above = index.Exit(shaft).LeadsTo ?? throw new CheckFailedException("The Morph Ball Room's elevator leads nowhere as authored.");
        var leads = new Dictionary<ExitRef, ExitRef?>(index.Authored.Leads) { [shaft] = null, [above] = null };
        play.Session.UseLayout(index.Laid(leads, index.Authored.Items, index.Authored.Places, new Dictionary<string, Vector2I>()));
        int restingY = play.RestingY(1408, 40);
        play.Restart(PixelPosition.FromWhole(1408, restingY), Facing.Right);
        play.Steps(20);
        for (int press = 0; press < 10; press++)
        {
            play.Step(GameAction.Up);
            play.Steps(5);
        }

        play.Steps(300);
        Samus samus = play.Samus;
        Expect.Equal(room, play.Room.SceneFilePath);
        Expect.False(samus.State is RidingElevatorState, $"she rides no elevator, in {samus.State.GetType().Name}");
        Expect.Equal(restingY, samus.Position.Y.Whole);
    }

    /// <summary>
    /// Every map of the pool fits the world, every room of it placed and every exit it names one of the world's. Whether a
    /// world on it can be finished hangs on the doors and items it is dealt, and is judged as one is made, as Map Rando does.
    /// </summary>
    [Check]
    public void EveryMapOfThePoolFitsTheWorld()
    {
        (_, _, WorldIndex index, _) = Randomizer();
        MapPool pool = RandomizerFiles.Maps(RandomizerContent());
        IReadOnlyList<PoolMap> maps = pool.Maps;
        Expect.True(maps.Count > 0, "the pool has maps");
        for (int at = 0; at < maps.Count; at++)
        {
            WorldLayout laid = index.Laid(maps[at].LeadsIn(index.Exits.Select(exit => exit.Ref)), index.Authored.Items, maps[at].PlacesOf(), new Dictionary<string, Vector2I>(), pool.ShapesOf());
            Expect.True(index.Exits.All(exit => exit.LeadsTo is null || index.Exit(exit.LeadsTo.Value) is not AuthoredDoor { Caps.Count: > 0 } || laid.LeadsTo(exit.Ref) is not null), $"on map {at} every door leads somewhere");
        }
    }

    /// <summary>
    /// The escape's timings time the authored world as Map Rando times its vanilla map at Basic, EASY's: the
    /// way from Mother Brain to the ship, 181.4 seconds of Map Rando's timings at its multiplier of 3.6, rounded up to 185.
    /// </summary>
    [Check]
    public void TheAuthoredWorldsEscapeIsTimedAsMapRandoTimesItsVanillaMap()
    {
        (RandomizerSettings settings, _, WorldIndex index, _) = Randomizer();
        Expect.Equal<int?>(18500, RandomizerFiles.Escape(RandomizerContent()).Hundredths(index.Authored.LeadsTo, settings.Skill));
    }

    /// <summary>
    /// A world of MAP, with the items placed anew: its rooms lie as a map of the pool puts them, some of them on another
    /// area's map than their own, and it is finishable.
    /// </summary>
    [Check]
    public void AWorldOfMapLaysTheRoomsAsAMapOfThePoolAndIsFinishable()
    {
        (RandomizerSettings settings, Logic logic, WorldIndex index, Func<string, ItemGrant> typeOf) = Randomizer();
        MapPool pool = RandomizerFiles.Maps(RandomizerContent());
        Generation made = WorldRandomizer.Generate(new Features(Items: true, Rooms: RoomRandomizing.Map), settings, logic, index, pool, RandomizerFiles.Escape(RandomizerContent()), typeOf, seed: 3);
        WorldLayout layout = made.Layout ?? throw new CheckFailedException("No world of MAP was made.");
        Expect.True(pool.Maps.Any(map => map.PlacesOf().All(place => layout.PlaceOf(place.Key) == place.Value)), "the rooms lie as a map of the pool puts them");
        Expect.True(index.Rooms.Any(room => layout.PlaceOf(room).Area != index.PlaceOf(room).Area), "some room lies on another area's map");
        Expect.True(made.Rounds.Count > 0, "the world is proven finishable");
        // Its doors are dealt Map Rando's colours, both doors of a pair the same and remembered as one (#4956).
        List<KeyValuePair<ExitRef, ExitHead>> coloured = [.. layout.Heads.Where(head => head.Value.RememberedAs.Length > 0)];
        Expect.True(coloured.Count > 0, "some doors are dealt a colour");
        foreach ((ExitRef door, ExitHead head) in coloured)
        {
            ExitHead other = layout.Heads[layout.LeadsTo(door) ?? throw new CheckFailedException($"{door} is dealt a colour and leads nowhere.")];
            Expect.Equal(head.RememberedAs, other.RememberedAs);
            Expect.Equal(DoorHeads.ColourOf(head.DataFile), DoorHeads.ColourOf(other.DataFile));
        }

        Expect.Equal(RandomizerFiles.Escape(RandomizerContent()).Hundredths(layout.LeadsTo, settings.Skill), made.EscapeTime);
        // Its doors between areas not shuffled, it lies on one map, every area of Zebes joined in it (#4928).
        Expect.Equal(string.Join(",", ZebesAreas()), string.Join(",", layout.JoinedAt.Keys.Order(StringComparer.Ordinal)));
    }

    /// <summary>
    /// Every map of the pool joins into one map of the world (#4928): its doors joined across areas agree where each area
    /// of Zebes lies on it, every area of Zebes is joined, and on the pause screen's and the HUD's maps no two areas' cells
    /// or markers fall at one place (<see cref="Area.Joined"/> refuses that).
    /// </summary>
    [Check]
    public void EveryMapOfThePoolJoinsIntoOneMapOfTheWorld()
    {
        using var play = new Glitches.GlitchPlay("res://game/rooms/crateria/landing_site.tscn", PixelPosition.FromWhole(1152, 1160), Facing.Right, null);
        WorldIndex index = play.Session.WorldIndex;
        MapPool pool = RandomizerFiles.Maps(RandomizerContent());
        IReadOnlyList<PoolMap> maps = pool.Maps;
        IReadOnlyDictionary<string, IReadOnlyList<Vector2I>> shapes = pool.ShapesOf();
        for (int at = 0; at < maps.Count; at++)
        {
            IReadOnlyDictionary<ExitRef, ExitRef?> leads = maps[at].LeadsIn(index.Exits.Select(exit => exit.Ref));
            IReadOnlyDictionary<string, RoomPlace> places = maps[at].PlacesOf();
            IReadOnlyDictionary<string, Vector2I> joined = JoinedMap.Offsets(index, leads, places, shapes);
            Expect.Equal(string.Join(",", ZebesAreas()), string.Join(",", joined.Keys.Order(StringComparer.Ordinal)), $"on map {at} every area of Zebes is joined");
            WorldLayout layout = index.Laid(leads, index.Authored.Items, places, joined, shapes);
            foreach (string look in new[] { "areas", "hud/areas" })
            {
                Area whole = Area.Joined(Data.Areas.Crateria, joined.Select(each => (Maps.AreaMaps.Of(play.Session, layout, look, each.Key), each.Value)));
                Expect.True(whole.Cells.All(cell => cell.Place.X >= 0 && cell.Place.Y >= 0), $"on map {at} the {look} whole map begins at its corner");
            }
        }
    }

    /// <summary>
    /// Every item the cartridge's room states hold only under a state of the world (the Wrecked Ship's seven once
    /// Phantoon is defeated, the Final Missile and the Morph Ball Room's power bombs once Zebes is awake, the Pit Room's
    /// missiles once Samus has the Morph Ball and missiles) lies in every state in a randomizer game, as Map Rando's All
    /// Items Spawn patch has it and the logic counts on (#4931, #4932): its room's condition for it holds once the
    /// randomizer's fact is recorded, and the logic takes it with no lock; and the Morph Ball lies in every state.
    /// </summary>
    [Check]
    public void AnItemTheCartridgeHoldsOnlyUnderAStateLiesInEveryStateInARandomizerGame()
    {
        (_, Logic logic, _, _) = Randomizer();
        ContentLibrary content = RandomizerContent();
        var spawned = new List<string>();
        foreach (LogicRoom room in logic.Rooms.Where(room => room.Items.Count > 0))
        {
            Room made = ProjectDefinition.Loaded.CreateRoom(room.Scene, content);
            try
            {
                foreach (Item item in ItemsIn(made))
                {
                    if (item.RememberedAs == "morph_ball_exposed_morph_ball")
                        Expect.True(item.PresentWhen is null, "the Morph Ball lies in every state of its room");
                    if (item.PresentWhen is not { Kind: ConditionKind.Any } any
                        || !any.Parts.Any(part => part is { Kind: ConditionKind.FactRecorded } && part.About == Data.StoryEvents.AllItemsSpawn))
                        continue;
                    int node = room.Items.Single(place => place.Value == item.RememberedAs).Key;
                    Expect.False(room.Locks.ContainsKey(node), $"{item.RememberedAs} is taken in the logic with no lock");
                    spawned.Add(item.RememberedAs);
                }
            }
            finally
            {
                made.Free();
            }
        }

        Expect.Equal(10, spawned.Count, $"the items there in every state in a randomizer game: {string.Join(", ", spawned)}");
    }

    /// <summary>Every item in <paramref name="node"/>, however deep.</summary>
    private static IEnumerable<Item> ItemsIn(Node node) =>
        node.GetChildren().SelectMany(child => child is Item item ? [item] : ItemsIn(child));

    /// <summary>The areas of Zebes, by name, in order: all but Ceres.</summary>
    private static string[] ZebesAreas() => [.. Data.Areas.All.Where(area => area != Data.Areas.Ceres).Order(StringComparer.Ordinal)];

    /// <summary>
    /// A world of MAP's maps are made of its rooms' pieces: each looks' map of each area has a moved room's own cells
    /// where the room now lies, drawn from the sheets of the room's own area, and no two rooms' pieces share a cell.
    /// </summary>
    [Check]
    public void AWorldOfMapDrawsEachRoomsOwnCellsWhereItNowLiesFromItsOwnAreasSheets()
    {
        using var play = new Glitches.GlitchPlay("res://game/rooms/crateria/landing_site.tscn", PixelPosition.FromWhole(1152, 1160), Facing.Right, null);
        WorldIndex index = play.Session.WorldIndex;
        MapPool pool = RandomizerFiles.Maps(RandomizerContent());
        PoolMap map = pool.Maps[0];
        WorldLayout layout = index.Laid(map.LeadsIn(index.Exits.Select(exit => exit.Ref)), index.Authored.Items, map.PlacesOf(), new Dictionary<string, Vector2I>(), pool.ShapesOf());
        foreach (string look in new[] { "areas", "hud/areas", "menus/save_map/areas" })
        {
            foreach (string area in index.Rooms.Select(room => layout.PlaceOf(room).Area).Where(area => area.Length > 0).Distinct())
                _ = Maps.AreaMaps.Of(play.Session, layout, look, area);
        }

        string moved = index.Rooms.Order(StringComparer.Ordinal)
            .First(room => index.ShapeOf(room).Count > 0 && layout.PlaceOf(room).Area != index.PlaceOf(room).Area);
        RoomPlace authored = index.PlaceOf(moved), placed = layout.PlaceOf(moved);
        Area own = Area.Read(play.Session.Content, $"areas/{authored.Area}.json");
        Area drawn = Maps.AreaMaps.Of(play.Session, layout, "areas", placed.Area);
        foreach (Vector2I cell in index.ShapeOf(moved, layout.Shapes).Where(cell => own.CellAt(authored.MapCell.X + cell.X, authored.MapCell.Y + cell.Y) is not null))
        {
            AreaCell from = own.CellAt(authored.MapCell.X + cell.X, authored.MapCell.Y + cell.Y)!;
            AreaCell now = drawn.CellAt(placed.MapCell.X + cell.X, placed.MapCell.Y + cell.Y) ?? throw new CheckFailedException($"{moved}'s cell {cell} is not drawn where it now lies.");
            Expect.Equal(from.Shows, now.Shows);
            Expect.Equal(from.Sheet, now.Sheet);
        }
    }

    /// <summary>
    /// A door stands in its room as the world's layout says (#4956): the Landing Site's green door to the Crateria Tube,
    /// dealt red, is one red cap that missiles open; the Pit Room's grey one, dealt blue, is blue and held shut by nothing;
    /// and one opened from its other side is set up plain.
    /// </summary>
    [Check]
    public void ADoorStandsInItsRoomInTheColourItWasDealt()
    {
        const string site = "res://game/rooms/crateria/landing_site.tscn";
        var door = new ExitRef(site, "ToCrateriaTube");
        using var play = new Glitches.GlitchPlay(site, PixelPosition.FromWhole(1152, 1160), Facing.Right, null);
        WorldIndex index = play.Session.WorldIndex;
        foreach (string colour in new[] { "red", "yellow", "blue" })
        {
            string file = $"objects/door_cap_{colour}_left.json", remembered = colour == "blue" ? "" : "door opened: a pair";
            play.Session.UseLayout(index.Laid(index.Authored.Leads, index.Authored.Items, index.Authored.Places, new Dictionary<string, Vector2I>(), null,
                new Dictionary<ExitRef, ExitHead> { [door] = new(file, remembered, "") }));
            play.Restart(PixelPosition.FromWhole(1152, 1160), Facing.Right);
            List<Engine.World.Objects.Barrier> caps = [.. play.Room.GetChildren().OfType<Engine.World.Objects.Barrier>().Where(cap => cap.ClosesBehindEntry == door.Exit)];
            Expect.Equal(1, caps.Count);
            Expect.Equal(file, caps[0].DataFile);
            Expect.Equal(remembered, caps[0].RememberedAs);
            Expect.False(caps[0].IsSealed);
        }
    }

    /// <summary>
    /// The door from Green Brinstar's main shaft to its own right half, dealt green, shows in each half that half's cap
    /// alone, though the two are one pair in one room; and the Crocomire Speedway's door to the save room, whose cap the
    /// cartridge has only as Samus comes in by it and two screens short of the door, stands beside the door (#4956).
    /// </summary>
    [Check]
    public void ADealtDoorsCapStandsAtItsDoorAndInItsOwnHalfOfTheRoom()
    {
        const string shaft = "res://game/rooms/brinstar/green_brinstar_main_shaft.tscn", speedway = "res://game/rooms/norfair/crocomire_speedway.tscn";
        var left = new ExitRef(shaft, "ToItsRightSide");
        var right = new ExitRef(shaft, "ToItsLeftSide");
        var save = new ExitRef(speedway, "ToCrocomireSave");
        using var play = new Glitches.GlitchPlay(shaft, PixelPosition.FromWhole(128, 1900), Facing.Right, null);
        WorldIndex index = play.Session.WorldIndex;
        play.Session.UseLayout(index.Laid(index.Authored.Leads, index.Authored.Items, index.Authored.Places, new Dictionary<string, Vector2I>(), null, new Dictionary<ExitRef, ExitHead>
        {
            [left] = new("objects/door_cap_green_left.json", "door opened: halves", ""),
            [right] = new("objects/door_cap_green_right.json", "door opened: halves", ""),
            [save] = new("objects/door_cap_red_left.json", "door opened: save", ""),
        }));
        play.Restart(PixelPosition.FromWhole(128, 1900), Facing.Right);
        Expect.Equal("objects/door_cap_green_left.json at 224, 1888", CapsIn(play.Room, "green"));

        using var norfair = new Glitches.GlitchPlay(speedway, PixelPosition.FromWhole(3200, 390), Facing.Right, null);
        norfair.Session.UseLayout(play.Session.Layout);
        norfair.Restart(PixelPosition.FromWhole(3200, 390), Facing.Right);
        Expect.Equal("objects/door_cap_red_left.json at 3296, 352", CapsIn(norfair.Room, "red_left"));

        static string CapsIn(Room room, string kind) => string.Join("; ", room.GetChildren().OfType<Engine.World.Objects.Barrier>()
            .Where(cap => cap.DataFile.StartsWith($"objects/door_cap_{kind}", StringComparison.Ordinal))
            .Select(cap => $"{cap.DataFile} at {cap.Position.X.Whole}, {cap.Position.Y.Whole}"));
    }

    private static Door.Way Opposite(Door.Way way) => way switch
    {
        Door.Way.Right => Door.Way.Left,
        Door.Way.Left => Door.Way.Right,
        Door.Way.Down => Door.Way.Up,
        _ => Door.Way.Down,
    };

    private static ContentLibrary RandomizerContent()
    {
        var content = new ContentLibrary(ContentLibrary.ProjectFolder);
        content.LayOver([ModFolder]);
        return content;
    }

    private static (RandomizerSettings Settings, Logic Logic, WorldIndex Index, Func<string, ItemGrant> TypeOf) Randomizer()
    {
        ContentLibrary content = RandomizerContent();
        WorldIndex index = WorldIndex.Of(ProjectDefinition.Loaded, content);
        Dictionary<string, ItemGrant> types = RandomizerFiles.Grants(content, index);
        return (RandomizerFiles.Settings(content), RandomizerFiles.Logic(content), index, file => types[file]);
    }
}
