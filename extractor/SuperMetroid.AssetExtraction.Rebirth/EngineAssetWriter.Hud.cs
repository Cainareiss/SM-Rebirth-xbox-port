using SuperMetroid.AssetExtraction.Frontend.Map;
using SuperMetroid.AssetExtraction.Hud;
using SuperMetroid.Core;
using SuperMetroid.Core.Assets;
using SuperMetroid.Core.Audio;
using SuperMetroid.Core.Escape;
using SuperMetroid.Core.Escape.Artwork;
using SuperMetroid.Core.Frontend.Artwork;
using SuperMetroid.Core.Frontend.Map;
using SuperMetroid.Core.Hud;
using SuperMetroid.Core.Frontend.Map.Artwork;
using SuperMetroid.Core.Hud.Artwork;
using SuperMetroid.Core.Map;
using SuperMetroid.Core.Progression;
using SuperMetroid.Core.Spatial;

namespace SuperMetroid.AssetExtraction.Engine;

/// <summary>What is shown over play: the strip across the top of the screen, the escape's countdown, and the areas' maps.</summary>
public sealed partial class EngineAssetWriter
{
    /// <summary>Writes the HUD's data file and pictures, and each area's map as the HUD and as the pause screen show it.</summary>
    private void WriteHud()
    {
        const string folder = "hud";
        ScreenContent screens = _cartridge.Maps.Game;
        GameplayHudPresentation hud = screens.GameplayHud;
        string Picture(HudImage image) => _sheets.WriteSprite(_tree, SpriteSheetId.PauseHud, image.FrameName, $"{folder}/{EngineSheets.FileName(image.FrameName)}.png");
        static Point Corner(PlacedHudImage placed) => At(placed.Corner.X, placed.Corner.Y);

        // Its background is the old game's top row and the rows under it, as one picture.
        (RgbaPixel[] top, int topWidth, int topHeight) = _sheets.SpritePixels(SpriteSheetId.PauseHud, GameplayHudPresentation.TopRow.Image.FrameName);
        (RgbaPixel[] rest, int restWidth, int restHeight) = _sheets.SpritePixels(SpriteSheetId.PauseHud, GameplayHudPresentation.Template.Image.FrameName);
        if (topWidth != restWidth || GameplayHudPresentation.TopRow.Corner != default || GameplayHudPresentation.Template.Corner != new Position16<ScreenPixels>(0, topHeight))
            throw new InvalidDataException("The HUD's top row and the rows under it do not lie one over the other, as this takes them to.");
        var template = new RgbaPixel[topWidth * (topHeight + restHeight)];
        top.CopyTo(template, 0);
        rest.CopyTo(template, top.Length);
        _tree.WritePicture(folder + "/template.png", topWidth, topHeight + restHeight, template, PictureSource.Made("the HUD's template: the pause HUD sheet's top row over the rows under it"));

        var digits = new List<string>();
        var ammoDigits = new List<string>();
        for (int numeral = 0; numeral < GameplayHudDefinitions.Numerals; numeral++)
        {
            digits.Add(Picture(new HudEnergyDigitImage(numeral)));
            ammoDigits.Add(Picture(new HudAmmoDigitImage(numeral)));
        }

        var tankPlaces = new List<Point>();
        for (int tank = 0; tank < GameplayHudDefinitions.EnergyTankCount; tank++)
            tankPlaces.Add(Corner(hud.EnergyTank(tank, HudEnergyTank.Full)));

        // Where a count's first digit goes: the old game lays a count of nothing out from there. VARIA's max ammo
        // display (#3031) widens a count of two digits to three, a digit to the left, once it reaches a hundred.
        HudCounterData Counter(HudAmmoCounter counter)
        {
            PlacedHudImage[] placed = [.. hud.Ammo(counter, 0)];
            return new HudCounterData { X = placed[0].Corner.X, Y = placed[0].Corner.Y, Digits = placed.Length, MostDigits = MaxAmmoDigits };
        }

        // An icon she has shows over the background, lit when it is what she has selected.
        (string Selects, HudIcon Icon)[] selectable =
        [
            ("missiles", HudIcon.Missile), ("super_missiles", HudIcon.SuperMissile), ("power_bombs", HudIcon.PowerBomb),
            ("grapple_beam", HudIcon.Grapple), ("xray_scope", HudIcon.XRay),
        ];
        // VARIA's max ammo display (#3031): an ammunition's cell shows the most she can carry in small digits on its top
        // row, its icon redrawn one row high on the row under, and the count under that. The small digits lie from the
        // icon's left, as many as the icon is wide, and a third a digit further left from a hundred.
        var icons = new Dictionary<string, HudIconData>(StringComparer.Ordinal);
        var maxCounters = new Dictionary<string, HudCounterData>(StringComparer.Ordinal);
        foreach ((string selects, HudIcon icon) in selectable)
        {
            PlacedHudImage plain = hud.Icon(icon, added: true, HudIconShade.Deselected)
                ?? throw new InvalidDataException($"The HUD shows nothing for {icon} when she has it.");
            PlacedHudImage lit = hud.Icon(icon, added: true, HudIconShade.Selected)
                ?? throw new InvalidDataException($"The HUD shows nothing for {icon} when it is selected.");
            var at = new HudIconData { X = plain.Corner.X, Y = plain.Corner.Y };
            if (VariaMaxAmmoDisplay.Icons.Contains(icon))
            {
                int width = VariaMaxAmmoDisplay.IconTiles(icon).Count;
                maxCounters[selects] = new HudCounterData
                {
                    X = plain.Corner.X,
                    Y = plain.Corner.Y,
                    Digits = width,
                    MostDigits = MaxAmmoDigits,
                };
                at.Y = plain.Corner.Y + MaxAmmoDigitWidth;
                at.Picture = Picture(new HudMaxAmmoIconImage(icon, HudIconShade.Deselected));
                at.SelectedPicture = Picture(new HudMaxAmmoIconImage(icon, HudIconShade.Selected));
            }
            else
            {
                at.Picture = Picture(plain.Image);
                at.SelectedPicture = Picture(lit.Image);
            }

            icons[selects] = at;
        }

        var maxDigits = new List<string>();
        var selectedMaxDigits = new List<string>();
        for (int numeral = 0; numeral < GameplayHudDefinitions.Numerals; numeral++)
        {
            maxDigits.Add(Picture(new HudMaxAmmoDigitImage(numeral, HudIconShade.Deselected)));
            selectedMaxDigits.Add(Picture(new HudMaxAmmoDigitImage(numeral, HudIconShade.Selected)));
        }

        PlacedHudImage full = hud.AutoReserve(HudReserveIndicator.Filled);
        var reserve = new HudReserveData { X = full.Corner.X, Y = full.Corner.Y };
        reserve.Full = Picture(full.Image);
        reserve.Empty = Picture(hud.AutoReserve(HudReserveIndicator.Empty).Image);
        reserve.Cleared = Picture(hud.AutoReserve(HudReserveIndicator.Cleared).Image);

        PlacedHudImage hidden = hud.MinimapCell(default, MinimapHiddenCell.Instance);

        // The countdown: its label and digits lie about one place, each by the point of its picture the old game puts there.
        EscapeTimerPresentation timer = screens.EscapeTimer;
        Point TimerAt(EscapeTimerAnchor anchor, EscapeTimerGlyph glyph)
        {
            (int _, int _, int originX, int originY) = _sheets.SpriteSize(SpriteSheetId.EscapeTimer, EscapeTimerComposition.FrameName(glyph));
            return At(timer.anchors[anchor].X - originX, timer.anchors[anchor].Y - originY);
        }

        EscapeTimerGlyph nought = EscapeTimerComposition.DigitGlyph(0);

        var data = new HudValues();
        data.AreaFolder = folder + "/areas";
        data.Template = folder + "/template.png";
        data.Digits = digits;
        data.AmmoDigits = ammoDigits;
        data.TankFull = Picture(new HudEnergyTankImage(HudEnergyTank.Full));
        data.TankEmpty = Picture(new HudEnergyTankImage(HudEnergyTank.Empty));
        data.TankPlaces = tankPlaces;
        data.EnergyAt = Corner(hud.EnergyCount(0).First());
        data.Counters = new(StringComparer.Ordinal)
        {
            ["missiles"] = Counter(HudAmmoCounter.Missiles),
            ["super_missiles"] = Counter(HudAmmoCounter.SuperMissiles),
            ["power_bombs"] = Counter(HudAmmoCounter.PowerBombs),
        };
        data.Icons = icons;
        data.MaxCounters = maxCounters;
        data.MaxDigits = maxDigits;
        data.SelectedMaxDigits = selectedMaxDigits;
        data.AutoReserve = reserve;
        data.MinimapAt = Corner(hidden);
        data.MinimapBacking = Picture(hidden.Image);
        // TIME, and the marks of its minutes and seconds under it, are written over the label's outline (#4829); the
        // figures are a lettering of their own, a figure every step of the timer's.
        string labelFrame = EscapeTimerComposition.FrameName(EscapeTimerGlyph.Label);
        (string label, List<PlacedWordsData> labelWords) = CutWords(SpriteSheetId.EscapeTimer, labelFrame, $"{folder}/timer_{EngineSheets.FileName(labelFrame)}.png",
        [
            new WordArt(0, 0, 3, 1, "TIME", LetterInk.AllButDarkest, "hud_timer_time", "hud_timer", ClearUnder: true),
            new WordArt(2, 1, 1, 1, "\u2032", LetterInk.AllButDarkest, "hud_timer_minutes", "hud_timer", ClearUnder: true),
            new WordArt(5, 1, 1, 1, "\u2033", LetterInk.AllButDarkest, "hud_timer_seconds", "hud_timer", ClearUnder: true),
        ]);
        string figures = CellLettering(SpriteSheetId.EscapeTimer, [.. Enumerable.Range(0, 10).Select(digit => EscapeTimerComposition.FrameName(EscapeTimerComposition.DigitGlyph(digit)))],
            "0123456789", $"{folder}/timer_figures", timer.DigitSpacing);
        data.Timer = new HudTimerData
        {
            Label = label,
            LabelWords = labelWords,
            LabelAt = TimerAt(EscapeTimerAnchor.Label, EscapeTimerGlyph.Label),
            Figures = figures,
            MinutesAt = TimerAt(EscapeTimerAnchor.Minutes, nought),
            SecondsAt = TimerAt(EscapeTimerAnchor.Seconds, nought),
            HundredthsAt = TimerAt(EscapeTimerAnchor.Centiseconds, nought),
            DigitSpacing = timer.DigitSpacing,
        };
        _tree.WriteData("hud/hud.json", data.Serialize());

        // The map as the HUD shows it, VARIA's tiles in the HUD's colours, and as the pause screen does, in VARIA's.
        CheckMapsNeverWrap();
        RgbaPixel[] HudCell(VariaMapTile tile, MinimapShade shade)
        {
            (RgbaPixel[] pixels, int width, int height) = _sheets.SpritePixels(SpriteSheetId.PauseHud, new HudVariaMinimapCellImage(tile, shade).FrameName);
            if (width != VariaMap.TilePixels || height != VariaMap.TilePixels)
                throw new InvalidDataException($"The HUD's picture of the map tile {tile.Name} is {width} by {height}, not {VariaMap.TilePixels} square.");
            return pixels;
        }

        // Both maps draw the doors alike (#4522).
        Func<AreaId, List<AreaMarkerData>> doors = DoorMarkers();
        WriteAreaMaps(
            screens, folder + "/areas",
            new AreaMapLook(
                tile => HudCell(tile, MinimapShade.Explored), tile => VariaMap.MinimapUnexplored(tile, HudCell(tile, MinimapShade.Unexplored)),
                tile => HudCell(tile, MinimapShade.SamusLocation),
                mark => Picture(new HudVariaMinimapMarkImage(mark)),
                VariaMap.MinimapFillPixels),
            null, doors);
        WriteAreaMaps(
            screens, "areas", PauseMapLook(),
            (area, revealedBy) => AreaMapLabels(screens, area, revealedBy, MapSpriteScreen.Pause, "areas/labels"),
            // The map stations' signs are the cartridge's pause map's ($82:B672, #4801); VARIA's tiles show the save
            // stations and those that refill her.
            area => [.. doors(area), .. StationMarkers(screens, area, MapStationKind.Map, MapSpriteScreen.Pause, "areas/markers")]);
    }

