using SuperMetroid.Core.Progression;
using SuperMetroid.Core.Samus.Artwork;
using SuperMetroid.Core.Samus.Projectiles;
using Segment = SuperMetroid.Core.Samus.Projectiles.SamusProjectileSegment;
using SparkleBeat = SuperMetroid.Core.Animation.AnimationBeat<SuperMetroid.Core.Samus.Projectiles.ProjectileTrailFrame, SuperMetroid.Core.Samus.Projectiles.ProjectileTrailCue>;

namespace SuperMetroid.AssetExtraction.Engine;

/// <summary>
/// What Samus's shots leave behind them: smoke behind a missile, and behind a beam a sparkle on one side of it or on
/// each, placed by the picture the shot shows and the way it flies, in the colours of the shot's beams.
/// </summary>
public sealed partial class EngineAssetWriter
{
    /// <summary>The folder the trails are written in.</summary>
    private const string TrailFolder = "samus/shots/trails";

    /// <summary>The updates from a shot's launch to its first trail, and from one to the next for most shots.</summary>
    private const int TrailInterval = 4;

    /// <summary>The updates from one trail to the next of an uncharged shot with the Wave Beam and neither the Spazer nor the Plasma Beam.</summary>
    private const int WaveTrailInterval = 3;

    /// <summary>The updates from one trail to the next of a super missile.</summary>
    private const int SuperMissileTrailInterval = 2;

    /// <summary>The sparkles' timelines written, each by its file, with what it shows.</summary>
    private readonly Dictionary<string, string> _sparkles = new(StringComparer.Ordinal);

    /// <summary>The two sparkles a beam's shot leaves.</summary>
    private static ProjectileTrailAnimations SparklesOf(SamusBeamCombination beams, bool charged) =>
        (charged ? ProjectileTrailDefinitions.ChargedBeamTrails : ProjectileTrailDefinitions.UnchargedBeamTrails)[beams];

    /// <summary>The frames of the trails the shots on the sheet of <paramref name="beams"/> leave: her missiles' are on the Power Beam's.</summary>
    private static HashSet<string> TrailFramesOn(SamusBeamCombination beams)
    {
        List<ProjectileTrailAnimations> left = [SparklesOf(beams, charged: false), SparklesOf(beams, charged: true)];
        if (beams == SamusBeamCombination.Power)
            left.Add(ProjectileTrailDefinitions.MissileTrail);
        if (beams == SamusBeamCombination.Spazer)
            left.Add(ProjectileTrailDefinitions.SpazerAttackTrail);
        return [.. left.SelectMany(pair => new[] { pair.Left, pair.Right }).SelectMany(ProjectileTrailSparkleAnimations.PlayedBeats)
            .OfType<SparkleBeat.Frame>().Select(beat => ProjectileSheetFrames.TrailFrame(beat.Shown))];
    }

    /// <summary>The trail of a beam's shot that flies each way <paramref name="animation"/> gives it an animation for; null for one that leaves none.</summary>
    private string? BeamTrail(SamusBeamCombination beams, SamusBeamCombination pictured, bool charged, string name, Func<SamusProjectileDirection, Segment> animation)
    {
        ProjectileTrailFamilyGroup group = charged ? ProjectileTrailFamilyGroup.Charged : ProjectileTrailFamilyGroup.Uncharged;
        int every = beams.HasWave && !charged && !beams.HasSpazer && !beams.HasPlasma ? WaveTrailInterval : TrailInterval;
        return WriteTrail($"{BeamsName(pictured)}/{name}", pictured, SparklesOf(beams, charged), every, ShotDirections, animation,
            direction => ProjectileTrailPlacements.List(group, beams, direction));
    }

    /// <summary>The trail of a missile or a super missile.</summary>
    private string MissileTrail(bool super, string name, SamusBeamCombination pictured, Func<SamusProjectileDirection, Segment> animation) =>
        WriteTrail(name, pictured, ProjectileTrailDefinitions.MissileTrail, super ? SuperMissileTrailInterval : TrailInterval, ShotDirections, animation,
            direction => ProjectileTrailPlacements.List(ProjectileTrailFamilyGroup.Uncharged, SamusBeamCombination.Power, direction))
        ?? throw new InvalidDataException($"Samus's {name} leaves no trail, which the old game's does.");

