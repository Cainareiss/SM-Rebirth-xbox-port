using System.Text;
using SuperMetroid.AssetExtraction.SheetFamilies;
using SuperMetroid.AssetExtraction.Rooms;
using SuperMetroid.Core.Compatibility;
using SuperMetroid.Core.Assets;
using SuperMetroid.Core.Fx;
using SuperMetroid.Core.Samus.Abilities;
using SuperMetroid.Core.Progression;
using SuperMetroid.Core.Rooms;
using SuperMetroid.Core.Rooms.Doors;
using SuperMetroid.Core.Animation;
using SuperMetroid.Core.Rooms.LevelData;
using SuperMetroid.Core.Rooms.RoomObjects;
using SuperMetroid.Core.Spatial;
using SuperMetroid.Core.World.RoomStates;

namespace SuperMetroid.AssetExtraction.Engine;

/// <summary>
/// Writes the Godot game's room layouts. A layout is a grid of letters, one a tile, with what each letter stands
/// for: nothing, something solid, a slope with its height at each pixel across, or a block that reacts. Each of the
/// old game's levels is written once for each area that uses it and each set of graphics it is drawn with, since a
/// block's reaction depends on the area and its picture on the graphics.
/// </summary>
/// <remarks>
/// The layouts are built first and written last, so that whatever writes a thing that changes its room's blocks
/// during play can give the room's layouts the patch that is that change.
/// </remarks>
internal sealed partial class EngineLayouts
{
    /// <summary>The width and height of a block, in pixels.</summary>
    internal const int Block = 16;

    /// <summary>The first letter given to a tile; letters go on from here, one for each different tile of a layout.</summary>
    private const char FirstLetter = 'À';

    private readonly EngineAssetTree _tree;
    private readonly EngineSheets _sheets;
    private readonly RoomLevelStreams _levels;
    private readonly HashSet<string> _blockTypes = new(StringComparer.Ordinal);
    private readonly SortedSet<string> _graphicsSets = new(StringComparer.Ordinal);
    private readonly Dictionary<string, Layout> _layouts = new(StringComparer.Ordinal);

    /// <summary>A layout as it is being built.</summary>
    private sealed partial class Layout(string tileset, RoomLevel level, string placed)
    {
        internal string Tileset { get; } = tileset;
        internal RoomLevel Level { get; } = level;

        /// <summary>What the room's own things put into it, as text: every use of the layout must put the same.</summary>
        internal string Placed { get; } = placed;
        internal Dictionary<string, TileData> Legend { get; } = new(StringComparer.Ordinal);
        internal Dictionary<string, char> Letters { get; } = new(StringComparer.Ordinal);
        internal List<string> Rows { get; } = [];
        internal Dictionary<string, TerrainPatchData> Patches { get; } = new(StringComparer.Ordinal);

        /// <summary>What a Wave shot's scan finds halfway through a block of the layout's top rows, where it reacts (<see cref="HalfwayReads"/>).</summary>
        internal List<HalfwayReadData> Halfway { get; } = [];

        /// <summary>
        /// Each blue door's cap the level holds, by the block that answers a shot and the side it faces, which the
        /// layout leaves as the open doorway (<see cref="BlueCapsFile"/>).
        /// </summary>
        internal List<BlueCapData> BlueCaps { get; } = [];

        /// <summary>A copy of it as it is, for a part of its room played as a room of its own (<see cref="Part"/>).</summary>
        internal Layout Copy()
        {
            var copy = new Layout(Tileset, Level, Placed);
            foreach ((string key, TileData tile) in Legend)
            {
                // A tile is copied by writing it and reading it back, so that marking the copy changes nothing of this.
                var copied = new TileData();
                copied.Deserialize(tile.Serialize());
                copy.Legend[key] = copied;
            }

            foreach ((string key, char letter) in Letters)
                copy.Letters[key] = letter;
            copy.Rows.AddRange(Rows);
            foreach ((string key, TerrainPatchData patch) in Patches)
                copy.Patches[key] = new TerrainPatchData { Column = patch.Column, Row = patch.Row, Rows = [.. patch.Rows] };
            foreach (HalfwayReadData read in Halfway)
                copy.Halfway.Add(new HalfwayReadData { Column = read.Column, Row = read.Row, Block = read.Block });
            foreach (BlueCapData cap in BlueCaps)
                copy.BlueCaps.Add(new BlueCapData { X = cap.X, Y = cap.Y, Way = cap.Way });
            foreach (List<int> drip in Drips)
                copy.Drips.Add([.. drip]);
            foreach (DripBlockData block in DripBlocks)
                copy.DripBlocks.Add(new DripBlockData { X = block.X, Y = block.Y, Picture = block.Picture });
            return copy;
        }
    }

    /// <summary>
    /// The data file the room generator reads every layout's blue door caps from, so that it places a cap at each: the
    /// layout leaves every cap's blocks as the open doorway, and a cap the cartridge draws in a level's blocks is shut
    /// whether or not anything comes in through its door. West Ocean's catwalk shows two such doors, whose ways lead
    /// out of the room and never in, and they stood open (#4507).
    /// </summary>
    private const string BlueCapsFile = "rooms/blue_caps.json";

    /// <summary>
    /// Where every retail room's door blocks lead, which the room generator (tools/godot-rooms/generate_rooms.py) reads
    /// to place each room's exits; the game reads none of it.
    /// </summary>
    private const string DoorBlocksFile = "rooms/door_blocks.json";

    /// <summary>
    /// The terrain a Wave shot's scan past the room's ceiling finds where it lands halfway through a block: the end of
    /// that block's stored word and the start of the next one's, decoded once from the level-word codec (#4123).
    /// </summary>
    private static readonly Lazy<StraddledTerrain<RoomTerrainBlock>> Straddled = new(() => StraddledTerrainDecoder.Decode());

    /// <summary>The rows above the ceiling a Wave shot's scan can start from, and its longest reach in steps.</summary>
    private const int HalfwayRows = 15;

    /// <summary>Every set of graphics a layout written so far is drawn with, by the old game's name for it.</summary>
    internal IReadOnlyList<string> GraphicsSets => [.. _graphicsSets];

    /// <summary>The room objects' pictured frames.</summary>
    private readonly RoomObjectFramePictures _roomObjectFrames;

    /// <summary>What the X-ray scope shows each kind of block as.</summary>
    private readonly SuperMetroid.Core.Samus.Abilities.Artwork.XrayRevealBlocks _xray;

    /// <summary>The layouts of the levels <paramref name="levels"/>, with the room objects' frames and the X-ray scope's reveals.</summary>
    internal EngineLayouts(EngineAssetTree tree, EngineSheets sheets, RoomLevelStreams levels, RoomObjectFramePictures roomObjectFrames,
        SuperMetroid.Core.Samus.Abilities.Artwork.XrayRevealBlocks xray)
    {
        _tree = tree;
        _sheets = sheets;
        _levels = levels;
        _roomObjectFrames = roomObjectFrames;
        _xray = xray;
    }

    /// <summary>The name of the game's rule under which a heavy spike of an area without power hurts, which a physics profile may switch on (#4859).</summary>
    private const string HeavySpikesRule = "heavy_spikes_hurt_unpowered";

    /// <summary>What a heavy spike does in the layout being written; null where the layout is shown both with its area's power and without.</summary>
    private int? _heavySpikesHurt = SpikeHazardDefinitions.HeavySpikeDamage;

    /// <summary>
    /// What a solid heavy spike does in one state of a room. The cartridge's heavy spikes do nothing in an area whose
    /// machinery has no power until its boss is beaten, which is the room's state until the one chosen once that boss
    /// is dead. A room of such an area with no state of its own for the boss's death is shown both ways by the one
    /// layout, which cannot say either: null.
    /// </summary>
    private static int? HeavySpikeDamageIn(RoomDefinition room, RoomStateSettings state)
    {
        if (!AreaIds.Of(room.Area).PoweredFromBossDefeat)
            return SpikeHazardDefinitions.HeavySpikeDamage;
        RoomStateChoice choice = RoomStateSelectionDefinitions.Choices[room];
        RoomStateCondition powered = RoomStateCondition.BossDead(DefeatedBosses.AreaBoss);
        if (!choice.Branches.Any(branch => branch.Condition == powered))
            return null;
        return choice.Branches.Any(branch => branch.Condition == powered && ReferenceEquals(branch.State, state)) ? SpikeHazardDefinitions.HeavySpikeDamage : 0;
    }

    /// <summary>Every state of every room, with its room.</summary>
    internal static IEnumerable<(RoomDefinition Room, RoomStateSettings State)> States()
    {
        foreach ((RoomDefinition room, RoomStateChoice choice) in RoomStateSelectionDefinitions.Choices)
        {
            foreach (RoomStateSettings state in choice.Branches.Select(branch => branch.State).Append(choice.Default))
                yield return (room, state);
        }
    }