    /// <summary>
    /// How the pause screen and the map of a saved game draw an area's map: VARIA's tiles in its colours, explored and
    /// not yet, and the item marks in the colour of its explored tiles' marks.
    /// </summary>
    private AreaMapLook PauseMapLook()
    {
        string Mark(VariaMapMark mark) => _pauseMarks.GetOrAdd(mark, _ => new Lazy<string>(() =>
        {
            string path = $"areas/marks/{EngineSheets.FileName(mark.ToString())}.png";
            _tree.WritePicture(path, VariaMap.TilePixels, VariaMap.TilePixels, VariaMap.PauseMarkPixels(mark), PictureSource.Made($"VARIA's map mark {mark}, drawn in its colours"));
            return path;
        })).Value;

        return new AreaMapLook(tile => VariaMap.PausePixels(tile, explored: true), tile => VariaMap.PausePixels(tile, explored: false), null, Mark, VariaMap.PauseFillPixels);
    }

    /// <summary>
    /// The pictures of the item marks the pause screen's map and the saved game's both show (<see cref="PauseMapLook"/>),
    /// each drawn once by whichever map first asks.
    /// </summary>
    private readonly System.Collections.Concurrent.ConcurrentDictionary<VariaMapMark, Lazy<string>> _pauseMarks = new();

