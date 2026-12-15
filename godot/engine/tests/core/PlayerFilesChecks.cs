using Engine.Core;

namespace Engine.Tests.Core;

/// <summary>Checks of moving the saves and the mods from the player's files into the game's own folder (#4860).</summary>
public sealed class PlayerFilesChecks
{
    /// <summary>The options kept on the device are taken in where the game has none (#4791), and the game's own are left as they are.</summary>
    [Check]
    public void AFileIsMovedOnlyWhereThereIsNone()
    {
        string root = Path.Combine(Path.GetTempPath(), "engine-checks", Guid.NewGuid().ToString("N"));
        string from = Path.Combine(root, "device", "options.json"), to = Path.Combine(root, "game", "options.json");
        Directory.CreateDirectory(Path.GetDirectoryName(from)!);
        try
        {
            File.WriteAllText(from, "device's");
            PlayerFiles.MoveFile(from, to);
            Expect.Equal("device's", File.ReadAllText(to));
            Expect.False(File.Exists(from), "the device no longer holds it");

            File.WriteAllText(from, "an older version's");
            PlayerFiles.MoveFile(from, to);
            Expect.Equal("device's", File.ReadAllText(to));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    /// <summary>
    /// A folder of the player's files is moved whole into the game's folder, in place of what was there, and is gone from
    /// the player's files; with none there, nothing changes.
    /// </summary>
    [Check]
    public void AFolderIsMovedIntoTheGamesFolderInPlaceOfWhatWasThereAndLeavesThePlayersFiles()
    {
        string root = Path.Combine(Path.GetTempPath(), "engine-checks", Guid.NewGuid().ToString("N"));
        try
        {
            string from = Path.Combine(root, "player", "saves"), to = Path.Combine(root, "game", "saves");
            Directory.CreateDirectory(Path.Combine(from, "deeper"));
            File.WriteAllText(Path.Combine(from, "slot1.json"), "player's");
            File.WriteAllText(Path.Combine(from, "deeper", "kept.json"), "deeper");
            Directory.CreateDirectory(to);
            File.WriteAllText(Path.Combine(to, "slot1.json"), "game's");
            File.WriteAllText(Path.Combine(to, "slot2.json"), "game's");

            PlayerFiles.Move(from, to);

            Expect.False(Directory.Exists(from), "the player's files no longer hold it");
            Expect.Equal("player's", File.ReadAllText(Path.Combine(to, "slot1.json")));
            Expect.Equal("deeper", File.ReadAllText(Path.Combine(to, "deeper", "kept.json")));
            Expect.False(File.Exists(Path.Combine(to, "slot2.json")), "what was in the game's folder is replaced whole");

            PlayerFiles.Move(from, to);
            Expect.Equal("player's", File.ReadAllText(Path.Combine(to, "slot1.json")));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }
}
