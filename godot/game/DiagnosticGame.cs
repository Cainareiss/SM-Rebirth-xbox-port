namespace Game;

/// <summary>
/// The game as a diagnostic run plays it (#4907, <see cref="Engine.Core.FrameTimes"/>): from the player's own files,
/// settings and mods, nothing pressed, so the title's opening plays to the title at rest, which, left alone, shows its
/// demos straight through, every set one after another, those of a completed game too, with no return to the title
/// between them (<see cref="Menus.DemoSchedule.StraightThrough"/>). The run is over once the last has played out.
/// </summary>
public partial class DiagnosticGame : SuperMetroid
{
    /// <summary>Its demos go straight through.</summary>
    protected override Menus.DemoSchedule CreateDemoSchedule() => Menus.DemoSchedule.StraightThrough();
}
