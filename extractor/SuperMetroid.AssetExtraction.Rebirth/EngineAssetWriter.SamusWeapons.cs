using SuperMetroid.Core;
using SuperMetroid.Core.Spatial;
using System.Globalization;
using SuperMetroid.AssetExtraction.Artwork;
using SuperMetroid.Core.Animation;
using SuperMetroid.Core.Assets;
using SuperMetroid.Core.Audio;
using SuperMetroid.Core.Compatibility;
using SuperMetroid.Core.Earthquakes;
using SuperMetroid.Core.Enemies;
using SuperMetroid.Core.Progression;
using SuperMetroid.Core.Samus.Abilities;
using SuperMetroid.Core.Samus.Artwork;
using SuperMetroid.Core.Samus.Projectiles;
using Segment = SuperMetroid.Core.Samus.Projectiles.SamusProjectileSegment;

namespace SuperMetroid.AssetExtraction.Engine;

/// <summary>
/// Samus's weapons: the beam in every combination she can carry, plain and charged, and the hyper beam; missiles and
/// super missiles; bombs and power bombs; the special attacks and the echoes of a shinespark. Each shot's hit is what
/// the enemies' reactions are written against: a beam's carries "beam" and each of its beams' kinds, and "charged"
/// when it is; the rest carry the one kind of what they are.
/// </summary>
public sealed partial class EngineAssetWriter
{
    /// <summary>The data files of her weapons, in the order the Godot game is given them.</summary>
    private static readonly string[] SamusWeaponFiles =
    [
        "samus/weapons/beam.json", "samus/weapons/missile.json", "samus/weapons/super_missile.json", "samus/weapons/bomb.json",
        "samus/weapons/power_bomb.json",
    ];

    /// <summary>The data file of the shot of a shinespark's echoes.</summary>
    private const string ShinesparkEchoFile = "samus/shots/shinespark_echo.json";

    /// <summary>The pool of places her beams, missiles and a crash's echoes share.</summary>
    private const string ShotPool = "shots";

    /// <summary>The beams that combine, with the equipment each is in the Godot game and the kind its hit carries.</summary>
    private static readonly (SamusBeamFlags Beam, string Equipment, string Kind)[] SamusBeams =
    [
        (SamusBeamFlags.Wave, "wave_beam", "wave"), (SamusBeamFlags.Ice, "ice_beam", "ice"), (SamusBeamFlags.Spazer, "spazer", "spazer"),
        (SamusBeamFlags.Plasma, "plasma_beam", "plasma"),
    ];

    /// <summary>The ways a shot can be launched, as the Godot game names them, with the old direction of each.</summary>
    private static readonly (string Name, SamusProjectileDirection Direction, SamusProjectileDirection? Twin)[] ShotDirections =
    [
        ("right", SamusProjectileDirection.Right, null), ("up_right", SamusProjectileDirection.UpRight, null),
        ("up", SamusProjectileDirection.UpFacingRight, SamusProjectileDirection.UpFacingLeft), ("up_left", SamusProjectileDirection.UpLeft, null),
        ("left", SamusProjectileDirection.Left, null), ("down_left", SamusProjectileDirection.DownLeft, null),
        ("down", SamusProjectileDirection.DownFacingRight, SamusProjectileDirection.DownFacingLeft), ("down_right", SamusProjectileDirection.DownRight, null),
    ];

    private readonly Dictionary<string, EngineSheetPictures> _shotPictures = new(StringComparer.Ordinal);

    /// <summary>Which picture of a sheet each frame of her shots' animations shows.</summary>
    private ProjectileFrameBindings ShotFrames => _cartridge.Projectiles.FrameBindings;

    /// <summary>The name of a combination of beams in file names.</summary>
    private static string BeamsName(SamusBeamCombination beams) => EngineSheets.FileName(SamusBeamCombinationKeys.Written.Of(beams));

    /// <summary>The pictures of the shots as one combination of beams colours them, cut once into a folder named for it.</summary>
    private EngineSheetPictures ShotPictures(SamusBeamCombination beams)
    {
        string sheet = SpriteSheetDefinitions.FileNames[ProjectileSheetFrames.For(beams)];
        if (_shotPictures.TryGetValue(sheet, out EngineSheetPictures? cut))
            return cut;
        // The flare at the end of her arm cannon is cut from the same sheet, in the same colours. Each picture has its map
        // of regions beside it: her colourings change her shots' colours region by region, as the hyper beam's cycle
        // does a colour that two of the sheet's inks share. What the shots leave behind them is cut with them.
        const string shots = "Projectile.";
        HashSet<string> trails = TrailFramesOn(beams);
        IEnumerable<string> frames = _sheets.FramesOf(SpriteFamily, sheet)
            .Where(frame => frame.StartsWith(shots, StringComparison.Ordinal) || frame.StartsWith(FlareFrames, StringComparison.Ordinal) || trails.Contains(frame));
        return _shotPictures[sheet] = _sheets.CutNamed(_tree, SpriteFamily, $"samus/shots/{BeamsName(beams)}/pictures", sheet, frames, null,
            frame => EngineSheets.FileName(frame[(frame.IndexOf('.', StringComparison.Ordinal) + 1)..]),
            regionMaps: true);
    }

    /// <summary>What the names of the flare's frames on a sheet of her shots begin with.</summary>
    private const string FlareFrames = "Flare.";