    /// <summary>The trail of a special attack's lights, which the old game reads as charged shots of its beam fired straight up.</summary>
    private string SpecialAttackTrail(string name, SamusBeamCombination beams, Segment segment) =>
        WriteTrail(name, beams, SparklesOf(beams, charged: true), TrailInterval, [("up", SamusProjectileDirection.UpFacingRight, null)], _ => segment,
            direction => ProjectileTrailPlacements.List(ProjectileTrailFamilyGroup.Charged, beams, direction))
        ?? throw new InvalidDataException($"The lights of {name} leave no trail, which the old game's do.");

    /// <summary>The trail of the spazer special attack's trailing pair, which differs by whether they rise to meet or not.</summary>
    private string SpazerAttackTrail(string name, SamusBeamCombination pictured, Segment segment) =>
        WriteTrail(name, pictured, ProjectileTrailDefinitions.SpazerAttackTrail, TrailInterval,
            [("up", SamusProjectileDirection.UpFacingRight, null), ("down", SamusProjectileDirection.DownFacingLeft, null)], _ => segment,
            direction => ProjectileTrailPlacements.SpazerAttackTrailingPairList(direction))
        ?? throw new InvalidDataException("The spazer special attack's trailing pair leaves no trail, which the old game's does.");

    /// <summary>
    /// Writes what a shot leaves flying each of <paramref name="ways"/>, and gives the path that names it: one file where
    /// every way leaves the same, and otherwise one for each, with the way's place in the path. Null, and nothing written,
    /// for a shot that leaves nothing whichever way it flies.
    /// </summary>
    private string? WriteTrail(string name, SamusBeamCombination pictured, ProjectileTrailAnimations pair, int every,
        IReadOnlyList<(string Name, SamusProjectileDirection Direction, SamusProjectileDirection? Twin)> ways,
        Func<SamusProjectileDirection, Segment> animation, Func<SamusProjectileDirection, ProjectileTrailPlacementList?> placements)
    {
        string? left = SparkleFile(pictured, pair, onLeft: true), right = SparkleFile(pictured, pair, onLeft: false);
        if (left is null && right is null)
            return null;

        string Trail(SamusProjectileDirection direction)
        {
            var steps = new List<ProjectileTrailStepData>();
            foreach (SamusProjectileFrameId frame in NamedShotTimeline(animation(direction)).Steps.Select(step => ShotFrameNamed(step.Picture ?? "")))
            {
                var step = new ProjectileTrailStepData();
                if (placements(direction) is { } list && ProjectileTrailPlacements.Start(list, frame) is { } placed)
                {
                    if (left is not null)
                        step.Leaves.Add(new() { Effect = left, At = new() { X = placed.Left.X, Y = placed.Left.Y } });
                    if (right is not null)
                        step.Leaves.Add(new() { Effect = right, At = new() { X = placed.Right.X, Y = placed.Right.Y } });
                }

                steps.Add(step);
            }

            return new ProjectileTrailData { FirstAfter = TrailInterval, Every = every, Steps = steps }.Serialize();
        }

        var written = new List<(string Way, string Trail)>();
        foreach ((string way, SamusProjectileDirection direction, SamusProjectileDirection? twin) in ways)
        {
            string trail = Trail(direction);
            if (twin is { } other && Trail(other) != trail)
                throw new InvalidDataException($"Samus's {name} shots leave one trail fired straight {way} facing right and another facing left, which the Godot game cannot say.");
            written.Add((way, trail));
        }

        if (written.All(one => one.Trail == written[0].Trail))
        {
            _tree.WriteData($"{TrailFolder}/{name}.json", written[0].Trail);
            return $"{TrailFolder}/{name}.json";
        }

        foreach ((string way, string trail) in written)
            _tree.WriteData($"{TrailFolder}/{name}_{way}.json", trail);
        return $"{TrailFolder}/{name}_{{direction}}.json";
    }