    /// <summary>
    /// The pictures of a state of a room's blocks laid together as the room shows them, its backdrop and what stands
    /// in it left out, see-through where a block shows nothing; and, block by block, whether a block is solid and shows
    /// nothing.
    /// </summary>
    internal (RgbaPixel[] Pixels, int Width, int Height, bool[] SolidShowingNothing) RoomPixels(RoomStateSettings state)
    {
        RoomLevel level = _levels.Get(state.Level);
        string tileset = state.GraphicsSet.ToString();
        int width = level.Size.X * Block, height = level.Size.Y * Block;
        var pixels = new RgbaPixel[width * height];
        var bare = new bool[level.Size.X * level.Size.Y];
        for (int y = 0; y < level.Size.Y; y++)
        {
            for (int x = 0; x < level.Size.X; x++)
            {
                int cell = y * level.Size.X + x;
                RoomTerrainBlock terrain = level.Foreground[cell];
                RoomBlockAppearance shown = terrain.Appearance;
                RgbaPixel[]? tile = shown.Shows == RoomBlockShown.Block
                    ? EngineRoomObjects.BlockPixels(_sheets, tileset, shown.Block, shown.Mirroring.HasFlag(BlockMirroring.Horizontal), shown.Mirroring.HasFlag(BlockMirroring.Vertical))
                    : null;
                if (tile is null)
                {
                    bare[cell] = terrain.Collision.IsSolidKind();
                    continue;
                }

                for (int row = 0; row < Block; row++)
                    tile.AsSpan(row * Block, Block).CopyTo(pixels.AsSpan((y * Block + row) * width + x * Block, Block));
            }
        }

        return (pixels, width, height, bare);
    }

    /// <summary>
    /// The region of each pixel of a state of a room's blocks laid together as <see cref="RoomPixels"/> lays them, as
    /// the set's blocks' maps of regions number them: none (0) where a block shows nothing, and for a set whose sheet
    /// tells no regions apart, as a picture without a map of regions is read.
    /// </summary>
    internal int[] RoomRegions(RoomStateSettings state)
    {
        RoomLevel level = _levels.Get(state.Level);
        string tileset = state.GraphicsSet.ToString();
        int width = level.Size.X * Block;
        var regions = new int[width * level.Size.Y * Block];
        for (int y = 0; y < level.Size.Y; y++)
        {
            for (int x = 0; x < level.Size.X; x++)
            {
                RoomBlockAppearance shown = level.Foreground[y * level.Size.X + x].Appearance;
                if (shown.Shows != RoomBlockShown.Block
                    || EngineRoomObjects.NamedBlockRegions(_sheets, tileset, EngineRoomObjects.BlockFrame(shown.Block),
                        shown.Mirroring.HasFlag(BlockMirroring.Horizontal), shown.Mirroring.HasFlag(BlockMirroring.Vertical)) is not { } tile)
                    continue;
                for (int row = 0; row < Block; row++)
                    tile.AsSpan(row * Block, Block).CopyTo(regions.AsSpan((y * Block + row) * width + x * Block, Block));
            }
        }

        return regions;
    }

    /// <summary>
    /// Which pixels of a state of a room's blocks, laid together as <see cref="RoomPixels"/> lays them, lie in a part
    /// of a block drawn in front of the room's things: the pieces the game draws again in front (a tile's front part).
    /// </summary>
    internal bool[] RoomFront(RoomStateSettings state)
    {
        RoomLevel level = _levels.Get(state.Level);
        string tileset = state.GraphicsSet.ToString();
        int width = level.Size.X * Block;
        var front = new bool[width * level.Size.Y * Block];
        for (int y = 0; y < level.Size.Y; y++)
        {
            for (int x = 0; x < level.Size.X; x++)
            {
                RoomBlockAppearance shown = level.Foreground[y * level.Size.X + x].Appearance;
                if (shown.Shows != RoomBlockShown.Block
                    || EngineRoomObjects.NamedBlockFrontPixels(_sheets, tileset, EngineRoomObjects.BlockFrame(shown.Block),
                        shown.Mirroring.HasFlag(BlockMirroring.Horizontal), shown.Mirroring.HasFlag(BlockMirroring.Vertical)) is not { } tile)
                    continue;
                for (int row = 0; row < Block; row++)
                {
                    for (int column = 0; column < Block; column++)
                        front[(y * Block + row) * width + x * Block + column] = tile[row * Block + column].A != 0;
                }
            }
        }

        return front;
    }

    /// <summary>Builds the layout of every state of every room.</summary>
    internal void BuildAll()
    {
        (RoomDefinition Room, RoomStateSettings State)[] states = [.. States()];

        // What a level draws behind itself is the same whichever of its states asks, and no layout reads it: each is
        // written once, for the first state that draws it, all of them at once on every core.
        var backgrounds = new List<RoomStateSettings>();
        var drawn = new HashSet<string>(StringComparer.Ordinal);
        foreach ((_, RoomStateSettings state) in states)
        {
            if (state.Background is null && drawn.Add(LevelBackgroundPath(state, EngineSheets.FileName(state.GraphicsSet.ToString()))))
                backgrounds.Add(state);
        }

        ExtractionWork.For(0, backgrounds.Count, index => WriteLevelBackground(backgrounds[index]));
        foreach ((RoomDefinition room, RoomStateSettings state) in states)
            Build(room, state);
    }

    /// <summary>Writes every layout built, with the patches it has been given.</summary>
    internal void WriteAll()
    {
        foreach ((string path, Layout layout) in _layouts)
        {
            var data = new TerrainLayoutData
            {
                TileSize = Block,
                // What stands in the room and looks as its graphics do is drawn with this set.
                Graphics = EngineRoomObjects.GraphicsName(layout.Tileset),
                Tiles = layout.Legend,
                Rows = [.. layout.Rows],
            };
            // Where nothing of the room is drawn the cartridge shows the first colour of the set's palette.
            if (_sheets.BackdropOf(AssetFamilyNames.RoomBlockSheetDirectoryName, layout.Tileset) is { } backdrop)
                data.Backdrop = backdrop;
            if (layout.Patches.Count > 0)
                data.Patches = layout.Patches;
            if (layout.Halfway.Count > 0)
                data.Halfway = layout.Halfway;
            _tree.WriteData(path, data.Serialize());
            if (layout.Drips.Count > 0)
                _tree.WriteData(DripsPath(path), new DripsData { Drips = layout.Drips, Blocks = layout.DripBlocks }.Serialize());
        }

        var caps = new BlueCapsData();
        foreach ((string path, Layout layout) in _layouts.OrderBy(built => built.Key, StringComparer.Ordinal))
            caps.Layouts[path] = layout.BlueCaps;
        _tree.WriteData(BlueCapsFile, caps.Serialize());
        WriteDoorBlocks();
    }

    /// <summary>
    /// Writes where every retail room's door blocks lead in each level its states use (<see cref="DoorBlocksFile"/>): by
    /// the room's, the level's and each exit's name, the blocks leading through the exit in rows from the top, each row
    /// from the left.
    /// </summary>
    private void WriteDoorBlocks()
    {
        var rooms = new DoorBlocksData();
        foreach (IGrouping<RoomDefinition, RoomLevelUse> room in RoomDoorBlockExtractor.RetailUses
                     .GroupBy(use => use.Room).OrderBy(uses => uses.Key.Name, StringComparer.Ordinal))
        {
            var levels = new Dictionary<string, Dictionary<string, List<Point>>>(StringComparer.Ordinal);
            foreach (RoomLevelUse use in room.OrderBy(use => use.Level.Name, StringComparer.Ordinal))
            {
                var exits = new Dictionary<string, List<Point>>(StringComparer.Ordinal);
                foreach (IGrouping<string, RoomDoorBlock> exit in _levels.DoorBlocks(use.Room, use.Level)
                             .OrderBy(block => block.Block.Y).ThenBy(block => block.Block.X)
                             .GroupBy(block => RoomDoorBlockExtractor.NameOf(block.Exit))
                             .OrderBy(blocks => blocks.Key, StringComparer.Ordinal))
                    exits[exit.Key] = [.. exit.Select(block => new Point { X = (int)block.Block.X, Y = (int)block.Block.Y })];
                levels[use.Level.Name] = exits;
            }
            rooms.Rooms[room.Key.Name] = levels;
        }
        _tree.WriteData(DoorBlocksFile, rooms.Serialize());
    }

    /// <summary>The letter of a tile in a layout, given the first time the layout has that tile.</summary>
    private static char Letter(Layout layout, TileData tile, string path)
    {
        string key = tile.Serialize();
        if (!layout.Letters.TryGetValue(key, out char letter))
        {
            letter = (char)(FirstLetter + layout.Letters.Count);
            if (char.IsSurrogate(letter))
                throw new InvalidDataException($"The layout {path} has more different tiles than there are letters for.");
            layout.Letters[key] = letter;
            layout.Legend[letter.ToString()] = tile;
        }

        return letter;
    }

    /// <summary>One block of a patch: where it lies from the patch's origin, and what the block there becomes.</summary>
    /// <param name="Across">How many blocks right of the origin.</param>
    /// <param name="Down">How many blocks below it.</param>
    /// <param name="Collision">What kind of block it becomes.</param>
    /// <param name="Block">The block of the room's graphics it shows; none for one that shows nothing.</param>
    /// <param name="Mirroring">How that block is mirrored.</param>
    /// <param name="Behavior">
    /// What the block does from then on, where the change writes that with its kind; none for a change that gives
    /// the block its kind and leaves what the level says it does.
    /// </param>
    /// <param name="KeepsPicture">
    /// Whether the block keeps the picture the level gives it, and takes only its kind and what it does: a change that
    /// writes a block's collision and behaviour and nothing it shows, as a cannon of Draygon's chamber does. Its
    /// <paramref name="Block"/> is then none.
    /// </param>
    internal readonly partial record struct PatchCell(
        int Across, int Down, RoomCollisionType Collision, int? Block, BlockMirroring Mirroring, RoomBlockBehavior? Behavior = null, bool KeepsPicture = false);

