namespace Engine.World;

/// <summary>
/// What stands at an exit in a world laid out anew, in place of what its room's scene puts there (<see cref="WorldLayout.Heads"/>,
/// #4956): the barriers that close behind whoever comes in by it are of this kind instead, and nothing holds them shut or open.
/// </summary>
/// <param name="DataFile">The barrier's data file.</param>
/// <param name="RememberedAs">What its opening is remembered by, which the exit it leads to may share, so that one opened is open from both sides; empty for one shut again on each visit.</param>
/// <param name="PlainOnce">The fact that, once recorded, has it set up as one opened and remembered; empty for none.</param>
public sealed record ExitHead(string DataFile, string RememberedAs, string PlainOnce)
{
    private const char Bar = '|';

    /// <summary>It as a save keeps it: its file, the fact and its memory, which may hold a bar itself, a bar between them.</summary>
    public string Written => $"{DataFile}{Bar}{PlainOnce}{Bar}{RememberedAs}";

    /// <summary>The one <paramref name="written"/> writes.</summary>
    /// <exception cref="InvalidDataException">It writes none.</exception>
    public static ExitHead Read(string written)
    {
        ArgumentNullException.ThrowIfNull(written);
        string[] parts = written.Split(Bar, 3);
        return parts.Length == 3 && parts[0].Length > 0
            ? new ExitHead(parts[0], parts[2], parts[1])
            : throw new InvalidDataException($"\"{written}\" is not what stands at an exit: a file, a fact and what it is remembered by, a bar between them.");
    }
}