    /// <summary>
    /// Writes, once for each sheet, the timeline of the sparkle on one side of <paramref name="pair"/> in the pictures of
    /// <paramref name="pictured"/>, and gives its path; null for a side nothing is left on.
    /// </summary>
    private string? SparkleFile(SamusBeamCombination pictured, ProjectileTrailAnimations pair, bool onLeft)
    {
        ProjectileTrailSegment sparkle = onLeft ? pair.Left : pair.Right;
        if (sparkle == ProjectileTrailSegment.EndsWithoutSparkle)
            return null;
        EngineSheetPictures pictures = ShotPictures(pictured);
        var steps = new List<TimelineStepData>();
        foreach ((ProjectileTrailFrame frame, int below) in SparkleUpdates(pair, onLeft))
        {
            string picture = pictures.Of(ProjectileSheetFrames.TrailFrame(frame));
            if (steps.Count > 0 && steps[^1].Picture == picture && (steps[^1].Offset?.Y ?? 0) == below)
                steps[^1].Updates++;
            else
                steps.Add(new TimelineStepData { Picture = picture, Updates = 1, Offset = below == 0 ? null : new() { Y = below } });
        }

        string timeline = new TimelineData { Steps = steps, Offset = new() { X = pictures.OffsetX, Y = pictures.OffsetY } }.Serialize();

        // An ice sparkle falls alike on either side, but for the spazer attack's pair, which both play the left one's.
        string kind = pair == ProjectileTrailDefinitions.SpazerAttackTrail ? onLeft ? "attack_left" : "attack_right"
            : sparkle is ProjectileTrailSegment.LeftIce or ProjectileTrailSegment.RightIce ? "ice"
            : EngineSheets.FileName(sparkle.ToString());
        string file = $"{TrailFolder}/{BeamsName(pictured)}/sparkle_{kind}.json";
        if (_sparkles.TryGetValue(file, out string? before))
            return before == timeline ? file : throw new InvalidDataException($"Two of her shots' sparkles written to {file} differ.");
        _tree.WriteData(file, timeline);
        _sparkles[file] = timeline;
        return file;
    }

    /// <summary>
    /// What the sparkle on one side of <paramref name="pair"/> shows on each update: its picture, and how far below where
    /// it was left. The old game plays the left sparkle and then the right, and a fall moves the sparkle its cue names,
    /// whichever side plays it: of two that both play the left one's animation, the left falls for both and the right never.
    /// </summary>
    private static IEnumerable<(ProjectileTrailFrame Frame, int Below)> SparkleUpdates(ProjectileTrailAnimations pair, bool onLeft)
    {
        List<(ProjectileTrailFrame Frame, List<ProjectileTrailCue> Falls)> left = PlayedUpdates(pair.Left), right = PlayedUpdates(pair.Right), own = onLeft ? left : right;
        ProjectileTrailCue moved = onLeft ? ProjectileTrailCue.MoveLeftDown : ProjectileTrailCue.MoveRightDown;
        int below = 0;
        for (int update = 0; update < own.Count; update++)
        {
            int byLeft = update < left.Count ? left[update].Falls.Count(fall => fall == moved) : 0;
            int byRight = update < right.Count ? right[update].Falls.Count(fall => fall == moved) : 0;
            // The left one shows before the right one's falls of this update are made.
            yield return (own[update].Frame, below + byLeft + (onLeft ? 0 : byRight));
            below += byLeft + byRight;
        }
    }

    /// <summary>A sparkle's animation, update by update: the frame it shows, and the falls it makes as it comes to it.</summary>
    private static List<(ProjectileTrailFrame Frame, List<ProjectileTrailCue> Falls)> PlayedUpdates(ProjectileTrailSegment sparkle)
    {
        var updates = new List<(ProjectileTrailFrame Frame, List<ProjectileTrailCue> Falls)>();
        var falls = new List<ProjectileTrailCue>();
        foreach (SparkleBeat beat in ProjectileTrailSparkleAnimations.PlayedBeats(sparkle))
        {
            switch (beat)
            {
                case SparkleBeat.Event fall:
                    falls.Add(fall.Raised);
                    break;
                case SparkleBeat.Frame shown:
                    for (int update = 0; update < shown.Duration; update++)
                    {
                        updates.Add((shown.Shown, falls));
                        falls = [];
                    }

                    break;
                default:
                    throw new InvalidDataException($"A sparkle has a beat this does not know: {beat.GetType().Name}.");
            }
        }

        return updates;
    }
}
