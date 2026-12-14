using Engine.Content;
using Engine.Core;
using Engine.Shared;
using Godot;

namespace Game;

/// <summary>
/// This game's assets made by the asset extractor from the player's own ROM: what the player is asked for, and how the
/// extractor's counts are shown as the setup screen's bar. The Android game carries the extractor and has it make them
/// (<see cref="RomAssets"/>); a computer's game has the extractor's program, shipped beside it, make them
/// (<see cref="ExtractorProgramAssets"/>). The setup's words are the extractor's, in every language it makes (#4834).
/// </summary>
public abstract class ExtractorAssets : AssetsMaker
{
    /// <summary>Where the setup's words are said to come from, when one is not there.</summary>
    private const string WordsSource = "the asset extractor's setup words";

    /// <summary>The name of the words that are a language's locale, as Godot names locales.</summary>
    private const string LocaleWords = "locale";

    /// <summary>
    /// The setup's words in every language the extractor makes, as it gives them: one object of JSON, each language's
    /// words by name under its name, its locale among them.
    /// </summary>
    protected abstract string SetupWords();

    /// <summary>
    /// The setup's words in the language the player chose, or before they have chosen one, in the language whose locale
    /// is nearest the device's, English when none is near it.
    /// </summary>
    /// <exception cref="InvalidOperationException">The language the player chose is not one the extractor makes.</exception>
    public override GameText Words(SettingValues settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        var languages = new SortedDictionary<string, GameText>(StringComparer.Ordinal);
        var reader = new Rebirth.Json.JsonReader(SetupWords());
        reader.BeginObject();
        while (reader.NextProperty(out string language))
            languages.Add(language, GameText.Read(WordsSource, reader));
        reader.End();
        string chosen = Settings.PlayerSettings.Language.Chosen(settings) ?? NearestTheDevice(languages);
        return languages.TryGetValue(chosen, out GameText? words)
            ? words
            : throw new InvalidOperationException($"The language set, \"{chosen}\", is not one the assets are made in: {string.Join(", ", languages.Keys)}.");
    }

    /// <summary>The language of <paramref name="languages"/> whose locale is nearest the device's: the first of the nearest, English when none is near.</summary>
    private static string NearestTheDevice(IReadOnlyDictionary<string, GameText> languages)
    {
        string device = OS.GetLocale();
        (string language, int nearness) nearest = (Settings.LanguageSetting.Default, 0);
        foreach ((string language, GameText words) in languages)
        {
            int nearness = TranslationServer.CompareLocales(device, words.Get(LocaleWords));
            if (nearness > nearest.nearness)
                nearest = (language, nearness);
        }

        return nearest.language;
    }

    /// <inheritdoc/>
    public override IReadOnlyList<string> Filters => ["*.smc", "*.sfc"];

    /// <summary>
    /// Tells the setup screen the extractor's progress as one length and a line of counts, in the setup's words. The
    /// extractor reports one at a time: the name of the words that say what it is doing, how many parts of the writing
    /// have started of how many there are, and how many files are written.
    /// </summary>
    protected sealed class Bar(GameText words, IProgress<MakingProgress> steps)
    {
        /// <summary>The name of the words that count the files written, <c>{files}</c> in them.</summary>
        private const string FilesWritten = "assets_files_written";

        /// <summary>Shows one of the extractor's reports.</summary>
        public void Report(string doing, int part, int parts, int files)
        {
            // A part of the writing is counted done as the next starts.
            float written = Math.Max(part - 1, 0) / (float)parts;
            steps.Report(new MakingProgress(words.Get(doing), written, words.Get(FilesWritten, ("files", $"{files:N0}"))));
        }
    }
}