    /// <summary>
    /// Gives the layout of one state of a room a named patch: the blocks a change to the room leaves, over the
    /// rectangle they span. A block of that rectangle the change does not touch stays as the layout has it. The same
    /// patch given again to a layout several states share is the one patch.
    /// </summary>
    /// <exception cref="InvalidDataException">The patch has no blocks, lies outside the level, or is given twice with different blocks.</exception>
    /// <param name="alsoMoving">
    /// An animation of blocks that is going where the patch is applied though the state's own effect does not set it
    /// going: something else of the room starts it, as a door's setup starts a belt.
    /// </param>
    internal void Patch(
        RoomDefinition room, RoomStateSettings state, string name, Position16<RoomBlocks> origin, IEnumerable<PatchCell> cells, BlockAnimation? alsoMoving = null)
    {
        string path = PathOf(room, state);
        Layout layout = _layouts.TryGetValue(path, out Layout? built)
            ? built
            : throw new InvalidDataException($"The layout {path} has not been built, and is given the patch {name}.");
        _moving = alsoMoving is { } more ? [.. MovedIn(state), more] : MovedIn(state);
        _heavySpikesHurt = HeavySpikeDamageIn(room, state);
        // Later blocks of a change lie over earlier ones.
        var last = new Dictionary<(int Across, int Down), PatchCell>();
        foreach (PatchCell cell in cells)
            last[(cell.Across, cell.Down)] = cell;
        if (last.Count == 0)
            throw new InvalidDataException($"The patch {name} of the layout {path} has no blocks.");
        int left = origin.X + last.Keys.Min(at => at.Across), top = origin.Y + last.Keys.Min(at => at.Down);
        int right = origin.X + last.Keys.Max(at => at.Across), bottom = origin.Y + last.Keys.Max(at => at.Down);
        if (left < 0 || top < 0 || right >= layout.Level.Size.X || bottom >= layout.Level.Size.Y)
            throw new InvalidDataException($"The patch {name} of the layout {path} does not lie inside its level.");
        var rows = new List<string>();
        var row = new StringBuilder(right - left + 1);
        for (int y = top; y <= bottom; y++)
        {
            row.Clear();
            for (int x = left; x <= right; x++)
            {
                if (!last.TryGetValue((x - origin.X, y - origin.Y), out PatchCell cell))
                {
                    row.Append(layout.Rows[y][x]);
                    continue;
                }

                if (cell.KeepsPicture && cell.Block is not null)
                    throw new InvalidDataException($"A block of the patch {name} of the layout {path} keeps its picture and is given one.");
                RoomBlockAppearance appearance = cell.KeepsPicture ? layout.Level.Foreground[y * layout.Level.Size.X + x].Appearance
                    : cell.Block is int block ? RoomBlockAppearance.Of(block).WithMirroring(cell.Mirroring) : RoomBlockAppearance.Nothing;
                // As in the old game, a change gives a block its kind and its picture and leaves what the level says
                // the block there does, its slope, its reaction, unless it writes that too.
                RoomBlockBehavior behavior = cell.Behavior ?? layout.Level.Behaviors[y * layout.Level.Size.X + x].In(room.Area);
                row.Append(Letter(layout, Tile(new RoomTerrainBlock(appearance, cell.Collision), behavior, underElevator: false, layout.Tileset), path));
            }

            rows.Add(row.ToString());
        }

        var patch = new TerrainPatchData { Column = left, Row = top, Rows = rows };
        if (layout.Patches.TryGetValue(name, out TerrainPatchData? given))
        {
            if (given.Serialize() != patch.Serialize())
                throw new InvalidDataException($"The layout {path} is given the patch {name} twice, with different blocks.");
            return;
        }

        layout.Patches[name] = patch;
    }

    /// <summary>
    /// How many updates the block an item is hidden in stays gone once shot: the old game's block crumbling away, the
    /// item showing, and the block coming back over it.
    /// </summary>
    private static int HiddenItemBlockUpdates()
    {
        int Updates(Animation<CollectibleSequence> animation)
        {
            (List<IAnimationBeat<CollectibleImage, CollectiblePhase>> lead, List<IAnimationBeat<CollectibleImage, CollectiblePhase>>? cycle) =
                EngineTimelines.Played(CollectibleSequenceAnimations.Segments, animation);
            if (cycle is not null)
                throw new InvalidDataException("An item's reveal goes round and round, so it has no length.");
            return lead.OfType<AnimationBeat<CollectibleImage, CollectiblePhase>.Frame>().Sum(frame => frame.Duration);
        }

        return Updates(CollectibleSequenceAnimations.ShotBlockReveal) + Updates(CollectibleSequenceAnimations.Revealed);
    }

    /// <summary>
    /// Each block of an elevator's platform drawn in <paramref name="tileset"/>, with the pictures it shows by turns, one
    /// for each frame of the platform's loop, each shown for as long as the others.
    /// </summary>
    /// <exception cref="InvalidDataException">The loop's frames show for different lengths or are not the platform's own, or a block is not solid or draws nothing.</exception>
    internal IReadOnlyList<(RoomBlockShapeCell Part, IReadOnlyList<string> Pictures)> PlatformPictures(string tileset)
    {
        const string directory = AssetFamilyNames.RoomObjectElevatorPlatformVisualDirectoryName;
        IReadOnlyList<ElevatorPlatformFrame> cycle = ElevatorPlatformObjectDefinitions.Cycle;
        if (cycle.Any(frame => frame.Updates != cycle[0].Updates))
            throw new InvalidDataException("An elevator platform's pictures do not all show for as long as one another.");
        var draws = cycle.Select(frame => frame.Draw is RoomObjectFrameDraw<ElevatorPlatformDraw> drawn
            ? drawn.Frame
            : throw new InvalidDataException("An elevator platform shows something that is not a frame of its own.")).ToList();
        var parts = new List<(RoomBlockShapeCell, IReadOnlyList<string>)>();
        foreach (RoomBlockShapeCell part in ElevatorPlatformDraws.Family.Shape(draws[0]).Cells)
        {
            if (part.Collision != RoomCollisionType.SolidBlock)
                throw new InvalidDataException($"An elevator platform has a block that is {part.Collision}, not solid.");
            var pictures = new List<string>();
            foreach (ElevatorPlatformDraw draw in draws)
            {
                (int block, BlockMirroring mirroring) = FrameBlock(directory, EngineSheets.FileName(draw.ToString()).Replace('_', '-'), part.Cell.X, part.Cell.Y)
                    ?? throw new InvalidDataException($"The elevator platform's frame {draw} draws nothing at one of its blocks.");
                pictures.Add(Picture(tileset, block, mirroring)
                    ?? throw new InvalidDataException($"The graphics {tileset} draw nothing for a block of an elevator platform."));
            }

            parts.Add((part, pictures));
        }

        return parts;
    }