    /// <summary>
    /// The flare at the end of her arm cannon while she holds a charge: when it shows, its three parts' timelines,
    /// where its pictures are for each combination of beams, and where it lies by how she stands, faces and aims.
    /// The old flare's parts are counted down a step before they are drawn, which the Godot flare does too.
    /// </summary>
    private ChargeFlareData ChargeFlareWritten()
    {
        const string main = "FlareMain";
        string[] rings = ["Widest", "Wider", "Wide", "Narrow", "Narrower", "Narrowest"];
        EngineSheetPictures power = ShotPictures(SamusBeamCombination.Power);

        // A step's picture is written by its name alone: the same name in the folder of each combination of beams.
        TimelineStepData Step(string part, string picture, int updates)
        {
            string path = power.Of($"{FlareFrames}{part}.{picture}");
            return new TimelineStepData { Picture = Path.GetFileNameWithoutExtension(path), Updates = updates };
        }

        // The glow: embers that swell to a white ball, then the ball and its starburst in turn for good.
        const int held = 4, embers = SuperMetroid.Core.Samus.Projectiles.ChargeFlareAnimationDefinitions.EmberGlowPlays, swelling = embers;
        var glow = new List<TimelineStepData>();
        for (int turn = 0; turn < embers; turn++)
        {
            glow.Add(Step(main, "Ember", held));
            glow.Add(Step(main, "Glow", held));
        }

        for (int turn = 0; turn < swelling; turn++)
        {
            glow.Add(Step(main, "WhiteBall", held));
            glow.Add(Step(main, "Glow", held));
        }

        // The loop is written as one round of it, each of its turns: the hyper beam counts the glow back through them
        // one by one before it reaches the swelling.
        int loop = glow.Count;
        for (int turn = 0; turn < SuperMetroid.Core.Samus.Projectiles.ChargeFlareAnimationDefinitions.StarburstPlays; turn++)
        {
            glow.Add(Step(main, "WhiteBall", held));
            glow.Add(Step(main, "Starburst", held));
        }

        // A ring of sparks as she faces right; the game mirrors it as she faces left, the cartridge's own left-facing
        // ring being the same pictures mirrored.
        TimelineData Ring(string speed, int[] updates)
        {
            var steps = new List<TimelineStepData>();
            for (int index = 0; index < rings.Length; index++)
                steps.Add(Step($"Flare{speed}SparksRight", "Sparks" + rings[index], updates[index]));
            return new TimelineData { Steps = steps, LoopsTo = 0 };
        }

        int[] slow = [6, 5, 4, 4, 4, 4], fast = [5, 4, 3, 3, 3, 3];
        // The pictures of each combination of beams: the folder they were cut into, which combinations that share a
        // sheet share, and where a picture's corner lies from the flare's place.
        var byBeams = new Dictionary<string, FlarePicturesData>(StringComparer.Ordinal);
        foreach (SamusBeamCombination beams in Enum.GetValues<SamusBeamCombination>())
        {
            EngineSheetPictures pictures = ShotPictures(beams);
            string ember = pictures.Of($"{FlareFrames}{main}.Ember");
            string folder = ember[..ember.LastIndexOf('/')];
            byBeams[BeamsName(beams)] = new() { Folder = folder, X = pictures.OffsetX, Y = pictures.OffsetY };
        }

        SuperMetroid.Core.Samus.Artwork.BeamFlarePlacements placed = _cartridge.Projectiles.FlarePlacement;

        // The grapple's flare has places of its own, which are also where its line is laid from.
        ChargeFlarePlacements grapplePlaced = _cartridge.Projectiles.Grapple.FlarePlacement;
        Dictionary<string, Dictionary<string, Point>> Places(bool running) => PlacesOf(placed, running);
        static Dictionary<string, Dictionary<string, Point>> PlacesOf(ChargeFlarePlacements placed, bool running)
        {
            var right = new Dictionary<string, Point>(StringComparer.Ordinal);
            var left = new Dictionary<string, Point>(StringComparer.Ordinal);
            foreach ((string aim, SamusProjectileDirection toRight, SamusProjectileDirection toLeft) in SamusAims)
            {
                Offset16<RoomPixels> rightward = placed.AtMuzzle(running, toRight), leftward = placed.AtMuzzle(running, toLeft);
                right[aim] = new() { X = rightward.X, Y = rightward.Y };
                left[aim] = new() { X = leftward.X, Y = leftward.Y };
            }

            return new Dictionary<string, Dictionary<string, Point>>(StringComparer.Ordinal) { ["right"] = right, ["left"] = left };
        }

        var turning = new Dictionary<string, Point>(StringComparer.Ordinal);
        foreach ((string name, SuperMetroid.Core.Samus.Poses.SamusTurningAim aim) in new[]
                 {
                     ("up", SuperMetroid.Core.Samus.Poses.SamusTurningAim.Up), ("neutral", SuperMetroid.Core.Samus.Poses.SamusTurningAim.Neutral),
                     ("down", SuperMetroid.Core.Samus.Poses.SamusTurningAim.Down),
                 })
        {
            Offset16<RoomPixels> at = placed.WhileTurning(aim);
            turning[name] = new() { X = at.X, Y = at.Y };
        }

        return new ChargeFlareData
        {
            ShowsFrom = SuperMetroid.Core.Samus.Projectiles.ChargeFlareAnimationDefinitions.MainFlareShownFrom,
            SparksFrom = SuperMetroid.Core.Samus.Projectiles.ChargeFlareAnimationDefinitions.SparksShownFrom,
            HyperPictureUpdates = SuperMetroid.Core.Samus.Projectiles.ChargeFlareAnimationDefinitions.HyperBeamPictureUpdates,
            HyperFirstPictureUpdates = SuperMetroid.Core.Samus.Projectiles.ChargeFlareAnimationDefinitions.HyperBeamFirstPictureUpdates,
            Pictures = byBeams,
            Main = new() { Steps = glow, LoopsTo = loop },
            SlowRight = Ring("Slow", slow),
            FastRight = Ring("Fast", fast),
            Places = new(StringComparer.Ordinal) { ["standing"] = Places(running: false), ["running"] = Places(running: true) },
            GrapplePlaces = new(StringComparer.Ordinal) { ["standing"] = PlacesOf(grapplePlaced, running: false), ["running"] = PlacesOf(grapplePlaced, running: true) },
            TurningPlaces = turning,
        };
    }

    /// <summary>The picture a frame of a shot's animation shows; empty for a frame that shows nothing.</summary>
    private string ShotPicture(EngineSheetPictures pictures, SamusProjectileFrameId frame) =>
        ShotFrames.Resolve(frame) is { } sprite ? pictures.Of(ProjectileSheetFrames.ProjectileFrame(sprite)) : "";

    /// <summary>
    /// The steps of one of her shots' animations, from the segment it starts with, each step's picture the name of the old
    /// frame it shows (<see cref="ShotFrameNamed"/>): what the shot's timeline and its trail are both written from, step
    /// for step.
    /// </summary>
    private static TimelineData NamedShotTimeline(Segment segment)
    {
        (List<IAnimationBeat<SamusProjectileFrameId, NoAnimationCue>> lead, List<IAnimationBeat<SamusProjectileFrameId, NoAnimationCue>>? cycle) =
            EngineTimelines.Played(SamusProjectileAnimations.Segments, SamusProjectileAnimations.StartingWith(segment));
        return EngineTimelines.Of<SamusProjectileFrameId, NoAnimationCue>(lead, cycle, static frame => "#" + frame, static _ => null);
    }

    /// <summary>The old frame a step of <see cref="NamedShotTimeline"/> shows.</summary>
    private static SamusProjectileFrameId ShotFrameNamed(string named) => Enum.Parse<SamusProjectileFrameId>(named[1..]);

    /// <summary>
    /// The timeline of one of her shots' animations, from the segment it starts with. Where it is the timeline of
    /// something that hits, each step where the old frame's size changes gives the cue that makes the projectile that
    /// size.
    /// </summary>
    private TimelineData ShotTimeline(EngineSheetPictures pictures, Segment segment, bool sized, bool restsAtEnd = false)
    {
        TimelineData timeline = NamedShotTimeline(segment);
        List<TimelineStepData> steps = timeline.Steps;
        if (restsAtEnd && timeline.LoopsTo is null)
            timeline.LoopsTo = steps.Count - 1;
        int loopsTo = timeline.LoopsTo ?? -1;
        (int Width, int Height)? size = null;
        for (int index = 0; index < steps.Count; index++)
        {
            TimelineStepData step = steps[index];
            string named = step.Picture ?? "";
            if (named.Length == 0)
                continue;
            SamusProjectileFrameId frame = ShotFrameNamed(named);
            step.Picture = ShotPicture(pictures, frame);
            if (!sized)
                continue;
            Extent16<RoomPixels> radius = SamusProjectileFrameDefinitions.Radius(frame);
            (int Width, int Height) now = (radius.X * 2, radius.Y * 2);
            if (now.Width <= 0 || now.Height <= 0)
                throw new InvalidDataException($"The frame {frame} of one of Samus's shots has no size, which something that hits must have.");
            if (size != now || index == loopsTo)
                step.Cues = [string.Create(CultureInfo.InvariantCulture, $"size:{now.Width}:{now.Height}")];
            size = now;
        }

        timeline.Offset = new() { X = pictures.OffsetX, Y = pictures.OffsetY };
        return timeline;
    }

