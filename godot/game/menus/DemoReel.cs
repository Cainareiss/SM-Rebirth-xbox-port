using Engine.Core;
using Engine.Input;

namespace Game.Menus;

/// <summary>
/// Where a diagnostic run begins (#4907, <see cref="DiagnosticGame"/>): no title, but the first of the title's demos
/// at once, from every set it has, a completed game's after its own, which the schedule then goes through straight
/// (<see cref="DemoSchedule.StraightThrough"/>).
/// </summary>
public partial class DemoReel : GameMode
{
    /// <summary>Hands over to the first demo of the first set.</summary>
    public override GameMode Step(GameInput input)
    {
        var data = new TitleData();
        Session.Content.ReadData(TitleMode.StandardDataFile, data.Deserialize);
        List<IReadOnlyList<string>> sets = [.. data.DemoSets, .. data.CompletedDemoSets];
        string demo = Session.Service<DemoSchedule>().FromTitle(sets);
        Session.BeginAgain();
        return AttractDemoMode.Of(Session.Content, demo);
    }
}
