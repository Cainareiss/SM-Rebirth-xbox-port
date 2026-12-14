using Engine.Actors;
using Engine.Actors.Movement;
using Engine.Core;
using Game.Saves;
using Engine.Input;
using Engine.Shared;
using Engine.World;
using Game.Enemies;

namespace Game.Tests.Movies;

/// <summary>
/// Begins the game where a movie that starts from a snapshot begins: mid-game, from the cartridge's whole memory as
/// the movie's first update began. The start is made through what the game has for starting somewhere: a saved
/// game, play's arrival in a room at a place, the random sequence restarted from a number, the view placed, a pause
/// asked for. What stood in the room is then set through the game's own members for it: Samus's state, the liquid's
/// motion played on to where the snapshot has it, and each enemy's place, health and what it was doing, the dead taken
/// out of the room. A member the start sets is the game's own, widened where it was private; none is added for it.
/// </summary>
/// <remarks>
/// <para>
/// The owner's rule for it (2026-11-27): "You should be able to set up the full state from the snapshots. If you
/// cant, then something is wrong. Every state is either required, and therefor an omission, or not required and
/// therefor not needed". What this cannot yet say through the game is returned and printed as the movie begins;
/// each is either carried here once the way is found, or an omission of the game's to fix.
/// </para>
/// </remarks>
public static class MovieStart
{
    /// <summary>
    /// Updates enough for any turn of the pause's page to play out, its fading out, the black between and its fading
    /// in, however many levels and waits its data gives them: no player input comes while they pass.
    /// </summary>
    private const int PageTurnUpdates = 240;

    /// <summary>What of a snapshot the start does not carry into the game yet, beside what a saved game of it cannot hold.</summary>
    private static readonly string[] NotCarried =
    [
        "Samus's shots in flight, and what the enemies have launched",
        "the room's own state beside its liquid and its open doors: blocks broken, a door or gate still shut but under way",
        "a pause's own state beside which screen is up: where its selector and its map are",
    ];

    /// <summary>
    /// Brings <paramref name="session"/>, just begun, to where <paramref name="memory"/> has the cartridge:
    /// <paramref name="step"/> plays one update of the game with the input it is given. Returns what of the snapshot
    /// was not carried.
    /// </summary>
    public static IReadOnlyList<string> FromSnapshot(GameSession session, byte[] memory, Action<GameInput> step, Func<int, int, GameInput> inputOf)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(memory);
        ArgumentNullException.ThrowIfNull(step);
        ArgumentNullException.ThrowIfNull(inputOf);
        int Word(int address) => memory[address] | (memory[address + 1] << 8);

        // What she carries, her progress, her maps, her controls and settings: the saved game the cartridge would
        // make of its memory as it stands, which the game loads as a player's.
        CartridgeSave save = CartridgeSave.OfMemory(memory);
        session.Saves.Write(session.Slot, save.Data);
        save.ApplySettings(session.Options, session.Definition.AllActions);

        // Through the title and the choice of saved game, as a player gets to play: confirming until play has control.
        var confirm = new GameInput([GameAction.Confirm], [GameAction.Confirm]);
        for (long update = 0; session.Mode is not PlayingMode; update++)
            step(update % 20 == 0 ? confirm : GameInput.None);
        var playing = (PlayingMode)session.Mode;

        // In the state she was in, and then into the snapshot's room, at her place, facing as she faced: her state is
        // taken first, as its form is fitted where she is, so that the room puts her where the snapshot has her.
        CarrySamus(session.Player, Word);
        ((Samus)session.Player).Select(Cartridge.SelectableItems[Word(Cartridge.SelectedItem)]);
        Facing facing = (memory[Cartridge.SamusFacing] & 0xff) == 4 ? Facing.Left : Facing.Right;
        var at = new PixelPosition(
            Pixels.FromParts(Word(Cartridge.SamusX), Word(Cartridge.SamusXPart)),
            Pixels.FromParts(Word(Cartridge.SamusY), Word(Cartridge.SamusYPart)));
        playing.ChangeRoom(CartridgeRooms.SceneOf(Word(Cartridge.Room)), new RoomEntry("", PixelVelocity.Zero, facing) { At = at });
        session.Camera.Place(Word(Cartridge.ViewX), Word(Cartridge.ViewY));

