using SuperMetroid.Core.Bosses.Crocomire;
using SuperMetroid.AssetExtraction.Bosses.Crocomire.Artwork;
using SuperMetroid.AssetExtraction.Artwork;
using SuperMetroid.AssetExtraction.Bosses;
using SuperMetroid.AssetExtraction.Fx;
using SuperMetroid.AssetExtraction.Video;
using SuperMetroid.AssetExtraction.Enemies;
using SuperMetroid.Core;
using SuperMetroid.Core.Areas.Tourian;
using SuperMetroid.Core.Assets;
using SuperMetroid.Core.Bosses.Crocomire.Artwork;
using SuperMetroid.Core.Enemies;
using SuperMetroid.Core.Fx;
using SuperMetroid.Core.Fx.Artwork;
using SuperMetroid.Core.Progression;
using SuperMetroid.Core.Rooms;
using SuperMetroid.Core.Rooms.Artwork;
using SuperMetroid.Core.World.RoomStates;
using SuperMetroid.Core.Rooms.Backgrounds;
using SuperMetroid.Core.Rooms.LevelData;
using SuperMetroid.Core.Rooms.RoomObjects;
using SuperMetroid.AssetExtraction.Hud;
using SuperMetroid.AssetExtraction.World.RoomStates;
using SuperMetroid.AssetExtraction.Areas.Tourian;
using SuperMetroid.AssetExtraction.Rooms.Artwork;
using SuperMetroid.Core.Rooms.Scrolling;

namespace SuperMetroid.AssetExtraction.Rooms;

/// <summary>
/// What each tileset's rooms show over their characters after loading (#1392, #1466), each as a value of the appearance
/// input gameplay names it by, so its block sheet pictures every block for each value the inputs it depends on can take:
/// the animated tiles their room effects run, the Tourian statues' frames, Kraid's room backdrop and, in the Ceres Ridley
/// arena, Ridley's looks over what the arena loads under its blocks (#1791); and the collectibles its rooms place, each pictured as its kind
/// alone (#1513, #1538), never under the room's other blocks.
/// </summary>
internal static partial class RoomBlockUploads
{
    /// <summary>Crocomire's melting illustrations in the order their bands are bound (#2567).</summary>
    private static readonly IReadOnlyList<CrocomireMeltingIllustration> MeltingOrder = Ensure.EveryMemberOnce<CrocomireMeltingIllustration>(
    [
        CrocomireMeltingIllustration.Flesh,
        CrocomireMeltingIllustration.BareSkull,
    ]);

    /// <summary>
    /// The tilesets of the retail room states that show a turning floor (<see cref="RoomStateSettings.TurningFloor"/>), each once in room
    /// order: those a turning floor is composed for, and the only ones a room shows one in (#1536, #1649). A tileset no such
    /// state loads installs no floor.
    /// </summary>
    internal static IReadOnlyList<TilesetDefinition> FloorTilesets() =>
        [.. RetailRooms.All.SelectMany(RoomStateLists.GetStates).Where(state => state.TurningFloor != RoomTurningFloor.None)
            .Select(state => RoomTilesets.Get(state.GraphicsSet)).Distinct()];