    /// <summary>
    /// How one of the maps draws an area: each of VARIA's tiles explored, not yet explored, and, where it shows it
    /// otherwise, as the cell Samus is in; the file of each item mark's picture; and where each tile shows its fill.
    /// </summary>
    private sealed partial record AreaMapLook(
        Func<VariaMapTile, RgbaPixel[]> Explored, Func<VariaMapTile, RgbaPixel[]> Unexplored, Func<VariaMapTile, RgbaPixel[]>? Here, Func<VariaMapMark, string> Mark,
        Func<VariaMapTile, RgbaPixel[]> Fill);

    /// <summary>
    /// The colour an explored cell's fill shows in where it is not the look's own: a room whose heat burns Samus red
    /// (#4524), a cell its area's map station does not reveal green, as a secret (#4525). Both are Metroid: Zero
    /// Mission's, sampled from the owner's picture of its map (the owner's, 2026-12-04). A secret heated cell is a secret.
    /// A cell lying fully underwater blue (#4541): the cartridge's own map blue, pause palette $B6:F000 line 3 colour 1,
    /// $44E5, the fill it gives a cell its map station revealed that is not yet explored ("just reuse the original cart
    /// blue", the owner's, 2026-12-04). A secret underwater cell is a secret too.
    /// </summary>
    private const string HeatedFill = "f0654b", SecretFill = "45ad5e", UnderwaterFill = "29398b";

