using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text;

namespace Rebirth.Scripting;

/// <summary>
/// The Luau code of one mod, apart from every other mod's. It reaches no file, network or clock, and no source of chance
/// but what the game offers it (<see cref="Offer"/>). Used on one thread, but for <see cref="Stop"/>.
/// </summary>
public sealed unsafe partial class LuauMod : IDisposable
{
    /// <summary>The most values one call gives or takes.</summary>
    public const int MostValues = 16;

    private const int ErrorSize = 1024;

    private readonly string _mod;
    private readonly List<ModFunction> _offered = [];
    private readonly int* _stop;
    private GCHandle _self;
    private nint _native;

    /// <summary>The exception one of the game's functions threw, kept while Luau returns from the code that called it.</summary>
    private Exception? _failure;

    /// <summary>Opens a mod's code, with none loaded.</summary>
    /// <param name="mod">The mod's id, which its errors name.</param>
    public LuauMod(string mod)
    {
        _mod = mod;
        _stop = (int*)NativeMemory.AllocZeroed(sizeof(int));
        _self = GCHandle.Alloc(this, GCHandleType.Weak);
        byte* error = stackalloc byte[ErrorSize];
        _native = ModOpen(&Called, GCHandle.ToIntPtr(_self), _stop, error, ErrorSize);
        if (_native == 0)
        {
            ModCodeException failed = Failed(error);
            Dispose();
            throw failed;
        }
    }

    /// <summary>Offers the mod's code one of the game's functions, as a method of things of a kind.</summary>
    public void Offer(string kind, string name, ModFunction function)
    {
        byte* error = stackalloc byte[ErrorSize];
        _offered.Add(function);
        if (ModOffer(_native, kind, name, _offered.Count - 1, error, ErrorSize) == 0)
            throw Failed(error);
    }

    /// <summary>Runs a file of code, and gives the number of the table of functions it returns.</summary>
    /// <param name="file">The file's name, which errors in it name.</param>
    /// <param name="source">Its text.</param>
    public int Load(string file, string source)
    {
        byte* error = stackalloc byte[ErrorSize];
        byte[] text = Encoding.UTF8.GetBytes(source);
        fixed (byte* start = text)
        {
            // Luau names a chunk whose name begins with "=" by the rest of it.
            int module = ModLoad(_native, "=" + file, start, text.Length, error, ErrorSize);
            return module != 0 ? module : throw Failed(error);
        }
    }

    /// <summary>The number of a function of a file's table, or null where it has none of that name.</summary>
    public int? Find(int module, string name)
    {
        byte* error = stackalloc byte[ErrorSize];
        int found = ModFind(_native, module, name, error, ErrorSize);
        return found switch { > 0 => found, 0 => null, _ => throw Failed(error) };
    }

    /// <summary>Makes the code's side of one of the game's things, whose functions are a file's and those offered its kind.</summary>
    public ModHandle Make(int module, string kind)
    {
        byte* error = stackalloc byte[ErrorSize];
        int thing = ModMake(_native, module, kind, error, ErrorSize);
        return thing != 0 ? new(thing) : throw Failed(error);
    }

    /// <summary>Forgets a thing that is gone; code that kept it fails when it next gives it to the game.</summary>
    public void Forget(ModHandle thing)
    {
        byte* error = stackalloc byte[ErrorSize];
        if (ModForget(_native, thing.Number, error, ErrorSize) == 0)
            throw Failed(error);
    }

    /// <summary>Calls a function of the mod's, and gives how many results it wrote.</summary>
    /// <exception cref="ModCodeException">The code, or a function of the game's it called, failed.</exception>
    public int Call(int function, ReadOnlySpan<ModValue> arguments, Span<ModValue> results)
    {
        ObjectDisposedException.ThrowIf(_native == 0, this);
        if (arguments.Length > MostValues)
            throw new ArgumentException($"At most {MostValues} values are given in one call.", nameof(arguments));
        byte* error = stackalloc byte[ErrorSize];
        Crossed* given = stackalloc Crossed[MostValues];
        Crossed* taken = stackalloc Crossed[MostValues];
        int count;
        try
        {
            for (int at = 0; at < arguments.Length; at++)
                given[at] = Crossed.From(arguments[at]);
            count = ModCall(_native, function, given, arguments.Length, taken, error, ErrorSize);
            GC.KeepAlive(this);
        }
        finally
        {
            for (int at = 0; at < arguments.Length; at++)
                given[at].Free();
        }

        if (count < 0)
            throw Failed(error);
        if (count > results.Length)
            throw new ModCodeException(_mod, $"a function gave {count} values where at most {results.Length} are wanted");
        for (int at = 0; at < count; at++)
            results[at] = taken[at].Value;
        return count;
    }