    /// <summary>
    /// Writes the timelines of a kind of shot, one for each way it can be launched, under <paramref name="folder"/>,
    /// and gives the path that names them all, with the way's place in it.
    /// </summary>
    private string WriteShotTimelines(string folder, string name, EngineSheetPictures pictures, Func<SamusProjectileDirection, Segment> animation)
    {
        foreach ((string way, SamusProjectileDirection direction, SamusProjectileDirection? twin) in ShotDirections)
        {
            Segment segment = animation(direction);
            if (twin is { } other && animation(other) != segment)
                throw new InvalidDataException($"Samus's {name} shots look one way fired straight {way} facing right and another facing left, which the Godot game cannot say.");
            _tree.WriteData($"{folder}/{name}_{way}.json", ShotTimeline(pictures, segment, sized: true).Serialize());
        }

        return $"{folder}/{name}_{{direction}}.json";
    }

    /// <summary>The first size of a shot's animation, as the old game gives a shot its size as it is fired.</summary>
    private static (int Width, int Height) FirstShotSize(Segment segment)
    {
        Extent16<RoomPixels> radius = SamusProjectilePlayback.InitialRadius(segment);
        return (Math.Max(1, radius.X * 2), Math.Max(1, radius.Y * 2));
    }

    /// <summary>What every shot that flies shares: it is gone a way outside the view, as far as the old game lets it fly.</summary>
    private static ProjectileData FlyingShot(Segment first, string timeline)
    {
        (int width, int height) = FirstShotSize(first);
        int margin = SamusProjectileMotionDefinitions.MovementWindowApron;
        if (SamusProjectileMotionDefinitions.MovementWindowFarEdge - ScreenGeometry.ScreenWidthPixels != margin)
            throw new InvalidDataException("Samus's shots fly further past one side of the view than the other, which one margin cannot say.");
        return new ProjectileData
        {
            Width = width,
            Height = height,
            Motion = ProjectileMoves.Accelerating,

            // The cartridge draws her shots straight after her, and so behind her and in front of the enemies that
            // stand behind her: one fired from within her outline comes out from behind her.
            Standing = Standing.JustBehind,
            ViewMargin = margin,
            ViewMarginBelow = SamusProjectileMotionDefinitions.MovementWindowFarEdge - ScreenGeometry.ScreenHeightPixels,
            Timeline = timeline,
        };
    }

    /// <summary>One of the speeds the old game gives along the axis a shot flies on, which it gives signed for the way.</summary>
    private static SignedEightEight Along(PixelVelocity<RoomPixels> acceleration) =>
        acceleration.X.IsZero ? throw new InvalidDataException("A shot fired across gains no speed across.") : acceleration.X;

    /// <summary>The projectile of a beam shot of one combination: how it flies, what it passes through, how it looks and what it leaves.</summary>
    private ProjectileData BeamProjectile(SamusBeamCombination beams, SamusBeamCombination pictured, bool charged, string name, bool passesWalls, bool leavesTrail = true)
    {
        SamusProjectileKind kind = SamusProjectileSelection.BeamShot(beams, charged);
        EngineSheetPictures pictures = ShotPictures(pictured);
        string folder = $"samus/shots/{BeamsName(pictured)}";
        string timeline = WriteShotTimelines(folder, name, pictures, direction => SamusProjectileKinds.Animation(kind, direction));
        ProjectileData projectile = FlyingShot(SamusProjectileKinds.Animation(kind, SamusProjectileDirection.Right), timeline);
        if (leavesTrail)
            projectile.Trail = BeamTrail(beams, pictured, charged, name, direction => SamusProjectileKinds.Animation(kind, direction));
        SignedEightEight straight = Along(SamusProjectileAccelerations.For(SamusProjectileDirection.Right).Beam);
        SignedEightEight slanted = Along(SamusProjectileAccelerations.For(SamusProjectileDirection.DownRight).Beam);
        projectile.Acceleration = EngineNames.Distance(straight);
        if (slanted != straight)
            projectile.DiagonalAcceleration = EngineNames.Distance(slanted);

        // A beam with the wave beam in it passes through walls, striking what it crosses; one with the plasma beam in
        // it passes through what it hurts and can hurt it again.
        projectile.MeetingTerrain = passesWalls ? ProjectileTerrain.PassesThroughAndHits : ProjectileTerrain.EndsAndHits;

        // A beam meets the room's blocks by the edge it leads with, once for each way it moves, and is stopped only
        // when every block across that edge stops it; and what it leaves on ending is left at its front.
        projectile.TerrainBy = ProjectileTerrainBy.FrontEdge;
        projectile.EndsAtFront = true;
        projectile.MeetingTarget = beams.HasPlasma ? ProjectileTarget.PassesThroughAndRehits : ProjectileTarget.Ends;
        if (!passesWalls)
        {
            string burst = $"{folder}/burst.json";
            _tree.WriteData(burst, ShotTimeline(pictures, Segment.BeamExplosion, sized: false).Serialize());
            projectile.EndingEffect = burst;
            // The cartridge draws the explosions of her shots and her bombs before all else, over everything.
            projectile.EndingEffectStanding = Standing.Topmost;
            // The cartridge sounds a beam's impact as it meets terrain alone, not as its hit lands on an enemy.
            projectile.TerrainSound = EngineNames.Sound(EnemySound.BeamImpact);
        }

        return projectile;
    }

    /// <summary>The damage of the Chainsaw's strike: the cartridge's 150, struck through the Super Missile's column (150 / 2 × 2).</summary>
    private const int ChainsawDamage = 150;

    /// <summary>
    /// The Chainsaw's projectile, made from the shot it stands in for: where it starts stays its own, its size is the
    /// charged Wave shot's as that shot's animation plays, its picture the charge flare's starburst in the Chainsaw's
    /// colours, and it is still, gone by no view, and it meets what it
    /// touches on every update, striking a target again each time the target can be struck.
    /// </summary>
    private ProjectileData ChainsawProjectile(ProjectileData standard)
    {
        ProjectileData chainsaw = Copied(standard);
        chainsaw.Picture = null;
        chainsaw.Acceleration = null;
        chainsaw.ViewMarginBelow = null;

        // Its size is the charged Wave shot's as that shot's animation plays, which the cartridge's Chainsaw plays as
        // its own, reading past the end of the uncharged table (Classic's SamusProjectileSelection): sixteen pixels wide,
        // swelling from 24 to 48 tall and back, on a cycle of sixteen updates (#4373). The cartridge draws none of it: its
        // characters for the Chainsaw are uploaded from zeros past the beam tile table, so what shows where it is fired is
        // the charge flare, a starburst in the Chainsaw's own colours. Its picture is that starburst, from the Chainsaw's
        // sheet, at every step (#4621).
        SamusProjectileKind kind = SamusProjectileSelection.BeamShot(SamusBeamCombination.SpazerPlasmaWave, charged: false);
        EngineSheetPictures sizes = ShotPictures(SamusBeamCombination.Wave);
        EngineSheetPictures chainsawSheet = ShotPictures(SamusBeamCombination.SpazerPlasmaWave);
        string starburst = chainsawSheet.Of($"{FlareFrames}FlareMain.Starburst");
        foreach ((string way, SamusProjectileDirection direction, SamusProjectileDirection? _) in ShotDirections)
        {
            TimelineData timeline = ShotTimeline(sizes, SamusProjectileKinds.Animation(kind, direction), sized: true);
            foreach (TimelineStepData step in timeline.Steps)
                step.Picture = starburst;
            timeline.Offset = new() { X = chainsawSheet.OffsetX, Y = chainsawSheet.OffsetY };
            _tree.WriteData($"samus/shots/chainsaw/plain_{way}.json", timeline.Serialize());
        }

        chainsaw.Timeline = "samus/shots/chainsaw/plain_{direction}.json";
        (int width, int height) = FirstShotSize(SamusProjectileKinds.Animation(kind, SamusProjectileDirection.Right));
        (chainsaw.Width, chainsaw.Height) = (width, height);
        chainsaw.Motion = ProjectileMoves.Still;
        chainsaw.MeetingTarget = ProjectileTarget.PassesThroughAndRehits;
        chainsaw.HitsEachUpdate = true;
        chainsaw.ViewMargin = -1;
        return chainsaw;
    }

