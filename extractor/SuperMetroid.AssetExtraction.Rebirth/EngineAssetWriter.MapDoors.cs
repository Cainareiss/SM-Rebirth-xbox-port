using SuperMetroid.AssetExtraction.Frontend.Map;
using SuperMetroid.Core.Assets;
using SuperMetroid.Core.Map;
using SuperMetroid.Core.Progression;
using SuperMetroid.Core.Rooms;
using SuperMetroid.Core.Rooms.Doors;
using SuperMetroid.Core.Rooms.RoomObjects;
using SuperMetroid.Core.Spatial;
using SuperMetroid.Core.World.RoomStates;

namespace SuperMetroid.AssetExtraction.Engine;

/// <summary>The doors on the maps (#3032), as Metroid: Zero Mission draws them (#4522).</summary>
public sealed partial class EngineAssetWriter
{
    /// <summary>
    /// The colours of the doors on the maps: each its cap's strongest colour, so that a door on the map is the colour of
    /// the door it marks. The grey cap has no strong colour; its body's grey is taken.
    /// </summary>
    private static readonly RgbaPixel BlueDoor = new(57, 115, 231), GreyDoor = new(156, 107, 123),
        RedDoor = new(181, 0, 49), GreenDoor = new(140, 239, 16), YellowDoor = new(255, 181, 0);

    /// <summary>One half of a door on a map: on an edge of a cell of an area's map.</summary>
    private readonly partial record struct DoorHalfPlace(AreaId Area, int Column, int Row, AreaCellEdge Edge);

    /// <summary>
    /// The maps' doors (#3032, #4522): every door with a cap, a half of it in each of the two cells its wall divides
    /// (<c>VariaMap.DoorHalf</c>), shown once its cell has been explored. A door is blue: where the level holds a
    /// blue cap, and where a door into the room shuts a blue cap behind Samus. A door locked for good until opened, a
    /// red, green or yellow one, a grey one that stays open once opened, or one behind an eye (grey), is drawn in its
    /// lock's colour over its blue until it is opened; a grey door shut again on each visit is drawn as the blue door
    /// it is between visits. A half is drawn only on a cell the map draws.
    /// </summary>
    private Func<AreaId, List<AreaMarkerData>> DoorMarkers()
    {
        var blue = new HashSet<DoorHalfPlace>();
        var locks = new Dictionary<(DoorHalfPlace Place, string Picture, string Unless), AreaMarkerData>();

        void Blue(RoomDefinition room, Position16<RoomBlocks> block, ColoredDoorOrientation way)
        {
            foreach (DoorHalfPlace half in Halves(room, block, way))
                blue.Add(half);
        }

        void Locked(RoomDefinition room, Position16<RoomBlocks> block, ColoredDoorOrientation way, RgbaPixel colour, string colourName, DoorLock locked)
        {
            if (locked.Persistence != DoorOpeningPersistence.Persistent)
                throw new InvalidDataException($"The door {locked.Door.Name} is shut again on each visit; the map draws such a door's lock only where it is a grey door's.");
            Blue(room, block, way);
            string unless = EngineSheets.FileName(locked.Door.Name);
            foreach (DoorHalfPlace half in Halves(room, block, way))
            {
                string picture = DoorHalfPicture(colourName, colour, half.Edge);
                locks.TryAdd((half, picture, unless), DoorHalfMarker(half, picture, unless));
            }
        }

        foreach ((RoomDefinition room, RoomStateSettings state) in EngineLayouts.States())
        {
            foreach ((Position16<RoomBlocks> block, ColoredDoorOrientation way) in Layouts.BlueCapsOf(room, state))
                Blue(room, block, way);
            foreach (DoorDefinition door in Layouts.DoorsOutOf(room, state))
            {
                // A closing door is a door of its room only where its cap stands on the screen Samus arrives on: one the
                // old door data puts on another screen, on a block of plain wall, is none, and the room has it only while
                // entered that way (the room generator's rule, #3732). Green Brinstar's main shaft's door to its own right
                // side has its cap a screen short of the door, and the map showed a doorway in the wall there (#4583).
                if (door.Orientation.Closing == DoorClosingBehavior.BlueDoorCloses && door.RoomObjectBlock is { } shut
                    && shut.X / BlocksPerScreen == door.DestinationScreen.X && shut.Y / BlocksPerScreen == door.DestinationScreen.Y)
                    Blue(door.DestinationRoom, shut, Enum.Parse<ColoredDoorOrientation>(door.Orientation.Direction.ToString()));
            }

            foreach (RoomObjectPlacement placement in state.ObjectPopulation.Placements.ToArray())
            {
                switch (placement.Setup)
                {
                    case ColoredDoorSetup coloured:
                        (RgbaPixel colour, string name) = coloured.Door.Color switch
                        {
                            ColoredDoorColor.Red => (RedDoor, "red"),
                            ColoredDoorColor.Green => (GreenDoor, "green"),
                            ColoredDoorColor.Yellow => (YellowDoor, "yellow"),
                            _ => throw new InvalidDataException($"The map has no colour for a {coloured.Door.Color} door."),
                        };
                        Locked(room, placement.Block, coloured.Door.Orientation, colour, name, coloured.LockedBy);
                        break;
                    case GreyDoorSetup grey when grey.Opening.Door.Persistence == DoorOpeningPersistence.Persistent:
                        Locked(room, placement.Block, grey.Door.Orientation, GreyDoor, "grey", grey.Opening.Door);
                        break;
                    case GreyDoorSetup grey:
                        Blue(room, placement.Block, grey.Door.Orientation);
                        break;
                    case EyeDoorEyeSetup eye:
                        // The eye's door's cap begins a block above the eye.
                        Locked(room, new Position16<RoomBlocks>(placement.Block.X, placement.Block.Y - 1),
                            eye.Orientation == EyeDoorOrientation.Left ? ColoredDoorOrientation.Left : ColoredDoorOrientation.Right, GreyDoor, "grey", eye.LockedBy);
                        break;
                }
            }
        }

        // No red door of the cartridge lies in a floor; a randomizer's world may have one (#4956).
        _ = DoorHalfPicture("red", RedDoor, AreaCellEdge.Bottom);

        var doors = new Dictionary<AreaId, List<AreaMarkerData>>();
        foreach (AreaId area in AreaIds.All)
        {
            IReadOnlyDictionary<Position16<MapTiles>, VariaMapTile> shown = VariaMap.Cells(area);
            bool Drawn(DoorHalfPlace half) => half.Area == area && shown.ContainsKey(new Position16<MapTiles>(half.Column, half.Row));
            var marked = new List<AreaMarkerData>();
            foreach (DoorHalfPlace half in blue.Where(Drawn).OrderBy(half => half.Row).ThenBy(half => half.Column).ThenBy(half => half.Edge))
                marked.Add(DoorHalfMarker(half, DoorHalfPicture("blue", BlueDoor, half.Edge), ""));
            foreach (AreaMarkerData locked in locks.Where(entry => Drawn(entry.Key.Place))
                         .OrderBy(entry => entry.Key.Place.Row).ThenBy(entry => entry.Key.Place.Column).ThenBy(entry => entry.Key.Place.Edge).ThenBy(entry => entry.Key.Picture, StringComparer.Ordinal)
                         .Select(entry => entry.Value))
                marked.Add(locked);
            doors[area] = marked;
        }

        // The pause map and the HUD's each lay their own copy into their own area's file.
        // Each map that draws the doors is given markers of its own, which it may go on to change.
        return area => [.. doors[area].Select(marker =>
        {
            var copy = new AreaMarkerData();
            copy.Deserialize(marker.Serialize());
            return copy;
        })];
    }

