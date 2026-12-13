using SuperMetroid.AssetExtraction.Cartridge;

namespace SuperMetroid.AssetExtraction.Engine;

/// <summary>
/// The words the game's setup shows while it has its assets made (#4834): that they are not there, what the player is
/// asked for, how far the making has come, part by part, and why it failed. The setup shows them before any assets are
/// there, so the extractor gives them by themselves, in every language it makes (<see cref="RebirthAssets.SetupWords"/>),
/// as well as in each language's file. A translation gives them as it gives the rest of its words, under the same names,
/// and its <c>locale</c>, as Godot names a locale (<c>pt_BR</c>): the setup is shown in the language whose locale is
/// nearest the device's until the player has chosen one.
/// </summary>
public sealed partial class EngineAssetWriter
{
    /// <summary>The name of the words that are the language's locale, as Godot names locales.</summary>
    private const string LocaleWords = "locale";

    /// <summary>The cartridge's Japanese's locale. The setup's words are the English's in it.</summary>
    private const string JapaneseLocale = "ja";

    /// <summary>What the name of every one of the setup's words begins with.</summary>
    private const string SetupPrefix = "assets_";

    /// <summary>The setup screen's words, in English, by name. In braces in them is what the game writes in their place.</summary>
    private static readonly IReadOnlyDictionary<string, string> SetupScreenWords = new Dictionary<string, string>
    {
        ["assets_not_installed"] = "The game's assets are not installed.",
        ["assets_asks"] = "Choose your Super Metroid ROM.",
        ["assets_press_any_button"] = "Press any button.",
        ["assets_making"] = "Making the game's assets. This is done once for each version of the game.",
        ["assets_files_written"] = "{files} files written",
        ["assets_failed"] = "The assets could not be made.",
        ["assets_choose_again"] = "Press any button to choose the file again.",
        ["assets_chooser_failed"] = "The file chooser could not be shown: {error}.",
        ["assets_unreadable"] = "The chosen file could not be read: {error}.",
        ["assets_zip_unreadable"] = "The chosen ZIP could not be read: {error}",
        ["assets_zip_holds_none"] = "The chosen ZIP holds no Super Metroid ROM (.smc or .sfc).",
        ["assets_zip_holds_many"] = "The chosen ZIP holds more than one ROM: {files}. Choose a ZIP that holds only one, or the ROM itself.",
        ["assets_zip_too_large"] = "{file}, in the chosen ZIP, is too large to be a Super Metroid ROM.",
        ["assets_no_file_at"] = "There is no file at {path}.",
        ["assets_empty_file"] = "The file at {path} is empty.",
        ["assets_nothing_kept"] = "No file was given to make the game's assets from, and none is kept.",
        ["assets_made"] = "The game's assets are made.",
        ["assets_failed_because"] = "The game's assets could not be made: {reason}",
        [RefusedSize] = "Choose a 3 MiB Super Metroid ROM (.smc or .sfc), optionally with a 512-byte copier header, or a ZIP holding one.",
        [RefusedRevision] = $"This file is not the supported {SupportedCartridge.Description} ROM. Other revisions, PAL images, and modified ROMs are not supported.",
        [ComposingTheSheets] = "Composing the sheets…",
    };

    /// <summary>The name of the words that say a file is not of the cartridge's size.</summary>
    private const string RefusedSize = "assets_rom_size";

    /// <summary>The name of the words that say a file of the cartridge's size is not the supported cartridge.</summary>
    private const string RefusedRevision = "assets_rom_revision";

    /// <summary>The name of the words that say why <paramref name="refusal"/> refused a file.</summary>
    internal static string RefusalWords(UnsupportedCartridgeException refusal)
    {
        ArgumentNullException.ThrowIfNull(refusal);
        return refusal.Why switch
        {
            UnsupportedCartridgeException.Reason.Size => RefusedSize,
            UnsupportedCartridgeException.Reason.Revision => RefusedRevision,
            _ => throw new InvalidOperationException($"A refusal of the cartridge has no words: {refusal.Why}."),
        };
    }

    /// <summary>The setup's words in English, by name: the screen's, and each part of the writing's as it begins.</summary>
    private static SortedDictionary<string, string> EnglishSetupWords()
    {
        var words = new SortedDictionary<string, string>(StringComparer.Ordinal);
        foreach ((string name, string screen) in SetupScreenWords)
            words.Add(name, screen);
        foreach ((string name, string writing, _) in RoomParts.Concat(AlongsideParts).Concat(FinishingParts))
            words.Add(name, $"Writing {writing}…");
        return words;
    }

    /// <summary>Gives the setup's words with the rest of the English's.</summary>
    private void GiveSetupWords()
    {
        foreach ((string name, string words) in EnglishSetupWords())
            Words(name, words);
        JapaneseWords(LocaleWords, JapaneseLocale);
    }

    /// <summary>
    /// The setup's words in every language the extractor makes, by the language's name: in each, its locale and every
    /// word whose name begins <see cref="SetupPrefix"/>.
    /// </summary>
    /// <exception cref="InvalidDataException">A translation lacks one of the setup's words, or has one the English has not.</exception>
    internal static SortedDictionary<string, SortedDictionary<string, string>> SetupWordsByLanguage()
    {
        SortedDictionary<string, string> english = EnglishSetupWords();
        english.Add(LocaleWords, OwnWords[LocaleWords]);
        var languages = new SortedDictionary<string, SortedDictionary<string, string>>(StringComparer.Ordinal)
        {
            ["english"] = english,
            ["japanese"] = new(english, StringComparer.Ordinal) { [LocaleWords] = JapaneseLocale },
        };
        foreach ((string resource, string language, SortedDictionary<string, string> translated) in CarriedTranslations())
        {
            var setup = new SortedDictionary<string, string>(StringComparer.Ordinal);
            foreach ((string name, string words) in translated)
            {
                if (name == LocaleWords || name.StartsWith(SetupPrefix, StringComparison.Ordinal))
                    setup.Add(name, words);
            }

            string[] missing = [.. english.Keys.Where(name => !setup.ContainsKey(name))];
            string[] extra = [.. setup.Keys.Where(name => !english.ContainsKey(name))];
            if (missing.Length > 0 || extra.Length > 0)
            {
                throw new InvalidDataException(
                    $"The translation {resource} does not have the setup's words: it lacks {(missing.Length == 0 ? "none" : string.Join(", ", missing))}, " +
                    $"and has {(extra.Length == 0 ? "none" : string.Join(", ", extra))} that the English has not.");
            }

            languages.Add(language, setup);
        }

        return languages;
    }
}
