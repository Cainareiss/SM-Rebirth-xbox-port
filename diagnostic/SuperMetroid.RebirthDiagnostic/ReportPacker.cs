using System.Formats.Tar;

namespace SuperMetroid.RebirthDiagnostic;

/// <summary>
/// Packs a diagnostic run's report into parts small enough to send (#4907): the game's summary and CSV of every frame
/// and the CPU recording, put into one tar archive, compressed with ZPAQ (<see cref="Zpaq"/>) in blocks, as many at a
/// time as the machine has cores and memory for, and the compressed stream written in order into parts
/// (<see cref="PartsStream"/>). Joined end to end, the parts are a ZPAQ stream holding the archive.
/// </summary>
internal static class ReportPacker
{
    /// <summary>The run's files the archive holds, by their names in the run's folder.</summary>
    private static readonly string[] RunFiles = ["summary.txt", "frames.csv"];

    /// <summary>
    /// The memory one block's compression takes: ZPAQ's method 5 on a block of 64 MiB peaked at 838 MB on one thread,
    /// measured on a CPU recording.
    /// </summary>
    private const long MemoryPerBlock = 1L << 30;

    /// <summary>
    /// Packs the run in <paramref name="run"/> and the recording <paramref name="trace"/> into parts in
    /// <paramref name="send"/>, telling <paramref name="done"/> how much of it is packed, from none to all, as it goes.
    /// </summary>
    public static void Pack(string run, string trace, string send, Action<double> done)
    {
        string name = $"diagnostic-{Path.GetFileName(run.TrimEnd(Path.DirectorySeparatorChar))}";
        string tar = Path.Combine(run, $"{name}.tar");
        using (FileStream archive = File.Create(tar))
        using (var writer = new TarWriter(archive, TarEntryFormat.Pax))
        {
            foreach (string file in RunFiles)
                writer.WriteEntry(Path.Combine(run, file), file);
            writer.WriteEntry(trace, Path.GetFileName(trace));
        }

        long length = new FileInfo(tar).Length;
        int blocks = (int)((length + Zpaq.BlockSize - 1) / Zpaq.BlockSize);
        long[] taken = new long[blocks];
        object telling = new();
        void Taken(int block, long count)
        {
            lock (telling)
            {
                taken[block] = count;
                done((double)taken.Sum() / length);
            }
        }

        // The game is still open beside it, so half the machine's memory is what the blocks may take.
        long memory = GC.GetGCMemoryInfo().TotalAvailableMemoryBytes / 2;
        int atOnce = (int)Math.Clamp(memory / MemoryPerBlock, 1, Math.Min(Environment.ProcessorCount, blocks));
        using var slots = new SemaphoreSlim(atOnce);
        Task<byte[]>[] compressed = [.. Enumerable.Range(0, blocks).Select(block => Task.Run(() =>
        {
            slots.Wait();
            try
            {
                byte[] input = Read(tar, (long)block * Zpaq.BlockSize, (int)Math.Min(Zpaq.BlockSize, length - (long)block * Zpaq.BlockSize));
                return Zpaq.CompressBlock(input, block == 0 ? Path.GetFileName(tar) : null, count => Taken(block, count));
            }
            finally
            {
                slots.Release();
            }
        }))];

        using (var parts = new PartsStream(send, $"{name}.tar.zpaq"))
        {
            foreach (Task<byte[]> block in compressed)
                parts.Write(block.GetAwaiter().GetResult());
        }

        File.Delete(tar);
        done(1);
    }

    /// <summary>The <paramref name="count"/> bytes of <paramref name="file"/> from <paramref name="at"/>.</summary>
    private static byte[] Read(string file, long at, int count)
    {
        byte[] bytes = new byte[count];
        using FileStream stream = File.OpenRead(file);
        stream.Seek(at, SeekOrigin.Begin);
        stream.ReadExactly(bytes);
        return bytes;
    }
}
