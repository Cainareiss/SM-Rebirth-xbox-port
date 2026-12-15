namespace Rebirth.Values;

/// <summary>How a projectile behaves, as settings: each not given is the projectile's own default.</summary>
[Rebirth.Json.JsonSerializable]
public sealed partial class ProjectileData
{
    /// <summary>How wide it is.</summary>
    public int? Width { get; set; }

    /// <summary>How tall it is.</summary>
    public int? Height { get; set; }

    /// <summary>What it does on meeting terrain or a solid.</summary>
    public ProjectileTerrain? MeetingTerrain { get; set; }

    /// <summary>What of it meets terrain.</summary>
    public ProjectileTerrainBy? TerrainBy { get; set; }

    /// <summary>Whether it ends at the front of what stops it.</summary>
    public bool? EndsAtFront { get; set; }

    /// <summary>Where it stands among what stands in the room.</summary>
    public Standing? Standing { get; set; }

    /// <summary>What it does on hurting a target.</summary>
    public ProjectileTarget? MeetingTarget { get; set; }

    /// <summary>What happens to it met by the other side's shot.</summary>
    public ProjectileMetBy? MetByShot { get; set; }

    /// <summary>How it moves.</summary>
    public ProjectileMoves? Motion { get; set; }

    /// <summary>How much speed it gains each update.</summary>
    public Pixels? Acceleration { get; set; }

    /// <summary>The speed it gains no more than.</summary>
    public Pixels? SpeedLimit { get; set; }

    /// <summary>How much speed it gains each update going corner to corner.</summary>
    public Pixels? DiagonalAcceleration { get; set; }

    /// <summary>The shake of the room as it meets terrain.</summary>
    public RoomShakeData? TerrainShake { get; set; }

    /// <summary>The shake of the room as it meets a target.</summary>
    public RoomShakeData? TargetShake { get; set; }

    /// <summary>The sound of it meeting terrain.</summary>
    public string? TerrainSound { get; set; }

    /// <summary>Whether it delivers its hit.</summary>
    public bool? DeliversHit { get; set; }

    /// <summary>Whether it meets the room's things.</summary>
    public bool? MeetsRoomThings { get; set; }

    /// <summary>Whether it hits again on every update it touches.</summary>
    public bool? HitsEachUpdate { get; set; }

    /// <summary>Whether it holds no place among the launched things of the room.</summary>
    public bool? HoldsNoPlace { get; set; }

    /// <summary>How many updates it lasts; none for as long as nothing ends it.</summary>
    public int? LastsUpdates { get; set; }

    /// <summary>How far outside the view it lasts.</summary>
    public int? ViewMargin { get; set; }

    /// <summary>How many updates pass between its launch and its first move.</summary>
    public int? LaunchDelayUpdates { get; set; }

    /// <summary>How far below the view it lasts.</summary>
    public int? ViewMarginBelow { get; set; }

    /// <summary>Its picture.</summary>
    public string? Picture { get; set; }

    /// <summary>Where its picture lies from its place.</summary>
    public Point? PictureOffset { get; set; }

    /// <summary>Its timeline, by its data file.</summary>
    public string? Timeline { get; set; }

    /// <summary>Its timeline while it falls.</summary>
    public string? FallingTimeline { get; set; }

    /// <summary>The data file of what it leaves behind it as it flies.</summary>
    public string? Trail { get; set; }

    /// <summary>The effect it leaves as it ends.</summary>
    public string? EndingEffect { get; set; }

    /// <summary>Where the effect it leaves stands.</summary>
    public Standing? EndingEffectStanding { get; set; }

    /// <summary>Whether the effect it leaves holds a place among the launched things.</summary>
    public bool? EndingEffectHoldsPlace { get; set; }

    /// <summary>How far within the view the effect it leaves stays.</summary>
    public int? EndingEffectStaysWithin { get; set; }

    /// <summary>Its timeline once shot.</summary>
    public string? ShotTimeline { get; set; }

    /// <summary>The burst it leaves as it ends.</summary>
    public string? EndingBurst { get; set; }

    /// <summary>The sound it makes as it ends.</summary>
    public string? EndingSound { get; set; }

    /// <summary>The rumble the player feels as it ends, as its explosion is felt.</summary>
    public RumbleData? EndingRumble { get; set; }

    /// <summary>What it leaves behind when it is destroyed.</summary>
    public DropTableData? Drops { get; set; }
}