        // The room's liquid as it stood: its own motion is played on from the room's setting up, so it is carried at
        // once. A liquid a boss had stilled is stilled here, and moves no more beneath a pause's darkening.
        CarryLiquid(playing.Room, Word);

        // A movie that begins paused begins with the pause screen up and in use, as the cartridge's state says: the
        // pause is asked for as a player asks, and played through its darkening, while play still goes on beneath it,
        // and its fading in, until the screen is fully lit again.
        if (Word(Cartridge.GameState) == Cartridge.Paused)
        {
            session.RequestPause(PauseAsker.Player);
            while (session.Mode is PlayingMode)
                step(GameInput.None);
            while (!session.Darkness.IsBlack)
                step(GameInput.None);
            while (!session.Darkness.IsFullyLit)
                step(GameInput.None);

            // The screen the snapshot has up: the equipment's is turned to as a player turns to it, with R held, and
            // its page turn played out. Its selector then rests on its first line, where the cartridge's rests; one
            // anywhere else is not carried yet, and stops the start.
            if (Word(Cartridge.PauseScreenShown) == Cartridge.EquipmentScreen)
            {
                if (Word(Cartridge.EquipmentSelector) != 0)
                    throw new NotSupportedException($"The snapshot's equipment selector is at {Word(Cartridge.EquipmentSelector):X4}, which a start does not reach yet.");
                // R turns the page once it has been held through the pause's repeat delay: pressed, held an update,
                // then held unchanged through the delay, as the cartridge's pause reads it.
                var pause = new PauseData();
                session.Content.ReadData("pause/pause.json", pause.Deserialize);
                int delay = pause.HeldRepeatDelay;
                step(inputOf(Cartridge.RButton, Cartridge.RButton));
                for (int update = 0; update < delay + 2; update++)
                    step(inputOf(Cartridge.RButton, 0));
                for (int update = 0; update < PageTurnUpdates; update++)
                    step(GameInput.None);
            }
        }
        else if (Word(Cartridge.GameState) != Cartridge.InPlay)
        {
            throw new NotSupportedException($"The snapshot is of the game state {Word(Cartridge.GameState):X2}, which a start is not yet made for.");
        }

        // The room's other things as they stood, and its music: once the pause is up, so that nothing of them goes on
        // beneath its darkening, as the cartridge's paused room has stood still since.
        CarryMusic(session, playing.Room, Word);
        CarryTerrain(playing.Room, Word);
        CarryBarriers(playing.Room, Word);
        CarryScrolls(session, memory, Word);
        CarryEnemies(playing.Room, Word);

        // The enemies' passes as the snapshot counts them, once the pause's darkening has counted its own: what is timed
        // by them, as Mother Brain's drain of Samus's ammunition, goes on from the snapshot's count.
        session.EnemyPasses = Word(Cartridge.EnemyPasses);

        // The clock as the snapshot's, once nothing more is played on the way here: its count of updates, the
        // cartridge's word, and its short count, the cartridge's byte, which a door starts over. The cartridge counts
        // an update as it begins, so the snapshot's next update reads one more than the snapshot holds; the game's
        // clock reads its count through an update and moves on at its end. Both counts move on together, so the long
        // is brought to where the short then makes it up.
        int updates = (Word(Cartridge.UpdateCount) + 1) & 0xffff, shortUpdates = (memory[Cartridge.ShortUpdateCount] + 1) & 0xff;
        session.Clock.Restart();
        session.Clock.Pass((updates - shortUpdates) & 0xffff);
        session.Clock.RestartShort();
        session.Clock.Pass(shortUpdates);

