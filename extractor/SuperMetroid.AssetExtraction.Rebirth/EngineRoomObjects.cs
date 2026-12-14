using SuperMetroid.Core.Rooms.LevelData;
using SuperMetroid.AssetExtraction.SheetFamilies;
using SuperMetroid.AssetExtraction.Rooms;
using SuperMetroid.Core.Spatial;
using SuperMetroid.Core.Rooms.RoomObjects;
using SuperMetroid.Core.Assets;

namespace SuperMetroid.AssetExtraction.Engine;

/// <summary>
/// The pictures of the things the old game draws into a room with the room's own blocks: door caps, gates, stations.
/// The assets keep each as cells of blocks, so the same thing looks as the room's set of graphics draws those
/// blocks. A picture is therefore written once for every set of graphics, into a folder named for the set, and named
/// by one path that has the Godot game's placeholder for the room's set in it. An item's looks are not of the room
/// (#4923): each is written once, in one look (<see cref="SheetPicture"/>, <see cref="OnePicture"/>).
/// </summary>
internal sealed partial class EngineRoomObjects
{
    /// <summary>The width and height of a block, in pixels.</summary>
    internal const int Block = 16;

    /// <summary>What stands in a picture's path for the set of graphics a room is drawn with, as the Godot game reads it.</summary>
    internal const string GraphicsPlaceholder = "{graphics}";

    private readonly EngineAssetTree _tree;
    private readonly EngineSheets _sheets;
    private readonly RoomObjectFramePictures _frames;
    private readonly IReadOnlyList<string> _graphicsSets;

    /// <summary>
    /// The emission maps written of all their frame's cells (<see cref="WriteEmission"/>), by the frame, the frame they are
    /// measured against, and their folder: the same in every set each time, as the sets are given once, so written once.
    /// </summary>
    private readonly HashSet<(string Directory, string Frame, string OtherDirectory, string OtherFrame, string Folder)> _emissions = [];

    /// <summary>The room objects' pictures, of the frames <paramref name="frames"/>, for the sets of graphics <paramref name="graphicsSets"/>.</summary>
    internal EngineRoomObjects(EngineAssetTree tree, EngineSheets sheets, RoomObjectFramePictures frames, IReadOnlyList<string> graphicsSets)
    {
        _tree = tree;
        _sheets = sheets;
        _frames = frames;
        _graphicsSets = graphicsSets;
    }

    /// <summary>The name of a set of graphics as the Godot game's files write it: a layout's "graphics" and the folder of its pictures.</summary>
    internal static string GraphicsName(string graphicsSet) => EngineSheets.FileName(graphicsSet);

    /// <summary>
    /// The pixels of one block of a set of graphics, mirrored as asked: the part of it behind a room's things and the
    /// part in front, as one picture. None for a block the set does not draw.
    /// </summary>
    /// <remarks>Drawn once and shared (<see cref="EngineSheets.BlockPixels"/>): read, never changed.</remarks>
    internal static RgbaPixel[]? BlockPixels(EngineSheets sheets, string graphicsSet, int block, bool mirroredAcross, bool mirroredDown) =>
        sheets.BlockPixels(new EngineSheets.BlockDrawing(graphicsSet, BlockFrame(block), InFront: false, mirroredAcross, mirroredDown));

    /// <summary>Draws what <see cref="BlockPixels"/> gives, for the picture named <paramref name="frame"/>.</summary>
    internal static RgbaPixel[]? DrawPixels(EngineSheets sheets, string graphicsSet, string frame, bool mirroredAcross, bool mirroredDown)
    {
        const string family = AssetFamilyNames.RoomBlockSheetDirectoryName;
        RgbaPixel[]? behind = sheets.FramePixels(family, graphicsSet, frame, Block, Block);
        RgbaPixel[]? front = sheets.FramePixels(family, graphicsSet, $"{frame}^front", Block, Block);
        if (behind is null && front is null)
            return null;
        var pixels = new RgbaPixel[Block * Block];
        for (int y = 0; y < Block; y++)
        {
            for (int x = 0; x < Block; x++)
            {
                int from = (mirroredDown ? Block - 1 - y : y) * Block + (mirroredAcross ? Block - 1 - x : x);
                pixels[y * Block + x] = front is not null && front[from].A != 0 ? front[from] : behind is not null ? behind[from] : default;
            }
        }

        return pixels;
    }

