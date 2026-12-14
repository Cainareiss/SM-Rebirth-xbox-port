namespace Engine.Content;

/// <summary>
/// The names of the words a diagnostic run shows while the program that started it records and packs it (#4907,
/// <see cref="Core.DiagnosticHost"/>), each in the game's words in the player's language. In braces in them is what the
/// game writes in their place.
/// </summary>
public static class DiagnosticWords
{
    /// <summary>The CPU recording is being started; the demos play once it has.</summary>
    public const string Starting = "diagnostic_starting";

    /// <summary>The demos are over, and the CPU recording is being saved.</summary>
    public const string Saving = "diagnostic_saving";

    /// <summary>The recording is being cut down to the game's own thread switches.</summary>
    public const string Filtering = "diagnostic_filtering";

    /// <summary>The report is being compressed into parts, <c>{percent}</c> of it so far.</summary>
    public const string Packing = "diagnostic_packing";

    /// <summary>All is done: the folder of parts to send has been opened.</summary>
    public const string Done = "diagnostic_done";

    /// <summary>The program failed, for <c>{reason}</c>.</summary>
    public const string Failed = "diagnostic_failed";

    /// <summary>The program went away before it said it was done.</summary>
    public const string Lost = "diagnostic_lost";
}
