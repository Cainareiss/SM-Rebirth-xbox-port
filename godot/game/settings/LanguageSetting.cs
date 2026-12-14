using Engine.Core;
using Engine.Shared;

namespace Game.Settings;

/// <summary>
/// The LANGUAGE of the game's words (#4460, #4834): the name of one of the files of the game's languages folder, which
/// are the languages the game offers (<see cref="GameSession.Languages"/>); English until it is set, as on a new file. A
/// language whose file is gone is not offered, and the game's words fail to be read in it.
/// </summary>
/// <remarks>
/// Each file says which of the cartridge's two languages, English or Japanese, it is built on
/// (<see cref="CartridgeLanguageOf"/>): the cartridge's options mode shows that one's pages and marks that one's row, and
/// what the cartridge shows in Japanese alone (its subtitles and second titles) shows in a language built on its Japanese.
/// </remarks>
public sealed class LanguageSetting(string name) : Setting(name)
{
    /// <summary>The language the game's words are in until one is set: the cartridge's own first, English.</summary>
    public const string Default = "english";

    /// <summary>The name of the words, in each language's file, that say which of the cartridge's languages it is built on.</summary>
    private const string CartridgeLanguageWords = "cartridge_language";

    /// <summary>The language, as the layers have it.</summary>
    public string In(SettingValues settings) => Chosen(settings) ?? Default;

    /// <summary>The language the layers have, if the player has chosen one; null if not.</summary>
    public string? Chosen(SettingValues settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        return settings.Find(Name);
    }

    /// <summary>Sets it in <paramref name="layer"/> to <paramref name="language"/>.</summary>
    public void Set(Dictionary<string, string> layer, string language)
    {
        ArgumentNullException.ThrowIfNull(layer);
        ArgumentException.ThrowIfNullOrWhiteSpace(language);
        layer[Name] = language;
    }

    /// <summary>
    /// Sets it in <paramref name="layer"/> to the language <paramref name="by"/> steps on from what <paramref name="session"/>'s
    /// settings have, among the languages it offers, round again past either end.
    /// </summary>
    /// <exception cref="InvalidOperationException">The language set is not one the game offers.</exception>
    public void Step(GameSession session, Dictionary<string, string> layer, int by)
    {
        ArgumentNullException.ThrowIfNull(session);
        IReadOnlyList<string> languages = session.Languages;
        string now = In(session.Settings);
        int at = languages.ToList().IndexOf(now);
        if (at < 0)
            throw new InvalidOperationException($"The language set, \"{now}\", is not one of the game's: {string.Join(", ", languages)}.");
        Set(layer, languages[(((at + by) % languages.Count) + languages.Count) % languages.Count]);
    }

    /// <summary>Which of the cartridge's two languages, "english" or "japanese", the language <paramref name="session"/>'s words are in is built on.</summary>
    public static string CartridgeLanguageOf(GameSession session)
    {
        ArgumentNullException.ThrowIfNull(session);
        return CartridgeLanguageOf(session.Text);
    }

    /// <summary>Which of the cartridge's two languages, "english" or "japanese", the language of <paramref name="words"/> is built on.</summary>
    public static string CartridgeLanguageOf(GameText words)
    {
        ArgumentNullException.ThrowIfNull(words);
        return words.Get(CartridgeLanguageWords);
    }
}