    /// <summary>Stops the code where it is, as the player asks when it hangs; it fails there, its line named. Called from any thread.</summary>
    public void Stop() => Volatile.Write(ref *_stop, 1);

    /// <summary>Lets go of the code once nothing made from it is left.</summary>
    ~LuauMod() => Close();

    /// <inheritdoc/>
    public void Dispose()
    {
        Close();
        GC.SuppressFinalize(this);
    }

    private void Close()
    {
        if (_native != 0)
            ModClose(_native);
        _native = 0;
        if (!_self.IsAllocated)
            return;
        _self.Free();
        NativeMemory.Free(_stop);
    }

    private ModCodeException Failed(byte* error)
    {
        Exception? cause = _failure;
        _failure = null;
        return new(_mod, Marshal.PtrToStringUTF8((nint)error) ?? "", cause);
    }

    /// <summary>One of the game's functions is called by the mod's code.</summary>
    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static int Called(nint context, int function, Crossed* arguments, int count, Crossed* results, byte* error, int errorSize)
    {
        var mod = (LuauMod)GCHandle.FromIntPtr(context).Target!;
        try
        {
            mod._failure = null;
            var given = new ValueBuffer();
            var written = new ValueBuffer();
            for (int at = 0; at < count; at++)
                given[at] = arguments[at].Value;
            int wrote = mod._offered[function](((ReadOnlySpan<ModValue>)given)[..count], written);
            for (int at = 0; at < wrote; at++)
                results[at] = Crossed.From(mod.Keep(written[at], at));
            return wrote;
        }
        catch (Exception exception)
        {
            // The boundary: kept, told to Luau as an error at the line that called, and thrown again by what called the mod.
            mod._failure = exception;
            int length = Encoding.UTF8.GetBytes(exception.Message.AsSpan()[..Math.Min(exception.Message.Length, errorSize / 4)], new Span<byte>(error, errorSize - 1));
            error[length] = 0;
            return -1;
        }
    }

    /// <summary>A result as it crosses. Text has no owner once it has crossed, so the game's functions give none.</summary>
    private ModValue Keep(ModValue value, int at) =>
        value.Kind != ModValueKind.Text ? value : throw new NotSupportedException($"Result {at} given to {_mod} is text, which the game's functions do not yet give.");

    [InlineArray(MostValues)]
    private struct ValueBuffer
    {
        private ModValue _first;
    }

    /// <summary>A value as the bridge lays it out.</summary>
    [StructLayout(LayoutKind.Sequential)]
    private struct Crossed
    {
        private int _kind;
        private int _length;
        private double _number;
        private byte* _text;

        public static Crossed From(ModValue value)
        {
            var crossed = new Crossed { _kind = (int)value.Kind, _number = value.Crossing };
            if (value.Kind != ModValueKind.Text)
                return crossed;
            int length = Encoding.UTF8.GetByteCount(value.Text);
            crossed._text = (byte*)NativeMemory.Alloc((nuint)length + 1);
            crossed._length = Encoding.UTF8.GetBytes(value.Text, new Span<byte>(crossed._text, length));
            return crossed;
        }

        public readonly ModValue Value => (ModValueKind)_kind switch
        {
            ModValueKind.Nil => ModValue.Nil,
            ModValueKind.Boolean => ModValue.Of(_number != 0),
            ModValueKind.Number => ModValue.Of(_number),
            ModValueKind.Text => ModValue.Of(Encoding.UTF8.GetString(_text, _length)),
            ModValueKind.Thing => ModValue.Of(new ModHandle((int)_number)),
            _ => throw new InvalidOperationException($"The bridge gave a value of kind {_kind}."),
        };

        public readonly void Free() => NativeMemory.Free(_text);
    }

    private const string Library = "rebirth_luau";

    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    private static partial nint ModOpen(delegate* unmanaged[Cdecl]<nint, int, Crossed*, int, Crossed*, byte*, int, int> call, nint context, int* stop, byte* error, int errorSize);

    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    private static partial void ModClose(nint mod);

    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    private static partial int ModOffer(nint mod, string kind, string name, int function, byte* error, int errorSize);

    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    private static partial int ModLoad(nint mod, string name, byte* source, int length, byte* error, int errorSize);

    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    private static partial int ModFind(nint mod, int module, string name, byte* error, int errorSize);

    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    private static partial int ModMake(nint mod, int module, string kind, byte* error, int errorSize);

    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    private static partial int ModForget(nint mod, int thing, byte* error, int errorSize);

    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    private static partial int ModCall(nint mod, int function, Crossed* arguments, int count, Crossed* results, byte* error, int errorSize);
}