    /// <summary>
    /// The region of each pixel of a named picture of a set of graphics, a block in size and mirrored as asked, as
    /// <see cref="BlockPixels"/> lays its part in front over its part behind. Null for a set whose sheet tells no
    /// regions apart, and for a picture the set does not draw.
    /// </summary>
    /// <remarks>Found once and shared (<see cref="EngineSheets.BlockRegions"/>): read, never changed.</remarks>
    internal static int[]? NamedBlockRegions(EngineSheets sheets, string graphicsSet, string frame, bool mirroredAcross, bool mirroredDown) =>
        sheets.BlockRegions(new EngineSheets.BlockDrawing(graphicsSet, frame, InFront: false, mirroredAcross, mirroredDown));

    /// <summary>Finds what <see cref="NamedBlockRegions"/> gives.</summary>
    internal static int[]? DrawRegions(EngineSheets sheets, string graphicsSet, string frame, bool mirroredAcross, bool mirroredDown)
    {
        const string family = AssetFamilyNames.RoomBlockSheetDirectoryName;
        if (!sheets.HasRegions(family, graphicsSet))
            return null;
        RgbaPixel[]? behind = sheets.FramePixels(family, graphicsSet, frame, Block, Block);
        RgbaPixel[]? front = sheets.FramePixels(family, graphicsSet, $"{frame}^front", Block, Block);
        if (behind is null && front is null)
            return null;
        int[]? behindRegions = sheets.FrameRegions(family, graphicsSet, frame, Block, Block);
        int[]? frontRegions = sheets.FrameRegions(family, graphicsSet, $"{frame}^front", Block, Block);
        var regions = new int[Block * Block];
        for (int y = 0; y < Block; y++)
        {
            for (int x = 0; x < Block; x++)
            {
                int from = (mirroredDown ? Block - 1 - y : y) * Block + (mirroredAcross ? Block - 1 - x : x);
                regions[y * Block + x] = front is not null && front[from].A != 0 ? frontRegions![from] : behind is not null ? behindRegions![from] : 0;
            }
        }

        return regions;
    }

    /// <summary>
    /// The pixels of the part of a named picture of a set of graphics that lies in front of a room's things, a block
    /// in size and mirrored as asked. Null for a picture with no such part, or whose such part shows nothing.
    /// </summary>
    /// <remarks>Drawn once and shared (<see cref="EngineSheets.BlockPixels"/>): read, never changed.</remarks>
    internal static RgbaPixel[]? NamedBlockFrontPixels(EngineSheets sheets, string graphicsSet, string frame, bool mirroredAcross, bool mirroredDown) =>
        sheets.BlockPixels(new EngineSheets.BlockDrawing(graphicsSet, frame, InFront: true, mirroredAcross, mirroredDown));

    /// <summary>Draws what <see cref="NamedBlockFrontPixels"/> gives.</summary>
    internal static RgbaPixel[]? DrawFrontPixels(EngineSheets sheets, string graphicsSet, string frame, bool mirroredAcross, bool mirroredDown)
    {
        const string family = AssetFamilyNames.RoomBlockSheetDirectoryName;
        RgbaPixel[]? front = sheets.FramePixels(family, graphicsSet, $"{frame}^front", Block, Block);
        if (front is null || Array.TrueForAll(front, pixel => pixel.A == 0))
            return null;
        var pixels = new RgbaPixel[Block * Block];
        for (int y = 0; y < Block; y++)
        {
            for (int x = 0; x < Block; x++)
                pixels[y * Block + x] = front[(mirroredDown ? Block - 1 - y : y) * Block + (mirroredAcross ? Block - 1 - x : x)];
        }

        return pixels;
    }

    /// <summary>
    /// The region of each pixel of the part <see cref="NamedBlockFrontPixels"/> gives. Null for a set whose sheet
    /// tells no regions apart, and for a picture with no such part.
    /// </summary>
    /// <remarks>Found once and shared (<see cref="EngineSheets.BlockRegions"/>): read, never changed.</remarks>
    internal static int[]? NamedBlockFrontRegions(EngineSheets sheets, string graphicsSet, string frame, bool mirroredAcross, bool mirroredDown) =>
        sheets.BlockRegions(new EngineSheets.BlockDrawing(graphicsSet, frame, InFront: true, mirroredAcross, mirroredDown));