    /// <summary>
    /// The tiles the things placed in one state of a room put over its level's own, by the cell each lies on: the
    /// block an item is hidden in, the blank air where an item lies in the open or in an orb, and an elevator's
    /// platform.
    /// </summary>
    private Dictionary<int, TileData> PlacedTiles(RoomDefinition room, RoomStateSettings state, RoomLevel level, string tileset, string path)
    {
        var tiles = new Dictionary<int, TileData>();
        foreach (RoomObjectPlacement placement in state.ObjectPopulation.Placements.ToArray())
        {
            int cell = placement.Block.Y * level.Size.X + placement.Block.X;
            switch (placement.Setup)
            {
                case CollectibleSetup { Item.Presentation: CollectiblePresentation.ShotBlock }:
                {
                    // The block looks as the level has it there, and any weapon breaks it for as long as the old
                    // game shows the item.
                    // It crumbles away and comes back over the item with the old game's own pictures.
                    var crumbling = new List<int>();
                    var block = new ReactingBlock("hidden_item", new BlockTypeData
                    {
                        Solid = true,
                        BrokenBy = AnyWeapon(),
                        RegrowsAfter = HiddenItemBlockUpdates(),
                        BreakSound = EngineNames.Sound(
                            SuperMetroid.Core.Audio.EnemySound.BlockCrumble, SuperMetroid.Core.Compatibility.SoundRequestPriority.Normal),

                        // The pictures of its crumbling and of its coming back are solid blocks on the cartridge.
                        BlocksWhileCrumbling = true,
                        Breaking = HiddenItemBlockLooks(CollectibleSequence.ShotBlockReveal, crumbling),
                        Regrowing = HiddenItemBlockLooks(CollectibleSequence.ShotBlockConceal, crumbling),
                    }, Pictures: crumbling);
                    foreach (int shared in crumbling)
                    {
                        if (Picture(tileset, shared, BlockMirroring.None) is null)
                            throw new InvalidDataException($"The graphics {tileset} draw nothing for the block {shared}, which the block an item hides in shows.");
                    }

                    var tile = new TileData { Kind = TileKind.Block, Block = BlockType(block) };
                    RoomBlockAppearance shown = level.Foreground[cell].Appearance;
                    if (shown.Shows == RoomBlockShown.Block && Picture(tileset, shown.Block, shown.Mirroring) is { } picture)
                        tile.Picture = picture;
                    tiles[cell] = tile;
                    break;
                }

                case CollectibleSetup { Item.Presentation: CollectiblePresentation.Exposed or CollectiblePresentation.ChozoOrb }:
                    // An item that lies in the open or in an orb has its own block where the level's was from the
                    // room's loading on, and leaves blank air there once it is opened or taken, or when the room is
                    // come to with it already taken: whatever the level has at that block is never seen nor met.
                    // Where the level has blank air there already nothing is put, so that a state of the room that
                    // places no item keeps the same layout.
                    RoomTerrainBlock own = level.Foreground[cell];
                    bool shows = own.Appearance.Shows == RoomBlockShown.Block && Picture(tileset, own.Appearance.Block, own.Appearance.Mirroring) is not null;
                    if (shows || own.Collision != RoomCollisionType.Air)
                        tiles[cell] = new TileData { Kind = TileKind.Empty };
                    break;

                case ElevatorPlatformSetup:
                {
                    // The platform an elevator comes to rest on: solid blocks that glow by turns, their zaps and lamps
                    // lighting the room about them (#4570).
                    int updates = ElevatorPlatformObjectDefinitions.Cycle[0].Updates;
                    foreach ((RoomBlockShapeCell part, IReadOnlyList<string> shown) in PlatformPictures(tileset))
                    {
                        int at = (placement.Block.Y + part.Cell.Y) * level.Size.X + placement.Block.X + part.Cell.X;
                        if (placement.Block.X + part.Cell.X >= level.Size.X || placement.Block.Y + part.Cell.Y >= level.Size.Y)
                            throw new InvalidDataException($"An elevator platform of the layout {path} does not lie inside its level.");
                        tiles[at] = new()
                        {
                            Kind = TileKind.Solid, Pictures = [.. shown],
                            Updates = updates, Lights = true,
                        };
                    }

                    break;
                }

                case MotherBrainEscapeRoomGateSetup:
                {
                    // The gate that shuts behind Samus in the first room of the escape. Placed, the old gate is drawn
                    // closed on its first update, and arriving by its door closes it through pictures that are solid
                    // every one: its blocks are solid from the room's start, and are shown closed.
                    const string directory = AssetFamilyNames.RoomObjectEscapeGateVisualDirectoryName;
                    string closed = SuperMetroid.AssetExtraction.Rooms.MotherBrainEscapeGateDrawKeys.Written.Of(MotherBrainEscapeGateDraw.Closed);
                    foreach (RoomBlockShapeCell part in MotherBrainEscapeGateDraws.Family.Shape(MotherBrainEscapeGateDraw.Closed).Cells)
                    {
                        if (part.Collision != RoomCollisionType.SolidBlock)
                            throw new InvalidDataException($"The escape room's gate has a block that is {part.Collision}, not solid.");
                        int x = placement.Block.X + part.Cell.X, y = placement.Block.Y + part.Cell.Y;
                        if (x >= level.Size.X || y >= level.Size.Y)
                            throw new InvalidDataException($"The escape room's gate of the layout {path} does not lie inside its level.");
                        var shut = new TileData { Kind = TileKind.Solid };
                        if (FrameBlock(directory, closed, part.Cell.X, part.Cell.Y) is { } drawn && Picture(tileset, drawn.Block, drawn.Mirroring) is { } picture)
                            shut.Picture = picture;
                        tiles[y * level.Size.X + x] = shut;
                    }

                    break;
                }

                case GreyDoorSetup { Door.Orientation: var way }:
                    PutDoorway(tiles, room, level, tileset, placement.Block, way, path);
                    break;

                case ColoredDoorSetup { Door.Orientation: var way }:
                    PutDoorway(tiles, room, level, tileset, placement.Block, way, path);
                    break;

                case EyeDoorEyeSetup eye:
                    // An eye door's cap begins a block above its eye. The level holds the eye door drawn open there,
                    // which the cartridge's eye and growth draw over from the room's loading on, and a blue door's
                    // blocks and then the doorway's once the eye is gone: the eye draws itself and its growth over all
                    // four, so the layout holds the doorway, as under any door a room object places.
                    PutDoorway(tiles, room, level, tileset, new Position16<RoomBlocks>(placement.Block.X, placement.Block.Y - 1),
                        eye.Orientation == EyeDoorOrientation.Left ? ColoredDoorOrientation.Left : ColoredDoorOrientation.Right, path);
                    break;

                default:
                    break;
            }
        }

        // The Ceres elevator shaft once Ridley is gone: its setup turns the blocks of the shaft's door solid and
        // leaves their pictures as they were, so the door looks the same and stops Samus instead of leading out.
        if (ReferenceEquals(state.SetupBehavior, RoomSetupBehavior.SealCeresElevatorDoorAndSpawnHaze))
        {
            if (SuperMetroid.Core.Areas.Ceres.CeresElevatorDoorSealDefinitions.SealedCollision != RoomCollisionType.SolidBlock)
                throw new InvalidDataException("The seal of the Ceres elevator shaft's door is not solid blocks.");
            Position16<RoomBlocks> top = SuperMetroid.Core.Areas.Ceres.CeresElevatorDoorSealDefinitions.DoorTop;
            for (int row = 0; row < SuperMetroid.Core.Areas.Ceres.CeresElevatorDoorSealDefinitions.HeightInBlocks; row++)
            {
                int x = top.X, y = top.Y + row;
                if (x >= level.Size.X || y >= level.Size.Y)
                    throw new InvalidDataException($"The seal of the door of the layout {path} does not lie inside its level.");
                int cell = y * level.Size.X + x;
                var sealedBlock = new TileData { Kind = TileKind.Solid };
                RoomBlockAppearance shown = level.Foreground[cell].Appearance;
                if (shown.Shows == RoomBlockShown.Block && Picture(tileset, shown.Block, shown.Mirroring) is { } picture)
                    sealedBlock.Picture = picture;
                tiles[cell] = sealedBlock;
            }
        }

        return tiles;
    }

    /// <summary>The block a frame draws at one of its cells and how it is mirrored; none where it draws nothing there.</summary>
    /// <exception cref="InvalidDataException">The frame has no such cell.</exception>
    internal (int Block, BlockMirroring Mirroring)? FrameBlock(string directory, string frame, int across, int down)
    {
        foreach ((Offset16<RoomBlocks> place, RoomBlockAppearance shown) in _roomObjectFrames.Picture(directory, frame).Cells)
        {
            if (place.X != across || place.Y != down)
                continue;
            if (shown.Shows == RoomBlockShown.Nothing)
                return null;
            return (shown.Block, shown.Mirroring);
        }

        throw new InvalidDataException($"The room object frame {frame} has no cell {across} across and {down} down.");
    }

    /// <summary>
    /// The blocks a patch is, from frames the old game draws one after another, each with the kinds of block it makes.
    /// A later frame's blocks lie over an earlier one's.
    /// </summary>
    internal IEnumerable<PatchCell> PatchCells(string directory, params ReadOnlySpan<(string Frame, RoomBlockShape Shape)> frames)
    {
        var cells = new List<PatchCell>();
        foreach ((string frame, RoomBlockShape shape) in frames)
        {
            foreach (RoomBlockShapeCell cell in shape.Cells)
            {
                (int Block, BlockMirroring Mirroring)? drawn = FrameBlock(directory, frame, cell.Cell.X, cell.Cell.Y);
                cells.Add(new PatchCell(cell.Cell.X, cell.Cell.Y, cell.Collision, drawn?.Block, drawn?.Mirroring ?? BlockMirroring.None));
            }
        }

        return cells;
    }

    /// <summary>
    /// The pictures the named patches of the layout of one state of a room show, and those the layout's own blocks show
    /// where the patches lie.
    /// </summary>
    /// <exception cref="InvalidDataException">The layout has not been built, or lacks one of the patches.</exception>
    internal IReadOnlySet<string> PicturesOfPatches(RoomDefinition room, RoomStateSettings state, IEnumerable<string> names)
    {
        string path = PathOf(room, state);
        Layout layout = _layouts.TryGetValue(path, out Layout? built)
            ? built
            : throw new InvalidDataException($"The layout {path} has not been built, to read the pictures of its patches.");
        var pictures = new HashSet<string>(StringComparer.Ordinal);
        void Add(char letter)
        {
            if (layout.Legend.GetValueOrDefault(letter.ToString())?.Picture is { } picture)
                pictures.Add(picture);
        }

        foreach (string name in names)
        {
            TerrainPatchData patch = layout.Patches.GetValueOrDefault(name)
                ?? throw new InvalidDataException($"The layout {path} has no patch {name}.");
            int column = patch.Column, row = patch.Row;
            List<string> rows = patch.Rows;
            for (int down = 0; down < rows.Count; down++)
            {
                string drawn = rows[down];
                for (int across = 0; across < drawn.Length; across++)
                {
                    Add(drawn[across]);
                    Add(layout.Rows[row + down][column + across]);
                }
            }
        }

        return pictures;
    }

    /// <summary>
    /// Marks every tile of the layout of one state of a room that shows one of <paramref name="pictures"/> as lighting
    /// ("lights", which the game's <c>TileLamps</c> reads). Done once every patch is given, before the layouts are written.
    /// </summary>
    /// <exception cref="InvalidDataException">The layout has not been built, or no tile of it shows any of the pictures.</exception>
    internal void MarkLighting(RoomDefinition room, RoomStateSettings state, IReadOnlySet<string> pictures)
    {
        string path = PathOf(room, state);
        Layout layout = _layouts.TryGetValue(path, out Layout? built)
            ? built
            : throw new InvalidDataException($"The layout {path} has not been built, to mark its tiles as lighting.");
        bool marked = false;
        foreach (TileData tile in layout.Legend.Values)
        {
            if (tile.Picture is { } picture && pictures.Contains(picture))
            {
                tile.Lights = true;
                marked = true;
            }
        }

        if (!marked)
            throw new InvalidDataException($"No tile of the layout {path} shows any of the pictures to mark as lighting.");
    }

    /// <summary>The path of the layout of one state of a room, as the Godot project's room scenes name it.</summary>
    internal static string PathOf(RoomDefinition room, RoomStateSettings state) =>
        $"rooms/{EngineSheets.FileName(room.Area.ToString())}/{EngineSheets.FileName(state.Level.Name)}_in_{EngineSheets.FileName(state.GraphicsSet.ToString())}.json";