    /// <summary>
    /// Where every item lies on the map: for each area, each cell holding items and the names the items are
    /// remembered taken under, as the room generator names them (<c>tools/godot-rooms/objects.py</c>).
    /// </summary>
    private static Dictionary<AreaId, Dictionary<Position16<MapTiles>, SortedSet<string>>> ItemCells()
    {
        var cells = new Dictionary<AreaId, Dictionary<Position16<MapTiles>, SortedSet<string>>>();
        foreach ((SuperMetroid.Core.Rooms.RoomDefinition room, SuperMetroid.Core.World.RoomStates.RoomStateSettings state) in EngineLayouts.States())
        {
            foreach (SuperMetroid.Core.Rooms.RoomObjects.RoomObjectPlacement placement in state.ObjectPopulation.Placements.ToArray())
            {
                if (placement.Setup is not SuperMetroid.Core.Rooms.RoomObjects.CollectibleSetup collectible)
                    continue;
                var place = new Position16<MapTiles>(
                    room.MapPosition.X + placement.Block.X / BlocksPerScreen, room.MapPosition.Y + placement.Block.Y / BlocksPerScreen);
                if (!cells.TryGetValue(room.Area, out Dictionary<Position16<MapTiles>, SortedSet<string>>? area))
                    cells[room.Area] = area = [];
                if (!area.TryGetValue(place, out SortedSet<string>? items))
                    area[place] = items = new SortedSet<string>(StringComparer.Ordinal);
                items.Add(EngineSheets.FileName(collectible.Collected.Location.Name));
            }
        }

        return cells;
    }