        // Last, so that nothing of the way here has drawn from it.
        session.Random.Restart((uint)Word(Cartridge.Random));
        return [.. save.NotCarried, .. NotCarried];
    }

    /// <summary>
    /// Puts Samus in the state the snapshot has her in. The saved game the start loads has her appear, as a game taken
    /// up does; the snapshot has her in play. Standing at rest is the only pose carried so far.
    /// </summary>
    /// <exception cref="NotSupportedException">The snapshot has her in a pose not carried yet, or standing with some speed.</exception>
    private static void CarrySamus(Player samus, Func<int, int> word)
    {
        int pose = word(Cartridge.SamusPose);
        if (pose is not (Cartridge.StandingFacingRight or Cartridge.StandingFacingLeft))
            throw new NotSupportedException($"The snapshot has Samus in the pose {pose:X2}, which the start does not carry yet.");
        if (Cartridge.SamusSpeeds.FirstOrDefault(address => word(address) != 0) is var moving and > 0)
            throw new NotSupportedException($"The snapshot has Samus standing with a speed (${moving:X4} is {word(moving):X4}), which the start does not carry yet.");
        samus.ChangeState(new StandingState());
    }

    /// <summary>
    /// Brings the room's liquid to the snapshot's motion by playing the liquid's own motion on from the room's setting
    /// up, as play would: its first move begins it, and each later one turns its tide and moves it toward where it is
    /// heading, until its level, its tide and how far its tide has turned stand where the snapshot has them. Its moves
    /// here are told to no one, so the random number is not stirred by them; it is set from the snapshot afterwards. A
    /// liquid a boss has stilled (the snapshot moves it no more) is stilled once it stands there; its level's part of a
    /// pixel is then never read again, and only its whole pixels are matched.
    /// </summary>
    /// <exception cref="NotSupportedException">The liquid's own moves never come to the snapshot's.</exception>
    private static void CarryLiquid(Room room, Func<int, int> word)
    {
        if (room.Liquid is not { } liquid)
            return;
        bool stilled = !Enumerable.Range(0, Cartridge.ScreenEffectPlaces).Any(place =>
            word(Cartridge.ScreenEffectChannels + place * 2) != 0 && word(Cartridge.ScreenEffectRoutines + place * 2) == Cartridge.LiquidEffect);
        Pixels level = Pixels.FromParts(word(Cartridge.LiquidLevel), word(Cartridge.LiquidLevelPart));
        Pixels tide = Pixels.FromParts((short)word(Cartridge.TideOffset), word(Cartridge.TideOffsetPart));
        int phase = word(Cartridge.TidePhase);
        bool LevelStands() => stilled ? liquid.Level.Whole == level.Whole : liquid.Level == level;
        var passed = new HashSet<(Pixels, Pixels, int)>();
        liquid.Move();
        while (!LevelStands() || liquid.Tide != tide || liquid.TidePhase != phase)
        {
            if (!passed.Add((liquid.Level, liquid.Tide, liquid.TidePhase)))
                throw new NotSupportedException($"The room's liquid never comes from its setting up to the snapshot's level {level}, tide {tide} and tide turned {phase:X4}.");
            liquid.Move();
        }

        if (stilled)
            liquid.Still();
    }

    /// <summary>
    /// Has the music stand as the snapshot has it: nothing waiting, its set loaded and that set's piece playing. The
    /// saved game the start loads asked for its own, with her fanfare; the snapshot's was asked for long before.
    /// </summary>
    /// <exception cref="NotSupportedException">The snapshot's music waits on something, plays a piece of its set other than the theme that has no name yet, or is of a set not named yet.</exception>
    private static void CarryMusic(GameSession session, Room room, Func<int, int> word)
    {
        if (word(Cartridge.MusicQueueStart) != word(Cartridge.MusicQueueEnd))
            throw new NotSupportedException("The snapshot's music has something waiting in its queue, which the start does not carry yet.");
        int number = word(Cartridge.MusicSet), piece = word(Cartridge.MusicPiece);
        if (!Cartridge.MusicSets.TryGetValue(number, out string? set))
            throw new NotSupportedException($"The snapshot's set of music {number:X2} has no name in Cartridge.MusicSets yet.");
        string? playing = null;
        if (piece != Cartridge.ThemePiece && !Cartridge.MusicPieces.TryGetValue((number, piece), out playing))
            throw new NotSupportedException($"The snapshot plays the piece {piece} of its set {number:X2}, which has no name in Cartridge.MusicPieces yet.");
        Compatibility.CartridgeSounds.Of(session).TakeAsPlaying(set, playing, room);
    }

    /// <summary>
    /// Applies the patches of the room's terrain that the snapshot's blocks show applied, as a boss's fight changes its
    /// room: one each of whose cells is open where the snapshot's block is open air and closed where it is not, and
    /// which the room as it stands does not show already. A cell of a block of the room's own kinds is not compared.
    /// </summary>
    private static void CarryTerrain(Room room, Func<int, int> word)
    {
        Terrain terrain = room.Terrain;
        int width = word(Cartridge.RoomWidthInBlocks), size = terrain.TileSize;
        bool SnapshotOpen(int column, int row) => word(Cartridge.RoomBlocks + (row * width + column) * 2) >> 12 == Cartridge.OpenAir;
        foreach ((string name, TerrainPatch patch) in terrain.Patches)
        {
            if (terrain.IsPatchApplied(name))
                continue;
            bool matches = true, differs = false;
            for (int row = 0; row < patch.Tiles.Length; row++)
            {
                for (int column = 0; column < patch.Tiles[row].Length; column++)
                {
                    TileDefinition tile = patch.Tiles[row][column];
                    if (tile.Kind == TileKind.Block)
                        continue;
                    (int x, int y) = (patch.Column + column, patch.Row + row);
                    bool open = SnapshotOpen(x, y);
                    matches &= (tile.Kind == TileKind.Empty) == open;
                    differs |= !terrain.IsSolidIn(new PixelRect(x * size, y * size, size, size), Engine.Collision.SlopeTreatment.Wall) != open;
                }
            }

            if (matches && differs)
                terrain.ApplyPatch(name);
        }
    }

    /// <summary>
    /// Sets how each of the room's screens lets the view in, as the snapshot has it: a boss's fight, or the room's
    /// things, may have closed or opened some since it was set up.
    /// </summary>
    /// <exception cref="NotSupportedException">A screen's scroll is none the cartridge has.</exception>
    private static void CarryScrolls(GameSession session, byte[] memory, Func<int, int> word)
    {
        int across = word(Cartridge.RoomScreensAcross), down = word(Cartridge.RoomScreensDown);
        for (int row = 0; row < down; row++)
        {
            for (int column = 0; column < across; column++)
            {
                session.ScrollCells.Write(column, row, memory[Cartridge.RoomScrolls + row * across + column] switch
                {
                    0 => ScreenScroll.Closed,
                    1 => ScreenScroll.OpenAlignedToTop,
                    2 => ScreenScroll.Open,
                    var scroll => throw new NotSupportedException($"The snapshot's screen {column},{row} scrolls {scroll}, which is none of the cartridge's."),
                });
            }
        }
    }

    /// <summary>
    /// Opens the room's door caps and gates the snapshot has open. Each stands on the cartridge as one of the room's
    /// objects at the block of its top-left corner, and is gone from the objects once opened: one the snapshot has no
    /// object at stands open, as one opened before in that visit of the room does.
    /// </summary>
    private static void CarryBarriers(Room room, Func<int, int> word)
    {
        int width = word(Cartridge.RoomWidthInBlocks);
        var standing = new HashSet<int>();
        for (int place = 0; place < Cartridge.RoomObjectPlaces; place++)
        {
            if (word(Cartridge.RoomObjectKinds + place * 2) != 0)
                standing.Add(word(Cartridge.RoomObjectBlocks + place * 2) / 2);
        }

        // A barrier stands open where the cartridge has neither a room object at its block nor anything but open air
        // there: a coloured door is a room object, and a blue door's cap only the room's own blocks, solid until shot.
        foreach (Engine.World.Objects.Barrier barrier in room.Objects.OfType<Engine.World.Objects.Barrier>())
        {
            int block = (barrier.Position.Y.Whole / 16 * width) + (barrier.Position.X.Whole / 16);
            bool solid = word(Cartridge.RoomBlocks + block * 2) >> 12 != Cartridge.OpenAir;
            if (!barrier.IsOpen && !standing.Contains(block) && !solid)
                barrier.StandOpen();
        }
    }

    /// <summary>
    /// Sets the room's enemies as the snapshot has them. The cartridge's list holds the room's enemies in the order the
    /// room places them, each in the place of its own number; one destroyed leaves its place empty. The game's room
    /// holds the same enemies in the same order, among things of its own the cartridge plays otherwise: each is given
    /// its place, its health and what it was doing, and one whose place is empty is taken out of the room.
    /// </summary>
    /// <exception cref="NotSupportedException">The two lists do not agree, or an enemy's own state is one the start does not carry yet.</exception>
    private static void CarryEnemies(Room room, Func<int, int> word)
    {
        List<Enemy> listed = [.. room.Enemies.Where(CartridgeEnemies.IsListed)];
        int next = 0;
        // The places of the next listed enemy's parts still to pass before its own, once it has been reached.
        int? partsLeft = null;
        for (int place = 0; place < Cartridge.EnemyPlaces; place++)
        {
            int at = Cartridge.Enemies + place * Cartridge.EnemyStride;
            int kind = word(at + Cartridge.EnemyKind);

            // A part an enemy plays itself, as Mother Brain's head, holds a place of its own on the cartridge: it is
            // carried with the enemy it belongs to.
            if (kind != 0 && CartridgeEnemies.Kinds.TryGetValue(kind, out CartridgeEnemies.Kind? part) && part.GameType is null)
                continue;
            if (next >= listed.Count)
            {
                if (kind != 0)
                    throw new NotSupportedException($"The snapshot's enemy {place} (kind {kind:X4}) is not among the room's {listed.Count}.");
                continue;
            }

            Enemy enemy = listed[next];
            partsLeft ??= CartridgeEnemies.PartsBefore(enemy);
            if (partsLeft > 0)
            {
                // A part's place, carried with its enemy: empty only where the enemy is gone.
                partsLeft--;
                continue;
            }

            (partsLeft, next) = (null, next + 1);
            if (kind == 0)
            {
                room.Remove(enemy);
                continue;
            }

            if (!CartridgeEnemies.Kinds.TryGetValue(kind, out CartridgeEnemies.Kind? played) || played.GameType != enemy.GetType().Name)
                throw new NotSupportedException($"The snapshot's enemy {place} is of the kind {kind:X4}; the room's is the {enemy.GetType().Name} \"{enemy.Name}\".");
            enemy.Position = new PixelPosition(
                Pixels.FromParts(word(at + Cartridge.EnemyX), word(at + Cartridge.EnemyXPart)),
                Pixels.FromParts(word(at + Cartridge.EnemyY), word(at + Cartridge.EnemyYPart)));
            enemy.Health.Take(enemy.Health.Current - word(at + Cartridge.EnemyHealth));
            enemy.Updates = word(at + Cartridge.EnemyTurns);
            int[] words = [.. Enumerable.Range(0, 6).Select(index => word(at + Cartridge.EnemyWords + index * 2))];
            switch (enemy)
            {
                case Crawler crawler:
                    CarryCrawler(crawler, words);
                    break;
                case PipeBug bug:
                    CarryPipeBug(bug, words, word(at + Cartridge.EnemyX), word(at + Cartridge.EnemyY));
                    break;
                case Powamp powamp:
                    CarryPowamp(powamp, words);
                    break;
                case MotherBrain mother:
                    CarryMotherBrain(room, mother, word, at);
                    break;
                case Zebetite when kind == ZebetiteKind && word(at + Cartridge.EnemyWords) == ZebetiteActive:
                    // Standing and active, it keeps no state of its own beside its place and health. A pair's lower
                    // stub, which the cartridge makes on the upper's first turn, is not carried yet.
                    break;
                default:
                    throw new NotSupportedException($"What the snapshot's {enemy.GetType().Name} \"{enemy.Name}\" was doing is not carried yet.");
            }
        }
    }

    /// <summary>
    /// A crawler's own words: its speed across (A) and down (B), in 256ths of a pixel, and the routine it runs (F),
    /// which crawls it across a floor or ceiling or up and down a wall. Crawling, its speed down presses it into a
    /// ceiling or a floor, and its speed across into a wall; it is settled on its surface.
    /// </summary>
    /// <exception cref="NotSupportedException">It was settling, falling, or doing something else not carried yet.</exception>
    private static void CarryCrawler(Crawler crawler, int[] words)
    {
        // One the cartridge has never run still has the routine its setting up gave it, which does nothing until its
        // first instruction names its crawl: it is as the room placed it, not settled, as the game's is.
        if (words[5] == CrawlerNotRunYet)
            return;
        bool leftward = (short)words[0] < 0, upward = (short)words[1] < 0;
        SurfaceCrawl.Clings side = words[5] switch
        {
            CrawlingAcross => upward ? SurfaceCrawl.Clings.Above : SurfaceCrawl.Clings.Below,
            CrawlingUpAndDown => leftward ? SurfaceCrawl.Clings.Left : SurfaceCrawl.Clings.Right,
            _ => throw new NotSupportedException($"The snapshot's crawler \"{crawler.Name}\" runs {words[5]:X4}, which the start does not carry yet."),
        };
        crawler.CrawlFrom(side, leftward, upward, settled: true);
    }

    /// <summary>
    /// A Powamp's body's own words: its speed up or down, whole pixels then the part of a pixel (A and B); the step of
    /// its wobble and the updates left of it (C and D); and the routine it runs (F). Only one sinking back to rest, its
    /// balloon emptied, is carried so far.
    /// </summary>
    /// <exception cref="NotSupportedException">It was doing something else.</exception>
    private static void CarryPowamp(Powamp powamp, int[] words)
    {
        if (words[5] != PowampSinking)
            throw new NotSupportedException($"The snapshot's Powamp \"{powamp.Name}\" runs {words[5]:X4}, which the start does not carry yet.");
        powamp.SinkFrom(Pixels.FromParts(words[0], words[1]), wiggleStep: words[2], wiggleWait: words[3]);
    }

    /// <summary>The routine of a Powamp's body that sinks it back to rest.</summary>
    private const int PowampSinking = 0xc51d;

    /// <summary>The routine a crawler's setting up gives it, which does nothing, before it has ever been run.</summary>
    private const int CrawlerNotRunYet = 0xe6c1;

    /// <summary>The routines of a crawler that crawls it along a floor or a ceiling, and up or down a wall.</summary>
    private const int CrawlingAcross = 0xe7f2, CrawlingUpAndDown = 0xe6c8;

    /// <summary>
    /// A pipe bug's own words: the way it will fly, by the sign of A; the place of its pipe, B and C; and the routine
    /// it runs (F). Only one waiting in its pipe is carried so far.
    /// </summary>
    /// <exception cref="NotSupportedException">It was out of its pipe, or its pipe is not where the room has it.</exception>
    private static void CarryPipeBug(PipeBug bug, int[] words, int x, int y)
    {
        if (words[1] != x || words[2] != y)
            throw new NotSupportedException($"The snapshot's pipe bug \"{bug.Name}\" is at {x},{y} away from its pipe at {words[1]},{words[2]}.");
        bug.Now = words[5] switch
        {
            WaitingToBeSeen => PipeBug.Doing.WaitingToBeSeen,
            WaitingForSamus => PipeBug.Doing.WaitingForSamus,
            _ => throw new NotSupportedException($"The snapshot's pipe bug \"{bug.Name}\" runs {words[5]:X4}, which the start does not carry yet."),
        };
        bug.Facing = (short)words[0] < 0 ? Facing.Left : Facing.Right;
    }

    /// <summary>
    /// Mother Brain as the snapshot has her. Her body's place and her brain's health are those of her body's place in
    /// the list; her head's place is that of the place after it, her head's own. Her body's routine names the stage of
    /// her fight and its phase: only her late fight, waiting for her rainbow beam's charge, is carried so far.
    /// </summary>
    /// <exception cref="NotSupportedException">She is at a stage, or in a form, pose or routine of her brain's, not carried yet.</exception>
    private static void CarryMotherBrain(Room room, MotherBrain mother, Func<int, int> word, int at)
    {
        // What her fight has done to her room's other things on the way: her tank's glass is gone once she is out of
        // it, and her turrets, the enemies' shots on the cartridge, are gone and the Rinkas' sources stopped once she
        // has had them deleted.
        if (word(Cartridge.MotherBrainForm) != 0)
        {
            foreach (MotherBrainGlass glass in room.Enemies.OfType<MotherBrainGlass>().ToList())
                room.Remove(glass);
        }

        if (word(Cartridge.MotherBrainTurretsDeleted) != 0)
        {
            foreach (MotherBrainTurret turret in room.Enemies.OfType<MotherBrainTurret>().ToList())
                turret.GoOut(withSmoke: false);

            // Their Rinkas are gone with them, not ended: one ended would die on its next turn, with its drop.
            foreach (Rinka rinka in room.Enemies.OfType<Rinka>().ToList())
                room.Remove(rinka);
            foreach (RinkaSpawner source in room.GetChildren().OfType<RinkaSpawner>())
                source.Triggered("stop");
        }

        int head = at + Cartridge.EnemyStride;
        mother.HeadPosition = new PixelPosition(
            Pixels.FromParts(word(head + Cartridge.EnemyX), word(head + Cartridge.EnemyXPart)),
            Pixels.FromParts(word(head + Cartridge.EnemyY), word(head + Cartridge.EnemyYPart)));
        mother.HeadHealth = word(at + Cartridge.EnemyHealth);
        mother.CurrentForm = word(Cartridge.MotherBrainForm) switch
        {
            0 => MotherBrain.Form.Glass,
            1 => MotherBrain.Form.FakeDeath,
            2 => MotherBrain.Form.SecondPhase,
            3 => MotherBrain.Form.Drained,
            4 => MotherBrain.Form.ThirdPhase,
            var form => throw new NotSupportedException($"The snapshot has Mother Brain in the form {form}, which is none of hers."),
        };
        (mother.CurrentStage, mother.LateStage, mother.RainbowStage) = word(Cartridge.MotherBrainBodyRoutine) switch
        {
            0xb93f => (MotherBrain.Stage.LateFight, MotherBrain.Late.RainbowBeam, MotherBrain.Rainbow.WaitForCharge),
            var routine => throw new NotSupportedException($"The snapshot has Mother Brain's body running {routine:X4}, which the start does not carry yet."),
        };
        // Her phase's count is the updates it has left; the cartridge's word is one fewer.
        mother.PhaseTimer = (short)word(Cartridge.MotherBrainBodyCount) + 1;
        mother.CurrentPose = word(Cartridge.MotherBrainPose) switch
        {
            0 => MotherBrain.Pose.Standing,
            1 => MotherBrain.Pose.Walking,
            2 => MotherBrain.Pose.Crouching,
            3 => MotherBrain.Pose.Crouched,
            4 => MotherBrain.Pose.DeathBeam,
            6 => MotherBrain.Pose.Leaning,
            var pose => throw new NotSupportedException($"The snapshot has Mother Brain in the pose {pose}, which is none of hers."),
        };
        int touching = word(Cartridge.MotherBrainTouching);
        (mother.BodyTouches, mother.BrainTouches, mother.NeckTouches) = ((touching & 1) != 0, (touching & 2) != 0, (touching & 4) != 0);
        mother.BrainOnNeck = word(Cartridge.MotherBrainBrainRoutine) switch
        {
            0x87a2 => true,
            var routine => throw new NotSupportedException($"The snapshot has Mother Brain's brain running {routine:X4}, which the start does not carry yet."),
        };
        (mother.LowerNeck, mother.UpperNeck) = (word(Cartridge.MotherBrainLowerNeck), word(Cartridge.MotherBrainUpperNeck));
        mother.NeckTurn = word(Cartridge.MotherBrainNeckTurn);
        mother.NeckMoves = word(Cartridge.MotherBrainNeckMoves) != 0;
        (mother.LowerNeckMove, mother.UpperNeckMove) = (NeckMoveOf(word(Cartridge.MotherBrainLowerNeckMove)), NeckMoveOf(word(Cartridge.MotherBrainUpperNeckMove)));
        mother.Drools = word(Cartridge.MotherBrainDrools) != 0;
        mother.Breathes = word(Cartridge.MotherBrainBreathes) != 0;
        mother.WalkCredit = word(Cartridge.MotherBrainWalk);
        mother.BrainShake = word(Cartridge.MotherBrainBrainShake);

        static MotherBrain.NeckMove NeckMoveOf(int index) => index switch
        {
            0 => MotherBrain.NeckMove.None,
            2 => MotherBrain.NeckMove.BobDown,
            4 => MotherBrain.NeckMove.BobUp,
            6 => MotherBrain.NeckMove.Lower,
            8 => MotherBrain.NeckMove.Raise,
            _ => throw new NotSupportedException($"{index} is none of Mother Brain's neck's movements."),
        };
    }

    /// <summary>The Zebetite's kind, and the routine it runs once active.</summary>
    private const int ZebetiteKind = 0xe27f, ZebetiteActive = 0xfc67;

    /// <summary>The routines of a pipe bug that wait for its pipe to be seen, and then for Samus.</summary>
    private const int WaitingToBeSeen = 0x8880, WaitingForSamus = 0x8890;
}