    /// <summary>
    /// The two halves of the door whose cap is at <paramref name="block"/> of <paramref name="room"/>, facing
    /// <paramref name="way"/>: a cap facing left is in its cell's right wall, one facing up in its cell's floor.
    /// </summary>
    private static DoorHalfPlace[] Halves(RoomDefinition room, Position16<RoomBlocks> block, ColoredDoorOrientation way)
    {
        int column = room.MapPosition.X + block.X / BlocksPerScreen, row = room.MapPosition.Y + block.Y / BlocksPerScreen;
        DoorHalfPlace Half(int across, int down, AreaCellEdge edge) => new(room.Area, column + across, row + down, edge);
        return way switch
        {
            ColoredDoorOrientation.Left => [Half(0, 0, AreaCellEdge.Right), Half(1, 0, AreaCellEdge.Left)],
            ColoredDoorOrientation.Right => [Half(-1, 0, AreaCellEdge.Right), Half(0, 0, AreaCellEdge.Left)],
            ColoredDoorOrientation.Up => [Half(0, 0, AreaCellEdge.Bottom), Half(0, 1, AreaCellEdge.Top)],
            ColoredDoorOrientation.Down => [Half(0, -1, AreaCellEdge.Bottom), Half(0, 0, AreaCellEdge.Top)],
            _ => throw new ArgumentOutOfRangeException(nameof(way), way, "Undefined door facing."),
        };
    }

    /// <summary>Writes, once, the picture of a half of a door of a colour, upright in a side wall or lying in a floor or a ceiling.</summary>
    private string DoorHalfPicture(string colourName, RgbaPixel colour, AreaCellEdge edge)
    {
        bool side = edge is AreaCellEdge.Left or AreaCellEdge.Right;
        string path = $"areas/doors/{colourName}_{(side ? "side" : "floor")}.png";
        if (_doorHalvesWritten.Add(path))
        {
            _tree.WritePicture(path, side ? VariaMap.DoorHalfDeep : VariaMap.DoorHalfLong, side ? VariaMap.DoorHalfLong : VariaMap.DoorHalfDeep,
                VariaMap.DoorHalf(colour, side), PictureSource.Made($"half of a door of the map, drawn in {colourName}"));
        }

        return path;
    }

    /// <summary>The pictures of halves of doors written so far.</summary>
    private readonly HashSet<string> _doorHalvesWritten = new(StringComparer.Ordinal);

    /// <summary>The marker of a half of a door: its picture against its edge of its cell, shown once the cell is explored, hidden by <paramref name="unless"/> where it names a fact.</summary>
    private static AreaMarkerData DoorHalfMarker(DoorHalfPlace half, string picture, string unless)
    {
        int x = half.Column * VariaMap.TilePixels, y = half.Row * VariaMap.TilePixels;
        (int left, int top) = half.Edge switch
        {
            AreaCellEdge.Left => (x, y + VariaMap.DoorHalfStart),
            AreaCellEdge.Right => (x + VariaMap.TilePixels - VariaMap.DoorHalfDeep, y + VariaMap.DoorHalfStart),
            AreaCellEdge.Top => (x + VariaMap.DoorHalfStart, y),
            AreaCellEdge.Bottom => (x + VariaMap.DoorHalfStart, y + VariaMap.TilePixels - VariaMap.DoorHalfDeep),
            _ => throw new ArgumentOutOfRangeException(nameof(half), half.Edge, "Undefined cell edge."),
        };
        var marker = new AreaMarkerData { X = left, Y = top };
        marker.Column = half.Column;
        marker.Row = half.Row;
        marker.Picture = picture;
        marker.When = AreaMarkerShows.Explored;
        marker.Edge = half.Edge;
        if (unless.Length > 0)
            marker.Unless = unless;
        return marker;
    }
}