    /// <summary>The damage of the Murder Beam's charged shot: the record the cartridge's charged all-beams shot reads past the end of its table.</summary>
    private const int MurderBeamDamage = 200;

    /// <summary>
    /// The Murder Beam's charged projectile, made from the shot it stands in for: where it starts stays its own, and
    /// it is still, unseen, a point, met by no terrain, gone by no view, and it meets what it touches on every update,
    /// striking a target again each time the target can be struck.
    /// </summary>
    private static ProjectileData MurderBeamProjectile(ProjectileData standard)
    {
        ProjectileData murder = Copied(standard);
        murder.Timeline = null;
        murder.Picture = null;
        murder.Acceleration = null;
        murder.ViewMarginBelow = null;
        // The cartridge's radii are nought: a point an enemy meets where its own radius covers it. The narrowest area a
        // projectile has is a pixel either side of its middle.
        murder.Width = 2;
        murder.Height = 2;
        murder.Motion = ProjectileMoves.Still;
        murder.MeetingTerrain = ProjectileTerrain.PassesThrough;
        murder.MeetingTarget = ProjectileTarget.PassesThroughAndRehits;
        murder.HitsEachUpdate = true;
        murder.ViewMargin = -1;
        // It holds no place of the shots out once fired. On the cartridge each holds one of the five for as long as the
        // room lasts, so five of them leave nothing to fire, not even at the door out: a softlock, which is not kept
        // (#4685).
        murder.HoldsNoPlace = true;
        return murder;
    }

