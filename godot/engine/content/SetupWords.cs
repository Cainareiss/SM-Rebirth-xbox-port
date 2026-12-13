namespace Engine.Content;

/// <summary>
/// The names of the words the setup shows, as an <see cref="AssetsMaker"/>'s words give them (<see cref="AssetsMaker.Words"/>,
/// #4834): the setup screen's (<see cref="Core.AssetsSetup"/>) and those the launcher's setup step prints
/// (<see cref="Core.AssetsPreparation"/>). In braces in them is what is written in their place.
/// </summary>
public static class SetupWords
{
    /// <summary>That the game's assets are not there.</summary>
    public const string NotInstalled = "assets_not_installed";

    /// <summary>What the player is asked for, in a few words: shown on the screen and as the file chooser's title.</summary>
    public const string Asks = "assets_asks";

    /// <summary>That any button opens the file chooser again.</summary>
    public const string PressAnyButton = "assets_press_any_button";

    /// <summary>That the assets are being made, shown over the progress.</summary>
    public const string Making = "assets_making";

    /// <summary>That the assets could not be made, shown over why.</summary>
    public const string Failed = "assets_failed";

    /// <summary>That any button lets the player choose the file again, after a failure.</summary>
    public const string ChooseAgain = "assets_choose_again";

    /// <summary>That the file chooser could not be shown, and the system's <c>{error}</c>.</summary>
    public const string ChooserFailed = "assets_chooser_failed";

    /// <summary>That the file chosen could not be read, and the system's <c>{error}</c>.</summary>
    public const string Unreadable = "assets_unreadable";

    /// <summary>That the zip chosen could not be read, and the <c>{error}</c>.</summary>
    public const string ZipUnreadable = "assets_zip_unreadable";

    /// <summary>That the zip chosen holds no file to make the assets from.</summary>
    public const string ZipHoldsNone = "assets_zip_holds_none";

    /// <summary>That the zip chosen holds more than one file to make the assets from, the <c>{files}</c> it holds.</summary>
    public const string ZipHoldsMany = "assets_zip_holds_many";

    /// <summary>That the <c>{file}</c> in the zip chosen is too large to make the assets from.</summary>
    public const string ZipTooLarge = "assets_zip_too_large";

    /// <summary>That there is no file at the <c>{path}</c> the launcher gave.</summary>
    public const string NoFileAt = "assets_no_file_at";

    /// <summary>That the file at the <c>{path}</c> the launcher gave is empty.</summary>
    public const string EmptyFile = "assets_empty_file";

    /// <summary>That the launcher gave no file and none is kept.</summary>
    public const string NothingKept = "assets_nothing_kept";

    /// <summary>That the assets could not be made, and the <c>{reason}</c>, on one line for the launcher.</summary>
    public const string FailedBecause = "assets_failed_because";

    /// <summary>That the assets are made.</summary>
    public const string Made = "assets_made";
}