    /// <summary>How many blocks across and down a room's screen is, which a cell of the map is.</summary>
    private const int BlocksPerScreen = 16;

    /// <summary>
    /// Each area's cells covered by a room whose heat burns Samus: a room any of whose versions, entered by any door,
    /// starts the heat colour effect. The map draws their fill red (#4524).
    /// </summary>
    private static Dictionary<AreaId, HashSet<Position16<MapTiles>>> HeatedCells()
    {
        var cells = new Dictionary<AreaId, HashSet<Position16<MapTiles>>>();
        foreach (IGrouping<SuperMetroid.Core.Rooms.RoomDefinition, (SuperMetroid.Core.Rooms.RoomDefinition Room, SuperMetroid.Core.World.RoomStates.RoomStateSettings State)> room in EngineLayouts.States().GroupBy(placed => placed.Room))
        {
            if (!room.Any(placed => (placed.State.Fx?.Effects ?? []).Any(effect => effect.ColourEffects.Contains(SuperMetroid.Core.Fx.ColourEffects.ColourEffectId.SamusInHeat))))
                continue;
            if (!cells.TryGetValue(room.Key.Area, out HashSet<Position16<MapTiles>>? area))
                cells[room.Key.Area] = area = [];
            for (int down = 0; down < room.Key.Size.Y; down++)
            {
                for (int across = 0; across < room.Key.Size.X; across++)
                    area.Add(new Position16<MapTiles>(room.Key.MapPosition.X + across, room.Key.MapPosition.Y + down));
            }
        }

        return cells;
    }

    /// <summary>How many lines down a room's screen is, which a cell of the map is.</summary>
    private const int LinesPerScreen = 256;

    /// <summary>
    /// Each area's cells lying fully underwater (#4541): cells of a room every version of which, entered by any door,
    /// fills with water, every line of the cell below the water's surface at the highest it reaches, its tide at its
    /// peak and a moving level at the higher of its two lines. A version entered by a door that shows no effect, or one
    /// that is not water, leaves none of the room's cells underwater.
    /// </summary>
    private static Dictionary<AreaId, HashSet<Position16<MapTiles>>> UnderwaterCells()
    {
        var cells = new Dictionary<AreaId, HashSet<Position16<MapTiles>>>();
        foreach (IGrouping<SuperMetroid.Core.Rooms.RoomDefinition, (SuperMetroid.Core.Rooms.RoomDefinition Room, SuperMetroid.Core.World.RoomStates.RoomStateSettings State)> room in EngineLayouts.States().GroupBy(placed => placed.Room))
        {
            int? highest = HighestWater(room.Select(placed => placed.State));
            if (highest is not { } surface)
                continue;
            if (!cells.TryGetValue(room.Key.Area, out HashSet<Position16<MapTiles>>? area))
                cells[room.Key.Area] = area = [];
            for (int down = 0; down < room.Key.Size.Y; down++)
            {
                if (down * LinesPerScreen < surface)
                    continue;
                for (int across = 0; across < room.Key.Size.X; across++)
                    area.Add(new Position16<MapTiles>(room.Key.MapPosition.X + across, room.Key.MapPosition.Y + down));
            }
        }

        return cells;
    }

    /// <summary>
    /// The highest line, from the room's top, the water's surface reaches in any of <paramref name="states"/>, entered by
    /// any door; null when one of them can show no water.
    /// </summary>
    private static int? HighestWater(IEnumerable<SuperMetroid.Core.World.RoomStates.RoomStateSettings> states)
    {
        int? highest = null;
        foreach (SuperMetroid.Core.World.RoomStates.RoomStateSettings state in states)
        {
            if (state.Fx is not { } selection)
                return null;
            // The effects its doors select, and the one any other door shows, which may be none.
            foreach (SuperMetroid.Core.Fx.RoomEffectDefinition? effect in selection.Effects.Append(selection.Select(null)))
            {
                if (effect is not { Type: SuperMetroid.Core.Fx.RoomFxType.Water, LiquidStartLevel: { } start, Liquid: { } liquid })
                    return null;
                int level = Math.Min(start, effect.LiquidTargetLevel ?? start);
                int tide = liquid.Tide == SuperMetroid.Core.Fx.LiquidTide.None ? 0 : SuperMetroid.Core.Fx.LiquidTideDefinitions.Motions[liquid.Tide].PeakPixels;
                highest = Math.Min(highest ?? int.MaxValue, level - tide);
            }
        }

        return highest;
    }