    /// <summary>Writes the beam: every combination she can carry, plain and charged, and the hyper beam.</summary>
    private void WriteSamusBeam()
    {
        const SamusBeamCombination plain = SamusBeamCombination.Power;
        static List<string> Kinds(SamusBeamCombination beams, bool charged = false)
        {
            List<string> kinds = ["beam"];
            foreach ((SamusBeamFlags beam, string _, string kind) in SamusBeams)
            {
                if ((beams.Components & beam) != SamusBeamFlags.None)
                    kinds.Add(kind);
            }

            if (charged)
                kinds.Add("charged");
            return kinds;
        }

        // A shot that passes through walls and strikes what it passes, the Wave Beam's and the Hyper Beam's, reads the
        // blocks it strikes moving up or down as the cartridge's Wave scan does (the game's WaveShot).
        List<WeaponShotData> Shots(ProjectileData projectile)
        {
            var shot = new WeaponShotData { Side = 0, Projectile = projectile };
            if (projectile.MeetingTerrain == ProjectileTerrain.PassesThroughAndHits)
                shot.Scene = "res://game/samus/wave_shot.tscn";
            return [shot];
        }
        // Nothing turns a beam's shot away.
        string? Sound(SamusBeamCombination beams, bool charged) => SamusProjectileSoundRouting.Resolve(charged, beams) is { } sound
            ? EngineNames.Sound(sound, SoundRequestPriority.Essential)
            : null;
        string SoundOf(SamusBeamCombination beams, bool charged) =>
            Sound(beams, charged) ?? throw new InvalidDataException($"The {beams} beam makes no sound as it is fired, which this expects it to.");

        // The old game moves a beam on from the speed it is fired at before it first moves; the Godot game after. So
        // it is launched with the first gain already in its speed.
        SignedEightEight straight = Along(SamusProjectileAccelerations.For(SamusProjectileDirection.Right).Beam);
        SignedEightEight slanted = Along(SamusProjectileAccelerations.For(SamusProjectileDirection.DownRight).Beam);
        var weapon = new WeaponStatsData
        {
            Name = "beam",
            Damage = SamusProjectileDamageDefinitions.UnchargedBeamDamage[plain],
            Kinds = Kinds(plain),
            Speed = EngineNames.Distance(SamusProjectileMotionDefinitions.CardinalSpeed + straight),
            DiagonalSpeed = EngineNames.Distance(SamusProjectileMotionDefinitions.DiagonalSpeed + slanted),
            InheritsSpeed = true,
            Cooldown = SamusProjectileCooldowns.Read(plain, BeamShotCooldowns.Shot.Uncharged),
            HeldCooldown = SamusProjectileCooldowns.Read(plain, BeamShotCooldowns.Shot.HeldFire),
            // A shot fired on the update of the press or on the one after waits the plain wait
            // (BeamFiring.TryFireBeam: both input-edge latches); only one the hold alone fires waits the longer.
            PressCarriesOver = true,
            MaxLive = SamusProjectileSystem.PlaceCount,
            // Beams and missiles share the five places: a beam takes one however many projectiles show it.
            Pool = ShotPool,
            Places = 1,
            ChargeUpdates = BeamChargeDefinitions.FullyChargedCounter,
            ChargeNeeds = "charge_beam",
            PartChargeFires = true,
            ChargedDamageTimes = SamusProjectileDamageDefinitions.ChargedBeamDamageMultiplier,
            ChargedKind = "charged",
            ChargedCooldown = SamusProjectileCooldowns.Read(plain, BeamShotCooldowns.Shot.Charged),
            Sound = SoundOf(plain, charged: false),
            ChargedSound = SoundOf(plain, charged: true),
            Projectile = BeamProjectile(plain, plain, charged: false, "plain", passesWalls: false),
            // The power beam's charged shot, fired with the charge beam alone.
            ChargedShots = Shots(BeamProjectile(plain, plain, charged: true, "charged", passesWalls: false)),
        };

        // Each variant is named by its beams, so that a mod changes one by its name (#4859).
        var variants = new Dictionary<string, WeaponVariantData>();
        static string Named(List<string> when) => string.Join("_", when.Select(equipment => equipment.EndsWith("_beam", StringComparison.Ordinal) ? equipment[..^"_beam".Length] : equipment));
        var variantOf = new Dictionary<SamusBeamCombination, WeaponVariantData>();
        foreach (SamusBeamCombination beams in SamusBeamCombinationKeys.ListedOrder)
        {
            if (!beams.CanBeEquipped || beams == plain)
                continue;
            if (SamusProjectileCooldowns.Read(beams, BeamShotCooldowns.Shot.Charged) != SamusProjectileCooldowns.Read(plain, BeamShotCooldowns.Shot.Charged) ||
                SamusProjectileCooldowns.Read(beams, BeamShotCooldowns.Shot.HeldFire) != SamusProjectileCooldowns.Read(plain, BeamShotCooldowns.Shot.HeldFire))
                throw new InvalidDataException($"The {beams} beam waits its own time after a charged or a held shot, which the weapon's one wait for each cannot say.");
            var when = new List<string>();
            foreach ((SamusBeamFlags beam, string equipment, string _) in SamusBeams)
            {
                if ((beams.Components & beam) != SamusBeamFlags.None)
                    when.Add(equipment);
            }

            var variant = new WeaponVariantData
            {
                When = when,
                Damage = SamusProjectileDamageDefinitions.UnchargedBeamDamage[beams],
                Kinds = Kinds(beams),
                Cooldown = SamusProjectileCooldowns.Read(beams, BeamShotCooldowns.Shot.Uncharged),
                Shots = Shots(BeamProjectile(beams, beams, charged: false, "plain", beams.HasWave)),
                ChargedShots = Shots(BeamProjectile(beams, beams, charged: true, "charged", beams.HasWave)),
            };
            if (Sound(beams, charged: false) is { } sound)
                variant.Sound = sound;
            if (Sound(beams, charged: true) is { } chargedSound)
                variant.ChargedSound = chargedSound;
            variants.Add(Named(when), variant);
            variantOf[beams] = variant;
        }

        // The glitch beams: Spazer and Plasma switched on together, the Chainsaw (with Wave), the Spacetime Beam (with
        // Ice), the Murder Beam (with both) and the two alone. Each is a beam of its own, its variant naming all it
        // needs, so that it is what fires for those beams and has an identity of its own (the owner's ruling,
        // 2026-12-03, #2712). Until each is built it is a stub: a copy of the shot those beams fired before, that of
        // the same beams with Spazer in place of Plasma.
        foreach (SamusBeamCombination beams in SamusBeamCombinationKeys.ListedOrder)
        {
            if (beams.CanBeEquipped)
                continue;
            SamusBeamCombination standard = SamusBeamCombinations.Of(beams.Components & ~SamusBeamFlags.Plasma);
            if (!variantOf.TryGetValue(standard, out WeaponVariantData? copied))
                throw new InvalidDataException($"The glitch beam {beams} has no ordinary {standard} beam to stand in for it.");
            var when = new List<string>();
            foreach ((SamusBeamFlags beam, string equipment, string _) in SamusBeams)
            {
                if ((beams.Components & beam) != SamusBeamFlags.None)
                    when.Add(equipment);
            }

            WeaponVariantData glitch = Copied(copied);
            glitch.When = when;

            // Enemies take each glitch beam by a column of their own tables, the Chainsaw's through a kind alone below,
            // the others' through a kind of their own beside their shots' (EngineReactions.GlitchBeamColumns); the VAR
            // Beam's (Spazer with Plasma) destroys whatever its shots harm with one hit (#4624).
            string? ownKind = beams == SamusBeamCombination.SpazerPlasma ? EngineReactions.VarBeamKind
                : beams == SamusBeamCombination.SpazerPlasmaIce ? EngineReactions.SpacetimeKind
                : beams == SamusBeamCombination.SpazerPlasmaIceWave ? EngineReactions.MurderKind
                : null;

            // The Spacetime Beam's shots are of a class of their own, which holds play from the press as the beam's
            // travel gathers (the owner's design, #4114, #4623); they look and fly as the stub's. It does not charge:
            // the hold, everything stopped, stands for its charge, and a hold carried through the reset fires nothing.
            if (beams == SamusBeamCombination.SpazerPlasmaIce)
            {
                glitch.Charges = false;
                foreach (WeaponShotData shot in (glitch.Shots ?? []).Concat(glitch.ChargedShots ?? []))
                    shot.Scene = "res://game/samus/spacetime_shot.tscn";
            }

            // The Murder Beam's charged shot, the cartridge's safe one fired left: it stays where it is fired, unseen,
            // for as long as the room lasts, a point that strikes whatever comes to it again each time it can be struck,
            // for the cartridge's 200 (the record its charged all-beams shot reads past the end of the table). The
            // cartridge's other Murder shots crash it: they are not emulated, and its plain shot stays the stub (#4115).
            if (beams == SamusBeamCombination.SpazerPlasmaIceWave)
            {
                glitch.ChargedDamage = MurderBeamDamage;
                glitch.Kinds = Kinds(beams);
                foreach (WeaponShotData shot in glitch.ChargedShots ?? [])
                {
                    shot.Projectile = MurderBeamProjectile(shot.Projectile!);
                    // Its point shows where it strikes, a look of the Godot game's own (#4622).
                    shot.Scene = "res://game/samus/murder_shot.tscn";
                }
            }

            // The Chainsaw's plain shot, the cartridge's uncharged Wave, Spazer and Plasma: unseen and still, struck for
            // 150, gone on any update no power bomb is exploding through, its first update's Wave scan opening a blue
            // door it lies in. It does not charge: its charged shot reads past the end of the cartridge's charged table and
            // runs whatever Samus's changing state holds as code (#4113), which is not emulated, so no stand-in is fired
            // for it either (#4686).
            if (beams == SamusBeamCombination.SpazerPlasmaWave)
            {
                glitch.Charges = false;
                glitch.Damage = ChainsawDamage;
                // Its strike is of a kind of its own: enemies take it as a Super Missile, through that column, and a
                // blue door's cap opens to it, as to the cartridge's beam family; no other door does.
                glitch.Kinds = ["chainsaw"];
                foreach (WeaponShotData shot in glitch.Shots ?? [])
                {
                    shot.Projectile = ChainsawProjectile(shot.Projectile!);
                    shot.Scene = "res://game/samus/chainsaw_shot.tscn";
                }
            }

            // The VAR Beam's shots (Spazer with Plasma) fly as the stub's and are black with white highlights (#4624).
            if (beams == SamusBeamCombination.SpazerPlasma)
            {
                foreach (WeaponShotData shot in (glitch.Shots ?? []).Concat(glitch.ChargedShots ?? []))
                    shot.Scene = "res://game/samus/var_beam_shot.tscn";
            }

            if (ownKind is not null)
                glitch.Kinds.Add(ownKind);
            variants.Add(Named(when), glitch);
        }

        // The hyper beam: a charged plasma shot to whatever it strikes, with its own damage, drawn in the colours of the
        // wave and plasma beams it is given with, passing through walls as a wave beam does. It fires for as long as
        // the attack is held and cannot be charged. Its equipment is named with the beams it switches on, so that it
        // is the shot that names the most of what she carries.
        const SamusBeamCombination hyper = SamusBeamCombination.Plasma, hyperPictured = SamusBeamCombination.PlasmaWave;
        variants.Add("hyper", new WeaponVariantData
        {
            When = ["hyper_beam", "charge_beam", "wave_beam", "plasma_beam"],
            Damage = SamusProjectileDamageDefinitions.HyperBeamDamage,
            Kinds = Kinds(hyper, charged: true),
            Cooldown = SamusProjectileCooldownDefinitions.HyperBeamShot,
            HeldCooldown = SamusProjectileCooldownDefinitions.HyperBeamShot,
            Charges = false,
            Sound = SoundOf(hyper, charged: true),
            Shots = Shots(BeamProjectile(hyper, hyperPictured, charged: true, "hyper", passesWalls: true, leavesTrail: false)),
        });
        weapon.Variants = variants;
        _tree.WriteData(SamusWeaponFiles[0], weapon.Serialize());
    }

    /// <summary>A shake of the room the old game starts, as a projectile's settings say one.</summary>
    private static RoomShakeData Shake(EarthquakeShake shake, int updates) => new()
    {
        Strength = ShakeStrength(shake),
        Updates = updates,
        Way = ShakeWayOf(shake),
        Reach = ShakeReachOf(shake),
    };

