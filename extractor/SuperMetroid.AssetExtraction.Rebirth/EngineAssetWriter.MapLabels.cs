using SuperMetroid.Core;
using SuperMetroid.Core.Assets;
using SuperMetroid.Core.Progression;
using SuperMetroid.Core.Frontend.Artwork;
using SuperMetroid.Core.Frontend.Map;
using SuperMetroid.Core.Frontend.Map.Artwork;
using SuperMetroid.Core.Spatial;

namespace SuperMetroid.AssetExtraction.Engine;

/// <summary>
/// What the old map screens lay over an area's map beside its cells: a sign where each great boss is, crossed out
/// once it is beaten, and the name of the area each elevator leads to.
/// </summary>
public sealed partial class EngineAssetWriter
{
    /// <summary>The words each elevator's destination spells on the map, a line to each row of cells.</summary>
    private static readonly IReadOnlyDictionary<MapSpriteId, string[]> ElevatorWords = new Dictionary<MapSpriteId, string[]>
    {
        [MapSpriteId.ElevatorCrateria] = ["CRATERIA"],
        [MapSpriteId.ElevatorBrinstar] = ["BRINSTAR"],
        [MapSpriteId.ElevatorNorfair] = ["NORFAIR"],
        [MapSpriteId.ElevatorWreckedShip] = ["WRECKED", "SHIP"],
        [MapSpriteId.ElevatorMaridia] = ["MARIDIA"],
    };

    /// <summary>The outline and the words of each elevator's destination, by the outline's path: drawn once, however many elevators lead there.</summary>
    private readonly Dictionary<string, (string Picture, List<PlacedWordsData> Words)> _elevatorLabels = new(StringComparer.Ordinal);

    /// <summary>
    /// The labels of <paramref name="area"/>'s map. A boss's sign shows once the area's map is had, as
    /// <paramref name="revealedBy"/> records, until the boss is beaten; then its cross and its sign in other colours
    /// show. An elevator's destination shows once the map is had.
    /// </summary>
    /// <param name="screens">The extracted screens.</param>
    /// <param name="area">The area.</param>
    /// <param name="revealedBy">The fact that the area's map is had.</param>
    /// <param name="screen">The screen the map is shown on, whose colours the labels are in.</param>
    /// <param name="folder">The folder the labels' pictures are written under.</param>
    private List<AreaLabelData> AreaMapLabels(ScreenContent screens, AreaId area, string revealedBy, MapSpriteScreen screen, string folder)
    {
        MapLandmarkPositions places = screens.Maps.Landmarks;
        var labels = new List<AreaLabelData>();

        // A map sprite in one of its colourings, written once, and where its corner lies when it is drawn at a place.
        AreaLabelData Label(MapSpriteId sprite, MapSpriteColouring colouring, Position16<MapPixels> at)
        {
            string frame = MapSpriteDefinitions.Names[sprite];
            (int _, int _, int originX, int originY) = _sheets.SpriteSize(SpriteSheetId.MapSprites, frame);
            string picture = _sheets.WriteSprite(
                _tree, SpriteSheetId.MapSprites, frame, $"{folder}/{EngineSheets.FileName(frame)}_{Named(colouring)}.png",
                MapSpriteShades.Drawn(screen, colouring).Key);
            return new AreaLabelData { X = at.X - originX, Y = at.Y - originY, Picture = picture };
        }

        foreach (MapBossMarker marker in MapLandmarks.BossMarkers(area))
        {
            Position16<MapPixels> at = places.Get(marker.Id);
            string defeated = EngineSheets.FileName(marker.Boss.ToString()) + "_defeated";
            AreaLabelData alive = Label(MapSpriteId.MarkerBoss, MapSpriteColouring.Markers, at);
            alive.When = revealedBy;
            alive.Unless = defeated;
            labels.Add(alive);
            AreaLabelData cross = Label(MapSpriteId.MarkerDefeatedBoss, MapSpriteColouring.Markers, at);
            cross.When = defeated;
            labels.Add(cross);
            AreaLabelData beaten = Label(MapSpriteId.MarkerBoss, MapSpriteColouring.DefeatedBossMarker, at);
            beaten.When = defeated;
            labels.Add(beaten);
        }

        // The station above Zebes has no elevators to name.
        if (!AreaIds.IsZebes(area, out ZebesArea zebes))
            return labels;
        // An elevator's destination is its words, coloured letters in a dark outline: the outline is the picture, the
        // letters are written over it (#4829), each name in a lettering of its own, which lays it out as the outline is.
        foreach (MapElevatorLabel elevator in MapLandmarks.Elevators(zebes))
        {
            MapSpriteId sprite = MapLandmarks.ElevatorPicture(elevator.Destination);
            string frame = MapSpriteDefinitions.Names[sprite];
            (int width, int _, int originX, int originY) = _sheets.SpriteSize(SpriteSheetId.MapSprites, frame);
            string path = $"{folder}/{EngineSheets.FileName(frame)}_{Named(MapSpriteColouring.Labels)}.png";
            if (!_elevatorLabels.TryGetValue(path, out (string Picture, List<PlacedWordsData> Words) label))
            {
                _elevatorLabels[path] = label = CutWords(SpriteSheetId.MapSprites, frame, path,
                    [.. ElevatorWords[sprite].Select((line, row) => new WordArt(0, row, width / Cell, 1, line, LetterInk.AllButDarkest, $"map_{Slug(line)}", $"map_label_{Slug(line)}", ClearUnder: true))],
                    MapSpriteShades.Drawn(screen, MapSpriteColouring.Labels).Key);
            }

            Position16<MapPixels> at = places.Get(elevator.Id);
            labels.Add(new AreaLabelData { X = at.X - originX, Y = at.Y - originY, Picture = label.Picture, Words = label.Words, When = revealedBy });
        }

        return labels;
    }
}
