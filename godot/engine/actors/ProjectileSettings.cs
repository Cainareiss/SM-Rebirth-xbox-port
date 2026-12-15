using Engine.Content;
using Engine.Input;
using Engine.Shared;
using Engine.World;

namespace Engine.Actors;

/// <summary>
/// How a projectile behaves, as settings: what it does on meeting terrain and a target, what the other side's shots
/// do to it, how it moves, how long it lasts and what it leaves. A projectile needs code of its own only for
/// behaviour no setting gives it.
/// </summary>
/// <remarks>
/// <code>
/// { "width": 8, "height": 8, "meeting_terrain": "ends", "terrain_by": "body", "ends_at_front": false, "meeting_target": "ends", "met_by_shot": "ignored",
///   "motion": "straight", "lasts_updates": 0, "view_margin": 64, "view_margin_below": 96, "picture": "shots/beam.png",
///   "terrain_shake": { "strength": 1, "updates": 30, "way": "both" } }
/// </code>
/// A step of its timeline may give the cue "size:&lt;width&gt;:&lt;height&gt;", which makes it that size: at once on its first
/// update, and on any later one once that update's move is made.
/// </remarks>
public sealed record ProjectileSettings
{
    /// <summary>Its width, in pixels.</summary>
    public int Width { get; init; } = 8;

    /// <summary>Its height, in pixels.</summary>
    public int Height { get; init; } = 8;

    /// <summary>What it does on meeting terrain or a solid.</summary>
    public ProjectileTerrain MeetingTerrain { get; init; }

    /// <summary>What of it meets terrain, and lands its hit on the terrain there.</summary>
    public ProjectileTerrainBy MeetsTerrainBy { get; init; }

    /// <summary>
    /// Whether what it leaves on ending is left at its front and not at its middle: half its width and half its
    /// height on from its middle along each way it was launched, as a shot that bursts against what it struck does.
    /// </summary>
    public bool EndsAtFront { get; init; }

    /// <summary>
    /// Where it stands against the player among the room's depths ("standing"); null for where what is launched
    /// lies, in front of the player (<see cref="Engine.World.RoomDepth.Launched"/>).
    /// </summary>
    public Standing? Standing { get; init; }

    /// <summary>What it does on hurting a target.</summary>
    public ProjectileTarget MeetingTarget { get; init; }

    /// <summary>What the other side's shots do to it.</summary>
    public ProjectileMetBy MetByShot { get; init; }

    /// <summary>How it moves.</summary>
    public ProjectileMoves Motion { get; init; }

    /// <summary>For one that accelerates, falls or homes: the speed it gains each update.</summary>
    public Pixels Acceleration { get; init; }

    /// <summary>
    /// For one that accelerates or homes: the most speed it reaches along either axis. For one that falls: the fastest
    /// it falls, which does not slow a throw upward. Zero for no limit.
    /// </summary>
    public Pixels SpeedLimit { get; init; }

    /// <summary>
    /// For one that accelerates, launched diagonally: the speed it gains each update along each axis, where that is
    /// not <see cref="Acceleration"/>; null for the same.
    /// </summary>
    public Pixels? DiagonalAcceleration { get; init; }
    /// <summary>
    /// The shake of the room it starts as terrain or something solid ends it, or the first time its hit lands on a
    /// thing of the room (a <see cref="Engine.World.RoomObject"/>: a door's cap, a gate); null for none.
    /// </summary>
    public RoomShake? TerrainShake { get; init; }
    /// <summary>The shake of the room it starts the first time its hit lands on anything else, an enemy; null for none.</summary>
    public RoomShake? TargetShake { get; init; }

    /// <summary>
    /// The sound asked for, by name, as terrain or something solid ends it, or the first time its hit lands on a thing
    /// of the room, as <see cref="TerrainShake"/> is started; empty for none. Its hit landing on anything else, an
    /// enemy, asks for none: the cartridge sounds a beam's or a missile's impact against its blocks alone.
    /// </summary>
    public string TerrainSound { get; init; } = "";
    /// <summary>Whether it delivers its hit to what it meets. One that does not only carries its ending, as a bomb does.</summary>
    public bool DeliversHit { get; init; } = true;

