using Engine.Core;
using Engine.Input;
using Engine.Shared;
using Engine.Ui;
using Engine.World.Objects;
using Game.Settings;

namespace Game.Menus;

/// <summary>
/// The item messages written out (#4480 to #4500): an item's name over the instruction manual's description of it and,
/// where a button uses it, how, in the control style set (#4295) and with the buttons the player has (#4294). The words
/// are the game's (<c>&lt;message&gt;_title</c>, <c>_description</c>, a line apiece, and <c>_controls</c>, or
/// <c>_controls_classic</c>, <c>_gba</c> and <c>_modern</c> where the styles differ, and <c>_controls_auto_run</c> where
/// AUTO RUN, #4290, changes them); in braces in them is what is drawn in place of words: <c>{icon}</c>, the item's
/// icon, and an action's name, the button it is on: the glyph of the cartridge's control it is on, as the cartridge's
/// messages draw a button, or, on a control the cartridge's messages draw none of (an item's own button, ARM, confirming),
/// the button bound to it, named and drawn as the options' Mapping page names and draws it (the cartridge's lettering has
/// not every character a button's name can hold, as an axis's "+"). The tanks of ammunition, the Energy Tank and the
/// Reserve Tank are written out so for the first of each kind alone; every later one shows the cartridge's message
/// (#4523, #4569, #4588). With the player's ITEM DESCRIPTIONS off, every item message is the cartridge's (#4787).
/// </summary>
public static class ItemMessages
{
    /// <summary>
    /// The messages whose description is written out only for the first of their kind, each with its item's type; a
    /// later one is the cartridge's own line under the title (#4523).
    /// </summary>
    private static readonly IReadOnlyDictionary<string, string> FirstOnly = new Dictionary<string, string>
    {
        ["missile_tank"] = "items/missile_tank.json",
        ["super_missile_tank"] = "items/super_missile_tank.json",
        ["power_bomb_tank"] = "items/power_bomb_tank.json",
        ["energy_tank"] = "items/energy_tank.json",
        ["reserve_tank"] = "items/reserve_tank.json",
    };

