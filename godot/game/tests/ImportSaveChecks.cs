using Engine.Content;
using Engine.Core;
using Engine.Tests;
using Game.Saves;
using Godot;

namespace Game.Tests;

/// <summary>Checks of IMPORT's taking a cartridge's saved games up from its kept memory, an emulator's .srm (#4944).</summary>
public sealed class ImportSaveChecks
{
    /// <summary>A cartridge's kept memory of three saved games, as Snes9x writes it (the issue-307 fixture).</summary>
    private static string Fixture => ProjectSettings.GlobalizePath("res://") + "../csharp/test-fixtures/issue-307-underwater-jump/Super Metroid.srm";

    [Check]
    public void EachSavedGameOfAnSrmIsTakenUpAsTheGamesOwnAndKeptAsItIsRead()
    {
        byte[] kept = File.ReadAllBytes(Fixture);
        Expect.Equal(CartridgeSave.KeptBytes, kept.Length);
        string folder = Path.Combine(Path.GetTempPath(), "game-checks", Guid.NewGuid().ToString("N"));
        try
        {
            var saves = new SaveFile(folder, 3);
            for (int slot = 0; slot < 3; slot++)
            {
                Expect.True(CartridgeSave.Holds(kept, slot), $"saved game {slot + 1} is held");
                SaveData taken = CartridgeSave.OfSlot(kept, slot, ContentLibrary.ForProject()).Data;
                Expect.True(taken.Room.StartsWith("res://game/rooms/", StringComparison.Ordinal), taken.Room);
                Expect.True(taken.EntryPoint.Length > 0, "it was saved at an entry point");
                Expect.True(taken.PlayUpdates > 0, "it was played");
                saves.Write(slot + 1, taken);
                SaveData read = saves.Read(slot + 1);
                Expect.Equal(taken.Room, read.Room);
                Expect.True(read.Facts.SequenceEqual(taken.Facts), "its progress is kept as taken");
            }
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    [Check]
    public void KeptMemoryWhoseChecksumsDoNotHoldHoldsNoSavedGame()
    {
        var blank = new byte[CartridgeSave.KeptBytes];
        for (int slot = 0; slot < 3; slot++)
            Expect.False(CartridgeSave.Holds(blank, slot), $"a blank kept memory holds no saved game {slot + 1}");
    }
}