    /// <summary>
    /// Whether its hit lands on what belongs to the room as its blocks do ("meets_room_things"): the things that
    /// stand as part of the room, a door's cap or a gate among them, and an enemy that takes its turn with the room's
    /// objects. One that does not touches nothing of the room, as a shot the cartridge never tries against its
    /// blocks: it opens no door, whatever its hit would do to one.
    /// </summary>
    public bool MeetsRoomThings { get; init; } = true;

    /// <summary>
    /// Whether its hit lands on everything it overlaps in every update, as a blast does, instead of once on meeting a
    /// target.
    /// </summary>
    public bool HitsEachUpdate { get; init; }

    /// <summary>
    /// Whether, once launched, it gives its place in its weapon's pool up while it goes on ("holds_no_place"): for a
    /// shot that lasts as long as the room and would otherwise hold its place for good, so that enough of them out leave
    /// nothing to fire, not even at a door (the Murder Beam's charged shot, #4685).
    /// </summary>
    public bool HoldsNoPlace { get; init; }

    /// <summary>How many updates it lasts; zero for no limit.</summary>
    public int LastsUpdates { get; init; }

    /// <summary>
    /// How far outside the view, in pixels, it may travel before it is gone; negative for no limit. It is gone once
    /// its middle point lies beyond the margin, whatever its size.
    /// </summary>
    public int ViewMargin { get; init; } = 64;

    /// <summary>
    /// How many updates it waits where it was launched before it sets off, as a shot that gathers at a muzzle does.
    /// Its timeline plays and it can hit all the while.
    /// </summary>
    public int LaunchDelayUpdates { get; init; }

    /// <summary>
    /// How far below the view it may go before it is taken away, where that is not <see cref="ViewMargin"/>; below
    /// zero for the same. With a <see cref="ViewMargin"/> below zero, it is taken away only for falling this far below.
    /// </summary>
    public int ViewMarginBelow { get; init; } = -1;

    /// <summary>Its picture, as a path within the assets tree; empty for none.</summary>
    public string Picture { get; init; } = "";

    /// <summary>
    /// Where its picture's top-left corner lies from its centre, across and down, in pixels. Every picture of one
    /// projectile shares it. When not given, the picture's corner is the corner of the projectile's own rectangle.
    /// </summary>
    public (int X, int Y)? PictureOffset { get; init; }

    /// <summary>
    /// The data file of the timeline it is shown by, when it is animated; empty for one shown by its picture alone.
    /// "{direction}" in it, or in the picture, stands for the way the projectile was launched: "right", "up_right",
    /// "up", "up_left", "left", "down_left", "down" or "down_right"; "{side}" stands for "left" or "right", the way
    /// across it is going.
    /// </summary>
    public string Timeline { get; init; } = "";

    /// <summary>
    /// For a falling projectile launched upward, the data file of the timeline it changes to at the top of its arc;
    /// empty for one that keeps the timeline it left with. It takes the same placeholders.
    /// </summary>
    public string FallingTimeline { get; init; } = "";

    /// <summary>
    /// The data file of what it leaves behind it as it flies (<see cref="ProjectileTrail"/>); empty for one that leaves
    /// nothing. It takes the same placeholders.
    /// </summary>
    public string Trail { get; init; } = "";

    /// <summary>The data file of the timeline of the effect it leaves on ending; empty for none.</summary>
    public string EndingEffect { get; init; } = "";

    /// <summary>
    /// Where the effect it leaves on ending stands against the player ("ending_effect_standing"); null for where what
    /// is launched and left lies. What a shot leaves need not lie where the shot did.
    /// </summary>
    public Standing? EndingEffectStanding { get; init; }

    /// <summary>
    /// Whether the effect it leaves on ending holds one of the room's places for what enemies launch and leave
    /// ("ending_effect_holds_place"). The projectile is then out of play before the effect is made, so the place it
    /// held is free for it, and with none free the effect is not made.
    /// </summary>
    public bool EndingEffectHoldsPlace { get; init; }

    /// <summary>
    /// The side of the square from the view's corner the effect it leaves on ending must lie in to go on
    /// ("ending_effect_stays_within", <see cref="Effect.StaysWithin"/>); null for none.
    /// </summary>
    public int? EndingEffectStaysWithin { get; init; }

    /// <summary>
    /// The data file of the burst it leaves on ending: another projectile with a hit and settings of its own, as an
    /// explosion is; empty for none. The burst plays its first update in the turn that leaves it.
    /// </summary>
    public string EndingBurst { get; init; } = "";

    /// <summary>The sound asked for as it ends, by name; empty for none.</summary>
    public string EndingSound { get; init; } = "";