    /// <summary>Finds what <see cref="NamedBlockFrontRegions"/> gives.</summary>
    internal static int[]? DrawFrontRegions(EngineSheets sheets, string graphicsSet, string frame, bool mirroredAcross, bool mirroredDown)
    {
        const string family = AssetFamilyNames.RoomBlockSheetDirectoryName;
        if (!sheets.HasRegions(family, graphicsSet) || sheets.FrameRegions(family, graphicsSet, $"{frame}^front", Block, Block) is not { } front)
            return null;
        var regions = new int[Block * Block];
        for (int y = 0; y < Block; y++)
        {
            for (int x = 0; x < Block; x++)
                regions[y * Block + x] = front[(mirroredDown ? Block - 1 - y : y) * Block + (mirroredAcross ? Block - 1 - x : x)];
        }

        return regions;
    }

    /// <summary>The name on a set's sheet of the picture of the block numbered <paramref name="block"/>.</summary>
    internal static string BlockFrame(int block) => $"block {block}";

    /// <summary>
    /// Writes one named picture of the sets of graphics, a block in size, once, as <paramref name="folder"/>/<paramref name="name"/>,
    /// and returns its path: the same picture wherever it is shown, whatever set the room is drawn with (#4923). Not every
    /// set has every such picture (an item's own is only in the sets of the rooms the cartridge places it in), and the sets
    /// that have it may colour it apart: it is the look most of them draw (<see cref="MostDrawn"/>).
    /// </summary>
    /// <param name="picture">The picture's name on the sets' sheets.</param>
    /// <param name="folder">The folder of the asset tree it goes in.</param>
    /// <param name="name">The name of the picture's file.</param>
    /// <exception cref="InvalidDataException">No set of graphics has the picture.</exception>
    internal string SheetPicture(string picture, string folder, string name)
    {
        const string family = AssetFamilyNames.RoomBlockSheetDirectoryName;
        string path = $"{folder}/{EngineSheets.FileName(name)}.png";
        if (_tree.Holds(path))
            return path;
        var drawn = new List<(string GraphicsSet, RgbaPixel[] Pixels)>();
        foreach (string graphicsSet in _graphicsSets)
        {
            RgbaPixel[]? behind = _sheets.FramePixels(family, graphicsSet, picture, Block, Block);
            RgbaPixel[]? front = _sheets.FramePixels(family, graphicsSet, $"{picture}^front", Block, Block);
            if (behind is null && front is null)
                continue;
            var pixels = new RgbaPixel[Block * Block];
            for (int index = 0; index < pixels.Length; index++)
                pixels[index] = front is not null && front[index].A != 0 ? front[index] : behind is not null ? behind[index] : default;
            drawn.Add((graphicsSet, pixels));
        }

        if (drawn.Count == 0)
            throw new InvalidDataException($"No set of graphics has the picture {picture}.");
        (string set, RgbaPixel[] chosen) = MostDrawn(drawn, each => each.Pixels);
        _tree.WritePicture(path, Block, Block, chosen, PictureSource.Cut(family, set, picture));
        return path;
    }

    /// <summary>
    /// Of the looks <paramref name="drawn"/> gives of one picture, a set of graphics each, the one the most sets draw alike,
    /// by <paramref name="pixelsOf"/>; of looks drawn by as many, the first set's, in the sets' order.
    /// </summary>
    private static T MostDrawn<T>(IReadOnlyList<T> drawn, Func<T, RgbaPixel[]> pixelsOf) =>
        drawn.GroupBy(each => Convert.ToHexString(System.Runtime.InteropServices.MemoryMarshal.AsBytes(pixelsOf(each).AsSpan())), StringComparer.Ordinal)
            .MaxBy(alike => alike.Count())!.First();

