using Engine.Content;
using Rebirth.Scripting;

namespace Engine.Mods;

/// <summary>
/// The code of the mods laid over the assets (#4979): each folder laid has its own, apart from the others', opened when a
/// file of it is first asked for. What is laid changing begins another, and what was made from this one keeps it.
/// </summary>
public sealed class ModCode
{
#if TOOLS
    // The editor loads the game's assembly from memory, so .NET knows no folder to find Luau's library in beside it. An
    // exported game has it linked in, and asks for none.
    static ModCode()
    {
        // Found once, as code is let go of after Godot has closed.
        string folder = Godot.ProjectSettings.GlobalizePath("res://.godot/mono/temp/bin/Debug/");
        nint library = System.Runtime.InteropServices.NativeLibrary.Load(folder + (OperatingSystem.IsWindows() ? "rebirth_luau.dll" : "librebirth_luau.so"));
        System.Runtime.InteropServices.NativeLibrary.SetDllImportResolver(typeof(LuauMod).Assembly, (_, _, _) => library);
    }
#endif

    private readonly Dictionary<string, ModThings> _byFolder = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, (ModThings Things, int Module)> _files = new(StringComparer.Ordinal);

    /// <summary>The functions of the file of code at <paramref name="path"/>, held by the folder at <paramref name="folder"/> as <paramref name="file"/>.</summary>
    /// <exception cref="ModCodeException">The code cannot be run.</exception>
    internal (ModThings Things, int Module) Load(string path, string folder, string file)
    {
        if (_files.TryGetValue(path, out (ModThings Things, int Module) loaded))
            return loaded;
        if (!_byFolder.TryGetValue(folder, out ModThings? things))
            _byFolder[folder] = things = new ModThings(Path.GetFileName(folder));
        loaded = (things, things.Code.Load(path, File.ReadAllText(file)));
        _files[path] = loaded;
        return loaded;
    }
}

/// <summary>One mod's code, and the game's things it knows, each by its handle.</summary>
public sealed class ModThings
{
    private readonly Dictionary<int, object> _things = [];

    /// <summary>Opens the code of a mod, offering it what each kind of thing lets code do.</summary>
    public ModThings(string mod)
    {
        Code = new LuauMod(mod);
        ScriptedEnemy.Offer(this);
    }

    /// <summary>The code.</summary>
    public LuauMod Code { get; }

    /// <summary>Makes the code's side of a thing.</summary>
    public ModHandle Add(int module, string kind, object thing)
    {
        ModHandle handle = Code.Make(module, kind);
        _things.Add(handle.Number, thing);
        return handle;
    }

    /// <summary>Forgets a thing that is gone.</summary>
    public void Remove(ModHandle handle)
    {
        _things.Remove(handle.Number);
        Code.Forget(handle);
    }

    /// <summary>The thing a value the code gave is.</summary>
    /// <exception cref="ArgumentException">It is a thing of another kind.</exception>
    public T The<T>(ModValue value) where T : class =>
        _things[value.Thing.Number] as T ?? throw new ArgumentException($"A {typeof(T).Name} is wanted here.");

    /// <summary>Offers the code something a kind of thing does, which gives nothing back.</summary>
    public void Offer<T>(string kind, string name, Action<T, GivenValues> act) where T : class =>
        Code.Offer(kind, name, (given, _) =>
        {
            act(The<T>(given[0]), new(given[1..]));
            return 0;
        });

    /// <summary>Offers the code something a kind of thing answers.</summary>
    public void Offer<T>(string kind, string name, Func<T, GivenValues, ModValue> answer) where T : class =>
        Code.Offer(kind, name, (given, results) =>
        {
            results[0] = answer(The<T>(given[0]), new(given[1..]));
            return 1;
        });
}

/// <summary>The values code gave a function of the game's, after the thing it is called on.</summary>
public readonly ref struct GivenValues(ReadOnlySpan<ModValue> values)
{
    private readonly ReadOnlySpan<ModValue> _values = values;

    /// <summary>The value at a place.</summary>
    /// <exception cref="ArgumentException">Fewer were given.</exception>
    public ModValue this[int at] => at < _values.Length ? _values[at] : throw new ArgumentException($"{at + 1} values are wanted, and {_values.Length} were given.");
}