    /// <summary>
    /// The message named <paramref name="message"/> written out, or null for a message that is no item's. With ITEM
    /// DESCRIPTIONS off, and for a tank after the first of its kind, it is the cartridge's: its line,
    /// <c>&lt;message&gt;_cartridge</c>, under its title, or the title alone for one whose cartridge message has no line.
    /// </summary>
    public static WrittenMessage? Write(GameSession session, string message, MessageLettering lettering)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(lettering);
        GameText text = session.Text;
        if (!text.Has(message + "_description"))
            return null;
        if (!PlayerSettings.ItemDescriptions.In(session.Settings)
            || (FirstOnly.TryGetValue(message, out string? typeFile) && !FirstOfItsKind(session, typeFile)))
        {
            return new WrittenMessage(text.Get(message + "_title"),
                text.Has(message + "_cartridge") ? [Pieces(session, message, lettering, text.Get(message + "_cartridge"))] : []);
        }
        var lines = new List<IReadOnlyList<WrittenPiece>>();
        foreach (string line in text.Get(message + "_description").Split('\n'))
            lines.Add(Pieces(session, message, lettering, line));
        if (ControlsOf(session, message) is { } controls)
            lines.Add(Pieces(session, message, lettering, text.Get(controls)));
        return new WrittenMessage(text.Get(message + "_title"), lines);
    }

    /// <summary>
    /// Whether the item of the type in <paramref name="typeFile"/>, its message showing as it has just been collected, is the
    /// first of its kind: the amount it expands holds no more than Samus starts with and it added. She starts with energy
    /// alone (<see cref="Engine.Actors.Player.StartingEnergy"/>).
    /// </summary>
    private static bool FirstOfItsKind(GameSession session, string typeFile)
    {
        ItemType type = ItemType.Read(session.Content, typeFile);
        int starting = type.Expands == Engine.Actors.Inventory.Energy ? session.Player.Values.StartingEnergy : 0;
        return session.Player.Inventory.Capacity(type.Expands) <= starting + type.ExpandsBy;
    }

    /// <summary>The name of the words that say how the item <paramref name="message"/> announces is used now; null where none do.</summary>
    private static string? ControlsOf(GameSession session, string message)
    {
        GameText text = session.Text;
        string style = ControlStyle.Of(session) switch
        {
            ControlStyle.Kind.Classic => "classic",
            ControlStyle.Kind.Gba => "gba",
            ControlStyle.Kind.Modern => "modern",
            ControlStyle.Kind other => throw new InvalidOperationException($"The control style {other} has no words of its own."),
        };
        string autoRun = message + "_controls_auto_run", ofStyle = $"{message}_controls_{style}", ofAll = message + "_controls";
        if (text.Has(autoRun) && CartridgePlay.Allows(session, PlayerSettings.AutoRun))
            return autoRun;
        if (text.Has(ofStyle))
            return ofStyle;
        return text.Has(ofAll) ? ofAll : null;
    }

    /// <summary>The pieces of a line of <paramref name="message"/>'s words: the words, and what is drawn for each thing in braces.</summary>
    /// <exception cref="InvalidOperationException">A brace is not closed.</exception>
    private static List<WrittenPiece> Pieces(GameSession session, string message, MessageLettering lettering, string line)
    {
        var pieces = new List<WrittenPiece>();
        int at = 0;
        while (at < line.Length)
        {
            int open = line.IndexOf('{', at);
            if (open < 0)
            {
                pieces.Add(WrittenPiece.Of(line[at..]));
                break;
            }

            if (open > at)
                pieces.Add(WrittenPiece.Of(line[at..open]));
            int close = line.IndexOf('}', open);
            if (close < 0)
                throw new InvalidOperationException($"The words of the message \"{message}\" open a brace they do not close: \"{line}\".");
            string named = line[(open + 1)..close];
            if (named == "icon")
                pieces.Add(WrittenPiece.PictureAt(lettering.IconOf(message)));
            else if (Glyph(session, lettering, named) is { } glyph)
                pieces.Add(WrittenPiece.PictureAt(glyph));
            else
            {
                string button = ButtonMapping.NameOf(session.Options, session.Text, named, onController: Controllers.Played is not null);
                pieces.Add(WrittenPiece.Of(
                    OptionsMenuLook.Words("Button", button, OptionsMenuLook.Lettering.Small, 0, 0),
                    new Godot.Vector2I(button.Length * OptionsMenuLook.CellWidth, OptionsMenuLook.CellHeight(OptionsMenuLook.Lettering.Small))));
            }
            at = close + 1;
        }

        return pieces;
    }

    /// <summary>
    /// The glyph a message draws for the action named <paramref name="action"/>: played on a controller, that of
    /// the controller button bound to it as the controller played on prints it (<see cref="FaceButtons.GlyphOf"/>), none where
    /// no button it has a glyph for is bound; without one, and where its control has a face button bound before #4896
    /// (<see cref="Options.IsOldFaceButton"/>) and none since, the cartridge's glyph of the control the action is on.
    /// </summary>
    private static string? Glyph(GameSession session, MessageLettering lettering, string action)
    {
        IReadOnlyList<string> buttons = session.Options.ButtonsOf(action);
        if (Controllers.Played is not int controller
            || (buttons.Any(Options.IsOldFaceButton) && !buttons.Any(button => Options.FacePlaceOf(button) is not null)))
            return lettering.GlyphOf(session.Options.ControlOf(action));
        FaceLabels labels = ControllerInput.LabelsOf(session.Options, controller);
        return buttons
            .Select(button => ControllerNumberOf(button) is int number ? FaceButtons.GlyphOf(labels, number) : null)
            .Select(name => name is null ? null : lettering.GlyphOf(name))
            .FirstOrDefault(glyph => glyph is not null);
    }

    /// <summary>
    /// The controller button <paramref name="button"/> binds, where it lies: a face button's place, or any other
    /// button's number; none for a key, an axis or a face button bound before #4896.
    /// </summary>
    private static int? ControllerNumberOf(string button) =>
        Options.FacePlaceOf(button) ?? (button.StartsWith("pad:", StringComparison.Ordinal) && !Options.IsOldFaceButton(button)
            && int.TryParse(button["pad:".Length..], System.Globalization.CultureInfo.InvariantCulture, out int number) ? number : null);
}
