using Engine.Collision;
using Engine.Mods;
using Engine.Shared;
using Engine.Tests.World;
using Rebirth.Scripting;

namespace Engine.Tests.Mods;

/// <summary>Checks of an enemy whose behaviour is a mod's code (#4979).</summary>
public sealed class ScriptedEnemyChecks
{
    private static readonly string[] OpenRoom = ["................", "................", "................", "................", "................", "################"];

    private const string Values = """{"health": 20, "contact_damage": 0, "code": "code/drifter.luau", "numbers": {"speed": 1.5}}""";

    [Check]
    public void AnEnemyOfAModMovesAsItsCodeSays()
    {
        using var mod = new CodeFolder("""
            local Drifter = {}
            function Drifter.behave(self) self:move_across(self:number("speed")) end
            return Drifter
            """);
        using var world = new StandInWorld(OpenRoom).StartAt(40, 40);
        ScriptedEnemy enemy = Placed(world, mod);
        Pixels start = enemy.Position.X;

        world.Step(2);

        Expect.Equal(start + Pixels.FromWhole(3), enemy.Position.X);
    }

    [Check]
    public void AnErrorInItsCodeNamesTheModTheFileAndTheLine()
    {
        using var mod = new CodeFolder("return { behave = function(self)\n self:move_across(self:number(\"none\")) end }");
        using var world = new StandInWorld(OpenRoom).StartAt(40, 40);
        Placed(world, mod);

        string said = "";
        try
        {
            world.Step(1);
        }
        catch (ModCodeException error)
        {
            said = error.Message;
        }

        Expect.True(said.StartsWith($"{Path.GetFileName(mod.Folder)}: code/drifter.luau:2:", StringComparison.Ordinal), said);
    }

    private static ScriptedEnemy Placed(StandInWorld world, CodeFolder mod)
    {
        world.Assets.With("drifter.json", Values);
        // The session lays the mods installed as it begins, so the folder is laid once it has begun.
        world.Session.Content.LayOver([mod.Folder]);
        var enemy = new ScriptedEnemy { Name = "Drifter", DataFile = "drifter.json" };
        StandInWorld.AddCollider(enemy, ColliderRole.Body, new PixelRect(-8, -8, 16, 16));
        StandInWorld.AddCollider(enemy, ColliderRole.Hurtbox, new PixelRect(-8, -8, 16, 16));
        world.Place(enemy, 160, 40);
        world.Setup();
        return enemy;
    }

    /// <summary>A throwaway mod's folder holding one file of code.</summary>
    private sealed class CodeFolder : IDisposable
    {
        public string Folder { get; } = Path.Combine(Path.GetTempPath(), "engine-checks", "code-" + Guid.NewGuid().ToString("N"));

        public CodeFolder(string code)
        {
            Directory.CreateDirectory(Path.Combine(Folder, "code"));
            File.WriteAllText(Path.Combine(Folder, "code", "drifter.luau"), code);
        }

        public void Dispose() => Directory.Delete(Folder, recursive: true);
    }
}