    /// <summary>
    /// The blue door caps the level of one state of a room holds, built: each by the block that answers a shot and the
    /// way it faces (<see cref="Layout.BlueCaps"/>).
    /// </summary>
    internal IEnumerable<(Position16<RoomBlocks> Block, ColoredDoorOrientation Way)> BlueCapsOf(RoomDefinition room, RoomStateSettings state) =>
        _layouts[PathOf(room, state)].BlueCaps.Select(cap => (
            new Position16<RoomBlocks>(cap!.X, cap.Y),
            Enum.Parse<ColoredDoorOrientation>(cap.Way, ignoreCase: true)));

    /// <summary>The doors that lead out of one state of a room, through its level's door blocks; not the elevator's ride.</summary>
    internal IEnumerable<DoorDefinition> DoorsOutOf(RoomDefinition room, RoomStateSettings state) =>
        _levels.DoorBlocks(room, state.Level).Select(block => block.Exit).OfType<DoorBlockExit.ThroughDoor>().Select(exit => exit.Door).Distinct();

    /// <summary>How many blocks a door's cap is.</summary>
    internal const int DoorCapBlocks = 4;

    /// <summary>Builds the layout of one state of a room, unless another state has already built the same one.</summary>
    /// <exception cref="InvalidDataException">Another state built the same layout with other things placed in it.</exception>
    private void Build(RoomDefinition room, RoomStateSettings state)
    {
        string path = PathOf(room, state);
        RoomLevel level = _levels.Get(state.Level);
        string tileset = state.GraphicsSet.ToString();
        _moving = MovedIn(state);
        _heavySpikesHurt = HeavySpikeDamageIn(room, state);
        Dictionary<int, TileData> placed = PlacedTiles(room, state, level, tileset, path);
        string placedAs = string.Join('|', placed.OrderBy(tile => tile.Key).Select(tile => $"{tile.Key}:{tile.Value.Serialize()}"));
        if (_layouts.TryGetValue(path, out Layout? built))
        {
            if (built.Placed != placedAs)
                throw new InvalidDataException($"Two states share the layout {path} and place different things in it.");
            return;
        }

        var layout = new Layout(tileset, level, placedAs);
        _layouts[path] = layout;
        var elevatorBlocks = new HashSet<Position16<RoomBlocks>>(
            _levels.DoorBlocks(room, state.Level).Where(door => door.Exit.IsElevatorRide).Select(door => door.Block));

        // A door's cap is four blocks of the level, a column or a row from the block that answers a shot. The Godot
        // game's cap is a barrier placed in the room's scene, which draws itself shut and opening; so the layout
        // leaves those blocks open. What it draws there is the doorway with nothing in it, as the cartridge leaves
        // the blocks once the cap has gone: tiles like any others, with the strip of them that lies in front of
        // what passes through.
        var capCells = new Dictionary<int, (int Block, BlockMirroring Mirroring)>();
        for (int y = 0; y < level.Size.Y; y++)
        {
            for (int x = 0; x < level.Size.X; x++)
            {
                int cell = y * level.Size.X + x;
                if (level.Foreground[cell].Collision != RoomCollisionType.ShootableBlock)
                    continue;
                (int across, int down, string side) = level.Behaviors[cell].In(room.Area).Shootable switch
                {
                    ShootableReaction.BlueDoorCapLeft => (0, 1, "left"),
                    ShootableReaction.BlueDoorCapRight => (0, 1, "right"),
                    ShootableReaction.BlueDoorCapUp => (1, 0, "up"),
                    ShootableReaction.BlueDoorCapDown => (1, 0, "down"),
                    _ => (0, 0, ""),
                };
                if ((across, down) != (0, 0))
                    layout.BlueCaps.Add(new() { X = x, Y = y, Way = side });
                for (int part = 0; part < DoorCapBlocks && (across, down) != (0, 0); part++)
                {
                    int capX = x + across * part, capY = y + down * part;
                    if (capX < level.Size.X && capY < level.Size.Y)
                    {
                        capCells[capY * level.Size.X + capX] =
                            FrameBlock(AssetFamilyNames.RoomObjectGreyDoorVisualDirectoryName, $"clear-{side}", across * part, down * part)
                            ?? throw new InvalidDataException($"The open doorway of a door on the {side} draws nothing {across * part} across and {down * part} down.");
                    }
                }
            }
        }

        var plants = new List<(int X, int Y, SpecialAirReaction Kind)>();
        var row = new StringBuilder(level.Size.X);
        for (int y = 0; y < level.Size.Y; y++)
        {
            row.Clear();
            for (int x = 0; x < level.Size.X; x++)
            {
                int cell = y * level.Size.X + x;
                RoomTerrainBlock terrain = level.Foreground[cell];
                RoomBlockBehavior behavior = level.Behaviors[cell].In(room.Area);
                if (terrain.Collision == RoomCollisionType.SpecialAir && behavior.SpecialAir is { } air && PlantOf(air) is not null)
                    plants.Add((x, y, air));
                TileData tile = capCells.TryGetValue(cell, out (int Block, BlockMirroring Mirroring) doorway)
                    ? EmptyShowing(Picture(tileset, doorway.Block, doorway.Mirroring))
                    : placed.TryGetValue(cell, out TileData? put)
                        ? put
                        : Tile(terrain, behavior, elevatorBlocks.Contains(new Position16<RoomBlocks>(x, y)), tileset);
                if (!capCells.ContainsKey(cell) && !placed.ContainsKey(cell) && terrain.Appearance.Shows == RoomBlockShown.Block && IsDrip(tileset, terrain.Appearance.Block))
                    DripTips(layout, tileset, terrain.Appearance, x, y, path);
                if (terrain.Collision is RoomCollisionType.HorizontalExtension or RoomCollisionType.VerticalExtension && !capCells.ContainsKey(cell) && !placed.ContainsKey(cell))
                {
                    RequireNoHoleAt(level, room, x, y, path);
                    // One that continues open air is met as that cell, where a room object may stand (a scroll
                    // trigger, which the cell's touch sets off on the cartridge: the Crab Hole's hole, #4097).
                    if (Continued(level, room, x, y, path) is { } into && level.Foreground[into.Row * level.Size.X + into.Column].Collision == RoomCollisionType.Air)
                        tile.Continues = [into.Column - x, into.Row - y];
                }
                row.Append(Letter(layout, tile, path));
            }

            layout.Rows.Add(row.ToString());
        }

        // A few of the cartridge's levels run on below their room (Double Chamber's and the Bowling Alley's each hold
        // a screen more of rows than the room has). The layout is the room's own rows: its screens are the room's.
        int roomRows = room.Size.Y * (256 / Block);
        if (layout.Rows.Count > roomRows)
            layout.Rows.RemoveRange(roomRows, layout.Rows.Count - roomRows);

        _graphicsSets.Add(tileset);
        foreach ((int x, int y, SpecialAirReaction kind) in plants)
            PatchPlant(room, state, x, y, kind);
        HalfwayReads(room, level, tileset, layout);
    }

    /// <summary>
    /// Writes, for each block of the layout that a Wave shot's horizontal scan reads halfway through once it runs past
    /// the room's ceiling (WaveScanRead, #1469; <see cref="HalfwayReached"/>), the reacting block the cartridge finds
    /// there, where a beam breaks it: the terrain straddling that block and the next in the room's reading order, with
    /// the behaviour of the block the read starts in. The game strikes them as the scan reaches them (#4123).
    /// </summary>
    private void HalfwayReads(RoomDefinition room, RoomLevel level, string tileset, Layout layout)
    {
        int width = level.Size.X, cells = width * level.Size.Y, rows = Math.Min(level.Size.Y, layout.Rows.Count);
        foreach (int cell in HalfwayReached(width, rows).Order())
        {
            if (cell + 1 >= cells)
                continue;
            RoomTerrainBlock straddled = Straddled.Value.Straddling(level.Foreground[cell], level.Foreground[cell + 1]);
            RoomBlockBehavior behavior = level.Behaviors[cell].In(room.Area);
            if (!RoomBlockKind.TryOf(straddled.Collision, behavior, out _) || Reacting(straddled.Collision, behavior) is not { Width: 1, Height: 1 } block
                || block.Rules.BrokenBy is not { } brokenBy || !brokenBy.Contains("beam"))
            {
                continue;
            }

            layout.Halfway.Add(new HalfwayReadData { Column = cell % width, Row = cell / width, Block = BlockTypeIn(tileset, block) });
        }
    }

    /// <summary>
    /// The blocks, by their place in the room's reading order, that a Wave shot's horizontal scan reads halfway through
    /// from a strip whose top lies in one of the <see cref="HalfwayRows"/> rows above the room's ceiling, at any column,
    /// over the scan's longest reach: its place counted in halves of a block within 65,536, the row and the width taken
    /// within 256, the width added twice a step and once more a half when the first addition ran past the count.
    /// </summary>
    private static HashSet<int> HalfwayReached(int width, int rows)
    {
        const int halves = 65536, cycle = 256;
        var reached = new HashSet<int>();
        for (int above = 1; above <= HalfwayRows; above++)
        {
            for (int x = 0; x < width; x++)
            {
                int place = ((cycle - above) * (width % cycle) + x) * 2 % halves;
                for (int step = 1; step <= HalfwayRows; step++)
                {
                    int first = place + width;
                    place = (first + width + (first >= halves ? 1 : 0)) % halves;
                    if (place % 2 != 0 && place / 2 / width < rows)
                        reached.Add(place / 2);
                }
            }
        }

        return reached;
    }