    /// <summary>The most digits a count of VARIA's max ammo display (#3031) shows, and how wide a digit is.</summary>
    private const int MaxAmmoDigits = 3, MaxAmmoDigitWidth = 8;

    /// <summary>
    /// Checks that nothing of the old game's maps reaches across their left and right edges. The old map wraps: a
    /// column past its right edge is the column as far from its left, in what is explored and in the little map of
    /// the HUD. The Godot maps do not, and need not while no room's screens pass the map's edges and no cell of a
    /// map lies within the little map's reach of the left or right edge, which is so of the game's own maps.
    /// </summary>
    /// <exception cref="InvalidDataException">A room or a cell of a map would be seen across the map's edge.</exception>
    private static void CheckMapsNeverWrap()
    {
        foreach (SuperMetroid.Core.Rooms.RoomDefinition room in EngineLayouts.States().Select(state => state.Room).Distinct())
        {
            if (room.MapPosition.X < 0 || room.MapPosition.Y < 0 || room.MapPosition.X + room.Size.X > AreaMapSize.WidthInMapTiles
                || room.MapPosition.Y + room.Size.Y > AreaMapSize.HeightInMapTiles)
            {
                throw new InvalidDataException($"The room {room.Name} runs past the edge of its area's map, where the old map wraps and the Godot map does not.");
            }
        }

        int reach = MinimapGrid.Reach.X;
        foreach (AreaId id in AreaIds.All)
        {
            foreach (Position16<MapTiles> place in VariaMap.Cells(id).Keys)
            {
                if (place.X < reach || place.X >= AreaMapSize.WidthInMapTiles - reach)
                    throw new InvalidDataException($"The map of {id} has a cell in column {place.X}, which the old little map shows from across the map's edge and the Godot one does not.");
            }
        }
    }

