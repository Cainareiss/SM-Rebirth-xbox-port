using Godot;

namespace Engine.Content;

/// <summary>
/// A file the player chose in the system's chooser, read as it is asked for and never held whole: a plain file as it is, or,
/// where the chooser names it by an address only the engine's own file access can open, as Android's does, through that.
/// </summary>
public sealed class ChosenFile : Stream
{
    private readonly Godot.FileAccess _file;
    private readonly long _length;

    private ChosenFile(Godot.FileAccess file) => (_file, _length) = (file, (long)file.GetLength());

    /// <summary>Opens the file the chooser named <paramref name="address"/> for reading.</summary>
    /// <exception cref="IOException">The file could not be opened.</exception>
    public static Stream Open(string address)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(address);
        return File.Exists(address) ? File.OpenRead(address) : new ChosenFile(Godot.FileAccess.Open(address, Godot.FileAccess.ModeFlags.Read)
            ?? throw new IOException($"{Godot.FileAccess.GetOpenError()}"));
    }

    /// <inheritdoc/>
    public override int Read(byte[] buffer, int offset, int count)
    {
        ValidateBufferArguments(buffer, offset, count);
        int left = (int)Math.Min(count, _length - Position);
        if (left <= 0)
            return 0;
        byte[] read = _file.GetBuffer(left);
        if (read.Length == 0)
            throw new IOException($"The chosen file could not be read: {_file.GetError()}.");
        read.CopyTo(buffer, offset);
        return read.Length;
    }

    /// <inheritdoc/>
    public override long Seek(long offset, SeekOrigin origin)
    {
        Position = offset + origin switch { SeekOrigin.Begin => 0, SeekOrigin.Current => Position, SeekOrigin.End => _length, _ => throw new ArgumentOutOfRangeException(nameof(origin)) };
        return Position;
    }

    /// <inheritdoc/>
    public override long Position
    {
        get => (long)_file.GetPosition();
        set => _file.Seek((ulong)value);
    }

    /// <inheritdoc/>
    public override long Length => _length;

    /// <inheritdoc/>
    public override bool CanRead => true;

    /// <inheritdoc/>
    public override bool CanSeek => true;

    /// <inheritdoc/>
    public override bool CanWrite => false;

    /// <inheritdoc/>
    public override void Flush()
    {
    }

    /// <inheritdoc/>
    public override void SetLength(long value) => throw new NotSupportedException();

    /// <inheritdoc/>
    public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

    /// <inheritdoc/>
    protected override void Dispose(bool disposing)
    {
        if (disposing)
            _file.Dispose();
        base.Dispose(disposing);
    }
}