    /// <summary>Writes the missile or the super missile.</summary>
    private void WriteSamusMissile(bool super)
    {
        const SamusBeamCombination pictured = SamusBeamCombination.Power;
        SamusProjectileKind kind = SamusProjectileSelection.Missile(super);
        EngineSheetPictures pictures = ShotPictures(pictured);
        string name = super ? "super_missile" : "missile";
        string timeline = WriteShotTimelines("samus/shots", name, pictures, direction => SamusProjectileKinds.Animation(kind, direction));
        ProjectileData projectile = FlyingShot(SamusProjectileKinds.Animation(kind, SamusProjectileDirection.Right), timeline);
        projectile.Trail = MissileTrail(super, name, pictured, direction => SamusProjectileKinds.Animation(kind, direction));
        SamusDirectionAccelerations straight = SamusProjectileAccelerations.For(SamusProjectileDirection.Right);
        SamusDirectionAccelerations slanted = SamusProjectileAccelerations.For(SamusProjectileDirection.DownRight);

        // Once lit, a missile gains what a beam gains and then its own; a super missile only its own.
        projectile.Acceleration = EngineNames.Distance(super ? Along(straight.SuperMissile) : Along(straight.Beam) + Along(straight.Missile));
        projectile.DiagonalAcceleration = EngineNames.Distance(super ? Along(slanted.SuperMissile) : Along(slanted.Beam) + Along(slanted.Missile));
        projectile.MeetingTerrain = ProjectileTerrain.EndsAndHits;
        // A missile tests the terrain at its middle point, not across its width.
        projectile.TerrainBy = ProjectileTerrainBy.Middle;
        projectile.MeetingTarget = ProjectileTarget.Ends;
        string burst = $"samus/shots/{name}_burst.json";
        TimelineData burstTimeline = ShotTimeline(pictures, super ? Segment.SuperMissileExplosion : Segment.MissileExplosion, sized: false);
        _tree.WriteData(burst, burstTimeline.Serialize());
        projectile.EndingEffect = burst;
        projectile.EndingEffectStanding = Standing.Topmost;
        // The cartridge sounds a missile's impact as it meets terrain alone, not as its hit lands on an enemy.
        projectile.TerrainSound = EngineNames.Sound(EnemySound.WeaponExplosion);
        if (super)
        {
            projectile.TerrainShake = Shake(SuperMissileDefinitions.WallImpactEarthquake, SuperMissileDefinitions.EarthquakeDuration);
            projectile.TargetShake = Shake(SuperMissileDefinitions.EnemyHitEarthquake, SuperMissileDefinitions.EarthquakeDuration);
        }

        // Rebirth's own: the explosion is felt in the player's hands, a super missile's heavy for as long as it shakes the
        // room, a missile's light for as long as its burst shows.
        projectile.EndingRumble = super
            ? new RumbleData { Strength = RumbleStrength.Heavy, Updates = SuperMissileDefinitions.EarthquakeDuration }
            : new RumbleData { Strength = RumbleStrength.Light, Updates = burstTimeline.Steps.Sum(step => step.Updates) };

        // The old game keeps a place among her shots for the unseen thing that trails a super missile, so she has
        // half as many of them out at once as that leaves room for.
        var weapon = new WeaponStatsData
        {
            Name = name,
            Damage = SamusProjectileDamage.Read(kind),
            Kinds = [name],

            // A missile leaves at the speed it lights at along each axis it flies on, straight or slanted.
            Speed = EngineNames.Distance(SamusProjectileMotionDefinitions.MissileIgnitionSpeed),
            DiagonalSpeed = EngineNames.Distance(SamusProjectileMotionDefinitions.MissileIgnitionSpeed),
            InheritsSpeed = true,
            Cooldown = super ? SamusProjectileCooldownDefinitions.SuperMissileShot : SamusProjectileCooldownDefinitions.MissileShot,
            // A missile is fired by a press of this update or of the one before (BeamFiring.TryFireMissile).
            PressCarriesOver = true,
            // A super missile takes a second place for its unseen link: none is fired with four places held.
            MaxLive = SamusProjectileSystem.PlaceCount,
            Pool = ShotPool,
            Places = super ? SamusProjectileSystem.PlaceCount - SuperMissileDefinitions.AdmissionLimit + 1 : 1,
            // The link leaves nothing as the missile ends: its explosion holds the missile's own place alone.
            PlacesLeftHeld = 1,
            Costs = super ? "super_missiles" : "missiles",
            Cost = 1,
            Sound = EngineNames.Sound(super ? SamusProjectileSoundRoutingDefinitions.SuperMissileRequest : SamusProjectileSoundRoutingDefinitions.MissileRequest),
            Projectile = projectile,
        };

        // A super missile is a class of its own: fast, it tries a second point against the terrain (the game's
        // SuperMissile), which the cartridge's unseen link is.
        if (super)
            weapon.Scene = "res://game/samus/super_missile.tscn";
        _tree.WriteData(SamusWeaponFiles[super ? 2 : 1], weapon.Serialize());
    }

    /// <summary>
    /// The timeline of a bomb's or a power bomb's fuse: its animation, and from so many updates before the end the
    /// quick one, picked up at the frame the slow one had reached.
    /// </summary>
    private TimelineData FuseTimeline(EngineSheetPictures pictures, Segment slow, Segment quick, bool restsAtEnd)
    {
        static List<(SamusProjectileFrameId Frame, int Updates)> Frames(Segment segment)
        {
            var frames = new List<(SamusProjectileFrameId, int)>();
            foreach (IAnimationBeat<SamusProjectileFrameId, NoAnimationCue> beat in SamusProjectileAnimations.Segments.Beats(segment))
            {
                frames.Add(beat is AnimationBeat<SamusProjectileFrameId, NoAnimationCue>.Frame shown
                    ? (shown.Shown, shown.Duration)
                    : throw new InvalidDataException($"A bomb's fuse has a beat this does not know: {beat.GetType().Name}."));
            }

            return frames;
        }

        List<(SamusProjectileFrameId Frame, int Updates)> slowFrames = Frames(slow), quickFrames = Frames(quick);
        if (slowFrames.Count != quickFrames.Count)
            throw new InvalidDataException("A bomb's quick fuse has not a frame for each of its slow one's.");
        int fuse = MorphBallBombDefinitions.InitialBombTimer, quickFrom = fuse - SamusPowerBombFuseData.FastAnimationTimer;
        var shown = new List<SamusProjectileFrameId>();
        int at = 0, left = slowFrames[0].Updates;
        for (int update = 0; update < fuse; update++)
        {
            if (update == quickFrom)
                left = Math.Min(left, quickFrames[at].Updates);
            shown.Add((update < quickFrom ? slowFrames : quickFrames)[at].Frame);
            if (--left == 0)
            {
                at = (at + 1) % slowFrames.Count;
                left = (update + 1 < quickFrom ? slowFrames : quickFrames)[at].Updates;
            }
        }

        var steps = new List<TimelineStepData>();
        for (int update = 0; update < shown.Count;)
        {
            int run = 1;
            while (update + run < shown.Count && shown[update + run] == shown[update])
                run++;
            steps.Add(new TimelineStepData { Picture = ShotPicture(pictures, shown[update]), Updates = run });
            update += run;
        }

        Extent16<RoomPixels> radius = SamusProjectileFrameDefinitions.Radius(slowFrames[0].Frame);
        steps[0].Cues = [string.Create(CultureInfo.InvariantCulture, $"size:{radius.X * 2}:{radius.Y * 2}")];
        var timeline = new TimelineData { Steps = steps, Offset = new() { X = pictures.OffsetX, Y = pictures.OffsetY } };
        if (restsAtEnd)
            timeline.LoopsTo = steps.Count - 1;
        return timeline;
    }

