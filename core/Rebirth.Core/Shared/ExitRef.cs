namespace Rebirth.Shared;

/// <summary>An exit of the world, by the scene of its room and its own name in that room.</summary>
/// <param name="Room">The scene of the exit's room.</param>
/// <param name="Exit">The exit's name in its room.</param>
public readonly record struct ExitRef(string Room, string Exit)
{
    /// <summary>The exit as a save writes it: the room and the exit, a bar between them.</summary>
    public string Written => $"{Room}|{Exit}";

    /// <summary>The exit <paramref name="written"/> gives, as <see cref="Written"/> writes it.</summary>
    /// <exception cref="InvalidDataException">The text is not a room and an exit with a bar between them.</exception>
    public static ExitRef Read(string written)
    {
        ArgumentNullException.ThrowIfNull(written);
        int bar = written.LastIndexOf('|');
        if (bar <= 0 || bar == written.Length - 1)
            throw new InvalidDataException($"\"{written}\" is not an exit written as its room and its name with a bar between them.");
        return new ExitRef(written[..bar], written[(bar + 1)..]);
    }

    /// <inheritdoc/>
    public override string ToString() => Written;
}
