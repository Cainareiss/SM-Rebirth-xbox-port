using Engine.Core;
using Engine.Tests.Content;

namespace Engine.Tests.Core;

/// <summary>Checks of a game's own settings: one set, the options', shared by every game and kept in the options file (#4647).</summary>
public sealed class SettingValuesChecks
{
    [Check]
    public void ASettingIsReadByNameOrItsReadersDefault()
    {
        var values = new Dictionary<string, string> { ["lights"] = "false", ["darkness"] = "40" };
        var settings = new SettingValues(values);

        Expect.False(settings.Flag("lights", fallback: true));
        Expect.Equal(40, settings.Number("darkness", 100));
        Expect.True(settings.Flag("effects", fallback: true));

        values.Remove("darkness");
        Expect.Equal(100, settings.Number("darkness", 100));
    }

    [Check]
    public void AValueThatCannotBeReadSaysSo()
    {
        var settings = new SettingValues(new Dictionary<string, string> { ["lights"] = "maybe", ["darkness"] = "dim" });
        Expect.Throws<InvalidDataException>(() => settings.Flag("lights", fallback: true));
        Expect.Throws<InvalidDataException>(() => settings.Number("darkness", 100));
    }

    [Check]
    public void NeitherBeginningAGameNorLoadingASaveChangesTheSettings()
    {
        using var game = new StandInGame();
        GameSession session = game.Session;
        session.Options.Settings["lights"] = "false";
        SaveData save = SaveData.Capture(session, "b", "West");

        session.Options.Settings["lights"] = "true";
        session.BeginAgain();
        Expect.True(session.Settings.Flag("lights", fallback: false));
        save.ApplyTo(session);
        Expect.True(session.Settings.Flag("lights", fallback: false));
        session.Player.Free();
    }

    [Check]
    public void TheSettingsAreKeptInTheOptionsFile()
    {
        using var assets = new TempAssets();
        string file = Path.Combine(assets.Folder, "options.json");
        Options options = Options.Load(file, new Dictionary<string, List<string>>());
        options.Settings["darkness"] = "30";
        options.Save();

        Options read = Options.Load(file, new Dictionary<string, List<string>>());
        Expect.Equal("30", read.Settings["darkness"]);
    }
}