    /// <summary>Writes the bomb and the power bomb, and the power bomb's blast.</summary>
    private void WriteSamusBombs()
    {
        const SamusBeamCombination pictured = SamusBeamCombination.Power;
        EngineSheetPictures pictures = ShotPictures(pictured);
        SamusProjectileKind bomb = SamusProjectileSelection.Bomb(SamusBombKind.Bomb), powerBomb = SamusProjectileSelection.Bomb(SamusBombKind.PowerBomb);

        // A bomb lies until its fuse is out and leaves its burst, which hurts what it reaches as it swells. The bomb
        // itself strikes the room's blocks as it goes.
        const string fuse = "samus/shots/bomb.json", burst = "samus/shots/bomb_burst.json", burstTimeline = "samus/shots/bomb_burst_timeline.json";
        _tree.WriteData(fuse, FuseTimeline(pictures, Segment.Bomb, Segment.FastBomb, restsAtEnd: false).Serialize());
        _tree.WriteData(burstTimeline, ShotTimeline(pictures, Segment.BombExplosion, sized: true).Serialize());
        (int burstWidth, int burstHeight) = FirstShotSize(Segment.BombExplosion);
        _tree.WriteData(burst, new ShotData
        {
            Damage = SamusProjectileDamage.Read(bomb),
            Kinds = ["bomb"],
            Projectile = new()
            {
                Width = burstWidth,
                Height = burstHeight,
                Motion = ProjectileMoves.Still,
                Standing = Standing.Topmost,
                MeetingTerrain = ProjectileTerrain.PassesThrough,
                // The old game strikes the room's blocks, a door's cap and a gate among them, with the bomb as it
                // goes off, never with the blast: the blast meets nothing of the room.
                MeetsRoomThings = false,
                // The old game marks a blast an enemy has answered, harmed or not, and takes the marked blast away
                // on its next update: it reaches every enemy it covers on that one update, and grows no further.
                MeetingTarget = ProjectileTarget.Ends,
                ViewMargin = -1,
                Timeline = burstTimeline,
            },
        }.Serialize());
        (int width, int height) = FirstShotSize(Segment.Bomb);
        _tree.WriteData(SamusWeaponFiles[3], new WeaponStatsData
        {
            Name = "bomb",
            Damage = SamusProjectileDamage.Read(bomb),
            Kinds = ["bomb"],
            Speed = Pixels.FromWhole(0),
            Cooldown = MorphBallBombDefinitions.NormalBombCooldown,
            // The first bomb is laid whatever the wait: the old game asks about the wait only with a bomb out.
            UnwaitedWithNoneOut = ["bomb"],
            MaxLive = MorphBallBombDefinitions.PlaceCount,
            Requires = "bombs",
            Scene = "res://game/samus/bomb.tscn",
            Projectile = new()
            {
                Width = width,
                Height = height,
                Motion = ProjectileMoves.Still,
                Standing = Standing.Topmost,
                DeliversHit = false,
                MeetingTerrain = ProjectileTerrain.PassesThrough,
                LastsUpdates = MorphBallBombDefinitions.InitialBombTimer,
                ViewMargin = -1,
                Timeline = fuse,
                EndingBurst = burst,
                EndingSound = EngineNames.Sound(EnemySound.WeaponExplosion),
            },
        }.Serialize());

        // A power bomb lies until its fuse is out; its blast is its own class's. One at a time.
        const string powerFuse = "samus/shots/power_bomb.json";
        _tree.WriteData(powerFuse, FuseTimeline(pictures, Segment.PowerBomb, Segment.FastPowerBomb, restsAtEnd: true).Serialize());
        (int powerWidth, int powerHeight) = FirstShotSize(Segment.PowerBomb);
        _tree.WriteData(SamusWeaponFiles[4], new WeaponStatsData
        {
            Name = "power_bomb",
            Damage = SamusProjectileDamage.Read(powerBomb),
            Kinds = ["power_bomb"],
            Speed = Pixels.FromWhole(0),
            Cooldown = MorphBallBombDefinitions.PowerBombCooldown,
            UnwaitedWithNoneOut = ["bomb"],

            // It is counted among the bombs out and takes one of their places ($90:C0E7 counts both in one count of
            // five), and only one of it may be out. The count takes its place before $90:BF9D looks for one to lay,
            // so one asked for with none left holds the place all the same, with nothing in it, and the wait an update
            // longer, until the room's shots are reset ($90:AD22).
            MaxLive = MorphBallBombDefinitions.PlaceCount,
            Pool = "bomb",
            MostOut = 1,
            HoldsPlaceUnpaid = true,
            Costs = "power_bombs",
            Cost = 1,
            Scene = "res://game/samus/power_bomb.tscn",
            Projectile = new()
            {
                Width = powerWidth,
                Height = powerHeight,
                Motion = ProjectileMoves.Still,
                Standing = Standing.Topmost,
                DeliversHit = false,
                MeetingTerrain = ProjectileTerrain.PassesThrough,
                ViewMargin = -1,
                Timeline = powerFuse,
            },
        }.Serialize());

        // The blast: how far it reaches on each update, as the old blast's own steps give it, from the update after
        // the fuse runs out until its glow has faded. The step that ends it is its cleanup, not a reach: the bomb ends
        // on that update, the one after its last reach.
        var blast = new PowerBombBlastTimeline();
        PowerBombGlowColorSet colours = _cartridge.Maps.Game.PowerBombGlowColors;
        // What is seen of it on each of those updates: the oval it shows, and the colour it adds inside it.
        static int Glow(RgbColor colour) => (colour.Red << 16) | (colour.Green << 8) | colour.Blue;
        blast.Start();
        var reaches = new List<int>();
        var ovals = new List<int>();
        var glows = new List<int>();
        blast.StepFrame(colours);
        while (blast.IsRunning)
        {
            reaches.Add(blast.ExplosionRadius.WholePixels);
            ovals.Add(blast.ShownRadius);
            glows.Add(Glow(blast.GlowColor));
            if (reaches.Count > 4096)
                throw new InvalidDataException("The old power bomb's blast does not end.");
            blast.StepFrame(colours);
        }

        // The blast a crystal flash starts: it reaches its first reach on the update it begins, and then as its own
        // steps give it, until its glow has faded.
        blast.BeginCrystalFlash();
        List<int> flashReaches = [blast.ExplosionRadius.WholePixels];
        List<int> flashOvals = [blast.ShownRadius];
        List<int> flashGlows = [Glow(blast.GlowColor)];
        blast.StepFrame(colours);
        while (blast.IsRunning)
        {
            flashReaches.Add(blast.ExplosionRadius.WholePixels);
            flashOvals.Add(blast.ShownRadius);
            flashGlows.Add(Glow(blast.GlowColor));
            if (flashReaches.Count > 4096)
                throw new InvalidDataException("The old crystal flash's blast does not end.");
            blast.StepFrame(colours);
        }

        _tree.WriteData("samus/power_bomb.json", new PowerBombValues()
            .With(v => v.FuseUpdates = MorphBallBombDefinitions.InitialBombTimer)
            .With(v => v.BlastReaches = [.. reaches])
            .With(v => v.FlashBlastReaches = [.. flashReaches])
            .With(v => v.BlastOvals = [.. ovals])
            .With(v => v.BlastGlows = [.. glows])
            .With(v => v.FlashBlastOvals = [.. flashOvals])
            .With(v => v.FlashBlastGlows = [.. flashGlows])
            .With(v => v.HeightParts = PowerBombExplosionDefinitions.OvalHeightParts)
            .With(v => v.WidthParts = PowerBombExplosionDefinitions.OvalWidthParts)
            .With(v => v.RehitAfter = EnemyCollisionDefinitions.PowerBombInvincibilityUpdates)
            .Serialize());
    }

    /// <summary>The data file of the shot of one of the special attacks' lights.</summary>
    private static string SpecialAttackFile(SamusComboKind kind) => $"samus/shots/special_attack_{EngineSheets.FileName(kind.ToString())}.json";