    /// <summary>The rooms of each tileset and what they show over their characters, in room order.</summary>
    /// <exception cref="InvalidDataException">A tileset is loaded both inside and outside Ceres.</exception>
    internal static IReadOnlyDictionary<TilesetDefinition, TilesetUploads> ByTileset(RoomBlockSheetInputs inputs)
    {
        Ensure.NotNull(inputs);
        var tilesets = new Dictionary<TilesetDefinition, TilesetUploads>();
        foreach (RoomDefinition room in RetailRooms.All)
        {
            bool ceres = room.Area == AreaId.Ceres;
            foreach (RoomStateSettings state in RoomStateLists.GetStates(room))
            {
                TilesetDefinition tileset = RoomTilesets.Get(state.GraphicsSet);
                if (!tilesets.TryGetValue(tileset, out TilesetUploads? uploads))
                    tilesets.Add(tileset, uploads = new TilesetUploads(ceres, inputs));
                else if (uploads.Ceres != ceres)
                    throw new InvalidDataException($"Tileset {tileset} is loaded both inside and outside Ceres.");
                foreach (AppearanceOption option in Of(inputs, state))
                    uploads.Add(option);
                foreach (AnimatedCharacterPlacement frame in AnimatedFrames(inputs, state).Where(frame => frame.Set == BgCharacterSet.Tiles))
                    uploads.AddAnimated(frame);
                if (state.EnemyPopulation.Placements.Span.Any(record => record.DefinitionId == EnemyDefinitionId.Crocomire))
                {
                    foreach (AnimatedCharacterPlacement frame in CrocomireMeltBandFrames(inputs))
                        uploads.AddAnimated(frame);
                }
                bool arena = DrawsBlocksOverArenaCharacters(state);
                BgCharacterUpload[] arenaLoad = [];
                AppearanceOption[] ridleyLooks = [];
                if (arena)
                {
                    arenaLoad = [.. ArenaLoadUploads(inputs, state)];
                    ridleyLooks = [.. EncounterLookOptions(inputs, state)];
                    uploads.DrawBlocksOverArena(arenaLoad, ridleyLooks);
                }
                else
                {
                    uploads.DrawBlocksOverTileset();
                }
                // Only a library background the player sees as its own picture is pictured (#1649).
                if (PicturedLibraryBackgrounds.TryProgramOf(state, out LibraryBackgroundProgram? library))
                {
                    foreach (LibraryBackgroundPicture door in DoorVariants(library))
                        uploads.AddBackground(Replay(inputs, tileset, library, door, StacksBackgroundPages(state)));
                }
                // BG3 shows the HUD over the layer-3 characters the room's load binds, and its effects' pages over their
                // frames.
                uploads.AddBg3(Loaded(inputs, tileset), EffectsIn(state));
                TileWordWriter[] writers = [.. WritersIn(state)];
                if (writers.Length > 0 && arena)
                {
                    // Words written over Ceres Ridley's arena show over what the arena loads under its blocks and Ridley's
                    // looks place there.
                    BgCharacterUpload[] written = [.. arenaLoad, .. ridleyLooks.Select(option => option.Upload)];
                    var content = new BgArtworkBindings();
                    foreach (BgCharacterUpload placement in written)
                        placement.BindTo(content);
                    uploads.AddWriters(writers, content, written);
                }
                else if (writers.Length > 0)
                {
                    // Words written over the room show over what its load binds.
                    uploads.AddWriters(writers, Loaded(inputs, tileset), []);
                }
                if (RoomBehaviorPictureDefinitions.MainSkies.TryGetValue(state.MainBehavior, out ScrollingSky variant))
                {
                    // The sky's rows show over what the room's load binds.
                    uploads.AddBackground(new RoomBackgroundMap(RoomBackgroundImage.SkyNameOf(variant, tileset),
                        BackgroundTileWords.ToWords(inputs.Skies.Tilemap(variant).Tiles), Loaded(inputs, tileset)));
                }
            }
        }
        return tilesets;
    }

    /// <summary>What one state of a room shows over its tile characters after it loads, collectibles and animations aside: Kraid's backdrop.</summary>
    private static IEnumerable<AppearanceOption> Of(RoomBlockSheetInputs inputs, RoomStateSettings state)
    {
        if (state.EnemyPopulation.Placements.Span.Any(record => record.DefinitionId == EnemyDefinitionId.Kraid))
        {
            yield return new AppearanceOption(AppearanceInputSpellings.KraidBackdrop, RoomAppearanceValues.Shown,
                new BgCharacterUpload(RoomBgArtwork.KraidBackdrop, BgCharacterSet.Tiles, RoomTileCharacters.KraidBackdropFirst,
                    inputs.Bosses.KraidBackground
                        .RoomBackgroundTiles.Characters));
        }
    }

    /// <summary>
    /// The frames one state of a room's animations paint over the block characters (#1406): its room effects' animated
    /// tiles and the Tourian statues' pictures.
    /// </summary>
    private static IEnumerable<AnimatedCharacterPlacement> AnimatedFrames(RoomBlockSheetInputs inputs, RoomStateSettings state)
    {
        foreach (RoomEffectDefinition record in state.Fx?.Effects ?? [])
        {
            foreach (BlockAnimation animatedObject in record.BlockAnimations)
            {
                foreach (AnimatedCharacterPlacement frame in AnimatedTiles(inputs, animatedObject))
                    yield return frame;
            }
        }
        if (state.SetupBehavior == RoomSetupBehavior.RunStatueUnlockingAnimations)
        {
            foreach (TourianStatueAnimationDefinition statue in TourianStatueAnimatedTilePrograms.All)
            {
                int destination = AnimatedTileVramDestinations.WordOf(TourianStatueAnimatedTilePrograms.ObjectOf(statue.Statue));
                // Phantoon's and Ridley's statues paint characters outside the room's tile characters, which no block reads.
                if (!BgCharacterWords.AmongTiles(destination))
                    continue;
                foreach (TourianStatueBlockPicture picture in RoomFxBlockAnimationPictures.TourianStatuePictures)
                {
                    yield return AnimatedCharacterPlacement.At(statue.Picture(picture), destination,
                        inputs.AnimatedTiles.TourianStatuePicture(statue.Statue, picture));
                }
            }
        }
    }