    /// <summary>
    /// Writes the picture of one frame once, as <paramref name="folder"/>/<paramref name="frame"/>, with the part drawn in
    /// front beside it where there is one, and returns its path: the same picture wherever it is shown, whatever set the
    /// room is drawn with (#4923). The frame is drawn from each set's blocks, which colour it apart: it is the look most
    /// sets that draw any of it draw (<see cref="MostDrawn"/>). Its top-left corner is that of the frame's leftmost and
    /// topmost cell.
    /// </summary>
    /// <param name="directory">Where the assets keep the frame.</param>
    /// <param name="frame">The frame.</param>
    /// <param name="folder">The folder of the asset tree it goes in.</param>
    /// <exception cref="InvalidDataException">No set of graphics draws any of the frame.</exception>
    internal string OnePicture(string directory, string frame, string folder)
    {
        string path = $"{folder}/{EngineSheets.FileName(frame)}.png";
        if (_tree.Holds(path))
            return path;
        IReadOnlyDictionary<Offset16<RoomBlocks>, RoomBlockAppearance> cells = Cells(directory, frame);
        (int firstColumn, int firstRow, int columns, int rows) = Bounds(directory, frame);
        int length = columns * Block * rows * Block;
        var drawn = new List<(RgbaPixel[] Canvas, RgbaPixel[] Front, bool HasFront, RgbaPixel[] Both)>();
        foreach (string graphicsSet in _graphicsSets)
        {
            var canvas = new RgbaPixel[length];
            var front = new RgbaPixel[length];
            bool hasFront = DrawBlocks(cells, frame, graphicsSet, null, firstColumn, firstRow, columns, canvas, front);
            if (Array.TrueForAll(canvas, pixel => pixel.A == 0))
                continue;
            drawn.Add((canvas, front, hasFront, [.. canvas, .. front]));
        }

        if (drawn.Count == 0)
            throw new InvalidDataException($"No set of graphics draws any of the room object frame {frame}.");
        (RgbaPixel[] chosen, RgbaPixel[] chosenFront, bool chosenHasFront, _) = MostDrawn(drawn, each => each.Both);
        _tree.WritePicture(path, columns * Block, rows * Block, chosen, PictureSource.Made("a room object laid from its blocks, in the look most sets of graphics draw it"));
        if (chosenHasFront && chosenFront.Any(pixel => pixel.A != 0))
            _tree.WriteMap(EngineAssetTree.FrontPath(path), columns * Block, rows * Block, chosenFront, PictureSource.Made("the front part of a room object, laid from its blocks' front parts"));
        return path;
    }

    /// <summary>The cells of the frame named <paramref name="frame"/> among those kept under <paramref name="directory"/>.</summary>
    /// <exception cref="InvalidDataException">No such frame is kept there.</exception>
    private IReadOnlyDictionary<Offset16<RoomBlocks>, RoomBlockAppearance> Cells(string directory, string frame) => _frames.Picture(directory, frame).Cells;

    /// <summary>
    /// The blocks a frame covers, counted from the block its object is placed on: the leftmost and topmost, and how
    /// many across and down. Only the cells <paramref name="wanted"/> picks out are counted, where it is given.
    /// </summary>
    internal (int Left, int Top, int Columns, int Rows) Bounds(string directory, string frame, Func<int, int, bool>? wanted = null)
    {
        var at = Cells(directory, frame).Keys.Select(cell => (cell.X, cell.Y))
            .Where(cell => wanted is null || wanted(cell.X, cell.Y)).ToList();
        if (at.Count == 0)
            throw new InvalidDataException($"The room object frame {frame} has none of the cells asked for.");
        int left = at.Min(cell => cell.X), top = at.Min(cell => cell.Y);
        return (left, top, at.Max(cell => cell.X) - left + 1, at.Max(cell => cell.Y) - top + 1);
    }