    /// <summary>The rumble the player feels as it ends, as its explosion is felt ("ending_rumble"); null for none.</summary>
    public Rumble? EndingRumble { get; init; }

    /// <summary>
    /// The data file of the timeline it plays itself when a shot destroys it, where it is; empty for one that is
    /// gone on its next update, leaving what it drops then. Shot down, the projectile holds still, stops shots no
    /// longer, harms what it touches and ends on it; what one with a timeline drops is left as the timeline ends, in
    /// the place it held.
    /// </summary>
    public string ShotTimeline { get; init; } = "";

    /// <summary>What it may leave when a shot destroys it; null for one that leaves nothing.</summary>
    public DropTable? Drops { get; init; }

    /// <summary>The settings <paramref name="data"/> writes, each it does not give the plain projectile's.</summary>
    /// <exception cref="InvalidDataException">They give a size that is not positive, a negative lifetime, or a bounce no projectile makes.</exception>
    public static ProjectileSettings From(ProjectileData data)
    {
        ArgumentNullException.ThrowIfNull(data);
        var plain = new ProjectileSettings();
        var settings = new ProjectileSettings
        {
            Width = data.Width ?? plain.Width,
            Height = data.Height ?? plain.Height,
            MeetingTerrain = data.MeetingTerrain ?? plain.MeetingTerrain,
            MeetsTerrainBy = data.TerrainBy ?? plain.MeetsTerrainBy,
            EndsAtFront = data.EndsAtFront ?? false,
            Standing = data.Standing,
            MeetingTarget = data.MeetingTarget ?? plain.MeetingTarget,
            MetByShot = data.MetByShot ?? plain.MetByShot,
            Motion = data.Motion ?? plain.Motion,
            Acceleration = data.Acceleration ?? Pixels.Zero,
            SpeedLimit = data.SpeedLimit ?? Pixels.Zero,
            DiagonalAcceleration = data.DiagonalAcceleration,
            TerrainShake = data.TerrainShake is { } terrainShake ? RoomShake.From(terrainShake) : null,
            TargetShake = data.TargetShake is { } targetShake ? RoomShake.From(targetShake) : null,
            TerrainSound = data.TerrainSound ?? "",
            DeliversHit = data.DeliversHit ?? true,
            MeetsRoomThings = data.MeetsRoomThings ?? true,
            HitsEachUpdate = data.HitsEachUpdate ?? false,
            HoldsNoPlace = data.HoldsNoPlace ?? false,
            LastsUpdates = data.LastsUpdates ?? 0,
            ViewMargin = data.ViewMargin ?? plain.ViewMargin,
            LaunchDelayUpdates = data.LaunchDelayUpdates ?? 0,
            ViewMarginBelow = data.ViewMarginBelow ?? plain.ViewMarginBelow,
            Picture = data.Picture ?? "",
            PictureOffset = data.PictureOffset is { } offset ? (offset.X, offset.Y) : null,
            Timeline = data.Timeline ?? "",
            FallingTimeline = data.FallingTimeline ?? "",
            Trail = data.Trail ?? "",
            EndingEffect = data.EndingEffect ?? "",
            EndingEffectStanding = data.EndingEffectStanding,
            EndingEffectHoldsPlace = data.EndingEffectHoldsPlace ?? false,
            EndingEffectStaysWithin = data.EndingEffectStaysWithin,
            ShotTimeline = data.ShotTimeline ?? "",
            EndingBurst = data.EndingBurst ?? "",
            EndingSound = data.EndingSound ?? "",
            EndingRumble = data.EndingRumble is { } endingRumble ? Rumble.From(endingRumble) : null,
            Drops = data.Drops is { } drops ? DropTable.From(drops) : null,
        };
        if (settings.Width <= 0 || settings.Height <= 0 || settings.LastsUpdates < 0)
            throw new InvalidDataException("A projectile's settings give a size that is not positive or a negative lifetime.");
        if (settings.MeetsTerrainBy is ProjectileTerrainBy.FrontEdge or ProjectileTerrainBy.LeadingSide or ProjectileTerrainBy.Middle && settings.MeetingTerrain == ProjectileTerrain.Bounces)
            throw new InvalidDataException("A projectile's settings meet terrain where each of its moves ends, by its middle or by the edge or side it leads with, and bounce, which no projectile does.");
        return settings;
    }
}
