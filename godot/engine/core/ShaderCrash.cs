using Godot;

namespace Engine.Core;

/// <summary>
/// What is known of a start that ended while it drew a shader before play (#4970): a graphics driver that crashes takes
/// the program with it, so nothing can be caught or said as it happens. Before each shader is drawn the facts of it are
/// kept in a file (<see cref="Keep"/>), which is taken away once none is being drawn (<see cref="Clear"/>); one still there
/// as the game starts is a start that ended so (<see cref="Left"/>).
/// </summary>
public sealed class ShaderCrash(string file)
{
    /// <summary>The facts kept, by the names the words that show them have them under in braces.</summary>
    public const string Step = "step", Steps = "steps", Shader = "shader", Version = "version", Shaders = "shaders", Card = "card", Driver = "driver",
        Renderer = "renderer", Device = "device", System = "system";

    /// <summary>Every fact, in the order they are written.</summary>
    public static IReadOnlyList<string> Facts { get; } = [Step, Steps, Shader, Version, Shaders, Card, Driver, Renderer, Device, System];

    /// <summary>The file this device keeps it in, with Godot's compiled shaders.</summary>
    public static ShaderCrash OfDevice { get; } = new(ProjectSettings.GlobalizePath("user://shader_cache/drawing.txt"));

    /// <summary>Keeps <paramref name="facts"/> of the shader about to be drawn, in place of the last one's.</summary>
    public void Keep(IReadOnlyDictionary<string, string> facts)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        File.WriteAllLines(file, Facts.Select(fact => $"{fact}: {facts[fact].ReplaceLineEndings(" ")}"));
    }

    /// <summary>The facts a start that ended drawing a shader left, each not found in the file empty; null where no start did.</summary>
    public IReadOnlyDictionary<string, string>? Left()
    {
        if (!File.Exists(file))
            return null;
        string[] lines = File.ReadAllLines(file);
        return Facts.ToDictionary(fact => fact, fact => lines.FirstOrDefault(line => line.StartsWith(fact + ": ", StringComparison.Ordinal))?[(fact.Length + 2)..] ?? "");
    }

    /// <summary>Takes the facts kept away: no shader is being drawn.</summary>
    public void Clear()
    {
        if (File.Exists(file))
            File.Delete(file);
    }
}