    /// <summary>
    /// What Crocomire's melt image shows over his characters (#1392, #1406, #1652): each band of each melt image before its
    /// dissolve erases a column, which his body pictures the image over once. Each step of the dissolve hides columns of
    /// the image as Core shows it, so no step is pictured.
    /// </summary>
    private static IEnumerable<AnimatedCharacterPlacement> CrocomireMeltBandFrames(RoomBlockSheetInputs inputs)
    {
        CrocomireMeltingArtwork artwork = inputs.Bosses.CrocomireMelting;
        foreach (CrocomireMeltingIllustration illustration in MeltingOrder)
        {
            byte[] image = artwork.Characters(illustration).ToArray();
            for (int band = 0; band < CrocomireMeltingDefinitions.MeltImageBandCount; band++)
            {
                yield return AnimatedCharacterPlacement.Of(CrocomireMeltBands.Undissolved(illustration, band),
                    BgCharacterSet.Tiles, CrocomireMeltDissolve.BandFirstCharacter(band), CrocomireMeltDissolve.BandCharacters(image, band));
            }
        }
    }

    /// <summary>The background's ordinary picture and the picture of each door that shows its own (#2558).</summary>
    internal static IEnumerable<LibraryBackgroundPicture> DoorVariants(LibraryBackgroundProgram program) =>
        [LibraryBackgroundPicture.Ordinary, .. program.Background.PictureDoors.Select(LibraryBackgroundPicture.Of)];

    /// <summary>
    /// Replays <paramref name="program"/> as a room of <paramref name="tileset"/> showing picture <paramref name="door"/>
    /// runs it: one period of the BG2 pages it leaves (<see cref="RoomBackgroundImageGeometry.OnePeriod"/>, #1651), the
    /// first page alone where both hold one tilemap, over the characters the room loads. Two different pages are laid out
    /// as the room shows them (#1617): one above the other where <paramref name="pagesStacked"/>, otherwise side by side.
    /// </summary>
    private static RoomBackgroundMap Replay(RoomBlockSheetInputs inputs, TilesetDefinition tileset,
        LibraryBackgroundProgram program, LibraryBackgroundPicture door, bool pagesStacked)
    {
        BgArtworkBindings content = Loaded(inputs, tileset);
        var vram = new SnesVram();
        LibraryBackgroundReplay.Execute(vram, program,
            door, new LibraryBackgroundArtwork
            {
                TilemapArt = inputs.BackgroundTilemaps,
                SkyArt = inputs.Skies,
                HudArt = inputs.Hud,
                CharacterArt = inputs.Characters,
            });
        ushort[] words = [.. Enumerable.Range(0, RoomBackgroundImageGeometry.Words).Select(word => vram.ReadWord(GameplayVramLayout.Bg2TilemapWord + word))];
        RoomBackgroundPeriod period = RoomBackgroundImageGeometry.AsShown(RoomBackgroundImageGeometry.OnePeriod(words), pagesStacked);
        return new RoomBackgroundMap(RoomBackgroundImage.NameOf(program.Background, door, tileset), period.Words, content) { WidthTiles = period.WidthTiles };
    }

    /// <summary>
    /// Whether a room in <paramref name="state"/> shows its background's two pages one above the other (#1617): the Tourian
    /// entrance's statues descend through them; every other room's layer lays them side by side.
    /// </summary>
    private static bool StacksBackgroundPages(RoomStateSettings state) =>
        (state.Fx?.Effects ?? []).Any(record => record.Type == RoomFxType.TourianEntranceStatue);

    /// <summary>What each enemy writes over its room's BG1 or BG2: the escape warnings Mother Brain and Ceres Ridley type.</summary>
    private static readonly Dictionary<EnemyDefinitionId, TileWordWriter[]> EnemyWriters = new()
    {
        [EnemyDefinitionId.MotherBrainBody] = [TileWordWriter.ZebesEscapeText],
        [EnemyDefinitionId.RidleyCeres] = [TileWordWriter.CeresEscapeText],
    };