    /// <summary>
    /// Writes the picture of one frame for every set of graphics, under <paramref name="folder"/>, and returns the one
    /// path that names them all. The picture's top-left corner is that of the frame's leftmost and topmost cell; a
    /// cell with no block shows nothing, and so does a block a set of graphics does not draw.
    /// </summary>
    /// <param name="directory">Where the assets keep the frame.</param>
    /// <param name="frame">The frame.</param>
    /// <param name="folder">The folder of the asset tree its pictures go under.</param>
    /// <param name="wanted">Which of its cells to draw, by how far across and down from the object's block; all of them when not given.</param>
    /// <param name="name">The picture's name, where it is not the frame's.</param>
    /// <param name="over">
    /// Something drawn over its blocks and under the part of them that the cartridge draws in front: its pixels, their
    /// width and height, and where their corner lies in the picture.
    /// </param>
    /// <param name="rows">How many blocks tall to make the picture at least, where that is more than its cells are.</param>
    internal string Picture(
        string directory, string frame, string folder, Func<int, int, bool>? wanted = null, string? name = null,
        (RgbaPixel[] Pixels, int Width, int Height, int Left, int Top)? over = null, int rows = 0)
    {
        IReadOnlyDictionary<Offset16<RoomBlocks>, RoomBlockAppearance> cells = Cells(directory, frame);
        (int firstColumn, int firstRow, int columns, int rowsOfCells) = Bounds(directory, frame, wanted);
        rows = Math.Max(rows, rowsOfCells);
        name = EngineSheets.FileName(name ?? frame);
        foreach (string graphicsSet in _graphicsSets)
        {
            string path = $"{folder}/{GraphicsName(graphicsSet)}/{name}.png";
            if (_tree.Holds(path))
                continue;
            var canvas = new RgbaPixel[columns * Block * rows * Block];

            // The part of its blocks that the cartridge draws in front of what stands in the room is written beside
            // the picture, as a tile's is, for the Godot game to draw there.
            var front = new RgbaPixel[canvas.Length];
            bool hasFront = DrawBlocks(cells, frame, graphicsSet, wanted, firstColumn, firstRow, columns, canvas, front);

            if (over is { } drawn)
            {
                if (drawn.Left < 0 || drawn.Top < 0 || drawn.Left + drawn.Width > columns * Block || drawn.Top + drawn.Height > rows * Block)
                    throw new InvalidDataException($"What is drawn over the room object frame {frame} does not lie inside it.");
                for (int y = 0; y < drawn.Height; y++)
                {
                    for (int x = 0; x < drawn.Width; x++)
                    {
                        RgbaPixel pixel = drawn.Pixels[y * drawn.Width + x];
                        if (pixel.A == 0)
                            continue;
                        // It lies over the blocks and under their front part, which is written beside the picture
                        // as it is: where the cartridge draws one of its sprites of the ordinary standing.
                        canvas[(drawn.Top + y) * columns * Block + drawn.Left + x] = pixel;
                    }
                }
            }

            _tree.WritePicture(path, columns * Block, rows * Block, canvas, PictureSource.Made("a room object laid from its blocks and the sprites drawn over them"));
            if (hasFront && front.Any(pixel => pixel.A != 0))
                _tree.WriteMap(EngineAssetTree.FrontPath(path), columns * Block, rows * Block, front, PictureSource.Made("the front part of a room object, laid from its blocks' front parts"));
        }

        return $"{folder}/{GraphicsPlaceholder}/{name}.png";
    }

    /// <summary>
    /// Draws a frame's blocks, in one set of graphics, onto <paramref name="canvas"/>, <paramref name="columns"/>
    /// blocks wide from the frame's cell at <paramref name="firstColumn"/> and <paramref name="firstRow"/>, and the
    /// part of them drawn in front of what stands in the room onto <paramref name="front"/>; whether there was any.
    /// </summary>
    private bool DrawBlocks(
        IReadOnlyDictionary<Offset16<RoomBlocks>, RoomBlockAppearance> cells, string frame, string graphicsSet, Func<int, int, bool>? wanted, int firstColumn, int firstRow, int columns,
        RgbaPixel[] canvas, RgbaPixel[] front)
    {
        bool hasFront = false;
        foreach ((Offset16<RoomBlocks> place, RoomBlockAppearance shown) in cells)
        {
            if (wanted is not null && !wanted(place.X, place.Y))
                continue;
            if (shown.Shows == RoomBlockShown.Nothing)
                continue;
            int block = shown.Block;
            bool across = (shown.Mirroring & BlockMirroring.Horizontal) != 0, down = (shown.Mirroring & BlockMirroring.Vertical) != 0;
            if (BlockPixels(_sheets, graphicsSet, block, across, down) is not { } pixels)
                continue;
            int left = (place.X - firstColumn) * Block, top = (place.Y - firstRow) * Block;
            for (int y = 0; y < Block; y++)
                pixels.AsSpan(y * Block, Block).CopyTo(canvas.AsSpan((top + y) * columns * Block + left, Block));
            if (NamedBlockFrontPixels(_sheets, graphicsSet, BlockFrame(block), across, down) is { } inFront)
            {
                for (int y = 0; y < Block; y++)
                    inFront.AsSpan(y * Block, Block).CopyTo(front.AsSpan((top + y) * columns * Block + left, Block));
                hasFront = true;
            }
        }

        return hasFront;
    }

