using SuperMetroid.AssetExtraction.Frontend.Map;
using SuperMetroid.Core;
using SuperMetroid.Core.Animation;
using SuperMetroid.Core.Assets;
using SuperMetroid.Core.Audio;
using SuperMetroid.Core.Frontend.Artwork;
using SuperMetroid.Core.Frontend.FileSelect;
using SuperMetroid.Core.Frontend.Map;
using SuperMetroid.Core.Frontend.Map.Artwork;
using SuperMetroid.Core.Frontend.Pause;
using SuperMetroid.Core.Hud;
using SuperMetroid.Core.Hud.Artwork;
using SuperMetroid.Core.Map;
using SuperMetroid.Core.Progression;
using SuperMetroid.Core.Rendering;
using SuperMetroid.Core.Spatial;

namespace SuperMetroid.AssetExtraction.Engine;

/// <summary>
/// The map of where a saved game was saved, shown between the options and the game (<c>menus/save_map.json</c>):
/// the planet and its areas' names, each area's own map as that screen colours it with its stations, its ship and
/// its bosses marked, and the window that opens from one to the other. With it, what that screen and the pause
/// screen's map page share: how a map is laid behind a frame and moved, its arrows, their highlight, and the
/// pulsing sign of a place.
/// </summary>
public sealed partial class EngineAssetWriter
{
    /// <summary>
    /// How a map screen lays an area's map behind its frame and moves it, as <c>ScrollingMap</c> reads it: the size
    /// of a cell and of the screen, the opening of the frame, where the map first lies, and how far a press moves it;
    /// as a <typeparamref name="TMap"/>, for a screen whose map has more.
    /// </summary>
    private static TMap ScrollingMap<TMap>(MapFraming framing)
        where TMap : ScrollingMapData, new() => new()
    {
        Cell = GameplayHudDefinitions.MinimapSquarePixels,
        ScreenWidth = ScreenGeometry.ScreenWidthPixels,
        ScreenHeight = ScreenGeometry.ScreenHeightPixels,
        // The opening of the frame the map shows through, in the frame's own picture.
        Opening = new OpeningData
        {
            X = MapFrameDefinitions.OpeningCorner.X, Y = MapFrameDefinitions.OpeningCorner.Y,
            Width = MapFrameDefinitions.OpeningSize.X, Height = MapFrameDefinitions.OpeningSize.Y,
        },
        CentreLine = framing.CentreLine,
        LeftEdge = framing.LeftEdge,
        RightEdge = framing.RightEdge,
        TopEdge = framing.TopEdge,
        BottomEdge = framing.BottomEdge,
        CentreColumn = MapFramingDefinitions.CentreColumn,
        RowMiddleAboveCentre = MapFramingDefinitions.RowMiddleAboveCentredLine,
        HereLeftmost = MapFramingDefinitions.MarkerLeftmostColumn,
        HereRightmost = MapFramingDefinitions.MarkerRightmostColumn,
        HereTop = MapFramingDefinitions.MarkerTopLine,
        LowestMapTop = MapFramingDefinitions.LowestMapTop,
        // The cells its bounds are taken to be while none of it shows.
        Unrevealed = new EdgesData
        {
            Left = MapFramingDefinitions.UnrevealedLeftColumn, Right = MapFramingDefinitions.UnrevealedRightColumn,
            Top = MapFramingDefinitions.UnrevealedTopRow, Bottom = MapFramingDefinitions.UnrevealedBottomRow,
        },
        // How the map is moved: VARIA's smooth map controls (#3032).
        ScrollTopSpeed = VariaMap.ScrollTopSpeed,
        ScrollSpeedEvery = VariaMap.ScrollSpeedEvery,
    };

    /// <summary>
    /// The highlight a map's arrows are coloured by: how long each of its looks lasts, and how long the first lasts
    /// the first time, which is what the old highlight has left as it is made.
    /// </summary>
    private static MapHighlightData MapHighlight(ScreenContent screens) => new()
    {
        FirstUpdates = new MapHighlightAnimation(screens.Maps.HighlightCycle).player.UpdatesLeft,
        Updates = [.. screens.Maps.HighlightCycle.Frames.Select(look => screens.Maps.HighlightCycle.Duration(look))],
    };