    /// <summary>What writes tile words over <paramref name="state"/>'s BG1 or BG2.</summary>
    private static IEnumerable<TileWordWriter> WritersIn(RoomStateSettings state) =>
        state.EnemyPopulation.Placements.ToArray().SelectMany(record => EnemyWriters.TryGetValue(record.DefinitionId, out TileWordWriter[]? writers)
            ? writers : []).Distinct();

    /// <summary>
    /// Whether a room in <paramref name="state"/> draws its blocks over what Ceres Ridley's arena loads for its fight rather
    /// than over its tileset's characters (#1357, #1648, #1791): the arena's setup ($8F:C97B) points BG1's and BG2's
    /// characters at the OBJ character table before the room's first frame, because the arena's tileset's characters are
    /// the turning floor of Ridley's getaway. Both of the arena's states run it, and no other state does; the simulation
    /// runs the arena's setup as the other Ceres rooms' haze, so the extractor names the arena's states (#2485).
    /// </summary>
    internal static bool DrawsBlocksOverArenaCharacters(RoomStateSettings state) =>
        RoomBehaviorPictureDefinitions.CeresRidleyArenaStates.Contains(Ensure.NotNull(state));

    /// <summary>
    /// What <paramref name="state"/>'s room uploads over the OBJ character table as it loads, which the Ceres Ridley arena's
    /// blocks show: each enemy's tiles its graphics set loads, named as the table records them.
    /// </summary>
    /// <exception cref="InvalidDataException">An enemy's tiles are not extracted.</exception>
    private static IEnumerable<BgCharacterUpload> ArenaLoadUploads(RoomBlockSheetInputs inputs, RoomStateSettings state)
    {
        IReadOnlyList<GraphicsSetMemberCharacters> members = GraphicsSetCharacterLayout.Of(RoomEnemyGraphicsSetLists.MembersOf(RoomEnemyGraphicsSetLists.Of(state))).Members;
        for (int member = 0; member < members.Count; member++)
        {
            ReadOnlyMemory<byte> tiles = members[member].Member.TilesIn(inputs.Objects.Enemies);
            yield return new BgCharacterUpload(new BgArtworkIdentity($"{members[member].Member.Name} set tiles"), BgCharacterSet.Tiles,
                EncounterCharacterPlacementDefinitions.EnemyTileAreaFirstCharacter + members[member].StagingOffset / SpriteCharacterTableLayout.CharacterByteCount, tiles);
        }
    }

    /// <summary>
    /// What <paramref name="state"/>'s encounters copy over the OBJ character table after its room loads, look by look of
    /// the encounters gameplay shows the looks of, each shown while its encounter shows its look (#1466, #1538): every copy
    /// of the looks up to it, in order, so the latest copy over a character shows there. Only the looks the state's room
    /// shows count (#1648): Ceres Ridley's self-destruct sequence copies his escape timer and warning ($A6:C4CB), which his
    /// arena shows so; the Ceres doors' own look only the elevator shaft's overlay door copies ($A6:F739), and his arena
    /// places none.
    /// </summary>
    private static IEnumerable<AppearanceOption> EncounterLookOptions(RoomBlockSheetInputs inputs, RoomStateSettings state)
    {
        foreach (ComposedEncounter encounter in EncounterLookUploads.Of(RoomEnemyGraphicsSetLists.MembersOf(RoomEnemyGraphicsSetLists.Of(state))))
        {
            if (EncounterLookUploads.ShownAs(encounter) is not EncounterArtwork shownAs || !EncounterLookUploads.ShownIn(encounter, state))
                continue;
            EncounterLookSteps steps = EncounterLookUploads.Steps(encounter, inputs.Objects);
            foreach (ComposedLook look in steps.Looks.Where(look => !look.IsLoaded))
            {
                var appearance = new EncounterLookAppearance(new EncounterLook(shownAs, look.Name));
                EncounterArtworkUpload[] copies = [.. steps.CopiesThrough(look)];
                for (int copy = 0; copy < copies.Length; copy++)
                    yield return new AppearanceOption(appearance, RoomAppearanceValues.Shown,
                        new BgCharacterUpload(new BgArtworkIdentity($"{encounter} look {look.Name} copy {copy}"), BgCharacterSet.Tiles,
                            copies[copy].FirstCharacter, copies[copy].Characters));
            }
        }
    }