    /// <summary>
    /// Refuses a cell that continues another block and is written as open space where the block it stands for is
    /// something there. On the cartridge such a cell collides and reacts as the block its links lead to
    /// (ContinuedBlocks); here it is open, which is right in three cases only: its links end in nothing or lead to
    /// open air; they lead to a reacting block of several cells that covers it by its size; or they lead to a plant,
    /// whose mouth the plants themselves reach across. Anything else would be a hole in the room.
    /// </summary>
    /// <exception cref="InvalidDataException">The cell stands for a block it is not covered by, or its links leave the level or never end.</exception>
    private void RequireNoHoleAt(RoomLevel level, RoomDefinition room, int x, int y, string path)
    {
        if (Continued(level, room, x, y, path) is not { } into)
            return;
        int at = into.Row * level.Size.X + into.Column;
        RoomTerrainBlock here = level.Foreground[at];
        RoomBlockBehavior does = level.Behaviors[at].In(room.Area);
        if (here.Collision == RoomCollisionType.Air)
            return;
        if (here.Collision == RoomCollisionType.SpecialAir && does.SpecialAir is { } air && PlantOf(air) is not null)
            return;
        if (Reacting(here.Collision, does) is { } whole && x >= into.Column && x < into.Column + whole.Width && y >= into.Row && y < into.Row + whole.Height)
            return;
        throw new InvalidDataException(
            $"The block {x} across and {y} down of the layout {path} continues the block {into.Column} across and {into.Row} down, a {here.Collision} that does not cover it: it would be a hole.");
    }

    /// <summary>
    /// The block a cell that continues another leads to, following its links to the first that continues none; null
    /// where its links end in nothing.
    /// </summary>
    /// <exception cref="InvalidDataException">Its links leave the level or never end.</exception>
    private static (int Column, int Row)? Continued(RoomLevel level, RoomDefinition room, int x, int y, string path)
    {
        int width = level.Size.X, cells = width * level.Size.Y;
        int at = y * width + x;
        for (int hops = 0; hops < cells; hops++)
        {
            RoomTerrainBlock here = level.Foreground[at];
            RoomBlockBehavior does = level.Behaviors[at].In(room.Area);
            if (here.Collision is not (RoomCollisionType.HorizontalExtension or RoomCollisionType.VerticalExtension))
                return (at % width, at / width);
            if (does.EndsExtension)
                return null;

            // A link along a row counts blocks in the room's reading order; one along a column counts rows.
            at += here.Collision == RoomCollisionType.HorizontalExtension ? does.ExtensionOffset : does.ExtensionOffset * width;
            if (at < 0 || at >= cells)
                throw new InvalidDataException($"The block {x} across and {y} down of the layout {path} continues a block outside its level.");
        }

        throw new InvalidDataException($"The block {x} across and {y} down of the layout {path} continues blocks that lead back to themselves.");
    }

    /// <summary>What one block of a level is as a tile of a layout.</summary>
    private TileData Tile(RoomTerrainBlock terrain, RoomBlockBehavior behavior, bool underElevator, string tileset)
    {
        var tile = new TileData();
        switch (terrain.Collision)
        {
            case RoomCollisionType.SolidBlock:
                tile.Kind = TileKind.Solid;
                break;
            case RoomCollisionType.DoorBlock:
                // A door's blocks are open, for the room's exit to lie over; those under an elevator are what it rests on.
                tile.Kind = underElevator ? TileKind.Solid : TileKind.Empty;
                break;
            case RoomCollisionType.Slope:
                tile.Kind = TileKind.Slope;
                var solid = new List<int>();
                for (int column = 0; column < SlopeShape.Columns; column++)
                {
                    // The old height of a column is how far its surface lies from the block's far edge, so the rest of
                    // the column is what is solid. A height past the block's own is a surface beyond the block, and
                    // is written as fewer than no solid pixels: nothing comes to rest in such a column, where a
                    // column of none still holds what would end exactly on the block's edge.
                    int across = behavior.Slope.FlipsHorizontally ? SlopeShape.Columns - 1 - column : column;
                    solid.Add(Block - Math.Max(behavior.Slope.Shape.HeightAt(across), 0));
                }

                tile.Solid = solid;
                if (behavior.Slope.FlipsVertically)
                    tile.From = SlopeAnchor.Top;

                // The old sloped shapes hold Samus up by her middle column alone; the square ones are steps and walls.
                if (behavior.Slope.IsNonSquare)
                    tile.Holds = "middle";
                else
                    tile.Step = Block / 2;

                // A slope read as a height profile lets only a share of a move along it through, counted in 256ths:
                // of Samus's on the ground where it is a floor's, and of a crawler's on a floor's or a ceiling's. The
                // old shapes keep the two apart and give every shape the same for both.
                int share = behavior.Slope.Shape.GroundedSpeedShare.TwoHundredFiftySixths;
                if (behavior.Slope.Shape.CrawlerTangentShare.TwoHundredFiftySixths != share)
                    throw new InvalidDataException($"The slope shape {behavior.Slope.Shape} lets a crawler through by another share than Samus, and a tile keeps one share.");
                if (behavior.Slope.IsNonSquare && share != SpeedShare.Whole.TwoHundredFiftySixths)
                    tile.Share = share;
                break;
            case RoomCollisionType.HorizontalExtension:
            case RoomCollisionType.VerticalExtension:
                // A cell that continues the block beside or above it: that block's own tile covers it.
                tile.Kind = TileKind.Empty;
                break;
            default:
                if (Reacting(terrain.Collision, behavior) is { } block)
                {
                    tile.Kind = TileKind.Block;
                    tile.Block = BlockTypeIn(tileset, block);
                    if (block.Width > 1)
                        tile.Width = block.Width;
                    if (block.Height > 1)
                        tile.Height = block.Height;
                }
                else
                {
                    tile.Kind = terrain.Collision.ToString().EndsWith("Block", StringComparison.Ordinal) ? TileKind.Solid : TileKind.Empty;
                }

                break;
        }

        // A block drawn as nothing but drips is drawn with nothing: the game's drips fall from where it hung (#4389).
        if (terrain.Appearance.Shows == RoomBlockShown.Block && !IsDrip(tileset, terrain.Appearance.Block))
        {
            if (Picture(tileset, terrain.Appearance.Block, terrain.Appearance.Mirroring) is { } picture)
            {
                tile.Picture = picture;
            }
            else if (MovingPictures(tileset, terrain.Appearance.Block, terrain.Appearance.Mirroring) is { } moving)
            {
                // A block the room's effect animates: its pictures in turn, or the one it rests on where nothing moves it.
                if (moving.Pictures.Count == 1)
                {
                    tile.Picture = moving.Pictures[0];
                }
                else
                {
                    tile.Pictures = moving.Pictures;
                    tile.Updates = moving.Updates;
                }
            }
        }

        // What the X-ray scope shows of a tile that is no reacting block, where that is not what it always shows.
        if (tile.Kind != TileKind.Block && SeenAs(terrain, behavior, tileset, tile.Picture) is { } seen)
            tile.Seen = seen;
        return tile;
    }

    /// <summary>A block that reacts: the rules it follows, by a name, and how many tiles it covers.</summary>
    private sealed partial record ReactingBlock(string Name, BlockTypeData Rules, int Width = 1, int Height = 1, IReadOnlyList<int>? Pictures = null);

    /// <summary>The hit kind of the Godot game by which an enemy cuts through the blocks an enemy breaks, as its Shaktool's saws do.</summary>
    private const string EnemyCutKind = "saw";

    /// <summary>
    /// The hit kinds of the Godot game that are "any weapon" to a block: every shot and bomb, and the grapple's touch,
    /// which strikes a block the cartridge's shots meet as a beam does (ShootableTable, BlockStrike.GrappleTouch).
    /// </summary>
    internal static List<string> AnyWeapon() => ["beam", "missile", "super_missile", "bomb", "power_bomb", "grapple"];

    /// <summary>Every shot and bomb without the grapple's touch, which the wall the animals escape through turns away.</summary>
    internal static List<string> AnyShot() => ["beam", "missile", "super_missile", "bomb", "power_bomb"];

