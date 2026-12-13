using Godot;

namespace Engine.Core;

/// <summary>
/// The folder the player's own files are kept in: saves, options and the like. It is Godot's user folder, unless the
/// game was started by RecompLauncher, which names a folder of the game's own for them in <c>RECOMPLAUNCHER_DATA</c>
/// and moves, backs up and uninstalls the game with what is in it (#4669).
/// </summary>
public static class PlayerFiles
{
    /// <summary>The variable RecompLauncher names the game's data folder in.</summary>
    private const string LauncherFolder = "RECOMPLAUNCHER_DATA";

    /// <summary>
    /// The folder, as an absolute path: the player's own, or, while a recording is played (<see cref="PlayFrom"/>), the
    /// folder its files were put in.
    /// </summary>
    public static string Folder { get; private set; } = System.Environment.GetEnvironmentVariable(LauncherFolder) is { Length: > 0 } named
        ? named
        : ProjectSettings.GlobalizePath("user://");

    /// <summary>
    /// Has the game keep its files in <paramref name="folder"/> from now on: a recording's own, as the recording is played
    /// (<see cref="Input.InputPlayback"/>), so that it starts from the files the recorded session started from and writes
    /// nothing of the player's.
    /// </summary>
    public static void PlayFrom(string folder)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(folder);
        Folder = Path.GetFullPath(folder);
    }

    /// <summary>
    /// Moves the folder <paramref name="from"/>, where earlier versions kept it among the player's files, to
    /// <paramref name="to"/> in the game's own folder, in place of anything there: the saves and the mods, which each copy
    /// of the game keeps in its own folder. Nothing is done when <paramref name="from"/> is not there. The folder is
    /// copied whole beside <paramref name="to"/> before it takes its place and the old one is removed, so a move cut short
    /// leaves the old one where it was.
    /// </summary>
    public static void Move(string from, string to)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(from);
        ArgumentException.ThrowIfNullOrWhiteSpace(to);
        if (!Directory.Exists(from))
            return;
        string moving = Path.TrimEndingDirectorySeparator(Path.GetFullPath(to)) + ".moving";
        if (Directory.Exists(moving))
            Directory.Delete(moving, recursive: true);
        Directory.CreateDirectory(moving);
        foreach (string file in Directory.EnumerateFiles(from, "*", SearchOption.AllDirectories))
        {
            string target = Path.Combine(moving, Path.GetRelativePath(from, file));
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            File.Copy(file, target);
        }

        if (Directory.Exists(to))
            Directory.Delete(to, recursive: true);
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(to))!);
        Directory.Move(moving, to);
        Directory.Delete(from, recursive: true);
    }

    /// <summary>The path of <paramref name="name"/>, a file or folder within the folder.</summary>
    public static string PathOf(string name)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        return Path.Combine(Folder, name);
    }
}