    /// <summary>The HUD's characters as gameplay setup uploads them, before any room loads.</summary>
    internal static BgCharacterUpload HudCharacters(RoomBlockSheetInputs inputs) =>
        new(BgArtworkIdentity.Asset(ArtworkId.StandardHudTiles), BgCharacterSet.Layer3, 0, Ensure.NotNull(inputs).Hud.Bytes[..HudTileAtlasFormat.CharacterByteCount]);

    /// <summary>The room effects <paramref name="state"/>'s rooms show on the effect overlay.</summary>
    internal static IEnumerable<RoomFxType> EffectsIn(RoomStateSettings state) =>
        (state.Fx?.Effects ?? []).Select(record => record.Type)
            .Where(RoomFxOverlayState.ShowsOnOverlay).Distinct();

    /// <summary>Each frame a room effect of <paramref name="type"/> animates over BG3's characters.</summary>
    internal static IEnumerable<AnimatedCharacterPlacement> EffectCharacters(RoomBlockSheetInputs inputs, RoomFxType type)
    {
        if (BlockAnimationLoops.OnEffectOverlay(type) is not { } mechanics)
            yield break;
        for (int frame = 0; frame < mechanics.Frames.Count; frame++)
            yield return Animated(inputs, mechanics.Frames[frame].Frame, mechanics.Image(frame),
                mechanics.PictureByteCount, AnimatedTileVramDestinations.WordOf(mechanics));
    }

    /// <summary>Bindings holding the HUD's characters and what a room of <paramref name="tileset"/> binds as it loads.</summary>
    internal static BgArtworkBindings Loaded(RoomBlockSheetInputs inputs, TilesetDefinition tileset)
    {
        var content = new BgArtworkBindings();
        HudCharacters(inputs).BindTo(content);
        foreach (BgCharacterUpload placement in LoadUploads(inputs, tileset))
            placement.BindTo(content);
        return content;
    }

    /// <summary>
    /// What a boss's body is shown over in <paramref name="state"/> (#1466): what the room loads (its library background
    /// writes the layer's map, never its characters), what the room binds after loading, and the frames its animations paint
    /// over its tile characters, Crocomire's melt bands among them in his room.
    /// </summary>
    internal static BossRoomCharacters ShownUnderBoss(RoomBlockSheetInputs inputs, RoomStateSettings state)
    {
        Ensure.NotNull(inputs);
        Ensure.NotNull(state);
        TilesetDefinition tileset = RoomTilesets.Get(state.GraphicsSet);
        BgArtworkBindings content = Loaded(inputs, tileset);
        AnimatedCharacterPlacement[] animated = [.. AnimatedFrames(inputs, state).Where(frame => frame.Set == BgCharacterSet.Tiles),
            .. state.EnemyPopulation.Placements.Span.Any(record => record.DefinitionId == EnemyDefinitionId.Crocomire)
                ? CrocomireMeltBandFrames(inputs) : []];
        return new BossRoomCharacters(tileset, content,
            [.. LoadUploads(inputs, tileset), HudCharacters(inputs)], [.. Of(inputs, state).Select(option => option.Upload)], animated);
    }

    /// <summary>
    /// The common room elements' and the tileset's characters a room of <paramref name="tileset"/> binds as it loads, in
    /// the order the cartridge copies them (#1350), with the bytes the extracted artwork holds for each.
    /// </summary>
    internal static IReadOnlyList<BgCharacterUpload> LoadUploads(RoomBlockSheetInputs inputs, TilesetDefinition tileset)
    {
        Ensure.NotNull(inputs);
        // Preserve $82:E783's transfer order, not merely its two destinations. Ordinary area art ends before the common
        // room elements' characters, but Ceres tileset $11 holds all 1024 tile characters. The tileset must therefore bind
        // over the common room elements; reversing these produces the vertical-stripe corruption seen when CRE replaces
        // Ceres tiles.
        return
        [
            new BgCharacterUpload(RoomBgArtwork.CommonRoomElements, BgCharacterSet.Tiles, RoomTileCharacters.CommonRoomElementsFirst,
                inputs.Characters.Cre.Characters),
            new BgCharacterUpload(RoomBgArtwork.Tileset(tileset.Characters), BgCharacterSet.Tiles, RoomTileCharacters.TilesetFirst,
                inputs.Characters.Get(tileset.Characters).Characters),
        ];
    }

