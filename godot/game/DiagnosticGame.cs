namespace Game;

/// <summary>
/// The game as a diagnostic run plays it (#4907, <see cref="Engine.Core.FrameTimes"/>): from the player's own files,
/// settings and mods, nothing pressed, and no title: the title's demos from the first (<see cref="Menus.DemoReel"/>),
/// straight through, every set one after another, those of a completed game too
/// (<see cref="Menus.DemoSchedule.StraightThrough"/>). The run is over once the last has played out.
/// </summary>
public partial class DiagnosticGame : SuperMetroid
{
    /// <summary>It begins on the first demo.</summary>
    public override Engine.Core.GameMode CreateFirstMode() => new Menus.DemoReel();

    /// <summary>Its demos go straight through.</summary>
    protected override Menus.DemoSchedule CreateDemoSchedule() => Menus.DemoSchedule.StraightThrough();
}
