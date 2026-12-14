namespace SuperMetroid.RebirthDiagnostic;

/// <summary>
/// A stream written into files of at most <see cref="PartSize"/> bytes each, one after another, named as
/// <c>name.001</c>, <c>name.002</c> and on: the parts of the diagnostic's report, each small enough to send where a
/// file may be no larger than 10 MB. Joined end to end in order, the parts are what was written.
/// </summary>
internal sealed class PartsStream(string folder, string name) : Stream
{
    /// <summary>The most bytes a part holds.</summary>
    public const int PartSize = 9_500_000;

    private FileStream? _part;
    private int _inPart;

    /// <summary>The parts written, in order.</summary>
    public List<string> Parts { get; } = [];

    public override void Write(byte[] buffer, int offset, int count) => Write(buffer.AsSpan(offset, count));

    public override void Write(ReadOnlySpan<byte> buffer)
    {
        while (buffer.Length > 0)
        {
            if (_part is null || _inPart == PartSize)
                NextPart();
            int taken = Math.Min(buffer.Length, PartSize - _inPart);
            _part!.Write(buffer[..taken]);
            _inPart += taken;
            buffer = buffer[taken..];
        }
    }

    private void NextPart()
    {
        _part?.Dispose();
        string path = Path.Combine(folder, $"{name}.{Parts.Count + 1:D3}");
        _part = new FileStream(path, FileMode.CreateNew, FileAccess.Write);
        Parts.Add(path);
        _inPart = 0;
    }

    public override void Flush() => _part?.Flush();

    protected override void Dispose(bool disposing)
    {
        if (disposing)
            _part?.Dispose();
        base.Dispose(disposing);
    }

    public override bool CanRead => false;

    public override bool CanSeek => false;

    public override bool CanWrite => true;

    public override long Length => throw new NotSupportedException();

    public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }

    public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();

    public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

    public override void SetLength(long value) => throw new NotSupportedException();
}
