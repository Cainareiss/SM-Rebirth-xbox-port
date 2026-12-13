using System.Security.Cryptography;
using System.Text.Json;
using Engine.Content;

namespace Engine.Tests.Content;

/// <summary>
/// A throwaway assets folder for one check, with the files the check writes into it. A picture is stored as the
/// extractor stores it: in a file named by its id, its name listed with the id in the tree's list of pictures' names
/// (<see cref="PictureNames"/>), which the library reads whole as it is made. The library is made the first time it is
/// asked for, so a check gives every picture before it reads any.
/// </summary>
public sealed class TempAssets : IDisposable
{
    /// <summary>The folder, an absolute path.</summary>
    public string Folder { get; } = Path.Combine(Path.GetTempPath(), "engine-checks", Guid.NewGuid().ToString("N"));

    /// <summary>Each picture's name given, with the file it is stored in.</summary>
    private readonly SortedDictionary<string, string> _pictures = new(StringComparer.Ordinal);

    /// <summary>Each picture's name that shows its file turned, with the turn (<see cref="PictureTurn"/>).</summary>
    private readonly Dictionary<string, PictureTurn> _turns = new(StringComparer.Ordinal);

    private ContentLibrary? _library;

    /// <summary>
    /// A new assets folder, holding no picture, and the stand-in player's and enemy's values
    /// (<see cref="Core.StandInPlayer.ValuesFile"/>, <see cref="Actors.StandInEnemy.ValuesFile"/>).
    /// </summary>
    public TempAssets()
    {
        Directory.CreateDirectory(Folder);
        WritePictureNames();
        With(Core.StandInPlayer.ValuesFile, Core.StandInPlayer.StandardValues().Serialize());
        With(Actors.StandInEnemy.ValuesFile, new Rebirth.Values.EnemyValues().Serialize());
    }

    /// <summary>
    /// A library reading the folder, made the first time it is asked for after a file is written: a library reads the
    /// folder as it is when made (<see cref="AssetTree"/>).
    /// </summary>
    public ContentLibrary Library => _library ??= new ContentLibrary(Folder);

    /// <summary>Writes a text file at <paramref name="path"/> within the folder.</summary>
    public TempAssets With(string path, string text)
    {
        if (path.EndsWith(".png", StringComparison.Ordinal))
            throw new ArgumentException($"A picture is given as its bytes (WithBytes), not as text: {path}.", nameof(path));
        string file = Path.Combine(Folder, path);
        Directory.CreateDirectory(Path.GetDirectoryName(file) ?? Folder);
        File.WriteAllText(file, text);
        _library = null;
        return this;
    }

    /// <summary>
    /// Writes a file of bytes at <paramref name="path"/> within the folder; a picture (a PNG) is stored by its id, and
    /// its name listed, as the extractor does.
    /// </summary>
    /// <exception cref="InvalidOperationException">A picture is given once the library has been made, which would not read it.</exception>
    public TempAssets WithBytes(string path, byte[] bytes)
    {
        if (path.EndsWith(".png", StringComparison.Ordinal))
        {
            if (_library is not null)
                throw new InvalidOperationException($"The picture {path} is given after the library was made, which reads the pictures' names as it is made.");
            string id = Convert.ToHexStringLower(SHA256.HashData(bytes))[..16];
            string name = path;
            path = $"pictures/{id[..2]}/{id}.png";
            Write(path, bytes);
            _pictures[name] = path;
            WritePictureNames();
            return this;
        }

        Write(path, bytes);
        return this;
    }

    /// <summary>Writes <paramref name="bytes"/> at <paramref name="path"/> within the folder.</summary>
    private void Write(string path, byte[] bytes)
    {
        string file = Path.Combine(Folder, path);
        Directory.CreateDirectory(Path.GetDirectoryName(file) ?? Folder);
        File.WriteAllBytes(file, bytes);
        _library = null;
    }

    /// <summary>
    /// Names the picture stored for <paramref name="of"/>, given before, <paramref name="name"/> as well, turned by
    /// <paramref name="turn"/>.
    /// </summary>
    /// <exception cref="InvalidOperationException">The library has been made, which would not read the name.</exception>
    public TempAssets WithTurned(string name, string of, PictureTurn turn)
    {
        if (_library is not null)
            throw new InvalidOperationException($"The picture {name} is given after the library was made, which reads the pictures' names as it is made.");
        _pictures[name] = _pictures[of];
        _turns[name] = turn;
        WritePictureNames();
        return this;
    }

    /// <summary>The file, a full path, the picture named <paramref name="name"/> is stored in.</summary>
    public string FileOf(string name) => Path.Combine(Folder, _pictures[name]);

    /// <summary>Writes the list of the pictures' names as it now is.</summary>
    private void WritePictureNames()
    {
        var pictures = _pictures.ToDictionary(pair => pair.Key, pair =>
        {
            // Its size as its name shows it: its file's, as a PNG's header gives it, turned.
            byte[] header = File.ReadAllBytes(Path.Combine(Folder, pair.Value))[16..24];
            int width = System.Buffers.Binary.BinaryPrimitives.ReadInt32BigEndian(header), height = System.Buffers.Binary.BinaryPrimitives.ReadInt32BigEndian(header.AsSpan(4));
            PictureTurn turn = _turns.GetValueOrDefault(pair.Key);
            int[] size = turn.HasFlag(PictureTurn.SwapAxes) ? [height, width] : [width, height];
            return new { id = Path.GetFileNameWithoutExtension(pair.Value), turn = (int)turn, size };
        });
        File.WriteAllText(Path.Combine(Folder, PictureNames.File), JsonSerializer.Serialize(new { pictures }));
        _library = null;
    }

    /// <summary>Deletes the folder and everything in it.</summary>
    public void Dispose() => Directory.Delete(Folder, recursive: true);
}
