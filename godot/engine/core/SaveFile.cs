using Rebirth.Json;

namespace Engine.Core;

/// <summary>
/// The save slots. It reads, writes, copies and clears them, each a plain text file in the saves folder. It holds no
/// live state of a game being played.
/// </summary>
public sealed class SaveFile
{
    private readonly string _folder;

    /// <summary>Save slots kept in <paramref name="folder"/>, an absolute path, of which there are <paramref name="slots"/>.</summary>
    public SaveFile(string folder, int slots)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(folder);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(slots);
        _folder = Path.GetFullPath(folder);
        Slots = slots;
    }

    /// <summary>How many slots there are, numbered from 1.</summary>
    public int Slots { get; }

    /// <summary>Whether a slot holds a saved game.</summary>
    public bool Has(int slot) => File.Exists(FileOf(slot));

    /// <summary>Writes a saved game to a slot, replacing what it held.</summary>
    public void Write(int slot, SaveData data)
    {
        ArgumentNullException.ThrowIfNull(data);
        Keep(FileOf(slot), data.Serialize());
    }

    /// <summary>Reads the saved game a slot holds.</summary>
    /// <exception cref="InvalidOperationException">The slot is empty.</exception>
    /// <exception cref="InvalidDataException">The slot's file cannot be read as a saved game.</exception>
    public SaveData Read(int slot)
    {
        string file = FileOf(slot);
        if (!File.Exists(file))
            throw new InvalidOperationException($"Save slot {slot} is empty.");
        try
        {
            var data = new SaveData();
            data.Deserialize(File.ReadAllText(file));
            return data;
        }
        catch (JsonReadException exception)
        {
            throw new InvalidDataException($"Save slot {slot} cannot be read: {exception.Message}", exception);
        }
    }

    /// <summary>Copies one slot's saved game over another's.</summary>
    public void Copy(int from, int to) => Write(to, Read(from));

    /// <summary>Empties a slot. Emptying an empty slot changes nothing.</summary>
    public void Clear(int slot) => Drop(FileOf(slot));

    /// <summary>
    /// Whether the game these slots are of has been completed: a record kept beside the slots, which saving, copying
    /// and emptying a slot leave as it is.
    /// </summary>
    public bool GameCompleted => File.Exists(CompletedFile);

    /// <summary>Records that the game has been completed.</summary>
    public void MarkCompleted()
    {
        Keep(CompletedFile, "");
    }

    /// <summary>Drops the record that the game has been completed. Dropping one that is not kept changes nothing.</summary>
    public void ForgetCompletion() => Drop(CompletedFile);

    /// <summary>
    /// The slot last chosen to be played, numbered from 1: a record kept beside the slots, so that the choice of saved
    /// game begins on it the next time the game is started. The first slot, until one has been chosen.
    /// </summary>
    /// <exception cref="InvalidDataException">The record names no slot.</exception>
    public int ChosenSlot
    {
        get
        {
            if (!File.Exists(ChosenFile))
                return 1;
            string kept = File.ReadAllText(ChosenFile);
            return int.TryParse(kept, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out int slot) && slot >= 1 && slot <= Slots
                ? slot
                : throw new InvalidDataException($"The record of the slot last chosen, {ChosenFile}, holds \"{kept}\", which is none of the {Slots} slots.");
        }

        set
        {
            ArgumentOutOfRangeException.ThrowIfLessThan(value, 1);
            ArgumentOutOfRangeException.ThrowIfGreaterThan(value, Slots);
            Keep(ChosenFile, value.ToString(System.Globalization.CultureInfo.InvariantCulture));
        }
    }

    /// <summary>Whether any slot holds a saved game.</summary>
    public bool HoldsAny => Enumerable.Range(1, Slots).Any(Has);

    /// <summary>The file that is the record of the game's completion.</summary>
    private string CompletedFile => Path.Combine(_folder, "completed");

    /// <summary>The file that is the record of the slot last chosen.</summary>
    private string ChosenFile => Path.Combine(_folder, "chosen");

    /// <summary>
    /// Writes <paramref name="text"/> as the file <paramref name="file"/> of the saves folder, making the folder if there is
    /// none. A folder that stands where the file is kept, made there by hand, is deleted first, with all it holds: the
    /// file's place is the game's, and a folder there would stop the game's writing it.
    /// </summary>
    private void Keep(string file, string text)
    {
        Directory.CreateDirectory(_folder);
        if (Directory.Exists(file))
            Directory.Delete(file, recursive: true);
        File.WriteAllText(file, text);
    }

    /// <summary>
    /// Deletes a record kept in the saves folder, when it is kept. The folder is made only by the first record written,
    /// so before then there is none, and <see cref="File.Delete"/> throws for a file in a folder that does not exist.
    /// </summary>
    private static void Drop(string file)
    {
        if (File.Exists(file))
            File.Delete(file);
    }

    /// <summary>The file a slot is kept in.</summary>
    private string FileOf(int slot)
    {
        if (slot < 1 || slot > Slots)
            throw new ArgumentOutOfRangeException(nameof(slot), slot, $"Slots are numbered 1 through {Slots}.");
        return Path.Combine(_folder, $"slot{slot}.json");
    }
}