    /// <summary>Each frame an animated-tile object the port runs shows; none for an object it does not animate.</summary>
    private static IEnumerable<AnimatedCharacterPlacement> AnimatedTiles(RoomBlockSheetInputs inputs, BlockAnimation animatedObject)
    {
        if (animatedObject is BlockAnimation.WreckedShipTreadmillRightwards or BlockAnimation.WreckedShipTreadmillLeftwards)
        {
            BlockAnimation treadmill = RoomFxBlockAnimationLoops.Require(animatedObject);
            for (int frame = 0; frame < treadmill.Frames.Count; frame++)
                yield return Animated(inputs, treadmill.Frames[frame].Frame, treadmill.TreadmillImage(frame),
                    RoomFxBlockAnimationLoops.TreadmillFrameByteCount, AnimatedTileVramDestinations.WordOf(animatedObject));
            yield break;
        }
        if (animatedObject is not (BlockAnimation.HorizontalSpikes or BlockAnimation.MaridiaSandCeiling or BlockAnimation.MaridiaSandFalling
            or BlockAnimation.VerticalSpikes or BlockAnimation.CrateriaLake or BlockAnimation.BrinstarMouth or BlockAnimation.WreckedShipScreen))
            yield break;
        BlockAnimation mechanics = RoomFxBlockAnimationLoops.Require(animatedObject);
        for (int frame = 0; frame < mechanics.Frames.Count; frame++)
            yield return Animated(inputs, mechanics.Frames[frame].Frame, mechanics.Image(frame),
                mechanics.PictureByteCount, AnimatedTileVramDestinations.WordOf(animatedObject));
    }

    /// <summary>Animation frame <paramref name="frame"/>, pictured from its extracted characters.</summary>
    private static AnimatedCharacterPlacement Animated(RoomBlockSheetInputs inputs, ArtworkFrame frame,
        AnimatedTileImage image, int byteCount, int firstWord) =>
        AnimatedCharacterPlacement.At(frame, firstWord, Frame(inputs, image, byteCount));

    /// <summary>The extracted bytes of an animated tile picture.</summary>
    private static ReadOnlyMemory<byte> Frame(RoomBlockSheetInputs inputs, AnimatedTileImage image, int byteCount) =>
        inputs.AnimatedTiles.TryResolve(image, byteCount, out ReadOnlyMemory<byte> frame) ? frame
            : throw new InvalidDataException($"Decoded animated tiles hold no {byteCount}-byte picture {image}.");

    /// <summary>What one tileset's rooms show over their characters.</summary>
    /// <param name="ceres">Whether the tileset's rooms are Ceres rooms, which load no common room elements.</param>
    /// <param name="inputs">The extracted artwork the uploads are drawn from.</param>
    internal sealed partial class TilesetUploads(bool ceres, RoomBlockSheetInputs inputs)
    {
        /// <summary>What the rooms show over their tile characters after loading, collectibles aside, each once.</summary>
        private readonly List<AppearanceOption> options = [];

        /// <summary>The library backgrounds the tileset's rooms load, by name.</summary>
        private readonly Dictionary<string, RoomBackgroundMap> backgrounds = new(StringComparer.Ordinal);

        /// <summary>What the rooms show over BG3's characters after loading: their effects' frames, each once.</summary>
        private readonly List<AppearanceOption> bg3Options = [];

        /// <summary>The library backgrounds the tileset's rooms load.</summary>
        internal IEnumerable<RoomBackgroundMap> Backgrounds => backgrounds.Values;

        /// <summary>Adds a library background unless one of its name is known, which must picture the same.</summary>
        /// <exception cref="InvalidDataException">A background of the name is known and pictures something else.</exception>
        internal void AddBackground(RoomBackgroundMap background)
        {
            if (!backgrounds.TryAdd(background.Name, background) && (backgrounds[background.Name].WidthTiles != background.WidthTiles
                || !backgrounds[background.Name].Words.SequenceEqual(background.Words)))
                throw new InvalidDataException($"Rooms show library background {background.Name} in two ways; it has one picture.");
        }

        /// <summary>What writes tile words over the tileset's rooms.</summary>
        internal HashSet<TileWordWriter> Writers { get; } = [];

        /// <summary>
        /// What Ceres Ridley's arena loads under its blocks, where the tileset's rooms are the arena's (#1791): the tiles its
        /// enemies' set loads; null where the tileset's rooms draw their blocks over the tileset's own characters.
        /// </summary>
        internal IReadOnlyList<BgCharacterUpload>? ArenaLoad { get; private set; }

