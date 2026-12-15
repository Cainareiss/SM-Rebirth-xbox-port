namespace Rebirth.Values;

/// <summary>What the data file of an enemy whose behaviour is a mod's code gives it (#4979).</summary>
[Rebirth.Json.JsonSerializable]
public sealed partial class ScriptedEnemyValues : EnemyValues
{
    /// <summary>The file of code that behaves for it, by its path in the mod.</summary>
    public string Code { get; set; } = "";

    /// <summary>The numbers its code asks for, each by its name.</summary>
    public Dictionary<string, double>? Numbers { get; set; }
}
