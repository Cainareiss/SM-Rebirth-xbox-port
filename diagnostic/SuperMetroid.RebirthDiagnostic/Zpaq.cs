using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace SuperMetroid.RebirthDiagnostic;

/// <summary>
/// ZPAQ compression through libzpaq, linked into the program (<c>diagnostic/zpaq</c>, #4907): method 5, the strongest of
/// ZPAQ's own methods, which compressed the diagnostic's CPU recordings about a fifth smaller than LZMA at its most. A
/// block compressed alone is a ZPAQ stream block: blocks written one after another are one ZPAQ stream, which
/// <c>zpaq x</c> extracts, the file named in the first going on through the blocks after it that name none.
/// </summary>
internal static unsafe partial class Zpaq
{
    /// <summary>The method, as libzpaq names it: method 5 in blocks of up to 64 MiB.</summary>
    private const string Method = "56";

    /// <summary>The most bytes a block of <see cref="Method"/> holds.</summary>
    public const int BlockSize = (64 << 20) - 4096;

    /// <summary>
    /// Compresses <paramref name="block"/>, of at most <see cref="BlockSize"/> bytes, into one ZPAQ block naming the file
    /// <paramref name="file"/>, or none for a block that goes on with the file of the block before it; tells
    /// <paramref name="taken"/> how many of its bytes the compressor has taken, as it goes.
    /// </summary>
    /// <exception cref="InvalidOperationException">libzpaq failed.</exception>
    public static byte[] CompressBlock(ReadOnlySpan<byte> block, string? file, Action<long> taken)
    {
        if (block.Length > BlockSize)
            throw new ArgumentOutOfRangeException(nameof(block), $"A block holds at most {BlockSize} bytes, not {block.Length}.");
        var state = new Block(taken);
        GCHandle handle = GCHandle.Alloc(state);
        try
        {
            byte* error = stackalloc byte[1024];
            int failed;
            fixed (byte* input = block)
                failed = ZpaqCompressBlock(input, block.Length, Method, file, &Written, &Taken, GCHandle.ToIntPtr(handle), error, 1024);
            if (state.Failure is { } failure)
                throw new InvalidOperationException("Handing on what ZPAQ compressed failed.", failure);
            if (failed != 0)
                throw new InvalidOperationException($"ZPAQ failed: {Marshal.PtrToStringUTF8((nint)error)}");
            return state.Output.ToArray();
        }
        finally
        {
            handle.Free();
        }
    }

    /// <summary>What a block's compression has written, and a failure in a callback, which may not throw into libzpaq.</summary>
    private sealed class Block(Action<long> taken)
    {
        public MemoryStream Output { get; } = new();

        public Action<long> Taken { get; } = taken;

        public Exception? Failure { get; set; }
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static void Written(byte* data, int length, nint context)
    {
        var block = (Block)GCHandle.FromIntPtr(context).Target!;
        try
        {
            block.Output.Write(new ReadOnlySpan<byte>(data, length));
        }
        catch (Exception exception)
        {
            // The callback's boundary: kept, and thrown once libzpaq has returned.
            block.Failure ??= exception;
        }
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static void Taken(long taken, nint context)
    {
        var block = (Block)GCHandle.FromIntPtr(context).Target!;
        try
        {
            block.Taken(taken);
        }
        catch (Exception exception)
        {
            // The callback's boundary: kept, and thrown once libzpaq has returned.
            block.Failure ??= exception;
        }
    }

    [LibraryImport("zpaq", StringMarshalling = StringMarshalling.Utf8)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    private static partial int ZpaqCompressBlock(
        byte* input, int length, string method, string? file,
        delegate* unmanaged[Cdecl]<byte*, int, nint, void> write,
        delegate* unmanaged[Cdecl]<long, nint, void> taken,
        nint context, byte* error, int errorSize);
}