    /// <summary>The data file of the shot of the spazer special attack's trailing pair of lights.</summary>
    private const string SpazerAttackTrailFile = "samus/shots/special_attack_spazer_trail.json";

    /// <summary>
    /// Writes the shot of the spazer special attack's trailing pair: from the start they are the spazer echo, an
    /// uncharged spazer shot with its own damage and pictures, the lights' pictures facing down and left.
    /// </summary>
    private void WriteSpazerAttackTrail(EngineSheetPictures pictures)
    {
        SamusProjectileKind trail = SamusProjectileSelection.Echo(SamusBeamEcho.SpazerComboTrail);
        SamusBeamCombination beams = SamusProjectileType.EchoOf(SamusBeamEcho.SpazerComboTrail).BeamCombination;
        Segment segment = SamusProjectileKinds.Animation(trail, SamusProjectileDirection.DownFacingLeft);
        string timeline = SpazerAttackTrailFile[..SpazerAttackTrailFile.LastIndexOf('.')] + "_timeline.json";
        _tree.WriteData(timeline, ShotTimeline(pictures, segment, sized: true).Serialize());
        (int width, int height) = FirstShotSize(segment);
        List<string> kinds = ["beam"];
        foreach ((SamusBeamFlags one, string _, string named) in SamusBeams)
        {
            if ((beams.Components & one) != SamusBeamFlags.None)
                kinds.Add(named);
        }

        _tree.WriteData(SpazerAttackTrailFile, new ShotData
        {
            Damage = SamusProjectileDamage.Read(trail),
            Kinds = kinds,
            Scene = $"res://game/samus/special_attack_{EngineSheets.FileName(nameof(SamusComboKind.Spazer))}.tscn",
            Projectile = new()
            {
                Width = width,
                Height = height,
                MeetingTerrain = ProjectileTerrain.PassesThrough,
                // The old game's special attack lights, falling as an echo too, are moved by their own routines, which
                // test no blocks: a door's cap, a gate or anything else of the room is never met.
                MeetsRoomThings = false,
                MeetingTarget = beams.HasPlasma ? ProjectileTarget.PassesThroughAndRehits : ProjectileTarget.Ends,
                ViewMargin = -1,
                // A light of a special attack is a shot of hers, and lies where her shots do.
                Standing = Standing.JustBehind,
                Timeline = timeline,
                Trail = SpazerAttackTrail("special_attack_spazer", SamusBeamCombination.Spazer, segment),
            },
        }.Serialize());
    }

    /// <summary>Writes the shots of the four special attacks and of a shinespark's echoes.</summary>
    private void WriteSamusSpecialShots()
    {
        foreach ((SamusBeamFlags beam, SamusComboKind kind) in SamusComboDefinitions.KindsOfSingleBeams)
        {
            SamusBeamCombination beams = SamusBeamCombinations.Of(beam);
            EngineSheetPictures pictures = ShotPictures(beams);

            // The ice attack's lights are charged ice shots; the others have a shot of their own.
            SamusProjectileKind shot = kind == SamusComboKind.Ice
                ? SamusProjectileSelection.BeamShot(beams, charged: true)
                : SamusProjectileSelection.SpecialAttackParticles(beams);
            Segment segment = kind == SamusComboKind.Ice
                ? SamusProjectileKinds.Animation(shot, SamusProjectileDirection.UpFacingRight)
                : SamusProjectileKinds.SoleAnimation(shot);
            string file = SpecialAttackFile(kind), timeline = file[..file.LastIndexOf('.')] + "_timeline.json";
            _tree.WriteData(timeline, ShotTimeline(pictures, segment, sized: true).Serialize());
            (int width, int height) = FirstShotSize(segment);
            List<string> kinds = ["beam"];
            foreach ((SamusBeamFlags one, string _, string named) in SamusBeams)
            {
                if (one == beam)
                    kinds.Add(named);
            }

            kinds.Add("charged");
            _tree.WriteData(file, new ShotData
            {
                Damage = SamusProjectileDamage.Read(shot),
                Kinds = kinds,
                Sound = EngineNames.Sound(BeamComboDefinitions.ActivationSounds[kind]),
                Scene = $"res://game/samus/special_attack_{EngineSheets.FileName(kind.ToString())}.tscn",
                Projectile = new()
                {
                    Width = width,
                    Height = height,
                    MeetingTerrain = ProjectileTerrain.PassesThrough,
                    // The old game's special attack lights are moved by their own routines, which test no blocks: a
                    // door's cap, a gate or anything else of the room is never met.
                    MeetsRoomThings = false,
                    MeetingTarget = beams.HasPlasma ? ProjectileTarget.PassesThroughAndRehits : ProjectileTarget.Ends,
                    ViewMargin = -1,
                    Standing = Standing.JustBehind,
                    Timeline = timeline,
                    // The spazer attack's leading lights leave nothing until they fall as the trailing pair's shot, and the
                    // plasma attack's lights nothing at all.
                    Trail = kind is SamusComboKind.Ice or SamusComboKind.Wave ? SpecialAttackTrail($"special_attack_{EngineSheets.FileName(kind.ToString())}", beams, segment) : null,
                },
            }.Serialize());

            if (kind == SamusComboKind.Spazer)
                WriteSpazerAttackTrail(pictures);
        }

        // A shinespark's echoes hit as a plasma and wave beam's shot of their own great damage. The old game draws
        // nothing for the shot itself.
        SamusProjectileKind echo = SamusProjectileSelection.Echo(SamusBeamEcho.ShinesparkEcho);
        SamusBeamCombination echoes = SamusProjectileType.EchoOf(SamusBeamEcho.ShinesparkEcho).BeamCombination;
        (int echoWidth, int echoHeight) = FirstShotSize(SamusProjectileKinds.Animation(echo, SamusProjectileDirection.Right));
        List<string> echoKinds = ["beam"];
        foreach ((SamusBeamFlags one, string _, string named) in SamusBeams)
        {
            if ((echoes.Components & one) != SamusBeamFlags.None)
                echoKinds.Add(named);
        }

        _tree.WriteData(ShinesparkEchoFile, new ShotData
        {
            Damage = SamusProjectileDamage.Read(echo),
            Kinds = echoKinds,
            Scene = "res://game/samus/shinespark_echo.tscn",
            Projectile = new()
            {
                Width = echoWidth,
                Height = echoHeight,
                MeetingTerrain = ProjectileTerrain.PassesThrough,
                // The old game never tries an echo against the room's blocks: it opens no door and wakes no gate.
                MeetsRoomThings = false,
                // The old game marks a shot an enemy has answered as spent, and an echo's own routine never looks
                // at the mark: nothing an enemy makes of an echo's hit ends it, and it is met again on every update.
                MeetingTarget = ProjectileTarget.StaysThroughAll,
                ViewMargin = -1,
                // An echo is a shot of hers, and lies where her shots do.
                Standing = Standing.JustBehind,
            },
        }.Serialize());
    }

    /// <summary>A copy of a projectile, made by writing it and reading it back, that can change without changing it.</summary>
    private static ProjectileData Copied(ProjectileData projectile)
    {
        var copy = new ProjectileData();
        copy.Deserialize(projectile.Serialize());
        return copy;
    }

    /// <summary>A copy of a variant of a weapon, made by writing it and reading it back, that can change without changing it.</summary>
    private static WeaponVariantData Copied(WeaponVariantData variant)
    {
        var copy = new WeaponVariantData();
        copy.Deserialize(variant.Serialize());
        return copy;
    }
}