    /// <summary>What a block of a kind that reacts is, or null for one that does nothing a plain tile does not.</summary>
    private ReactingBlock? Reacting(RoomCollisionType collision, RoomBlockBehavior behavior)
    {
        bool solid = collision.ToString().EndsWith("Block", StringComparison.Ordinal);
        string body = solid ? "block" : "air";
        switch (collision)
        {
            case RoomCollisionType.ShootableBlock or RoomCollisionType.ShootableAir:
            {
                string reaction = behavior.Shootable.ToString();
                (int width, int height) = Span(reaction);
                bool comesBack = reaction.StartsWith("Respawning", StringComparison.Ordinal);
                List<string>? brokenBy = reaction switch
                {
                    _ when reaction.Contains("Break", StringComparison.Ordinal) => AnyWeapon(),
                    _ when reaction.Contains("PowerBomb", StringComparison.Ordinal) => ["power_bomb"],
                    _ when reaction.Contains("SuperMissile", StringComparison.Ordinal) => ["super_missile"],
                    _ => null,
                };
                if (brokenBy is null)
                    return null;
                var rules = new BlockTypeData { Solid = solid, BrokenBy = brokenBy };
                var pictures = new List<int>();
                if (reaction.Contains("Break", StringComparison.Ordinal))
                {
                    pictures.AddRange(AddBreakup(rules, comesBack
                        ? Frames(BlockReactionChanges.RespawningShot(behavior.Shootable))
                        : Frames(BlockReactionChanges.PermanentShot(behavior.Shootable))));
                }
                else
                {
                    // A block only a power bomb or a super missile breaks: a bomb shows it for what it is.
                    WeaponShotBlock weapon = WeaponBlockReactionDefinitions.WeaponShotBlocks[ShotBlockReactionDefinitions.Handled[behavior.Shootable]];
                    pictures.Add(AddReveal(rules, weapon.Reveal, width, height));
                    pictures.AddRange(AddBreakup(rules, Frames(weapon.Break)));
                }

                pictures.AddRange(AddSight(rules, collision, reaction, width, height));
                return new ReactingBlock($"shot_{body}_{EngineSheets.FileName(reaction)}", rules, width, height, pictures);
            }

            case RoomCollisionType.BombableBlock or RoomCollisionType.BombableAir:
            {
                if (behavior.Bombable is not { } bombable || !bombable.ToString().Contains("Break", StringComparison.Ordinal))
                    return null;
                string reaction = bombable.ToString();
                (int width, int height) = Span(reaction);
                // A bomb, a power bomb, and Samus breaking through at speed or with the screw attack.
                var rules = new BlockTypeData
                {
                    Solid = solid,
                    BrokenBy = ["bomb", "power_bomb", "screw_attack", "speed_boost", "shinespark"],
                };
                // A bombable block stands by the PLM it spawns as it is met; with none to spawn it is as air (#4108).
                if (solid)
                    rules.HeldByRoomObject = true;
                // The breaking a bomb sets off, which is silent under the bomb's own blast.
                BlockReactionChange bombed = BlockReactionChangeDefinitions.BombBreak[bombable];
                List<int> pictures = AddBreakup(rules, Frames(bombed));
                // A power bomb and Samus's body break it the same way, each with a sound of its own.
                string byPowerBomb = BreakSoundOf(bombed, BlockReactionChangeDefinitions.ReactionBomb[bombable]);
                string byBody = BreakSoundOf(bombed, BlockReactionChangeDefinitions.CollisionBomb[bombable]);
                rules.BreakSoundByKind = new()
                {
                    ["power_bomb"] = byPowerBomb,
                    ["screw_attack"] = byBody,
                    ["speed_boost"] = byBody,
                    ["shinespark"] = byBody,
                };
                pictures.AddRange(AddSight(rules, collision, reaction, width, height));
                return new ReactingBlock($"bomb_{body}_{EngineSheets.FileName(reaction)}", rules, width, height, pictures);
            }

            case RoomCollisionType.SpecialBlock:
            {
                if (behavior.Special is not { } special)
                    return null;
                string reaction = special.ToString();
                (int width, int height) = Span(reaction);
                // A special block stands by the PLM it spawns as it is met; with none to spawn it is as air (#4108).
                var rules = new BlockTypeData { Solid = true, HeldByRoomObject = true };
                var pictures = new List<int>();
                if (BlockReactionDefinitions.ContactCrumbles.TryGetMeaning(special, out ContactCrumbleBlock crumble))
                {
                    // It gives way a moment after it is stood on.
                    BlockReactionChange change = BlockReactionChanges.ContactCrumble(crumble);
                    rules.BreaksWhenStoodOn = true;
                    rules.StoodOnUpdates = change.FirstFrameDelay;
                    pictures.AddRange(AddBreakup(rules, Frames(change)));
                }
                else if (SpeedBoosterBlockObjectDefinitions.CommonBlocks.TryGetValue(special, out BlockReactionChange? common)
                    || SpeedBoosterBlockObjectDefinitions.BrinstarBlocks.TryGetValue(special, out common))
                {
                    rules.BrokenBy = ["speed_boost", "shinespark"];
                    pictures.AddRange(AddBreakup(rules, Frames(common)));
                }
                else if (special != SpecialBlockReaction.BombRevealsSpeedBlock)
                {
                    return null;
                }

                // A bomb shows each of these for what it is; one of them only looks like a block that speed breaks.
                pictures.Add(AddReveal(rules, BombSpecialBlockReactions.ChangeFor(special), width, height));
                // A crumble block or a Speed Booster block comes back looking like the block it is, not as the level's tile:
                // its setup restores it as its parent's picture (#4526, #4739).
                pictures.AddRange(AddSight(rules, collision, reaction, width, height, showsItselfAgain: rules.BreaksWhenStoodOn is not null || rules.BrokenBy is not null));
                return new ReactingBlock($"special_{EngineSheets.FileName(reaction)}", rules, width, height, pictures);
            }

            case RoomCollisionType.SpikeBlock or RoomCollisionType.SpikeAir:
            {
                if (behavior.Spike is not { } spike)
                    return null;

                // A block an enemy breaks: nothing of Samus's does, and an enemy that cuts its way through, by a hit
                // of the saw's kind, clears it at once. It breaks up as a single block does, with the crumble's sound.
                if (SuperMetroid.Core.Enemies.EnemyBreakableTerrain.IsEnemyBreakable(spike))
                {
                    var cut = new BlockTypeData { Solid = solid, BrokenBy = [EnemyCutKind] };
                    List<int> shown = AddBreakup(cut, Frames(ScriptedTerrainChangeDefinitions.EnemyBreakableBlockBreak));
                    return new ReactingBlock($"spike_{body}_{EngineSheets.FileName(spike.ToString())}", cut, Pictures: shown);
                }

                // An area whose machinery has no power until its boss is beaten has harmless heavy spikes until then,
                // as the Wrecked Ship's are before Phantoon; Super Metroid Redux's physics, an option of the game, has
                // them hurt as ever (#4291, the patch's $94:8E92). They hurt only under that rule.
                bool unpowered = spike == SpikeReaction.HeavySpike && solid && (_heavySpikesHurt
                    ?? throw new InvalidDataException("A heavy spike lies in a layout that is shown both with its area's power and without it.")) == 0;
                if (unpowered)
                {
                    var underRedux = new BlockTypeData
                    {
                        Solid = true, Contact = BlockContact.Hurts, ContactHit = SpikeHazardDefinitions.HeavySpikeDamage,
                        HurtsOnlyUnder = HeavySpikesRule,
                    };
                    return new ReactingBlock($"spike_{body}_{EngineSheets.FileName(spike.ToString())}_unpowered", underRedux);
                }

                int damage = spike switch
                {
                    SpikeReaction.HeavySpike when solid => _heavySpikesHurt!.Value,
                    SpikeReaction.LightSpike or SpikeReaction.TurretSpike when solid => SpikeHazardDefinitions.LightSpikeDamage,

                    // Air hurts her only with the damaging spike air's reaction: with a heavy or a light spike's it
                    // does nothing, as the cartridge's test of what she is inside has it.
                    SpikeReaction.DamagingSpikeAir when !solid => SpikeHazardDefinitions.LightSpikeDamage,
                    _ => 0,
                };
                if (damage == 0)
                    return null;
                var hurts = new BlockTypeData { Solid = solid, Contact = BlockContact.Hurts, ContactHit = damage };

                // The air's hurt, found by what she is inside, spares her while her body is an attack: the cartridge
                // asks her contact damage first. A solid spike's, met by a move, asks nothing of it.
                if (!solid)
                    hurts.SparesBodyPowers = true;
                return new ReactingBlock($"spike_{body}_{EngineSheets.FileName(spike.ToString())}", hurts);
            }

            case RoomCollisionType.GrappleBlock:
            {
                if (behavior.Grapple is not { } grapple || grapple == GrappleReaction.Rejected)
                    return null;
                bool breaks = grapple is GrappleReaction.RespawningBreakableAnchor or GrappleReaction.PermanentBreakableAnchor;
                var rules = new BlockTypeData { Solid = true, Contact = breaks ? BlockContact.LatchOnce : BlockContact.Latch };
                var pictures = new List<int>();
                if (breaks)
                {
                    // It holds for so long once the beam has it, and then breaks whether or not the beam still does.
                    BlockReactionChange change = grapple == GrappleReaction.RespawningBreakableAnchor
                        ? BlockReactionChangeDefinitions.RespawningBreakableGrappleBlock
                        : BlockReactionChangeDefinitions.PermanentBreakableGrappleBlock;
                    rules.LatchedUpdates = GrappleHeldUpdates(change);
                    pictures.AddRange(AddBreakup(rules, GrappleFrames(change)));
                }

                pictures.AddRange(AddSight(rules, collision, grapple.ToString(), 1, 1));
                return new ReactingBlock($"grapple_{EngineSheets.FileName(grapple.ToString())}", rules, Pictures: pictures);
            }

            case RoomCollisionType.SpecialAir:
            {
                if (behavior.SpecialAir is not { } air)
                    return null;
                BlockTypeData? rules = air switch
                {
                    SpecialAirReaction.RightwardConveyor or SpecialAirReaction.RightwardConveyorOnFoot
                        or SpecialAirReaction.LeftwardConveyor or SpecialAirReaction.LeftwardConveyorOnFoot => Conveyor(air),
                    SpecialAirReaction.SlowSandfall =>
                        new() { Solid = false, Contact = BlockContact.PullsDown, ContactSpeed = EngineNames.Distance(QuicksandDefinitions.SlowSandfallDisplacement) },
                    SpecialAirReaction.FastSandfall =>
                        new() { Solid = false, Contact = BlockContact.PullsDown, ContactSpeed = EngineNames.Distance(QuicksandDefinitions.FastSandfallDisplacement) },
                    SpecialAirReaction.QuicksandSurface => QuicksandSurface(),

                    // A plant that seizes Samus: a block that does nothing of itself, which the room's plants are found by.
                    SpecialAirReaction.FloorPlant or SpecialAirReaction.CeilingPlant => new() { Solid = false },

                    // Sand she sinks through: a move of hers that reaches it ends her speed up and down, and it takes
                    // her down at its own pace and holds nothing up: she is in the air in it, as the cartridge's move
                    // passes through it.
                    SpecialAirReaction.SubmergingQuicksand => new()
                    {
                        Solid = false,
                        Contact = BlockContact.PullsDown,
                        ContactSpeed = EngineNames.Distance(QuicksandDefinitions.SubmergingSinkDisplacement),
                        StopsVerticalSpeed = SpecialAirReactions.CollisionOf(air).StopsFall,
                    },
                    _ => null,
                };
                // Sand acts on her by a PLM it spawns at each point of her the cartridge looks at, every update she
                // is in it; with none free it does nothing (#4108).
                if (rules is not null && air is SpecialAirReaction.SlowSandfall or SpecialAirReaction.FastSandfall
                    or SpecialAirReaction.QuicksandSurface or SpecialAirReaction.SubmergingQuicksand)
                {
                    rules.ActsByRoomObject = true;
                }

                return rules is null ? null : new ReactingBlock($"air_{EngineSheets.FileName(air.ToString())}", rules);
            }

            default:
                return null;
        }
    }

