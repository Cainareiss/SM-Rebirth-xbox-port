namespace Rebirth.Values;

/// <summary>What a projectile leaves behind it while one step of its timeline shows.</summary>
[Rebirth.Json.JsonSerializable]
public sealed partial class ProjectileTrailStepData
{
    /// <summary>Each thing left; none for a step that leaves nothing.</summary>
    public List<LeftEffectData> Leaves { get; set; } = [];
}