        /// <summary>The looks Ridley shows over the arena's blocks after it loads, in the order he shows them; none outside the arena.</summary>
        internal IReadOnlyList<AppearanceOption> RidleyLooks { get; private set; } = [];

        /// <summary>Whether some room of the tileset draws its blocks over the tileset's own characters.</summary>
        private bool drawsOverTileset;

        /// <summary>
        /// What shows over the characters the tileset's blocks read after a room loads: Ridley's looks in his arena, otherwise
        /// the animations' frames and Kraid's backdrop.
        /// </summary>
        internal IReadOnlyList<AppearanceOption> BlockOptions => ArenaLoad is null ? options : RidleyLooks;

        /// <summary>Records that a room of the tileset draws its blocks over the tileset's own characters.</summary>
        /// <exception cref="InvalidDataException">Another room of the tileset is Ceres Ridley's arena: its blocks would have two pictures.</exception>
        internal void DrawBlocksOverTileset()
        {
            if (ArenaLoad is not null)
                throw new InvalidDataException("A tileset of Ceres Ridley's arena is loaded by a room that draws its blocks over the tileset's characters.");
            drawsOverTileset = true;
        }

        /// <summary>
        /// Records that a room of the tileset is Ceres Ridley's arena, whose blocks show <paramref name="loaded"/> as it loads
        /// and the looks <paramref name="looks"/> Ridley shows there after.
        /// </summary>
        /// <exception cref="InvalidDataException">
        /// Another room of the tileset draws its blocks over the tileset's characters, or another state of the arena loads
        /// otherwise.
        /// </exception>
        internal void DrawBlocksOverArena(IReadOnlyList<BgCharacterUpload> loaded, IReadOnlyList<AppearanceOption> looks)
        {
            if (drawsOverTileset)
                throw new InvalidDataException("A tileset of Ceres Ridley's arena is loaded by a room that draws its blocks over the tileset's characters.");
            if (ArenaLoad is { } known && (!known.Select(PagePlacement.Of).SequenceEqual(loaded.Select(PagePlacement.Of))
                || !RidleyLooks.Select(option => PagePlacement.Of(option.Upload)).SequenceEqual(looks.Select(option => PagePlacement.Of(option.Upload)))))
                throw new InvalidDataException("Two states of Ceres Ridley's arena load different artwork under its blocks.");
            ArenaLoad ??= loaded;
            if (RidleyLooks.Count == 0)
                RidleyLooks = looks;
        }

        /// <summary>What the first room recorded showing BG3 shows its words over; none before a room is recorded.</summary>
        private BgArtworkBindings? bg3Content;

        /// <summary>Finds what the first room recorded showing BG3 shows its words over: false before a room is recorded.</summary>
        internal bool TryGetBg3Content([System.Diagnostics.CodeAnalysis.NotNullWhen(true)] out BgArtworkBindings? content)
        {
            content = bg3Content;
            return content is not null;
        }

        /// <summary>The room effects whose BG3 pages the tileset's rooms show.</summary>
        internal HashSet<RoomFxType> FxTypes { get; } = [];

        /// <summary>What the tileset's rooms show over BG3's characters after loading: their effects' frames.</summary>
        internal IReadOnlyList<AppearanceOption> Bg3Options => bg3Options;

        /// <summary>Records a room showing BG3 over <paramref name="content"/>'s layer-3 characters, with <paramref name="effects"/>' pages.</summary>
        internal void AddBg3(BgArtworkBindings content, IEnumerable<RoomFxType> effects)
        {
            bg3Content ??= content;
            foreach (RoomFxType effect in effects)
            {
                if (!FxTypes.Add(effect))
                    continue;
                foreach (AnimatedCharacterPlacement frame in EffectCharacters(Inputs, effect))
                    AddOnce(bg3Options, frame.Option);
            }
        }

        /// <summary>What the first room with writers shows their words over, or null without writers.</summary>
        internal BgArtworkBindings? WordContent { get; private set; }

        /// <summary>The placements <see cref="WordContent"/> binds beyond the room's load, whose characters the words show.</summary>
        internal IReadOnlyList<BgCharacterUpload> WordUploads { get; private set; } = [];