    /// <summary>
    /// The arrows that say which ways a map can be moved: each lies with its own point at its place, as far down the
    /// screen from where the old game keeps it as the screen's framing says, and has a picture for each look of the
    /// highlight, written under <paramref name="folder"/>.
    /// </summary>
    private Dictionary<string, PlacedPicturesData> MapArrows(ScreenContent screens, MapFraming framing, string folder)
    {
        var arrows = new Dictionary<string, PlacedPicturesData>(StringComparer.Ordinal);
        foreach (MapScrollDirection direction in MapScrollControls.Directions)
        {
            string frame = MapSpriteDefinitions.Names[MapArrowDefinitions.ArrowPictures[direction]];
            (int _, int _, int originX, int originY) = _sheets.SpriteSize(SpriteSheetId.MapSprites, frame);
            var looks = new List<string>();
            foreach (MapHighlightFrame look in screens.Maps.HighlightCycle.Frames)
            {
                looks.Add(_sheets.WriteSprite(
                    _tree, SpriteSheetId.MapSprites, frame, $"{folder}/map_{EngineSheets.FileName(frame)}_{look.Frame}.png", MapSpriteShades.Highlight(look).Key));
            }

            var at = screens.Maps.Arrows.Get(direction).Position;
            arrows[Named(direction)] = new PlacedPicturesData { X = at.X - originX, Y = at.Y + framing.ArrowDrop - originY, Pictures = looks };
        }

        return arrows;
    }

    /// <summary>
    /// The timeline of the sign that swells and shrinks about a place of a map: where Samus is on the pause screen,
    /// where the game was saved on the map of a saved game. Its pictures are placed from that place. Its first look
    /// lasts, the first time, only as long as the old pulse has left as it is made; each time it comes round after
    /// that, its first look gives <paramref name="cue"/>, where one is named.
    /// </summary>
    private TimelineData MapIndicatorPulse(MapSpriteScreen screen, string folder, string? cue)
    {
        TimelineStepData Step(MapSpriteId sprite, int updates)
        {
            string frame = MapSpriteDefinitions.Names[sprite];
            (int _, int _, int originX, int originY) = _sheets.SpriteSize(SpriteSheetId.MapSprites, frame);
            return new TimelineStepData
            {
                Picture = _sheets.WriteSprite(
                    _tree, SpriteSheetId.MapSprites, frame, $"{folder}/map_{EngineSheets.FileName(frame)}.png",
                    MapSpriteShades.Drawn(screen, MapSpriteColouring.Markers).Key),
                Updates = updates,
                Offset = At(-originX, -originY),
            };
        }

        var looks = new List<AnimationBeat<MapSpriteId, MapIndicatorCue>.Frame>();
        IReadOnlyList<AnimationBeat<MapSpriteId, MapIndicatorCue>> beats = PauseMapIndicatorAnimation.Segments.Beats(MapIndicatorSegment.Pulse);
        for (int beat = 0; beat < beats.Count; beat++)
        {
            if (beats[beat] is AnimationBeat<MapSpriteId, MapIndicatorCue>.Frame look)
                looks.Add(look);
            else if (beats[beat] is not AnimationBeat<MapSpriteId, MapIndicatorCue>.Event { Raised: MapIndicatorCue.PulseCompleted } || beat != beats.Count - 1)
                throw new InvalidDataException("The map's pulsing sign does something other than show its looks and then say it has come round, which this does not know.");
        }

        // The first look, cut short the first time; the rest; and the first again as the pulse comes round to it.
        List<TimelineStepData> steps = [Step(looks[0].Shown, new MapIndicatorPulse().player.UpdatesLeft)];
        foreach (AnimationBeat<MapSpriteId, MapIndicatorCue>.Frame look in looks.Skip(1))
            steps.Add(Step(look.Shown, look.Duration));
        TimelineStepData round = Step(looks[0].Shown, looks[0].Duration);
        if (cue is not null)
            round.Cues = [cue];
        steps.Add(round);
        return new TimelineData { Steps = steps, LoopsTo = 1 };
    }

