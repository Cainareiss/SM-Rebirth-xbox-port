namespace Rebirth.Values;

/// <summary>What a projectile leaves behind it as it flies: a missile its smoke, a beam its sparkles.</summary>
[Rebirth.Json.JsonSerializable]
public sealed partial class ProjectileTrailData
{
    /// <summary>On which of its updates it leaves the first.</summary>
    public int FirstAfter { get; set; }

    /// <summary>How many updates pass from one to the next.</summary>
    public int Every { get; set; }

    /// <summary>What it leaves while each step of its timeline shows, in the timeline's order.</summary>
    public List<ProjectileTrailStepData> Steps { get; set; } = [];
}