    /// <summary>How many tiles across and down a reaction named for its size covers.</summary>
    private static (int Width, int Height) Span(string reaction) =>
        reaction.EndsWith("2x2", StringComparison.Ordinal) ? (2, 2)
        : reaction.EndsWith("2x1", StringComparison.Ordinal) ? (2, 1)
        : reaction.EndsWith("1x2", StringComparison.Ordinal) ? (1, 2)
        : (1, 1);

    /// <summary>
    /// The data file of a reacting block (<see cref="BlockType"/>) that a layout drawn with the graphics
    /// <paramref name="tileset"/> names, its pictures written for them: what it shows as it breaks, and for what it is,
    /// every set of graphics that has it must hold.
    /// </summary>
    /// <exception cref="InvalidDataException">The graphics draw nothing for a picture the block shows.</exception>
    private string BlockTypeIn(string tileset, ReactingBlock block)
    {
        foreach (int shared in block.Pictures ?? [])
        {
            if (Picture(tileset, shared, BlockMirroring.None) is null)
                throw new InvalidDataException($"The graphics {tileset} draw nothing for the block {shared}, which the block {block.Name} shows.");
        }

        return BlockType(block);
    }

    /// <summary>The data file of a reacting block's rules, written the first time a layout names it.</summary>
    private string BlockType(ReactingBlock block)
    {
        string path = $"blocks/{block.Name}.json";
        if (_blockTypes.Add(path))
            _tree.WriteData(path, block.Rules.Serialize());
        return path;
    }

    /// <summary>
    /// Puts the doorway with nothing in it over the four blocks of a door a room object places: open, and drawn as the
    /// cartridge's door leaves them once its cap has gone. The Godot game's cap is a barrier of the room's scene that
    /// draws itself over them, shut and opening, so whatever the level has there, a door drawn shut among it, is
    /// never seen under an open cap. Where the level has a blue door's cap or the open doorway there already nothing
    /// is put, so that a state of the room without the door shares the layout still.
    /// </summary>
    /// <exception cref="InvalidDataException">Its doorway draws nothing.</exception>
    private void PutDoorway(
        Dictionary<int, TileData> tiles, RoomDefinition room, RoomLevel level, string tileset, Position16<RoomBlocks> block,
        ColoredDoorOrientation way, string path)
    {
        // A door placed where the level has a blue door's cap stands on blocks every layout already leaves as the doorway.
        if (block.X < level.Size.X && block.Y < level.Size.Y)
        {
            int first = block.Y * level.Size.X + block.X;
            if (level.Foreground[first].Collision == RoomCollisionType.ShootableBlock && level.Behaviors[first].In(room.Area).Shootable
                is ShootableReaction.BlueDoorCapLeft or ShootableReaction.BlueDoorCapRight or ShootableReaction.BlueDoorCapUp or ShootableReaction.BlueDoorCapDown)
            {
                return;
            }
        }

        (int across, int down, string side) = way switch
        {
            ColoredDoorOrientation.Left => (0, 1, "left"),
            ColoredDoorOrientation.Right => (0, 1, "right"),
            ColoredDoorOrientation.Up => (1, 0, "up"),
            ColoredDoorOrientation.Down => (1, 0, "down"),
            _ => throw new InvalidDataException($"A door of the layout {path} faces {way}, which this does not know."),
        };
        for (int part = 0; part < DoorCapBlocks; part++)
        {
            int x = block.X + across * part, y = block.Y + down * part;
            // The cartridge places a door beyond the edge of a level here and there: there is no block of it to put.
            if (x >= level.Size.X || y >= level.Size.Y)
                continue;
            (int Block, BlockMirroring Mirroring) doorway =
                FrameBlock(AssetFamilyNames.RoomObjectGreyDoorVisualDirectoryName, $"clear-{side}", across * part, down * part)
                ?? throw new InvalidDataException($"The open doorway of a door on the {side} draws nothing {across * part} across and {down * part} down.");
            int cell = y * level.Size.X + x;
            string? shown = Picture(tileset, doorway.Block, doorway.Mirroring);
            RoomTerrainBlock own = level.Foreground[cell];
            string? ownShown = own.Appearance.Shows == RoomBlockShown.Block ? Picture(tileset, own.Appearance.Block, own.Appearance.Mirroring) : null;
            if (own.Collision == RoomCollisionType.Air && ownShown == shown)
                continue;
            tiles[cell] = EmptyShowing(shown);
        }
    }

    /// <summary>A tile that is open and shows a picture, or nothing where there is none.</summary>
    private static TileData EmptyShowing(string? picture)
    {
        var tile = new TileData { Kind = TileKind.Empty };
        if (picture is not null)
            tile.Picture = picture;
        return tile;
    }

    /// <summary>
    /// The block Maridia's sets of graphics draw as a field of crosses, which fills the screens of a room the
    /// cartridge's camera never shows (East Tunnel's lower screens): a display wider than the camera's view would show
    /// it beside the screens it does, so it is drawn as nothing. Found once by its picture among every set's blocks,
    /// mirrored or not: only these two sets draw it, and only as this block.
    /// </summary>
    private const int CrossFillerBlock = 1023;

    /// <summary>The sets of graphics that draw <see cref="CrossFillerBlock"/> as a field of crosses, by file name.</summary>
    private static readonly HashSet<string> CrossFillerSets = ["sandless_maridia", "sandy_maridia"];

    /// <summary>
    /// The picture of one block of a set of graphics, mirrored as the level shows it: the part of it behind the
    /// room's things and the part in front, as one picture. None for a block that shows nothing, and for Maridia's
    /// field of crosses (<see cref="CrossFillerBlock"/>).
    /// </summary>
    private string? Picture(string tileset, int block, BlockMirroring mirroring)
    {
        if (block == CrossFillerBlock && CrossFillerSets.Contains(EngineSheets.FileName(tileset)))
            return null;
        string path =$"tiles/{EngineSheets.FileName(tileset)}/{block}{(mirroring.HasFlag(BlockMirroring.Horizontal) ? "_h" : "")}{(mirroring.HasFlag(BlockMirroring.Vertical) ? "_v" : "")}.png";
        if (_tree.Holds(path))
            return path;
        if (EngineRoomObjects.BlockPixels(_sheets, tileset, block, mirroring.HasFlag(BlockMirroring.Horizontal), mirroring.HasFlag(BlockMirroring.Vertical)) is not { } pixels)
            return null;
        _tree.WritePicture(path, Block, Block, pixels, PictureSource.Made($"the block {block} of {tileset}, laid from its tiles"));
        if (EngineRoomObjects.NamedBlockRegions(_sheets, tileset, EngineRoomObjects.BlockFrame(block),
                mirroring.HasFlag(BlockMirroring.Horizontal), mirroring.HasFlag(BlockMirroring.Vertical)) is { } regions)
            _tree.WriteRegionMap(path, Block, Block, regions, PictureSource.Made($"the block {block} of {tileset}, laid from its tiles"));
        WriteFront(path, tileset, EngineRoomObjects.BlockFrame(block), mirroring);
        return path;
    }

    /// <summary>
    /// Writes, beside a tile's picture, the part of it that lies in front of the things standing in a room, where it
    /// has one, with that part's map of regions where the set's sheet tells regions apart. The tile's own picture
    /// stays whole: the part is drawn again over what stands in the room.
    /// </summary>
    private void WriteFront(string path, string tileset, string frame, BlockMirroring mirroring)
    {
        bool across = mirroring.HasFlag(BlockMirroring.Horizontal), down = mirroring.HasFlag(BlockMirroring.Vertical);
        if (EngineRoomObjects.NamedBlockFrontPixels(_sheets, tileset, frame, across, down) is not { } pixels)
            return;
        string front = EngineAssetTree.FrontPath(path);
        _tree.WriteMap(front, Block, Block, pixels, PictureSource.Cut(AssetFamilyNames.RoomBlockSheetDirectoryName, tileset, frame + "^front"));
        if (EngineRoomObjects.NamedBlockFrontRegions(_sheets, tileset, frame, across, down) is { } regions)
            _tree.WriteRegionMap(front, Block, Block, regions, PictureSource.Cut(AssetFamilyNames.RoomBlockSheetDirectoryName, tileset, frame + "^front"));
    }
}