    /// <summary>
    /// Writes every area's map, VARIA's (#3032): its cells and the tile each shows, which of them the area's map station
    /// does not reveal, the sheets of small pictures its cells are drawn from, explored, unexplored and, where the look
    /// has them, as the cell Samus is in, and a marker on each cell holding items (#3041): VARIA's circle while one is
    /// still to be taken, its dot once all are.
    /// </summary>
    private void WriteAreaMaps(ScreenContent screens, string folder, AreaMapLook look, Func<AreaId, string, List<AreaLabelData>>? labels, Func<AreaId, List<AreaMarkerData>>? markers)
    {
        Dictionary<AreaId, Dictionary<Position16<MapTiles>, SortedSet<string>>> itemCells = ItemCells();
        Dictionary<AreaId, HashSet<Position16<MapTiles>>> heatedCells = HeatedCells();
        Dictionary<AreaId, HashSet<Position16<MapTiles>>> underwaterCells = UnderwaterCells();
        string remaining = look.Mark(VariaMapMark.Remaining), found = look.Mark(VariaMapMark.Found);
        foreach (AreaId id in AreaIds.All)
        {
            IAreaMapView map = screens.Get(id);
            IReadOnlyDictionary<Position16<MapTiles>, VariaMapTile> shown = VariaMap.Cells(id);
            string name = Named(id);
            var cells = new List<AreaCellData>();
            var kinds = new List<VariaMapTile>();
            foreach ((Position16<MapTiles> place, VariaMapTile tile) in shown.OrderBy(cell => cell.Key.Y).ThenBy(cell => cell.Key.X))
            {
                if (!kinds.Contains(tile))
                    kinds.Add(tile);
                var entry = new AreaCellData { Column = place.X, Row = place.Y, Shows = tile.Name };
                bool heatedHere = heatedCells.TryGetValue(id, out HashSet<Position16<MapTiles>>? heated) && heated.Contains(place);
                bool underwater = underwaterCells.TryGetValue(id, out HashSet<Position16<MapTiles>>? flooded) && flooded.Contains(place);
                if (heatedHere && underwater)
                    throw new InvalidDataException($"The map of {id} has the cell at column {place.X}, row {place.Y} both heated and fully underwater; which fill it shows is not decided (#4541).");
                if (!VariaMap.IsRevealed(id, place))
                {
                    entry.Secret = true;
                    entry.Fill = SecretFill;
                }
                else if (heatedHere)
                {
                    entry.Fill = HeatedFill;
                }
                else if (underwater)
                {
                    entry.Fill = UnderwaterFill;
                }

                // The low piece of a sloped hallway's floor has the hallway's other half in the cell above it: the
                // cartridge explores that cell with it.
                if (map.Cell(place).Slope is MapCellSlope.RightwardFloorLow or MapCellSlope.LeftwardFloorLow)
                    entry.ExploresAbove = true;
                cells.Add(entry);
            }

            // Each cell holding items is marked, as its cell shows; a cell VARIA's map does not draw is the data's mistake.
            var marked = new List<AreaMarkerData>();
            foreach ((Position16<MapTiles> place, SortedSet<string> items) in itemCells.GetValueOrDefault(id, []).OrderBy(cell => cell.Key.Y).ThenBy(cell => cell.Key.X))
            {
                if (!shown.ContainsKey(place))
                    throw new InvalidDataException($"The items {string.Join(", ", items)} lie in the cell {place} of {id}, which VARIA's map does not draw.");
                var mark = new AreaMarkerData { X = place.X * VariaMap.TilePixels, Y = place.Y * VariaMap.TilePixels };
                mark.Column = place.X;
                mark.Row = place.Y;
                mark.Picture = remaining;
                mark.Facts = [.. items.Select(item => item)];
                mark.ChangedPicture = found;
                marked.Add(mark);
            }

            // An area with no map (the station above Zebes) still has a file, of no cells.
            const int size = VariaMap.TilePixels;
            var tiles = new Dictionary<string, TilePlaceData>(StringComparer.Ordinal);
            for (int kind = 0; kind < kinds.Count; kind++)
                tiles[kinds[kind].Name] = new TilePlaceData { Column = kind, Row = 0 };
            string Sheet(string shade, Func<VariaMapTile, RgbaPixel[]> drawn)
            {
                string path = $"{folder}/{name}_{shade}.png";
                int across = Math.Max(1, kinds.Count);
                var strip = new RgbaPixel[across * size * size];
                for (int kind = 0; kind < kinds.Count; kind++)
                {
                    RgbaPixel[] pixels = drawn(kinds[kind]);
                    for (int y = 0; y < size; y++)
                        pixels.AsSpan(y * size, size).CopyTo(strip.AsSpan((y * across + kind) * size, size));
                }

                _tree.WritePicture(path, across * size, size, strip, PictureSource.Made($"a strip of an area map's tiles, each drawn in VARIA's {shade} colours"));
                return path;
            }

            // The fact the Godot engine's map station records for the area it is in.
            string revealedBy = $"map revealed: {name}";
            var data = new AreaData
            {
                Name = name,
                RevealedBy = revealedBy,
                Sheet = Sheet("explored", look.Explored),
                UnexploredSheet = Sheet("unexplored", look.Unexplored),
                FillSheet = Sheet("fill", look.Fill),
            };
            if (look.Here is not null)
                data.HereSheet = Sheet("here", look.Here);
            data.TileSize = size;
            data.Doorway = new AreaDoorwayData { From = VariaMap.DoorwayFrom, Length = VariaMap.DoorwayPixels };
            data.Tiles = tiles;
            data.Cells = cells;
            if (markers?.Invoke(id) is { Count: > 0 } others)
                marked.AddRange(others);

            if (marked.Count > 0)
                data.Markers = marked;
            if (labels?.Invoke(id, revealedBy) is { Count: > 0 } laid)
                data.Labels = laid;
            _tree.WriteData($"{folder}/{name}.json", data.Serialize());
        }
    }
}
