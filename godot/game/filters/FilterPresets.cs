using Engine.Content;

namespace Game.Filters;

/// <summary>
/// The RetroArch shader presets (#4288) the mods switched on give (#4860): every <c>.glslp</c> and <c>.slangp</c> file
/// in a mod's filters folder, or in a folder within it, each known by its place there, its folders parted by "/". A
/// shader pack is installed as a mod, its presets and their shaders under <see cref="Folder"/>; the assets give none.
/// </summary>
public static class FilterPresets
{
    /// <summary>The folder of a mod that holds its presets, by its place in the assets tree.</summary>
    public const string Folder = "filters";

    /// <summary>The file of the preset at <paramref name="place"/>, in the mod that gives it.</summary>
    /// <exception cref="ContentException">No mod switched on gives it.</exception>
    public static string PathOf(ContentLibrary content, string place)
    {
        ArgumentNullException.ThrowIfNull(content);
        ArgumentNullException.ThrowIfNull(place);
        return content.FileOf($"{Folder}/{place}");
    }

    /// <summary>Every preset's place, in order of its folder and then its name.</summary>
    public static IReadOnlyList<string> All(ContentLibrary content)
    {
        ArgumentNullException.ThrowIfNull(content);
        return [.. content.FilesWithin(Folder)
            .Where(IsPreset)
            .OrderBy(FolderOf, StringComparer.OrdinalIgnoreCase)
            .ThenBy(place => place, StringComparer.OrdinalIgnoreCase)];
    }

    /// <summary>Whether the file at <paramref name="path"/> is a preset: a <c>.glslp</c> or a <c>.slangp</c>.</summary>
    public static bool IsPreset(string path)
    {
        ArgumentNullException.ThrowIfNull(path);
        return path.EndsWith(".glslp", StringComparison.OrdinalIgnoreCase) || path.EndsWith(".slangp", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>The folder a place is in, "" for the filters folder itself.</summary>
    public static string FolderOf(string place)
    {
        ArgumentNullException.ThrowIfNull(place);
        int slash = place.LastIndexOf('/');
        return slash < 0 ? "" : place[..slash];
    }

    /// <summary>A preset's name: its file's, without the folder or the kind.</summary>
    public static string NameOf(string place)
    {
        ArgumentNullException.ThrowIfNull(place);
        return Path.GetFileNameWithoutExtension(place[(place.LastIndexOf('/') + 1)..]);
    }
}