    /// <summary>
    /// Writes, beside the picture of <paramref name="frame"/> under <paramref name="folder"/> in every set of graphics,
    /// its emission map (<see cref="EngineAssetTree.EmissionPath"/>): the picture's own pixels within its glowing
    /// surface, clear everywhere else (the experiment of #3999). The surface is found by its shape, the same in every
    /// set that draws the frame in the same shape: the pixels that differ from <paramref name="otherFrame"/> of
    /// <paramref name="otherDirectory"/>, the same object in another colour drawn the same size cell for cell (a door
    /// cap and the cap in another colour in the same pose), in every such set that draws both and where any differ. A
    /// set may colour more than the surface differently (the save station's caps differ over their metal band too),
    /// and only what differs in all of them is the surface. Sets that draw the frame in another shape (Ceres's own
    /// smaller floor and ceiling caps) are measured apart: measured with the rest, their shape cut every other set's
    /// surface down to its middle. A set that draws the frame and not the other colour (a floor's blue cap in a set
    /// with no grey floor cap, the grey one drawn as nothing) tells nothing of the surface, measured against nothing,
    /// but takes its map from the sets of its shape all the same; with none of its shape measured, it has no map. A
    /// set where both are drawn and nothing differs (Ceres's side caps) has no map.
    /// Only the cells <paramref name="wanted"/> names are drawn, where it names any, as for its picture.
    /// </summary>
    internal void WriteEmission(string directory, string frame, string otherDirectory, string otherFrame, string folder, Func<int, int, bool>? wanted = null)
    {
        if (wanted is null && !_emissions.Add((directory, frame, otherDirectory, otherFrame, folder)))
            return;
        IReadOnlyDictionary<Offset16<RoomBlocks>, RoomBlockAppearance> cells = Cells(directory, frame), otherCells = Cells(otherDirectory, otherFrame);
        (int firstColumn, int firstRow, int columns, int rows) = Bounds(directory, frame, wanted);
        (int otherColumn, int otherRow, int otherColumns, int otherRows) = Bounds(otherDirectory, otherFrame, wanted);
        if (otherColumns != columns || otherRows != rows)
            throw new InvalidDataException($"The room object frame {frame} and its look in another colour {otherFrame} are not the same size.");
        string name = EngineSheets.FileName(frame);
        int length = columns * Block * rows * Block;

        // Each set's picture, whether it draws the other colour at all, and which of its pixels differ from it.
        var drawn = new List<(string GraphicsSet, RgbaPixel[] Lit, bool OtherDrawn, bool[] Differs)>();
        foreach (string graphicsSet in _graphicsSets)
        {
            var lit = new RgbaPixel[length];
            var other = new RgbaPixel[length];
            DrawBlocks(cells, frame, graphicsSet, wanted, firstColumn, firstRow, columns, lit, new RgbaPixel[length]);
            DrawBlocks(otherCells, otherFrame, graphicsSet, wanted, otherColumn, otherRow, columns, other, new RgbaPixel[length]);
            if (!lit.Any(pixel => pixel.A != 0))
                continue;
            bool[] differs = [.. Enumerable.Range(0, length).Select(i => lit[i].A != 0 && !lit[i].Equals(other[i]))];
            drawn.Add((graphicsSet, lit, other.Any(pixel => pixel.A != 0), differs));
        }

        // Each shape's surface: what differs in every set of that shape that draws both colours where anything does.
        foreach (var shaped in drawn.GroupBy(set => string.Concat(set.Lit.Select(pixel => pixel.A != 0 ? '1' : '0'))))
        {
            var measured = shaped.Where(set => set.OtherDrawn && set.Differs.Any(each => each)).ToList();
            if (measured.Count == 0)
                continue;
            bool[] surface = [.. Enumerable.Range(0, length).Select(i => measured.All(set => set.Differs[i]))];
            foreach ((string graphicsSet, RgbaPixel[] lit, _, _) in shaped.Where(set => !set.OtherDrawn || set.Differs.Any(each => each)))
            {
                string path = $"{folder}/{GraphicsName(graphicsSet)}/{name}.png";
                var emission = new RgbaPixel[length];
                for (int i = 0; i < length; i++)
                {
                    if (surface[i])
                        emission[i] = lit[i];
                }

                _tree.WriteMap(EngineAssetTree.EmissionPath(path), columns * Block, rows * Block, emission, PictureSource.Made("what of a room object gives off light, from its picture"));
            }
        }
    }
}