    /// <summary>
    /// The markers of <paramref name="area"/>'s map on the map of a saved game: each missile, energy and map station
    /// once the cell it stands in has been explored, and the ship where it landed, always.
    /// </summary>
    private List<AreaMarkerData> SaveMapMarkers(ScreenContent screens, AreaId area, string folder)
    {
        // In the old order of drawing: the missile stations, the energy stations, the map stations, then the ship.
        List<AreaMarkerData> markers =
        [
            .. StationMarkers(screens, area, MapStationKind.Missile, MapSpriteScreen.FileSelect, folder),
            .. StationMarkers(screens, area, MapStationKind.Energy, MapSpriteScreen.FileSelect, folder),
            .. StationMarkers(screens, area, MapStationKind.Map, MapSpriteScreen.FileSelect, folder),
        ];
        if (MapLandmarks.ShowsGunship(area))
        {
            Position16<MapPixels> at = screens.Maps.Landmarks.Get(MapLandmarkDefinitions.Gunship);
            const int cell = GameplayHudDefinitions.MinimapSquarePixels;
            markers.Add(MapMarker(MapSpriteId.MarkerGunship, at, at.X / cell, at.Y / cell, AreaMarkerShows.Always, MapSpriteScreen.FileSelect, folder));
        }

        return markers;
    }

    /// <summary>The markers of <paramref name="area"/>'s stations of a kind, each shown once the cell it stands in has been explored, in the colours of <paramref name="screen"/>.</summary>
    private IEnumerable<AreaMarkerData> StationMarkers(ScreenContent screens, AreaId area, MapStationKind kind, MapSpriteScreen screen, string folder)
    {
        MapSpriteId sprite = kind switch
        {
            MapStationKind.Missile => MapSpriteId.StationMissile,
            MapStationKind.Energy => MapSpriteId.StationEnergy,
            MapStationKind.Map => MapSpriteId.StationMap,
            _ => throw new InvalidDataException($"No map marks a station of the kind {kind}."),
        };
        return MapStationDiscoveryRules.Get(area, kind)
            .Select(rule => MapMarker(sprite, screens.Maps.Stations.Get(rule.Id), rule.Cell.X, rule.Cell.Y, AreaMarkerShows.Explored, screen, folder));
    }

    /// <summary>A map's marker that shows <paramref name="sprite"/> in the colours <paramref name="screen"/> draws markers in, its picture written under <paramref name="folder"/>.</summary>
    private AreaMarkerData MapMarker(MapSpriteId sprite, Position16<MapPixels> at, int column, int row, AreaMarkerShows when, MapSpriteScreen screen, string folder)
    {
        string frame = MapSpriteDefinitions.Names[sprite];
        (int _, int _, int originX, int originY) = _sheets.SpriteSize(SpriteSheetId.MapSprites, frame);
        return new AreaMarkerData
        {
            Column = column, Row = row,
            Picture = _sheets.WriteSprite(
                _tree, SpriteSheetId.MapSprites, frame, $"{folder}/{EngineSheets.FileName(frame)}.png",
                MapSpriteShades.Drawn(screen, MapSpriteColouring.Markers).Key),
            X = at.X - originX, Y = at.Y - originY, When = when,
        };
    }

    /// <summary>
    /// The entry point a game saved at <paramref name="station"/> resumes at in the Godot game: the marker the room
    /// generator places for it, the ship's among them.
    /// </summary>
    private static string SavedEntryPoint(LoadStation station) => "At" + station.Name;

    /// <summary>The words each area's name spells on the world map, a line to each row of cells.</summary>
    private static readonly IReadOnlyDictionary<ZebesArea, string[]> WorldWords = new Dictionary<ZebesArea, string[]>
    {
        [ZebesArea.Crateria] = ["CRATERIA"],
        [ZebesArea.Brinstar] = ["BRINSTAR"],
        [ZebesArea.Norfair] = ["NORFAIR"],
        [ZebesArea.WreckedShip] = ["WRECKED", "SHIP"],
        [ZebesArea.Maridia] = ["MARIDIA"],
        [ZebesArea.Tourian] = ["TOURIAN"],
    };

