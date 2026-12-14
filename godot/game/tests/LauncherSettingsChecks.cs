using System.Reflection;
using System.Text.Json;
using Engine.Core;
using Engine.Tests;
using Game.Settings;

namespace Game.Tests;

/// <summary>
/// Checks of the settings RecompLauncher shows on the game's page (#4672), as <c>recomplauncher.json</c> names them:
/// each writes one of the game's own settings into the options file, as text the game reads, with a choice the game
/// has, and the launcher's default is the game's.
/// </summary>
public sealed class LauncherSettingsChecks
{
    /// <summary>The options file's layer the launcher writes into.</summary>
    private const string Layer = "Settings/";

    [Check]
    public void EverySettingTheLauncherShowsIsOneOfTheGamesWithItsChoicesAndDefault()
    {
        JsonElement settings = Manifest().GetProperty("settings");
        Expect.True(settings.GetArrayLength() > 0);
        foreach (JsonElement row in settings.EnumerateArray())
        {
            string id = row.GetProperty("id").GetString() ?? "";
            (string name, string fallback) = Default(row.GetProperty("defaults"));
            Setting setting = GameSetting(name);
            Expect.Equal(DefaultOf(setting), fallback);
            foreach (JsonElement choice in row.GetProperty("choices").EnumerateArray())
            {
                (string chosenName, string value) = Default(choice.GetProperty("set"));
                Expect.Equal(name, chosenName);
                Expect.True(Holds(setting, value), $"{id}: \"{value}\" is not a choice of the game's {name}.");
            }
        }
    }

    [Check]
    public void AnOptionsFileWrittenAsTheLauncherWritesItIsReadByTheGame()
    {
        string folder = Path.Combine(Path.GetTempPath(), "game-checks", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        try
        {
            string file = Path.Combine(folder, "options.json");
            File.WriteAllText(file, """{ "Settings": { "resolution": "1080", "full_screen": "true", "darkness": "35" } }""");
            Options options = Options.Load(file, new Dictionary<string, List<string>>());
            var settings = new SettingValues(options.Settings);
            Expect.Equal("1080", PlayerSettings.Resolution.In(settings));
            Expect.True(PlayerSettings.FullScreen.In(settings));
            Expect.Equal(35, PlayerSettings.Darkness.In(settings));
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    /// <summary>The game's <c>recomplauncher.json</c>.</summary>
    private static JsonElement Manifest()
    {
        string path = Godot.ProjectSettings.GlobalizePath("res://recomplauncher.json");
        return JsonDocument.Parse(File.ReadAllText(path)).RootElement.Clone();
    }

    /// <summary>
    /// The one key a setting's values name and the value given it, which is text in the options file: the launcher reads
    /// the value as JSON, so it is written quoted.
    /// </summary>
    private static (string Name, string Value) Default(JsonElement values)
    {
        JsonProperty only = values.EnumerateObject().Single();
        Expect.True(only.Name.StartsWith(Layer, StringComparison.Ordinal), $"{only.Name} is not in the options file's settings.");
        JsonElement written = JsonDocument.Parse(only.Value.GetString() ?? "").RootElement;
        Expect.Equal(JsonValueKind.String, written.ValueKind);
        return (only.Name[Layer.Length..], written.GetString() ?? "");
    }

    /// <summary>The game's own setting of <paramref name="name"/>.</summary>
    private static Setting GameSetting(string name) =>
        typeof(PlayerSettings).GetFields(BindingFlags.Public | BindingFlags.Static)
            .Select(field => field.GetValue(null)).OfType<Setting>().SingleOrDefault(setting => setting.Name == name)
        ?? throw new InvalidOperationException($"The game has no setting named {name}.");

    /// <summary>A setting's value with nothing set, as the options file writes it.</summary>
    private static string DefaultOf(Setting setting)
    {
        var none = new SettingValues(new Dictionary<string, string>());
        return setting switch
        {
            FlagSetting flag => SettingValues.Written(flag.In(none)),
            ChoiceSetting choice => choice.In(none),
            LevelSetting level => SettingValues.Written(level.In(none)),
            _ => throw new InvalidOperationException($"The launcher does not show a setting like {setting.Name}."),
        };
    }

    /// <summary>Whether <paramref name="value"/> is one the game's <paramref name="setting"/> may be set to.</summary>
    private static bool Holds(Setting setting, string value) => setting switch
    {
        FlagSetting => value is "true" or "false",
        ChoiceSetting choice => choice.Choices.Contains(value),
        LevelSetting level => int.TryParse(value, System.Globalization.CultureInfo.InvariantCulture, out int number)
            && number >= 0 && number <= level.Most && number % level.Step == 0,
        _ => false,
    };
}