        /// <summary>
        /// Records that a room's <paramref name="writers"/> write words over its blocks, shown over <paramref name="content"/>,
        /// which binds <paramref name="uploads"/> beyond the room's load.
        /// </summary>
        internal void AddWriters(IEnumerable<TileWordWriter> writers, BgArtworkBindings content, IReadOnlyList<BgCharacterUpload> uploads)
        {
            Writers.UnionWith(writers);
            if (WordContent is null)
            {
                WordContent = content;
                WordUploads = uploads;
            }
        }

        /// <summary>Whether the tileset's rooms are Ceres rooms.</summary>
        internal bool Ceres { get; } = ceres;

        /// <summary>The extracted artwork the uploads are drawn from.</summary>
        private RoomBlockSheetInputs Inputs { get; } = inputs;

        /// <summary>What the rooms show over their tile characters after loading, collectibles aside: Kraid's backdrop and animations' frames.</summary>
        internal IReadOnlyList<AppearanceOption> Options => options;

        /// <summary>The artwork <see cref="Options"/> shows, each once.</summary>
        internal IEnumerable<BgCharacterUpload> Uploads => options.Select(option => option.Upload);

        /// <summary>
        /// The graphics of every collectible showing its own picture, in the order the dynamic uploads list their kinds
        /// (<see cref="RoomObjectDynamicCollectibleGraphicsDefinitions.Kinds"/>, #1453, #1538, #2567), whichever the rooms
        /// place: a randomizer game places any of them in any room (#4923), and each is pictured in the tileset's colours as
        /// the cartridge would draw it there. Its kind's pictures are composed from them alone, never under the room's other
        /// blocks (#1513), and an edit of the extracted room block sheet restyles them. None in Ceres, whose rooms place none.
        /// </summary>
        internal IReadOnlyList<RoomObjectDynamicCollectibleGraphic> Collectibles => Ceres
            ? []
            : [.. RoomObjectDynamicCollectibleGraphicsDefinitions.Kinds
                .Where(kind => CollectibleDefinitions.Items[kind].Picture == CollectiblePictureSource.OwnPicture)
                .OrderBy(DynamicCollectibleGraphics.UploadOrder).Select(DynamicCollectibleGraphics.Get)];

        /// <summary>Adds an option unless the same value of the same input already shows the same artwork at the same place.</summary>
        internal void Add(AppearanceOption option) => AddOnce(options, option);

        /// <summary>Adds <paramref name="option"/> to <paramref name="known"/> unless the same value of the same input already shows there.</summary>
        private static void AddOnce(List<AppearanceOption> known, AppearanceOption option)
        {
            if (!known.Any(other => other.Input == option.Input && other.Value == option.Value && other.Upload.Identity == option.Upload.Identity
                && other.Upload.Set == option.Upload.Set && other.Upload.FirstCharacter == option.Upload.FirstCharacter))
                known.Add(option);
        }

        /// <summary>Adds a frame an animation of the tileset's rooms paints over the BG1 and BG2 characters (#1406).</summary>
        internal void AddAnimated(AnimatedCharacterPlacement frame) => Add(Ensure.NotNull(frame).Option);
    }

    /// <summary>
    /// One period of the BG2 pages a library background leaves (#1651), or the sky's rows, under its written name, and what
    /// then shows at each character.
    /// </summary>
    /// <param name="Name">The background's written name.</param>
    /// <param name="Words">
    /// The tilemap words of one period of what the background shows: a library background's one page where its two pages
    /// hold one tilemap, otherwise its two pages as the room shows them (#1617); or the sky's rows.
    /// </param>
    /// <param name="Content">The bindings the room's load leaves.</param>
    internal sealed partial record RoomBackgroundMap(string Name, ushort[] Words, BgArtworkBindings Content)
    {
        /// <summary>Tiles across one row of <see cref="Words"/>: a page, or one period across of a page that repeats (#1675).</summary>
        internal int WidthTiles { get; init; } = RoomBackgroundImageGeometry.PageTiles;
    }

    /// <summary>What an OBJ character table holds at one place: the artwork and the character it starts at.</summary>
    /// <param name="Identity">The artwork.</param>
    /// <param name="FirstCharacter">The character it starts at.</param>
    private readonly partial record struct PagePlacement(BgArtworkIdentity Identity, int FirstCharacter)
    {
        /// <summary>Where <paramref name="placement"/> places its artwork.</summary>
        internal static PagePlacement Of(BgCharacterUpload placement) => new(placement.Identity, placement.FirstCharacter);
    }
}