    /// <summary>Writes the map of where a saved game was saved.</summary>
    private void WriteSaveMap()
    {
        const string folder = "menus/save_map", areaFolder = folder + "/areas";
        ScreenContent screens = _cartridge.Maps.Game;
        MapFraming framing = MapFramingDefinitions.FileSelect;

        // Each area's map as this screen colours it, with what it lays over the cells.
        // VARIA's map draws this one in the pause screen's colours, as it does the pause screen's map (#3032).
        WriteAreaMaps(
            screens, areaFolder, PauseMapLook(),
            (area, revealedBy) => AreaMapLabels(screens, area, revealedBy, MapSpriteScreen.FileSelect, areaFolder + "/labels"),
            area => AreaIds.IsZebes(area) ? SaveMapMarkers(screens, area, areaFolder + "/markers") : []);

        // A map sprite in one of this screen's colourings, with where its corner lies when it is drawn at a place.
        PlacedPictureData Sprite(MapSpriteId sprite, MapSpriteColouring colouring, int x, int y)
        {
            string frame = MapSpriteDefinitions.Names[sprite];
            (int _, int _, int originX, int originY) = _sheets.SpriteSize(SpriteSheetId.MapSprites, frame);
            var at = new PlacedPictureData { X = x - originX, Y = y - originY };
            at.Picture = _sheets.WriteSprite(
                _tree, SpriteSheetId.MapSprites, frame, $"{folder}/{EngineSheets.FileName(frame)}_{Named(colouring)}.png",
                MapSpriteShades.Drawn(MapSpriteScreen.FileSelect, colouring).Key);
            return at;
        }

        // A map sprite of words, coloured letters in a dark outline, in one of this screen's colourings: the outline is the
        // picture and the words are written over it, a line to each row of cells (#4829). The outline is drawn about each
        // letter where the cartridge put it, so each name has a lettering of its own, which lays it out just so.
        PlacedPictureData WordedSprite(MapSpriteId sprite, MapSpriteColouring colouring, int x, int y, string[] lines)
        {
            string frame = MapSpriteDefinitions.Names[sprite];
            (int width, int height, int originX, int originY) = _sheets.SpriteSize(SpriteSheetId.MapSprites, frame);
            int rows = (height + Cell - 1) / Cell / lines.Length;
            (string picture, List<PlacedWordsData> words) = CutWords(SpriteSheetId.MapSprites, frame,
                $"{folder}/{EngineSheets.FileName(frame)}_{Named(colouring)}.png",
                [.. lines.Select((line, at) => new WordArt(0, at * rows, (width + Cell - 1) / Cell, rows, line, LetterInk.AllButDarkest, $"save_map_{Slug(line)}", $"save_map_label_{Slug(line)}", ClearUnder: true))],
                MapSpriteShades.Drawn(MapSpriteScreen.FileSelect, colouring).Key);
            return new PlacedPictureData { X = x - originX, Y = y - originY, Picture = picture, Words = words };
        }

        var areas = new Dictionary<string, SaveMapAreaData>(StringComparer.Ordinal);
        var frames = new Dictionary<string, PlacedPictureData>(StringComparer.Ordinal);
        foreach (ZebesArea zebes in Enum.GetValues<ZebesArea>())
        {
            AreaId area = AreaIds.Area(zebes);
            string name = Named(area);
            Offset16<ScreenPixels> labelAt = screens.Maps.Labels.Get(zebes);
            PlacedPictureData lit = WordedSprite(MapSpriteDefinitions.WorldLabels[zebes], MapSpriteColouring.Labels, labelAt.X, labelAt.Y, WorldWords[zebes]);
            PlacedPictureData dim = WordedSprite(MapSpriteDefinitions.WorldLabels[zebes], MapSpriteColouring.DimLabels, labelAt.X, labelAt.Y, WorldWords[zebes]);
            FileSelectMapWindowMotion reveal = FileSelectMapWindowMotions.Get(zebes);
            areas[name] = new SaveMapAreaData
            {
                Backdrop = Colour(screens.Backdrops.World(area)),
                // The planet and the area's glow over it, each a whole picture in the colours this area gives the planet.
                Foreground = _sheets.WriteSprite(
                    _tree, ScreenPictureSheetDefinitions.AreaMapForegrounds[area], AreaMapPictures.WorldForegroundFrame, $"{folder}/world_{name}_foreground.png"),
                Glow = _sheets.WriteSprite(
                    _tree, ScreenPictureSheetDefinitions.AreaMapBackgrounds[area], AreaMapPictures.WorldBackgroundFrame, $"{folder}/world_{name}_glow.png"),
                Label = new SaveMapLabelData
                {
                    X = lit.X, Y = lit.Y,
                    Lit = lit.Picture, Dim = dim.Picture, LitWords = lit.Words, DimWords = dim.Words,
                },
                // The window onto the area's map opens from its name: how long its edges move, and how far each
                // moves an update, in 65536ths of a pixel.
                LabelAt = Place(labelAt.X, labelAt.Y),
                Reveal = new SaveMapRevealData
                {
                    Updates = reveal.MovingUpdates, Left = reveal.Left.RawValue, Right = reveal.Right.RawValue,
                    Top = reveal.Top.RawValue, Bottom = reveal.Bottom.RawValue,
                },
            };

            // The frame of the area's map lies as far up the screen as the old game scrolls it; one the assets
            // lists as showing nothing has no picture.
            // Its name and its legend are written over it (#4829).
            string roomFrame = AreaMapPictures.RoomFrameName(area);
            (string framePicture, List<PlacedWordsData> frameWords) = CutWords(SpriteSheetId.RoomMapPictures, roomFrame, $"{folder}/frame_{name}.png",
                [.. CellWordsOf(MapPictureSheets.RoomMapSubjects(_cartridge.Maps).Single(subject => subject.Name == roomFrame), "save_map", "map_frame")]);
            frames[name] = new PlacedPictureData
            {
                Picture = framePicture, Words = frameWords,
                X = 0, Y = -FileSelectMapDefinitions.RoomFrameVerticalScroll,
            };
        }

        // The places a game can be saved at that this map marks, by the entry point a game saved there resumes at.
        var stations = new Dictionary<string, SaveStationData>(StringComparer.Ordinal);
        foreach (LoadStation station in LoadStationDefinitions.Usable.Where(MapSaveMarkers.IsMarked))
        {
            Position16<MapPixels> marker = screens.Maps.SaveMarkers.Get(station), anchor = FileSelectMapLoadAnchors.Get(station);
            stations[SavedEntryPoint(station)] = new SaveStationData
            {
                X = marker.X, Y = marker.Y, Anchor = Place(anchor.X, anchor.Y),
            };
        }

        ScrollingMapData map = ScrollingMap<ScrollingMapData>(framing);
        PlacedPictureData backing = Sprite(MapSpriteId.IndicatorBacking, MapSpriteColouring.Markers, 0, 0);

        // The load's fade takes a level an update from full, so its length is the number of levels.
        if (FileSelectMapDefinitions.LoadFadeFrames != DisplayBrightness.StepsFromBlackToFull)
            throw new InvalidDataException("The old load from the map fades for other than one update a level of brightness, which the Godot screen fades by.");
        _tree.WriteData("menus/save_map.json", new SaveMapData
        {
            FadeLevels = DisplayBrightness.StepsFromBlackToFull,
            Entry = new SaveMapEntryData
            {
                BlackUpdates = FileSelectMapDefinitions.EntryBlackHoldUpdates,
                Left = FileSelectMapDefinitions.EntryWindowLeft, Right = FileSelectMapDefinitions.EntryWindowRight,
                Top = FileSelectMapDefinitions.EntryWindowTop, Speed = FileSelectMapDefinitions.EntryWindowSpeed,
            },
            World = new SaveMapWorldData
            {
                Title = WordedSprite(
                    MapSpriteId.WorldTitle, MapSpriteColouring.Labels, FileSelectMapDefinitions.WorldTitlePosition.X, FileSelectMapDefinitions.WorldTitlePosition.Y,
                    ["PLANET ZEBES"]),
                Order = [.. FileSelectMapAreaOrder.Labels.Select(zebes => Named(AreaIds.Area(zebes)))],
                Areas = areas,
            },
            Room = new SaveMapRoomData
            {
                Backdrop = Colour(screens.Backdrops.Menus),
                Frames = frames,
                Map = map,
                AreaFolder = areaFolder,
                Highlight = MapHighlight(screens),
                Arrows = MapArrows(screens, framing, folder),
                Marker = new SaveMapMarkerData
                {
                    Backing = backing,
                    // Each time the pulse comes round, the backing shows or hides.
                    Pulse = MapIndicatorPulse(MapSpriteScreen.FileSelect, folder, "completed"),
                },
            },
            Return = new SaveMapReturnData
            {
                SetupUpdates = FileSelectMapDefinitions.ReturnSetupFrames,
                Inset = FileSelectMapDefinitions.ReturnWindowInset,
                FewerUpdates = FileSelectMapDefinitions.ReturnWindowTimerReduction,
            },
            Load = new SaveMapLoadData
            {
                PreludeUpdates = FileSelectMapDefinitions.LoadPreludeFrames,
                BlackUpdates = FileSelectMapDefinitions.LoadBlackFrames,
            },
            Stations = stations,
            Sounds = new SaveMapSoundsData
            {
                Confirm = EngineNames.Sound(SamusSound.MenuConfirm),
                Expand = EngineNames.Sound(SamusSound.MapExpand),
                Return = EngineNames.Sound(SamusSound.MapReturn),
                Scroll = EngineNames.Sound(SamusSound.MapScroll),
                Highlight = EngineNames.Sound(RoomSound.PauseBeep),
            },
        }.Serialize());
    }
}
