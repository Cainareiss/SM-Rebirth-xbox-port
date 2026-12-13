using System.IO.Compression;
using Engine.Content;

namespace Game.Filters;

/// <summary>
/// A RetroArch shader pack's zip as it is downloaded (#4884): libretro's <c>shaders_slang.zip</c> or
/// <c>shaders_glsl.zip</c>, or a zip of RetroArch's <c>shaders</c> folder, holding presets and no manifest. It is made
/// into a mod of its own, the pack laid whole in the mod's filters folder (<see cref="FilterPresets.Folder"/>), every
/// folder of it kept, so that its presets find their shaders and pictures where they always did. A zip whose files all
/// lie in one folder is laid as it is, that folder the pack's; any other is laid in a folder named for the zip. The mod is
/// named for the pack (<see cref="InstalledMods.MadeManifest"/>), so that the same pack imported again takes its place.
/// </summary>
public static class ShaderPackImport
{
    /// <summary>What the id of a shader pack's mod begins with.</summary>
    private const string Kind = "filters";

    /// <summary>Makes the pack in <paramref name="archive"/>, a zip named <paramref name="name"/>, into a mod in <paramref name="folder"/>.</summary>
    /// <exception cref="InvalidDataException">The archive is no zip, holds no preset, or names a file outside itself.</exception>
    public static void Make(byte[] archive, string name, string folder)
    {
        ArgumentNullException.ThrowIfNull(archive);
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentException.ThrowIfNullOrWhiteSpace(folder);
        using var zip = new ZipArchive(new MemoryStream(archive), ZipArchiveMode.Read);
        (ZipArchiveEntry Entry, string Path)[] files = [.. zip.Entries
            .Select(entry => (entry, entry.FullName.Replace('\\', '/')))
            .Where(file => !file.Item2.EndsWith('/'))];
        if (!files.Any(file => FilterPresets.IsPreset(file.Path)))
        {
            throw new InvalidDataException(
                $"The archive has no {InstalledMods.ManifestFile} at its top or at the top of its one folder, and no RetroArch preset (.slangp, .glslp).");
        }

        string[] tops = [.. files.Select(file => file.Path.Contains('/') ? file.Path[..file.Path.IndexOf('/')] : "").Distinct()];
        bool inOneFolder = tops is [{ Length: > 0 }];
        string pack = inOneFolder ? tops[0] : name;
        string within = inOneFolder ? FilterPresets.Folder : $"{FilterPresets.Folder}/{name}";
        foreach ((ZipArchiveEntry entry, string path) in files)
            entry.ExtractToFile(InstalledMods.PlaceIn(folder, $"{within}/{path}"));
        File.WriteAllText(InstalledMods.PlaceIn(folder, InstalledMods.ManifestFile), InstalledMods.MadeManifest(Kind, pack).Serialize());
    }
}
