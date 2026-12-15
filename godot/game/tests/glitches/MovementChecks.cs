using System.IO.Compression;
using Engine.Actors;
using Engine.Input;
using Engine.Shared;
using Engine.Tests;
using Game.Data;
using Godot;
using static Game.Tests.Glitches.Captures;

namespace Game.Tests.Glitches;

/// <summary>
/// Samus's movement as the cartridge makes it, to its part of a pixel: Classic's technique verifications, each against
/// the original CPU's records.
/// </summary>
public sealed class MovementChecks
{
    /// <summary>
    /// A jump, a wall jump or a bomb's launch, in the air, under water or in lava, with and without the Hi-Jump Boots
    /// and with no dash or two of the Speed Booster's, followed for 320 updates in an empty room; the same launched
    /// under water or in lava through the surface; and a fall begun at whole speed four and a fraction, five, five
    /// and a fraction, and six, which shows the cap a whole-word equality: her height and her speed up or down, to
    /// their parts of a pixel, match the original CPU's every update: Classic's vertical speed, jump height and
    /// medium transitions (#423, its native capture <c>vertical-speed-423.zip</c>, 74 cases). The cartridge's probe ran
    /// its launch routines and its mover alone; here each launch is the game's own speed for it
    /// (<see cref="Player.LaunchSpeed"/>, the medium's bomb jump speed), and the updates are the game's.
    /// </summary>
    [Check]
    public void LaunchesAndFallsMatchTheCartridgesInEveryMedium()
    {
        // kind,family,medium,high,bonus,crossing,frame,y,yspeed,ydir,(yaccel). Kind 0 a launch (family 0 a jump, 1 a
        // wall jump, 2 a bomb's), kind 1 a fall begun at a speed ("high" its index).
        string[] lines;
        using (ZipArchive zip = ZipFile.OpenRead(Fixture("vertical-speed-423.zip")))
        using (var reader = new StreamReader(zip.GetEntry("native.csv")!.Open()))
            lines = reader.ReadToEnd().Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)[1..];
        var cases = lines.Select(line => line.Split(',')).GroupBy(fields => string.Join(",", fields.Take(6))).ToList();
        Expect.Equal(74, cases.Count);

        Pixels[] fallSpeeds = [Pixels.FromParts(4, 0xFFFF), Pixels.FromWhole(5), Pixels.FromParts(5, 1), Pixels.FromWhole(6)];
        using var assets = new GlitchAssets();

        // The cartridge's probe kept her standing radius, 21, through the air, which play never gives her there; her
        // medium turns as her lowest pixel crosses the surface. The surface is put lower by as much as her jumping
        // body is shorter, so that it is crossed at the height the probe's was.
        int jumpingHalf;
        using (var measure = new GlitchPlay(GlitchRoom.Open("vertical_measure", 16, 16, (_, _) => false), PixelPosition.FromWhole(128, 128), Facing.Right, assets: assets))
            jumpingHalf = measure.Samus.HalfHeightOf(Player.Jumping);
        const int probeHalf = 21;
        foreach (var group in cases)
        {
            int[] key = [.. group.Key.Split(',').Select(int.Parse)];
            (int kind, int family, int medium, int high, int bonus, int crossing) = (key[0], key[1], key[2], key[3], key[4], key[5]);
            int surface = crossing == 1 ? 2020 + jumpingHalf - probeHalf : 8;
            GlitchRoom room = GlitchRoom.Open($"vertical_{group.Key.Replace(',', '_')}", 16, 255, (_, _) => false) with
            {
                Liquid = medium switch { 1 => ("liquids/water.json", surface), 2 => ("liquids/lava.json", surface), _ => null },
            };

            using var play = new GlitchPlay(room, PixelPosition.FromWhole(128, 2048), Facing.Right, assets: assets);
            Samus samus = play.Samus;
            // She is given the energy to last the trace in lava, whose burn the cartridge's mover alone never took.
            samus.Inventory.SetCapacity(Amounts.Energy, 1499);
            samus.Inventory.Fill(Amounts.Energy);
            GameAction[] held = [];
            if (kind == 0)
            {
                if (high == 1)
                    samus.Inventory.Grant(Equipment.HiJumpBoots);
                if (bonus > 0)
                {
                    samus.Inventory.Grant(Equipment.SpeedBooster);
                    samus.BeGivenDash(bonus == 1 ? Pixels.FromParts(3, 0x9000) : Pixels.FromParts(5, 0xF000));
                }

                Pixels launch = family switch
                {
                    0 => samus.LaunchSpeed(offWall: false, Player.Jumping),
                    1 => samus.LaunchSpeed(offWall: true, Player.Jumping),
                    _ => samus.Medium.Speed(BombJumpingState.Speed),
                };
                samus.ChangeState(new JumpingState(keepsSpeed: true));
                Expect.Equal(jumpingHalf, samus.HalfHeight);
                samus.Rise(launch);
                held = [GameAction.Jump];
            }
            else
            {
                samus.ChangeState(new FallingState());
                samus.Velocity = new PixelVelocity(Pixels.Zero, fallSpeeds[high]);
            }

            // Her speed down, in 65536ths of a pixel, up being less than nought. The cartridge keeps a size and a
            // way; a rising size run below nought is a speed down until its falling check turns the way, which is
            // the same speed.
            string Record(int frame)
            {
                Pixels y = samus.Position.Y, speed = samus.Velocity.Y;
                long down = (long)speed.Whole * Pixels.FractionsPerPixel + speed.Fraction;
                return $"{frame}: y {Hex(y.Whole)}{Hex(y.Fraction)}, speed down {down}";
            }

            string Expected(string[] fields)
            {
                long size = unchecked((int)Convert.ToUInt32(fields[8], 16));
                long down = fields[9] == "0001" ? -size : size;
                return $"{fields[6]}: y {fields[7]}, speed down {down}";
            }

            string[][] frames = [.. group];
            string first = Record(0);
            if (first != Expected(frames[0]))
                throw new CheckFailedException($"{group.Key}: expected {Expected(frames[0])}, got {first}.");
            for (int frame = 1; frame < frames.Length; frame++)
            {
                play.Step(held);
                string actual = Record(frame);
                if (actual != Expected(frames[frame]))
                    throw new CheckFailedException($"{group.Key}: expected {Expected(frames[frame])}, got {actual}.");
            }
        }
    }

    /// <summary>
    /// Running, with the dash held or not, on flat ground dry, under water and under water with the Gravity Suit,
    /// either way, then letting go and stopping as eight patterns of up and the aiming buttons have her: her place, to
    /// its parts of a pixel, matches the original CPU's every update of 160: Classic's Stop on a Dime (#453, its
    /// native capture <c>stop-on-dime-453.zip</c>, 96 cases). The room is the probe's, 144 blocks by 80 with a floor
    /// along row 16.
    /// </summary>
    [Check]
    public void StoppingOnADimeMatchesTheCartridge()
    {
        // left,dash,medium,pattern,frame,input,x,y,(pose,movement,anim,timer,base,extra,accel,facing,yspeed,ydir,charge)
        string[] lines;
        using (ZipArchive zip = ZipFile.OpenRead(Fixture("stop-on-dime-453.zip")))
        using (var reader = new StreamReader(zip.GetEntry("stop-on-dime-453-v1.csv")!.Open()))
            lines = reader.ReadToEnd().Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)[1..];
        var cases = lines.Select(line => line.Split(',')).GroupBy(fields => string.Join(",", fields.Take(4))).ToList();
        Expect.Equal(96, cases.Count);
        using var assets = new GlitchAssets();

        foreach (var group in cases)
        {
            int[] key = [.. group.Key.Split(',').Select(int.Parse)];
            (bool left, bool dash, int medium, int pattern) = (key[0] == 1, key[1] == 1, key[2], key[3]);
            GlitchRoom room = GlitchRoom.Open($"dime_{medium}", 144, 80, (_, row) => row == 16) with
            {
                Liquid = medium > 0 ? ("liquids/water.json", 8) : null,
            };

            using var play = new GlitchPlay(room, PixelPosition.FromWhole(1024, 235), left ? Facing.Left : Facing.Right, assets: assets);
            Samus samus = play.Samus;
            samus.Inventory.Grant(Equipment.MorphBall);
            if (medium == 2)
                samus.Inventory.Grant(Equipment.GravitySuit);

            GameAction way = left ? GameAction.Left : GameAction.Right;
            foreach (string[] fields in group)
            {
                int frame = int.Parse(fields[4], System.Globalization.CultureInfo.InvariantCulture);
                var held = new List<GameAction>();
                if (dash && frame < 80)
                    held.Add(Actions.Run);
                if (frame < 80 || pattern == 5)
                    held.Add(way);
                if (frame >= 80 && pattern is >= 1 and <= 5)
                {
                    switch (pattern)
                    {
                        case 1: held.Add(GameAction.Up); break;
                        case 2 or 5: held.Add(Actions.AngleUp); break;
                        case 3: held.Add(Actions.AngleDown); break;
                        default: held.AddRange([Actions.AngleUp, Actions.AngleDown]); break;
                    }
                }

                if ((pattern == 6 && frame >= 81) || (pattern == 7 && frame >= 79))
                    held.Add(Actions.AngleUp);
                play.Step([.. held]);

                PixelPosition at = samus.Position;
                string actual = $"{Hex(at.X.Whole)}{Hex(at.X.Fraction)},{Hex(at.Y.Whole)}{Hex(at.Y.Fraction)}";
                string expected = $"{fields[6]},{fields[7]}";
                if (actual != expected)
                    throw new CheckFailedException($"{group.Key} frame {frame}: x,y expected {expected}, got {actual}.");
            }
        }
    }

    /// <summary>
    /// Standing, then walking, with the Charge Beam's shot held or not, the aiming buttons and the shot pumped in five
    /// patterns from update 60: on flat ground, jumping on update 55, up a slope rising a pixel a column and one rising
    /// two, and against a wall. Her place, to its parts of a pixel, matches the original CPU's every update of 120:
    /// Classic's Arm Pumping (#452, its native capture <c>arm-pump-452.zip</c>, 120 cases). The room is the probe's,
    /// 144 blocks by 80 with a floor along row 16, its slopes the cartridge's shapes $12 and $1B.
    /// </summary>
    [Check]
    public void ArmPumpingMatchesTheCartridge()
    {
        // left,charge,terrain,pattern,frame,input,x,y,(pose,movement,anim,timer,base,extra,accel,facing,yspeed,ydir,charge)
        string[] lines;
        using (ZipArchive zip = ZipFile.OpenRead(Fixture("arm-pump-452.zip")))
        using (var reader = new StreamReader(zip.GetEntry("arm-pump-452-v2.csv")!.Open()))
            lines = reader.ReadToEnd().Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)[1..];
        var cases = lines.Select(line => line.Split(',')).GroupBy(fields => string.Join(",", fields.Take(4))).ToList();
        Expect.Equal(120, cases.Count);
        using var assets = new GlitchAssets();

        // The cartridge's slope shapes $12 (a pixel a column) and $1B (two, its lower block), from its catalog.
        int[] unitRise = [16, 15, 14, 13, 12, 11, 10, 9, 8, 7, 6, 5, 4, 3, 2, 1];
        int[] doubleRiseLower = [20, 20, 20, 20, 20, 20, 20, 20, 16, 14, 12, 10, 8, 6, 4, 2];
        foreach (var group in cases)
        {
            int[] key = [.. group.Key.Split(',').Select(int.Parse)];
            (bool left, bool charge, int terrain, int pattern) = (key[0] == 1, key[1] == 1, key[2], key[3]);
            bool Slope(int column) => terrain is 2 or 3 && (left ? column < 61 : column > 66);
            GlitchRoom room = new GlitchRoom($"arm_{left}_{terrain}", Enumerable.Range(0, 80).Select(row => string.Concat(Enumerable.Range(0, 144).Select(column =>
                row == 16 ? (Slope(column) ? 's' : '#')
                : terrain == 4 && row < 16 && column == (left ? 57 : 70) ? '#'
                : '.'))).ToList())
            {
                Tiles = new Dictionary<char, Dictionary<string, object>>
                {
                    ['s'] = GlitchRoom.Slope(terrain == 2 ? unitRise : doubleRiseLower, terrain == 2 ? 192 : 128, mirrored: left),
                },
            };

            using var play = new GlitchPlay(room, PixelPosition.FromWhole(1024, 235), left ? Facing.Left : Facing.Right, assets: assets);
            Samus samus = play.Samus;
            samus.Inventory.Grant(Equipment.MorphBall);
            samus.Inventory.Grant(Equipment.ChargeBeam);

            foreach (string[] fields in group)
            {
                int frame = int.Parse(fields[4], System.Globalization.CultureInfo.InvariantCulture);
                var held = new HashSet<GameAction>();
                if (charge)
                    held.Add(GameAction.Attack);
                if (frame >= 40)
                    held.Add(left ? GameAction.Left : GameAction.Right);
                if (terrain == 1 && frame >= 55)
                    held.Add(GameAction.Jump);
                if (frame >= 60)
                {
                    bool firstHalf = (frame - 60) % 8 < 4;
                    switch (pattern)
                    {
                        case 1 when firstHalf: held.Add(Actions.AngleUp); break;
                        case 2 when firstHalf: held.Add(Actions.AngleDown); break;
                        case 3: held.Add(firstHalf ? Actions.AngleUp : Actions.AngleDown); break;
                        case 4 when firstHalf: held.Add(GameAction.Attack); break;
                        case 5 when firstHalf: held.UnionWith([Actions.AngleUp, Actions.AngleDown]); break;
                    }
                }

                play.Step([.. held]);
                PixelPosition at = samus.Position;
                string actual = $"{Hex(at.X.Whole)}{Hex(at.X.Fraction)},{Hex(at.Y.Whole)}{Hex(at.Y.Fraction)}";
                string expected = $"{fields[6]},{fields[7]}";
                if (actual != expected)
                    throw new CheckFailedException($"{group.Key} frame {frame}: x,y expected {expected}, got {actual}.");
            }
        }
    }

    /// <summary>
    /// The ball meeting the floor at eight speeds down, carried across at eight speeds, with the jump and the way held
    /// or not: its bounces and its roll match the original CPU's every update of 96: Classic's Morph Ball bounce
    /// momentum (#449, its native capture <c>morph-bounce-449.zip</c>, 256 cases). The room is the probe's, 16 blocks
    /// by 32 with a floor along row 16 and walls at its ends.
    /// </summary>
    [Check(SplitsCases = true)]
    public void TheBallsBouncesMatchTheCartridge()
    {
        // left,speed,carry,inputMode,frame,input,x,y,...
        uint[] speeds = [0, 0x1FFFF, 0x2C7FF, 0x2E3FF, 0x2E400, 0x2FFFF, 0x30000, 0x50000];
        uint[] carries = [0, 0x14000, 0x30000, 0x50000, 0x4000, 0xC000, 0x14000, 0x20000];
        GlitchRoom room = GlitchRoom.Open("bounce", 16, 32, (column, row) => row == 16 || (row <= 16 && (column == 0 || column == 15)));
        RunPositionMatrix("morph-bounce-449.zip", "morph-bounce-449-v3.csv", 256, (key, _) =>
        {
            (bool left, int speed, int carry, bool held) = (key[0] == 1, key[1], key[2], key[3] == 1);
            return (room, PixelPosition.FromWhole(128, 235), left, samus =>
            {
                samus.Inventory.Grant(Equipment.MorphBall);
                samus.ChangeState(new CrawlingState(inAir: true));
                Expect.Equal(249, samus.Position.Y.Whole);
                uint across = carry < 4 ? carries[carry] : 0x14000;
                samus.Velocity = new PixelVelocity(Signed(Parts(across), left), Parts(speeds[speed]));
                if (carry >= 4)
                    samus.BeGivenDash(Parts(carries[carry]));
            }, frame => held ? [GameAction.Jump, left ? GameAction.Left : GameAction.Right] : []);
        });
    }

    /// <summary>
    /// A run, a jump with the jump held or tapped, and the ball taken in the air at 21 timings after four lengths of
    /// run, carried on through a tunnel: her place matches the original CPU's every update of 200: Classic's Mockball
    /// soft morph and speed carry (#469, its native capture <c>mockball-469.zip</c>, 336 cases). The room is the
    /// probe's, 144 blocks by 80 with a floor along row 16, walls at its ends and a ceiling at row 14 outside its middle.
    /// </summary>
    [Check(SplitsCases = true)]
    public void MockballMatchesTheCartridge()
    {
        int[] runFrames = [8, 16, 24, 40];
        GlitchRoom room = GlitchRoom.Open("mockball", 144, 80,
            (column, row) => row == 16 || (row <= 16 && (column == 0 || column == 143)) || (row == 14 && (column < 16 || column >= 112)));
        RunPositionMatrix("mockball-469.zip", "mockball-469-v2.csv", 336, (key, _) =>
        {
            (bool left, int speed, int carry, bool held) = (key[0] == 1, key[1], key[2], key[3] == 1);
            int launch = runFrames[carry], firstDown = launch + (held ? 40 : 10), secondDown = launch + (held ? 78 : 20) + speed;
            GameAction forward = left ? GameAction.Left : GameAction.Right;
            return (room, PixelPosition.FromWhole(1024, 235), left, samus => samus.Inventory.Grant(Equipment.MorphBall), frame =>
            {
                if (frame < launch)
                    return [Actions.Run, forward];
                var held2 = new List<GameAction>();
                if (held || frame != launch + 8)
                    held2.Add(GameAction.Jump);
                if (frame == firstDown || frame == secondDown)
                    held2.Add(GameAction.Down);
                if (frame < firstDown || frame > secondDown)
                    held2.Add(forward);
                return [.. held2];
            });
        });
    }

    /// <summary>
    /// A run off a ledge, a jump with one update of it let go, and the ball taken in the air at nine timings, falling
    /// into water, lava or acid with the Speed Booster: her place matches the original CPU's every update of 300:
    /// Classic's waterball and liquid-entry mockball (#450, its native capture <c>waterball-450.zip</c>, 108 cases).
    /// The room is the probe's, 144 blocks by 80 with a floor along row 40, a ledge along row 32 on the side she starts,
    /// walls at its ends, and the liquid's surface at 560.
    /// </summary>
    [Check(SplitsCases = true)]
    public void WaterballMatchesTheCartridge()
    {
        RunPositionMatrix("waterball-450.zip", "waterball-450-v1.csv", 108, (key, _) =>
        {
            (bool left, int medium, bool run, int timing) = (key[0] == 1, key[1], key[2] == 1, key[3]);
            GlitchRoom room = GlitchRoom.Open($"waterball_{left}_{medium}", 144, 80,
                (column, row) => row == 40 || (row == 32 && (left ? column >= 88 : column < 56)) || column == 0 || column == 143) with
            {
                Liquid = (medium switch { 0 => "liquids/water.json", 1 => "liquids/lava.json", _ => "liquids/acid.json" }, 560),
            };
            int launch = run ? 96 : 64, first = launch + 10, second = launch + 20 + timing * 2;
            GameAction forward = left ? GameAction.Left : GameAction.Right;
            return (room, PixelPosition.FromWhole(left ? 2176 : 128, 491), left, samus =>
            {
                samus.Inventory.Grant(Equipment.MorphBall);
                samus.Inventory.Grant(Equipment.SpeedBooster);
                samus.Inventory.SetCapacity(Amounts.Energy, 1499);
                samus.Inventory.Fill(Amounts.Energy);
            }, frame =>
            {
                if (frame < launch)
                    return [Actions.Run, forward];
                var held = new List<GameAction>();
                if (frame != launch + 8)
                    held.Add(GameAction.Jump);
                if (frame == first || frame == second)
                    held.Add(GameAction.Down);
                if (frame < first || frame > second)
                    held.Add(forward);
                return [.. held];
            });
        });
    }

    /// <summary>
    /// A boosted run of four lengths, a jump with the jump held or tapped, and the ball taken in the air at 25 timings
    /// with the Speed Booster's momentum carried into it: her place, her speed across and dash, and the boost's stage
    /// match the original CPU's every update of 300, so the ball that lands rolling keeps the run's dash and boost as
    /// the cartridge's does and the one that does not loses them: Classic's Speedball sequence (#470, its native capture
    /// <c>speedball-470.zip</c>, 400 cases). The room is the probe's, 144 blocks by 80 with a floor along row 32 and
    /// walls at its ends.
    /// </summary>
    [Check(SplitsCases = true)]
    public void SpeedballMatchesTheCartridge()
    {
        int[] boostRunFrames = [64, 80, 96, 112], fullMorphOffsets = [96, 117, 117, 140];
        GlitchRoom room = GlitchRoom.Open("speedball", 144, 80, (column, row) => row == 32 || (row <= 32 && (column == 0 || column == 143)));
        RunPositionMatrix("speedball-470.zip", "speedball-sequence-470-v3.csv", 400, ["left", "speed", "carry", "inputMode"],
            CaptureRun.Whole with { Readings = new Dictionary<string, Func<string, string>> { ["boost"] = word => $"{Convert.ToInt32(word, 16) >> 8}" } },
            (key, _) =>
        {
            (bool left, int speed, int carry, bool held) = (key[0] == 1, key[1], key[2], key[3] == 1);
            int launch = boostRunFrames[carry], firstDown = launch + (held ? 40 : 10);
            int secondDown = held ? launch + fullMorphOffsets[carry] + speed : launch + 20 + speed;
            GameAction forward = left ? GameAction.Left : GameAction.Right;
            return (room, PixelPosition.FromWhole(left ? 2176 : 128, 491), left, (_, samus) =>
            {
                samus.Inventory.Grant(Equipment.MorphBall);
                samus.Inventory.Grant(Equipment.SpeedBooster);
            }, (_, frame) =>
            {
                if (frame < launch)
                    return [Actions.Run, forward];
                var input = new List<GameAction>();
                if (held || frame != launch + 8)
                    input.Add(GameAction.Jump);
                if (frame == firstDown || frame == secondDown)
                    input.Add(GameAction.Down);
                if (frame < firstDown || frame > secondDown)
                    input.Add(forward);
                return [.. input];
            });
        },
            ("baseSpeed", samus => $"{Hex(samus.Velocity.X.Abs().Whole)}{Hex(samus.Velocity.X.Abs().Fraction)}"),
            ("extraSpeed", samus => $"{Hex(samus.DashSpeed.Whole)}{Hex(samus.DashSpeed.Fraction)}"),
            ("boost", samus => $"{samus.BoostStage}"));
    }

    /// <summary>
    /// Falling, jumping, wall-jumping, unmorphing in the air and hurt by a Zoomer's touch, carried across with a kept
    /// dash, and then down and the way behind or ahead pressed at seventeen delays, with and without blocks beside
    /// her path: her place matches the original CPU's every update of 112: Classic's downback compressed-hitbox
    /// movement (#461, its native capture <c>downback-461.zip</c>, 1,360 cases). The room is the probe's, 144 blocks
    /// by 80 with a floor along row 48 and, for its second geometry, blocks at rows 29 and 32 of the column ahead. Each
    /// entry is the state it names with the probe's place and speeds: 1.25 across, a dash of 4 that no momentum keeps
    /// (the probe left the cartridge's momentum flag clear), unsteered, as the cartridge's retained-momentum mode carries
    /// her on with nothing held, and nothing down. The probe's Zoomer touched her in the enemies' pass of her first
    /// update; the game's stands beside her and has had a turn by then, as an enemy has nothing to touch with before
    /// its first. The probe's jump is a bomb's throw at its top (pose $51, which a bomb's throw sets, falling from rest
    /// in the cartridge's retained-momentum mode as the throw's rise ends): a bomb behind her throws her, and from its top
    /// she is put at the probe's place. Down with the way ahead beside the blocks asks for a taller stance that is
    /// blocked above and below, which puts her in the crouch, lifted, and she falls on from rest.
    /// </summary>
    [Check(SplitsCases = true)]
    public void DownbackMatchesTheCartridge()
    {
        RunPositionMatrix("downback-461.zip", "downback-461-v2.csv", 1360, 5, (key, _) =>
        {
            (bool left, int entry, int geometry, int pattern, int delay) = (key[0] == 1, key[1], key[2], key[3], key[4]);
            int beside = left ? 61 : 66;
            GlitchRoom room = GlitchRoom.Open($"downback_{left}_{geometry}", 144, 80,
                (column, row) => row == 48 || (geometry == 1 && column == beside && row is 29 or 32));
            GameAction forward = left ? GameAction.Left : GameAction.Right, back = left ? GameAction.Right : GameAction.Left;
            Enemy? zoomer = null;
            return (room, PixelPosition.FromWhole(1024, 472), left, (play, samus) =>
            {
                samus.Inventory.Grant(Equipment.MorphBall);
                samus.Inventory.Grant(Equipment.SpeedBooster);
                void Seed()
                {
                    samus.ChangeState(entry switch
                    {
                        0 => new FallingState(),
                        2 => new WallJumpingState(),
                        3 => new CrawlingState(inAir: true),
                        _ => new JumpingState(keepsSpeed: true),
                    });
                    samus.Position = PixelPosition.FromWhole(1024, entry == 3 ? 484 : 472);
                    samus.Velocity = new PixelVelocity(Signed(Pixels.FromParts(1, 0x4000), left), Pixels.Zero);
                    samus.BeGivenDash(Pixels.FromWhole(4));
                    samus.HasMomentum = false;
                    samus.SteerAfresh();
                }

                if (entry == 1)
                {
                    // The probe's jump is a bomb's throw at its top: a bomb behind her on the floor throws her ahead in the
                    // jump's pose, and as its rise ends she falls from rest, carried on with nothing held, as the
                    // cartridge's throw leaves her (Samus_BombJumpRisingYMovement). She is then put at the probe's place.
                    samus.Inventory.Grant(Equipment.Bombs);
                    samus.Position = PixelPosition.FromWhole(1024, 747);
                    WeaponStats bombs = samus.Weapons.Named(Arsenal.Bomb);
                    samus.Weapons.Launch(samus, bombs, PixelPosition.FromWhole(1024 + (left ? 4 : -4), 747), PixelVelocity.Zero,
                        bombs.ShotsFor(samus.Inventory, charged: false)[0].Projectile);
                    bool thrown = false;
                    for (int update = 0; !(thrown && samus.IsFalling && samus.Velocity.Y.IsZero); update++)
                    {
                        if (update == 300)
                            throw new CheckFailedException($"The bomb's throw did not reach its top; she is in {samus.State.GetType().Name}.");
                        play.Step(thrown ? [forward] : []);
                        thrown |= samus.State is BombJumpingState;
                    }

                    samus.Position = PixelPosition.FromWhole(1024, 472);
                    return;
                }

                Seed();
                if (entry == 4)
                {
                    // The probe's Zoomer touched her once in the enemies' pass of her first update, 8 pixels to her side
                    // behind, and was gone after it. The game's Zoomer stands still there and has had a turn by then, as
                    // an enemy shows nothing to touch with before its first: a set-up update with her safe, undone after.
                    zoomer = Godot.ResourceLoader.Load<Godot.PackedScene>("res://game/enemies/crawler/crawler.tscn").Instantiate<Enemy>();
                    zoomer.Set("DataFile", "enemies/zoomer.json");
                    zoomer.Position = PixelPosition.FromWhole(1024 + (left ? 8 : -8), 472);
                    Expect.True(play.Room.Spawn(zoomer), "the Zoomer placed");
                    zoomer.HoldOff(100_000);
                    samus.BeInvincibleFor(1);
                    play.Step();
                    Seed();
                    play.HoldAlready(forward);
                }
            }, (play, frame) =>
            {
                if (frame == 1 && zoomer is not null)
                    play.Room.Remove(zoomer);
                if (frame >= 40)
                    return [];
                if (entry == 3 && frame == 0)
                    return [GameAction.Up];
                if (pattern == 0 || frame < 8 + delay)
                    return [forward];
                if (frame == 8 + delay || pattern == 1)
                    return [GameAction.Down];
                return [GameAction.Down, pattern == 2 ? back : forward];
            });
        });
    }

    /// <summary>
    /// A jump from standing or from a crouch, held 156 updates, with no aim, an angle up, an angle down or both taken
    /// up at five offsets about the jump, dry, under water and under water with the Gravity Suit, with and without
    /// the Hi-Jump Boots, either way: her place matches the original CPU's every update of 240: Classic's crouch-jump
    /// height and angle exceptions (#462, its native capture <c>crouch-jump-462.zip</c>, 480 cases). The room is the
    /// probe's, 144 blocks by 80 with a floor along row 48.
    /// </summary>
    [Check(SplitsCases = true)]
    public void CrouchJumpsMatchTheCartridge()
    {
        RunPositionMatrix("crouch-jump-462.zip", "crouch-jump-462-v2.csv", 480, 6, (key, _) =>
        {
            (int medium, bool high, bool left, bool crouch, int angle, int offset) = (key[0], key[1] == 1, key[2] == 1, key[3] == 1, key[4], key[5]);
            GlitchRoom room = GlitchRoom.Open($"crouch_jump_{medium}", 144, 80, (_, row) => row == 48) with
            {
                Liquid = medium > 0 ? ("liquids/water.json", 8) : null,
            };
            return (room, PixelPosition.FromWhole(1024, 747), left, (play, samus) =>
            {
                samus.Inventory.Grant(Equipment.MorphBall);
                if (high)
                    samus.Inventory.Grant(Equipment.HiJumpBoots);
                if (medium == 2)
                    samus.Inventory.Grant(Equipment.GravitySuit);
            }, (play, frame) =>
            {
                var held = new List<GameAction>();
                if (crouch && frame == 2)
                    held.Add(GameAction.Down);
                if (frame is >= 24 and < 180)
                    held.Add(GameAction.Jump);
                if (frame >= 24 + offset && frame < 180)
                {
                    if ((angle & 1) != 0)
                        held.Add(Actions.AngleUp);
                    if ((angle & 2) != 0)
                        held.Add(Actions.AngleDown);
                }

                return [.. held];
            });
        });
    }

    /// <summary>
    /// The way behind her held from 25 offsets about a crouch from standing, or a stand from the ball, on update 16,
    /// let go for one update or not: her place matches the original CPU's every update of 96: Classic's native crouch
    /// lock input behaviour (#451, its native capture <c>crouch-lock-451.zip</c>, 200 cases). The room is the probe's,
    /// 144 blocks by 80 with a floor along row 16.
    /// </summary>
    [Check(SplitsCases = true)]
    public void CrouchLockMatchesTheCartridge()
    {
        GlitchRoom room = GlitchRoom.Open("crouch_lock", 144, 80, (_, row) => row == 16);
        RunPositionMatrix("crouch-lock-451.zip", "crouch-lock-451.csv", 200, (key, _) =>
        {
            (bool left, bool ball, int offset, bool repress) = (key[0] == 1, key[1] == 1, key[2], key[3] == 1);
            GameAction behind = left ? GameAction.Right : GameAction.Left;
            return (room, PixelPosition.FromWhole(1024, 235), left, samus =>
            {
                samus.Inventory.Grant(Equipment.MorphBall);
                if (ball)
                {
                    samus.ChangeState(new CrawlingState());
                    Expect.Equal(249, samus.Position.Y.Whole);
                }
            }, frame =>
            {
                var held = new List<GameAction>();
                if (frame >= 16 + offset && !(repress && frame == 48))
                    held.Add(behind);
                if (frame == 16)
                    held.Add(ball ? GameAction.Up : GameAction.Down);
                return [.. held];
            });
        });
    }

    /// <summary>
    /// A charged run toward a platform, a jump held with its release taken once or not, and wall jumps off the platform
    /// and the walls, then the shot and down from 21 updates for a soft morph: her place matches the original CPU's
    /// every update of 320: Classic's Continuous Wall Jump momentum retention (#445, its native capture
    /// <c>continuous-walljump-445.zip</c>, 420 cases). The room is the probe's, 144 blocks by 80 with a floor along row
    /// 16, walls at columns 1 and 142 and a platform rising from row 11 of the column ahead.
    /// </summary>
    [Check(SplitsCases = true)]
    public void ContinuousWallJumpsMatchTheCartridge()
    {
        RunPositionMatrix("continuous-walljump-445.zip", "continuous-walljump-471-v3.csv", 420, ["left", "downFrame", "jump", "skipRelease"], (key, _) =>
        {
            (bool left, int downFrame, int jump, bool skipRelease) = (key[0] == 1, key[1], key[2], key[3] == 1);
            int platform = left ? 56 : 87;
            GlitchRoom room = GlitchRoom.Open($"continuous_walljump_{left}", 144, 80,
                (column, row) => row <= 16 && (row == 16 || column == 1 || column == 142 || (column == platform && row >= 11)));
            GameAction forward = left ? GameAction.Left : GameAction.Right;
            return (room, PixelPosition.FromWhole(left ? 1281 : 1024, 235), left, (play, samus) =>
            {
                samus.Inventory.Grant(Equipment.MorphBall);
                samus.Inventory.Grant(Equipment.Bombs);
                samus.Inventory.Grant(Equipment.ChargeBeam);
            }, (play, frame) =>
            {
                var held = new HashSet<GameAction>();
                if (frame <= 70)
                    held.Add(GameAction.Attack);
                if (frame >= 30 && (skipRelease || frame != jump - 2))
                    held.Add(forward);
                if (frame is >= 30 and < 70)
                    held.Add(Actions.Run);
                if ((frame >= 70 && frame < jump - 1) || frame >= jump)
                    held.Add(GameAction.Jump);
                if (frame >= downFrame)
                    held.UnionWith([GameAction.Attack, GameAction.Down]);
                if (frame >= 300)
                    held.Remove(GameAction.Down);
                return [.. held];
            });
        });
    }

    /// <summary>
    /// Falling aiming down, or spinning, just under a ledge at three speeds down and nine gaps below it, the way ahead
    /// taken for four updates (aiming down) or an angle up taken (spinning) at six delays or none: her place matches
    /// the original CPU's every update of 96: Classic's edge and corner boosts from hitbox expansion (#464, its native
    /// capture <c>edge-boost-464.zip</c>, 1,296 cases). The room is the probe's, 144 blocks by 80 with a floor along row
    /// 48 and the ledge's block at row 31 of column 64 (63 to the left). Each start is the state the probe seeded: the
    /// fall aiming down with down held, or a spin jump falling with the jump held, with the probe's speed down.
    /// </summary>
    [Check(SplitsCases = true)]
    public void EdgeBoostsMatchTheCartridge()
    {
        RunPositionMatrix("edge-boost-464.zip", "edge-boost-464-v2.csv", 1296, 6, (key, _) =>
        {
            (bool left, bool spin, int speed, bool ledge, int gap, int delay) = (key[0] == 1, key[1] == 1, key[2], key[3] == 1, key[4], key[5]);
            GlitchRoom room = GlitchRoom.Open($"edge_boost_{left}_{ledge}", 144, 80,
                (column, row) => row == 48 || (ledge && row == 31 && column == (left ? 63 : 64)));
            return (room, PixelPosition.FromWhole(left ? 1028 : 1020, 400), left, (play, samus) =>
            {
                samus.Inventory.Grant(Equipment.MorphBall);
                if (spin)
                {
                    samus.ChangeState(new SpinJumpingState(SpinJumpingState.Start.FromGround));
                }
                else
                {
                    samus.Aim = Aim.Down;
                    samus.ChangeState(new FallingState());
                    Expect.True(samus.TrySetForm(Player.AimingDown));
                }

                samus.Position = PixelPosition.FromWhole(left ? 1028 : 1020, 512 + samus.HalfHeight + gap);
                samus.Velocity = new PixelVelocity(Pixels.Zero, Pixels.FromWhole(speed == 2 ? 5 : speed));
                // What set the start up is held into it, as the probe kept it: a fresh down would ask for the ball.
                play.HoldAlready(spin ? GameAction.Jump : GameAction.Down);
            }, (play, frame) =>
            {
                if (delay < 0 || frame < delay)
                    return spin ? [GameAction.Jump] : [GameAction.Down];
                if (spin)
                    return [GameAction.Jump, Actions.AngleUp];
                return frame < delay + 4 ? [left ? GameAction.Left : GameAction.Right] : [];
            });
        });
    }

    /// <summary>
    /// Running at 1.25 with a dash of nought, two or four toward a gap of one to four blocks, with down taken while
    /// running for 0, 1, 4 or 12 updates at 25 delays: her place matches the original CPU's every update of 112:
    /// Classic's down-aim gap skips (#460, its native capture <c>gap-skip-460.zip</c>, 2,400 cases). The room is the
    /// probe's, 144 blocks by 80 with a floor along row 48 and one along row 32 with the gap in it. The start is the
    /// game's run with the probe's speeds, the run and the way held into it.
    /// </summary>
    [Check(SplitsCases = true)]
    public void GapSkipsMatchTheCartridge()
    {
        RunPositionMatrix("gap-skip-460.zip", "gap-skip-460-v1.csv", 2400, 5, (key, _) =>
        {
            (bool left, int speed, int width, int delay, int hold) = (key[0] == 1, key[1], key[2], key[3], key[4]);
            GlitchRoom room = GlitchRoom.Open($"gap_skip_{left}_{width}", 144, 80, (column, row) =>
                row == 48 || (row == 32 && !(left ? column <= 61 && column > 61 - width : column >= 66 && column < 66 + width)));
            GameAction forward = left ? GameAction.Left : GameAction.Right;
            int duration = hold switch { 1 => 1, 2 => 4, 3 => 12, _ => 0 };
            return (room, PixelPosition.FromWhole(1024, 491), left, (play, samus) =>
            {
                samus.Inventory.Grant(Equipment.MorphBall);
                samus.Inventory.Grant(Equipment.SpeedBooster);
                samus.ChangeState(new RunningState());
                samus.Velocity = new PixelVelocity(Signed(Pixels.FromParts(1, 0x4000), left), Pixels.Zero);
                samus.BeGivenDash(Pixels.FromWhole(speed * 2));
                play.HoldAlready(Actions.Run, forward);
            }, (play, frame) =>
            {
                if (frame >= 80)
                    return [];
                if (frame >= delay && frame < delay + duration)
                    return [Actions.Run, GameAction.Down];
                return [Actions.Run, forward];
            });
        });
    }

    /// <summary>
    /// Running at 1.25 with a dash of nought, two or four off a ledge, the way reversed or not at 25 delays and the
    /// jump held 40 updates at nine more: her place matches the original CPU's every update of 112: Classic's Corner /
    /// Flatley Jump (#457, its native capture <c>corner-jump-457.zip</c>, 2,700 cases). The room is the probe's, 144
    /// blocks by 80 with a floor along row 48 and one along row 32 ending at the ledge. The start is the game's run with
    /// the probe's speeds, the run and the way held into it.
    /// </summary>
    [Check(SplitsCases = true)]
    public void CornerJumpsMatchTheCartridge()
    {
        RunPositionMatrix("corner-jump-457.zip", "corner-jump-457-v1.csv", 2700, 5, (key, _) =>
        {
            (bool left, int speed, bool reverse, int delay, int jumpDelay) = (key[0] == 1, key[1], key[2] == 1, key[3], key[4]);
            GlitchRoom room = GlitchRoom.Open($"corner_jump_{left}", 144, 80, (column, row) =>
                row == 48 || (row == 32 && !(left ? column <= 61 : column >= 66)));
            GameAction forward = left ? GameAction.Left : GameAction.Right, back = left ? GameAction.Right : GameAction.Left;
            return (room, PixelPosition.FromWhole(1024, 491), left, (play, samus) =>
            {
                samus.Inventory.Grant(Equipment.MorphBall);
                samus.Inventory.Grant(Equipment.SpeedBooster);
                samus.ChangeState(new RunningState());
                samus.Velocity = new PixelVelocity(Signed(Pixels.FromParts(1, 0x4000), left), Pixels.Zero);
                samus.BeGivenDash(Pixels.FromWhole(speed * 2));
                play.HoldAlready(Actions.Run, forward);
            }, (play, frame) =>
            {
                if (frame >= 80)
                    return [];
                var held = new List<GameAction> { Actions.Run, reverse && frame >= delay ? back : forward };
                if (frame >= delay + jumpDelay && frame < delay + jumpDelay + 40)
                    held.Add(GameAction.Jump);
                return [.. held];
            });
        });
    }

    /// <summary>
    /// A charge built, a run and jump into a wall, a wall jump off it, then the shot and down from 13 updates for a
    /// charged soft morph: her place matches the original CPU's every update of 270: Classic's charged wall jump and
    /// morph handoff (#471, its native capture <c>charged-walljump-471.zip</c>, 26 cases). The room is the probe's, 144
    /// blocks by 80 with a floor along row 16 and a wall up from it at column 66 (61 to the left).
    /// </summary>
    [Check(SplitsCases = true)]
    public void ChargedWallJumpsMatchTheCartridge()
    {
        RunPositionMatrix("charged-walljump-471.zip", "charged-walljump-471-v3.csv", 26, ["left", "downFrame"], (key, _) =>
        {
            (bool left, int downFrame) = (key[0] == 1, key[1]);
            int wall = left ? 61 : 66;
            GlitchRoom room = GlitchRoom.Open($"charged_walljump_{left}", 144, 80,
                (column, row) => row <= 16 && (row == 16 || column == wall));
            GameAction forward = left ? GameAction.Left : GameAction.Right, back = left ? GameAction.Right : GameAction.Left;
            return (room, PixelPosition.FromWhole(left ? 1047 : 1000, 235), left, (play, samus) =>
            {
                samus.Inventory.Grant(Equipment.MorphBall);
                samus.Inventory.Grant(Equipment.Bombs);
                samus.Inventory.Grant(Equipment.ChargeBeam);
            }, (play, frame) =>
            {
                var held = new HashSet<GameAction>();
                if (frame < 80)
                    held.Add(GameAction.Attack);
                if (frame >= 60)
                    held.Add(frame < 92 ? forward : back);
                if (frame is >= 60 and < 73)
                    held.Add(Actions.Run);
                if ((frame >= 70 && frame < 92) || frame >= 94)
                    held.Add(GameAction.Jump);
                if (frame >= downFrame)
                    held.UnionWith([GameAction.Attack, GameAction.Down]);
                if (frame >= 240)
                    held.Remove(GameAction.Down);
                return [.. held];
            });
        });
    }

    /// <summary>
    /// The charged wall jump of <see cref="ChargedWallJumpsMatchTheCartridge"/> with a fixed soft morph, the Bombs
    /// switched off in the equipment screen before update 150 and on again before 260, and down held from 260 for
    /// eight lengths: her place matches the original CPU's every update of 500: Classic's charge carried around the
    /// equipment screen (#471, its native capture <c>charge-equipment-471.zip</c>, 16 cases). The probe ran the
    /// screen's own input with no update passing, as switching the equipment between two updates does. The room is the
    /// probe's, 144 blocks by 80 with a floor along row 16, walls at columns 1 and 142 and one at column 66 (61 to the
    /// left).
    /// </summary>
    [Check(SplitsCases = true)]
    public void ChargeCarriedAroundTheEquipmentScreenMatchesTheCartridge()
    {
        RunPositionMatrix("charge-equipment-471.zip", "charge-equipment-471-v3.csv", 16, ["left", "delay"], (key, _) =>
        {
            (bool left, int delay) = (key[0] == 1, key[1]);
            int wall = left ? 61 : 66;
            GlitchRoom room = GlitchRoom.Open($"charge_equipment_{left}", 144, 80,
                (column, row) => row <= 16 && (row == 16 || column == 1 || column == 142 || column == wall));
            GameAction forward = left ? GameAction.Left : GameAction.Right, back = left ? GameAction.Right : GameAction.Left;
            return (room, PixelPosition.FromWhole(left ? 1047 : 1000, 235), left, (play, samus) =>
            {
                samus.Inventory.Grant(Equipment.MorphBall);
                samus.Inventory.Grant(Equipment.Bombs);
                samus.Inventory.Grant(Equipment.ChargeBeam);
            }, (play, frame) =>
            {
                if (frame is 150 or 260)
                    play.Samus.Inventory.Switch(Equipment.Bombs, frame == 260);
                var held = new HashSet<GameAction>();
                if (frame < 80 || frame >= 195)
                    held.Add(GameAction.Attack);
                if (frame >= 60)
                    held.Add(frame < 92 ? forward : back);
                if (frame is >= 60 and < 73)
                    held.Add(Actions.Run);
                if ((frame >= 70 && frame < 92) || frame >= 94)
                    held.Add(GameAction.Jump);
                if ((frame >= 195 && frame < 200) || (frame >= 260 && frame < 260 + delay))
                    held.Add(GameAction.Down);
                return [.. held];
            });
        });
    }

    /// <summary>
    /// A run and a held jump, the X-ray Scope selected on update 75 and a charge built after it, then Run held across
    /// the landing (or not) with the way let go about a down taken at 15 updates for a soft morph: her place matches
    /// the original CPU's every update of 250: Classic's charge carried with the X-ray Scope selected (#471, its native
    /// capture <c>xray-charge-471.zip</c>, 90 cases). The room is the probe's, 144 blocks by 80 with a floor along row
    /// 16 and walls at columns 1 and 142.
    /// </summary>
    [Check(SplitsCases = true)]
    public void ChargeCarriedWithTheXrayScopeSelectedMatchesTheCartridge()
    {
        GlitchRoom room = GlitchRoom.Open("xray_charge", 144, 80,
            (column, row) => row <= 16 && (row == 16 || column == 1 || column == 142));
        RunPositionMatrix("xray-charge-471.zip", "xray-charge-471-v3.csv", 90, ["mode", "left", "downFrame"], (key, _) =>
        {
            (int mode, bool left, int downFrame) = (key[0], key[1] == 1, key[2]);
            GameAction forward = left ? GameAction.Left : GameAction.Right;
            int chargeEnd = mode == 1 ? 135 : 137;
            return (room, PixelPosition.FromWhole(1024, 235), left, (play, samus) =>
            {
                samus.Inventory.Grant(Equipment.MorphBall);
                samus.Inventory.Grant(Equipment.Bombs);
                samus.Inventory.Grant(Equipment.XrayScope);
                samus.Inventory.Grant(Equipment.ChargeBeam);
            }, (play, frame) =>
            {
                var held = new HashSet<GameAction>();
                if (frame >= 30 && (frame < downFrame - 2 || frame > downFrame))
                    held.Add(forward);
                if ((frame >= 30 && frame < 70) || (mode != 2 && frame > chargeEnd && frame <= downFrame + 1))
                    held.Add(Actions.Run);
                if (frame >= 70)
                    held.Add(GameAction.Jump);
                if (frame == 75)
                    held.Add(Actions.ItemSelect);
                if ((frame >= 76 && frame <= chargeEnd) || frame >= downFrame + 1)
                    held.Add(GameAction.Attack);
                if (frame == downFrame - 2 || (frame >= downFrame && frame < 220))
                    held.Add(GameAction.Down);
                return [.. held];
            });
        });
    }

    /// <summary>
    /// The ball dropped from three heights, up taken at three updates to stand in the air, the X-ray Scope selected on
    /// update 60 and a charge built, then a run, a held jump and Run held across a down taken at 18 updates for a soft
    /// morph: her place matches the original CPU's every update of 320, or of 126 where the stand made an ordinary
    /// landing: Classic's soft-unmorph charge carry (#471, its native capture <c>soft-unmorph-charge-471.zip</c>, 324
    /// cases). The room is the probe's, 144 blocks by 80 with a floor along row 16 and walls at columns 1 and 142.
    /// </summary>
    [Check(SplitsCases = true)]
    public void ChargeCarriedFromASoftUnmorphMatchesTheCartridge()
    {
        GlitchRoom room = GlitchRoom.Open("soft_unmorph_charge", 144, 80,
            (column, row) => row <= 16 && (row == 16 || column == 1 || column == 142));
        RunPositionMatrix("soft-unmorph-charge-471.zip", "soft-unmorph-charge-471-v2.csv", 324, ["height", "up", "left", "downFrame"], (key, _) =>
        {
            (int height, int up, bool left, int downFrame) = (key[0], key[1], key[2] == 1, key[3]);
            GameAction forward = left ? GameAction.Left : GameAction.Right;
            return (room, PixelPosition.FromWhole(1024, 235), left, (play, samus) =>
            {
                samus.Inventory.Grant(Equipment.MorphBall);
                samus.Inventory.Grant(Equipment.Bombs);
                samus.Inventory.Grant(Equipment.XrayScope);
                samus.Inventory.Grant(Equipment.ChargeBeam);
                samus.ChangeState(new CrawlingState(inAir: true));
                samus.Position = PixelPosition.FromWhole(1024, height);
                samus.Velocity = PixelVelocity.Zero;
            }, (play, frame) =>
            {
                var held = new HashSet<GameAction>();
                if (frame == up)
                    held.Add(GameAction.Up);
                if (frame == 60)
                    held.Add(Actions.ItemSelect);
                if ((frame >= 61 && frame <= 125) || frame >= downFrame + 1)
                    held.Add(GameAction.Attack);
                if (frame >= 126 && frame <= downFrame + 1)
                    held.Add(Actions.Run);
                if (frame >= 130 && (frame < downFrame - 2 || frame > downFrame))
                    held.Add(forward);
                if (frame >= 145)
                    held.Add(GameAction.Jump);
                if (frame == downFrame - 2 || (frame >= downFrame && frame < 300))
                    held.Add(GameAction.Down);
                return [.. held];
            });
        });
    }

    /// <summary>
    /// A charge built and a run and held jump, then the game paused with down held on one of 31 updates, down held
    /// while the screen darkens, the menu left with Start, and down and the way held as the screen brightens, with
    /// and without the Speed Booster: her place matches the original CPU's every update, through the pause, of a
    /// soft morph carried across it: Classic's pause-separated charged soft morph (#471, its native capture
    /// <c>pause-charge-471.zip</c>, 124 cases). The probe ran the cartridge's whole game-state dispatch, the pause's
    /// fades and menu included, and chose its input by the game's state; the check plays the input it recorded, so
    /// the pause must take the cartridge's updates for her to be where it was. The room is the probe's, 144 blocks by
    /// 80 with a floor along row 16.
    /// </summary>
    [Check(SplitsCases = true)]
    public void ChargeCarriedAcrossAPauseMatchesTheCartridge()
    {
        GlitchRoom room = GlitchRoom.Open("pause_charge", 144, 80, (column, row) => row == 16);
        RunPositionMatrix("pause-charge-471.zip", "pause-charge-471-v2.csv", 124, ["pauseAt", "left", "booster"], (key, recorded) =>
        {
            (bool left, bool booster) = (key[1] == 1, key[2] == 1);
            return (room, PixelPosition.FromWhole(1000, 235), left, (play, samus) =>
            {
                samus.Inventory.Grant(Equipment.MorphBall);
                samus.Inventory.Grant(Equipment.Bombs);
                samus.Inventory.Grant(Equipment.ChargeBeam);
                if (booster)
                    samus.Inventory.Grant(Equipment.SpeedBooster);
            }, (play, frame) => recorded.Held(frame));
        });
    }

    /// <summary>
    /// The charged run and held jump of <see cref="ContinuousWallJumpsMatchTheCartridge"/> with the way ahead held
    /// throughout, from 13 places and with the jump's release at five updates, under a ceiling at row 7 or none: her
    /// place matches the original CPU's every update of 180: Classic's ceiling-bonk Continuous Wall Jump (#445, its
    /// native capture <c>ceiling-walljump-445.zip</c>, 260 cases). The room is the probe's, 144 blocks by 80 with a
    /// floor along row 16, walls at columns 1 and 142 and a platform rising from row 13 of column 85 (58 to the left).
    /// </summary>
    [Check(SplitsCases = true)]
    public void CeilingBonkWallJumpsMatchTheCartridge()
    {
        RunPositionMatrix("ceiling-walljump-445.zip", "445-ceiling-capture.csv", 260, ["ceiling", "left", "jump", "shift"], (key, recorded) =>
        {
            (bool ceiling, bool left, int shift) = (key[0] == 1, key[1] == 1, key[3]);
            int platform = left ? 58 : 85;
            GlitchRoom room = GlitchRoom.Open($"ceiling_walljump_{left}_{ceiling}", 144, 80, (column, row) => row <= 16
                && (row == 16 || column == 1 || column == 142 || (column == platform && row >= 13) || (ceiling && row == 7)));
            return (room, PixelPosition.FromWhole((left ? 1279 : 1024) + shift, 235), left, (play, samus) =>
            {
                samus.Inventory.Grant(Equipment.MorphBall);
                samus.Inventory.Grant(Equipment.Bombs);
                samus.Inventory.Grant(Equipment.ChargeBeam);
            }, (play, frame) => recorded.Held(frame));
        });
    }

    /// <summary>
    /// A charge built, a run and jump into a wall and a wall jump off it, the shot let go at 17 updates: her place,
    /// whether she strikes with the charged spin (the cartridge's pseudo screw contact), and her charge match the
    /// original CPU's every update of 140: Classic's Pseudo Screw Attack through a wall jump (#421, its native capture
    /// <c>pseudo-walljump-421.zip</c>, 34 cases). The room is the probe's, 144 blocks by 80 with a floor along row 16
    /// and a wall up from it at column 66 (61 to the left).
    /// </summary>
    [Check(SplitsCases = true)]
    public void PseudoScrewWallJumpsMatchTheCartridge()
    {
        RunPositionMatrix("pseudo-walljump-421.zip", "pseudo-walljump-421-v1.csv", 34, ["left", "release"], (key, recorded) =>
        {
            bool left = key[0] == 1;
            int wall = left ? 61 : 66;
            GlitchRoom room = GlitchRoom.Open($"pseudo_walljump_{left}", 144, 80,
                (column, row) => row <= 16 && (row == 16 || column == wall));
            return (room, PixelPosition.FromWhole(left ? 1047 : 1000, 235), left, (play, samus) =>
            {
                samus.Inventory.Grant(Equipment.MorphBall);
                samus.Inventory.Grant(Equipment.Bombs);
                samus.Inventory.Grant(Equipment.ChargeBeam);
            }, (play, frame) => recorded.Held(frame));
        },
        ("contact", samus => samus.Power(HitKinds.ChargedSpin) is { IsActive: true } ? "0004" : "0000"),
        ("charge", samus => Hex(samus.Weapons.ChargedFor)));
    }

    /// <summary>
    /// A run from rest with the dash held from 41 delays, then down with the dash once the boost reaches its fourth
    /// stage, until a shine is stored: her place matches the original CPU's every update: Classic's quick charge (#447,
    /// its native capture <c>quick-charge-447.zip</c>, 82 cases). The probe chose down by the boost's own stage, so the
    /// check plays the input it recorded. The room is the probe's, 144 blocks by 80 with a floor along row 32.
    /// </summary>
    [Check(SplitsCases = true)]
    public void QuickChargesMatchTheCartridge()
    {
        GlitchRoom room = GlitchRoom.Open("quick_charge", 144, 80, (column, row) => row == 32);
        RunPositionMatrix("quick-charge-447.zip", "quick-charge-447-v2.csv", 82, ["left", "delay"], (key, recorded) =>
            (room, PixelPosition.FromWhole(1024, 491), key[0] == 1, (play, samus) =>
            {
                samus.Inventory.Grant(Equipment.MorphBall);
                samus.Inventory.Grant(Equipment.SpeedBooster);
            }, (play, frame) => recorded.Held(frame)));
    }

    /// <summary>
    /// A run from rest with the way let go on the updates of seven patterns, the published multi-tap and stutter ones
    /// among them, and the dash tapped two to four times at the published updates or one off either way, then down with
    /// the dash once the boost reaches its fourth stage, until a shine is stored: her place matches the original CPU's
    /// every update: Classic's short charges (#446, its native capture <c>short-charge-446.zip</c>, 126 cases). The probe
    /// chose down by the boost's own stage, so the check plays the input it recorded. The room is the probe's, 144
    /// blocks by 80 with a floor along row 32.
    /// </summary>
    [Check(SplitsCases = true)]
    public void ShortChargesMatchTheCartridge()
    {
        GlitchRoom room = GlitchRoom.Open("short_charge", 144, 80, (column, row) => row == 32);
        RunPositionMatrix("short-charge-446.zip", "short-charge-446-v2.csv", 126, ["left", "taps", "pattern", "shift"], (key, recorded) =>
            (room, PixelPosition.FromWhole(1024, 491), key[0] == 1, (play, samus) =>
            {
                samus.Inventory.Grant(Equipment.MorphBall);
                samus.Inventory.Grant(Equipment.SpeedBooster);
            }, (play, frame) => recorded.Held(frame)));
    }

    /// <summary>
    /// A moonwalk off a ledge into a deep shaft, aiming down or up, in thirteen scenarios of the jump, the shot, the
    /// angle let go, the way turned, down tapped, up pressed and blocks below, with the Moonwalk option on or off, dry,
    /// under water and under water with the Gravity Suit: her place matches the original CPU's every update of 240:
    /// Classic's Moonfall (#468, its native capture <c>moonfall-468.zip</c>, 156 cases). The check plays the input the
    /// probe recorded. The room is the probe's, 48 blocks by 144 with a floor from row 138, a ledge along row 16 ending
    /// at column 24 (from column 23 to the right), a block row at 125 in scenario 7 and 126 in scenario 9, and water
    /// from pixel 8 down.
    /// </summary>
    [Check(SplitsCases = true)]
    public void MoonfallsMatchTheCartridge()
    {
        RunPositionMatrix("moonfall-468.zip", "moonfall-468-v6.csv", 156, ["left", "enabled", "medium", "scenario"], (key, recorded) =>
        {
            (bool left, bool enabled, int medium, int scenario) = (key[0] == 1, key[1] == 1, key[2], key[3]);
            int sequence = scenario >= 10 ? scenario - 10 : scenario;
            GlitchRoom room = GlitchRoom.Open($"moonfall_{left}_{scenario}_{medium > 0}", 48, 144, (column, row) =>
                row >= 138 || (row == 16 && (left ? column <= 24 : column >= 23)) || (scenario == 7 && row == 125) || (scenario == 9 && row == 126)) with
            {
                Liquid = medium > 0 ? ("liquids/water.json", 8) : null,
            };
            int x = scenario == 8 ? (left ? 403 : 364) : (left ? 400 : 367);
            return (room, PixelPosition.FromWhole(x, 235), left, (play, samus) =>
            {
                Game.Settings.PlayerSettings.Moonwalk.Set(play.Session.Options.Settings, enabled);
                samus.Inventory.Grant(Equipment.MorphBall);
                if (medium == 2)
                    samus.Inventory.Grant(Equipment.GravitySuit);
                // The second sequence's jump was held already as the probe began.
                if (sequence == 2)
                    play.HoldAlready(GameAction.Jump);
            }, (play, frame) => recorded.Held(frame));
        });
    }

    /// <summary>
    /// The way behind taken with the shot held, in fourteen scenarios of entering and leaving a moonwalk (from a run, a
    /// crouch, a wall, reversing at once, jumping with a partial or full charge, off a ledge, aimed diagonally, onto a
    /// spike, the way behind and the jump together), with the Moonwalk option on or off, dry, under water and under
    /// water with the Gravity Suit: her place matches the original CPU's every update of 120: Classic's moonwalk
    /// (#467, its native capture <c>moonwalk-467.zip</c>, 168 cases). The check plays the input the probe recorded.
    /// The room is the probe's, 144 blocks by 80 with a floor along row 16 (ending at a ledge in scenarios 6, 10 and
    /// 11), a wall in scenario 3, a heavy spike in the floor in scenario 9, and water from pixel 8 down.
    /// </summary>
    [Check(SplitsCases = true)]
    public void MoonwalksMatchTheCartridge()
    {
        var spike = new Dictionary<char, Dictionary<string, object>> { ['S'] = new() { ["kind"] = "block", ["block"] = "blocks/spike_block_heavy_spike.json" } };
        RunPositionMatrix("moonwalk-467.zip", "moonwalk-467-v6.csv", 168, ["left", "enabled", "medium", "scenario"], (key, recorded) =>
        {
            (bool left, bool enabled, int medium, int scenario) = (key[0] == 1, key[1] == 1, key[2], key[3]);
            bool ledge = scenario is 6 or 10 or 11;
            var rows = new string[80];
            for (int row = 0; row < 80; row++)
            {
                rows[row] = string.Concat(Enumerable.Range(0, 144).Select(column =>
                    row == 16 && scenario == 9 && column == (left ? 65 : 62) ? 'S'
                    : row == 16 && (!ledge || (left ? column <= 64 : column >= 63)) ? '#'
                    : scenario == 3 && row < 16 && column == (left ? 62 : 65) ? '#'
                    : '.'));
            }
            GlitchRoom room = new GlitchRoom($"moonwalk_{left}_{scenario}_{medium > 0}", rows)
            {
                Tiles = spike,
                Liquid = medium > 0 ? ("liquids/water.json", 8) : null,
            };
            return (room, PixelPosition.FromWhole(1024, 235), left, (play, samus) =>
            {
                Game.Settings.PlayerSettings.Moonwalk.Set(play.Session.Options.Settings, enabled);
                samus.Inventory.Grant(Equipment.MorphBall);
                samus.Inventory.Grant(Equipment.ChargeBeam);
                if (medium == 2)
                    samus.Inventory.Grant(Equipment.GravitySuit);
            }, (play, frame) => recorded.Held(frame));
        });
    }

    /// <summary>
    /// Falling aiming down, rising in a jump aiming down, or spinning, at a ledge block's corner from above or from
    /// beside it, at three speeds and nine gaps, the way ahead taken for four updates (aimed down) or an angle up taken
    /// (spinning) at seven delays or none: her place matches the original CPU's every update of 128: Classic's early
    /// landings and ledge grabs (#459, its native capture <c>ledge-grab-459.zip</c>, all 1,728 cases). The check plays the
    /// input the probe recorded; each start is the state it seeded, with the input that set it up held into it. The
    /// room is the probe's, 144 blocks by 80 with a floor along row 48 and the ledge's block at row 32 of column 64
    /// (63 to the left).
    /// </summary>
    [Check(SplitsCases = true)]
    public void LedgeGrabsMatchTheCartridge()
    {
        RunPositionMatrix("ledge-grab-459.zip", "ledge-grab-459-v1.csv", 1728, 6, (key, recorded) =>
        {
            (bool left, bool spin, bool rising, int speed, int gap) = (key[0] == 1, key[1] == 1, key[2] == 1, key[3], key[4]);
            GlitchRoom room = GlitchRoom.Open($"ledge_grab_{left}", 144, 80,
                (column, row) => row == 48 || (row == 32 && column == (left ? 63 : 64)));
            int x = left ? (rising ? 1029 : 1028) : (rising ? 1019 : 1020);
            return (room, PixelPosition.FromWhole(x, 400), left, (play, samus) =>
            {
                samus.Inventory.Grant(Equipment.MorphBall);
                if (spin)
                {
                    samus.ChangeState(new SpinJumpingState(SpinJumpingState.Start.FromGround));
                }
                else
                {
                    samus.Aim = Aim.Down;
                    samus.ChangeState(rising ? new JumpingState(new AirStance(Aim.Down)) : new FallingState());
                    Expect.True(samus.TrySetForm(Player.AimingDown));
                }

                samus.Position = PixelPosition.FromWhole(x, 512 - samus.HalfHeight + (rising ? gap - 4 : -gap));
                Pixels pace = Pixels.FromWhole(speed == 2 ? 3 : speed);
                if (rising)
                {
                    // Rising with the speed across the cartridge's pose set-up gave (1.25 for the jump aiming down, 1.375
                    // for the spin) in its retained-momentum mode: unsteered, which carries her on in the air.
                    samus.Rise(pace);
                    samus.Velocity = samus.Velocity.WithX(Signed(spin ? Pixels.FromParts(1, 0x6000) : Pixels.FromParts(1, 0x4000), left));
                    samus.HasMomentum = false;
                    samus.Steering = Steering.Unsteered;
                }
                else
                {
                    samus.Velocity = new PixelVelocity(Pixels.Zero, pace);
                }
                play.HoldAlready(spin ? [GameAction.Jump] : rising ? [GameAction.Jump, GameAction.Down] : [GameAction.Down]);
            }, (play, frame) => recorded.Held(frame));
        });
    }

    /// <summary>
    /// A jump under a low ceiling and the way behind taken at eleven delays, the ceiling taken away at one of thirteen
    /// updates or never: her place matches the original CPU's every update of 80: Classic's Quick Drop and its
    /// turnaround against a ceiling (#456, its native capture <c>quick-drop-timeline-456.zip</c>, 308 cases). The
    /// check plays the input the probe recorded, and takes the ceiling away before the update the probe did. The room
    /// is the probe's, 144 blocks by 80 with a floor along row 16 and a ceiling along row 12.
    /// </summary>
    [Check(SplitsCases = true)]
    public void QuickDropsUnderACeilingMatchTheCartridge()
    {
        const string Opened = "ceiling_gone";
        GlitchRoom room = GlitchRoom.Open("quick_drop", 144, 80, (column, row) => row is 12 or 16) with
        {
            Patches = new Dictionary<string, (int Column, int Row, IReadOnlyList<string> Rows)> { [Opened] = (0, 12, [new string('.', 144)]) },
        };
        RunPositionMatrix("quick-drop-timeline-456.zip", "quick-drop-timeline-456-v1.csv", 308, ["left", "delay", "remove"], (key, recorded) =>
        {
            (bool left, int remove) = (key[0] == 1, key[2]);
            return (room, PixelPosition.FromWhole(1024, 235), left, (play, samus) => samus.Inventory.Grant(Equipment.MorphBall), (play, frame) =>
            {
                if (remove < 13 && frame == 8 + remove)
                    play.Room.Terrain.ApplyPatch(Opened);
                return recorded.Held(frame);
            });
        });
    }

    /// <summary>
    /// Falling at three onto a row of five bomb blocks, respawning or for good, the way behind taken at five delays,
    /// and a Bomb's or Power Bomb's blast on the blocks at one of four updates: her place matches the original CPU's
    /// every update of 60: Classic's Quick Drop through bombed blocks (#456, its native capture
    /// <c>quick-drop-bomb-456.zip</c>, 160 cases). The probe ran the cartridge's bombed-block reaction on each block
    /// before its update; the check lands the blast's hit on them before the same update. The check plays the input the
    /// probe recorded. The room is the probe's, 144 blocks by 80 with a floor along row 32 and the bomb blocks at row
    /// 16, columns 62 to 66.
    /// </summary>
    [Check(SplitsCases = true)]
    public void QuickDropsThroughBombedBlocksMatchTheCartridge()
    {
        RunPositionMatrix("quick-drop-bomb-456.zip", "quick-drop-bomb-456-v1.csv", 160, ["left", "power", "permanent", "delay", "blast"], (key, recorded) =>
        {
            (bool left, bool power, bool permanent, int blast) = (key[0] == 1, key[1] == 1, key[2] == 1, key[4]);
            var tiles = new Dictionary<char, Dictionary<string, object>>
            {
                ['B'] = new() { ["kind"] = "block", ["block"] = permanent ? "blocks/bomb_block_permanent_break1x1.json" : "blocks/bomb_block_respawning_break1x1.json" },
            };
            var rows = new string[80];
            for (int row = 0; row < 80; row++)
                rows[row] = string.Concat(Enumerable.Range(0, 144).Select(column => row == 32 ? '#' : row == 16 && column is >= 62 and <= 66 ? 'B' : '.'));
            GlitchRoom room = new GlitchRoom($"quick_drop_bomb_{permanent}", rows) { Tiles = tiles };
            var blasted = new PixelRect(62 * 16, 16 * 16, 5 * 16, 16);
            var hit = new Hit(0, HitSide.Player, new HitKind(power ? HitKinds.PowerBomb : HitKinds.Bomb));
            return (room, PixelPosition.FromWhole(1032, 233), left, (play, samus) =>
            {
                samus.Inventory.Grant(Equipment.MorphBall);
                samus.ChangeState(new FallingState());
                samus.Velocity = new PixelVelocity(Pixels.Zero, Pixels.FromWhole(3));
            }, (play, frame) =>
            {
                if (frame == blast)
                    play.Room.Terrain.TakeHit(hit, blasted);
                return recorded.Held(frame);
            });
        });
    }

    /// <summary>
    /// Falling at three onto a row of five crumble blocks whose crumbling began nought to five updates before, the way
    /// behind taken at five delays: her place matches the original CPU's every update of 60: Classic's Quick Drop
    /// through crumbling blocks (#456, its native capture <c>quick-drop-crumble-456.zip</c>, 60 cases). The probe
    /// started each block's crumble as a stand from above starts it and aged it by its own ticks; the check stands on
    /// the blocks and moves the terrain's changes on as many times. The check plays the input the probe recorded. The
    /// room is the probe's, 144 blocks by 80 with a floor along row 32 and the crumble blocks at row 16, columns 62 to 66.
    /// </summary>
    [Check(SplitsCases = true)]
    public void QuickDropsThroughCrumblingBlocksMatchTheCartridge()
    {
        var tiles = new Dictionary<char, Dictionary<string, object>>
        {
            ['C'] = new() { ["kind"] = "block", ["block"] = "blocks/special_respawning_crumble1x1.json" },
        };
        var rows = new string[80];
        for (int row = 0; row < 80; row++)
            rows[row] = string.Concat(Enumerable.Range(0, 144).Select(column => row == 32 ? '#' : row == 16 && column is >= 62 and <= 66 ? 'C' : '.'));
        GlitchRoom room = new GlitchRoom("quick_drop_crumble", rows) { Tiles = tiles };
        RunPositionMatrix("quick-drop-crumble-456.zip", "quick-drop-crumble-456-v3.csv", 60, ["left", "delay", "age"], (key, recorded) =>
        {
            int age = key[2];
            return (room, PixelPosition.FromWhole(1032, 233), key[0] == 1, (play, samus) =>
            {
                samus.Inventory.Grant(Equipment.MorphBall);
                play.Room.Terrain.StandOn(new PixelRect(62 * 16, 16 * 16 - 1, 5 * 16, 1));
                for (int tick = 0; tick < age; tick++)
                    play.Room.Terrain.StepChanges();
                samus.ChangeState(new FallingState());
                samus.Velocity = new PixelVelocity(Pixels.Zero, Pixels.FromWhole(3));
            }, (play, frame) => recorded.Held(frame));
        });
    }

    /// <summary>
    /// A shine stored standing on update 20, the jump from 24 and the way ahead held from 36 offsets after it, until a
    /// shinespark's pose begins, dry, under water and under water with the Gravity Suit: her place matches the
    /// original CPU's every update: Classic's grounded shinespark direction window (#465, its native capture
    /// <c>spark-window-465.zip</c>, 216 cases).
    /// </summary>
    [Check(SplitsCases = true)]
    public void GroundedSparkWindowsMatchTheCartridge() => RunSparkWindow("spark-window-465.zip", "spark-window-465-v1.csv", 216);

    /// <summary>
    /// As <see cref="GroundedSparkWindowsMatchTheCartridge"/>, with the way ahead tapped for one update at each offset
    /// rather than held: Classic's tapped shinespark direction window (#465, <c>spark-tap-window-465.zip</c>, 216 cases).
    /// </summary>
    [Check(SplitsCases = true)]
    public void TappedSparkWindowsMatchTheCartridge() => RunSparkWindow("spark-tap-window-465.zip", "spark-tap-window-465-v1.csv", 216);

    /// <summary>
    /// A shine stored standing, a forward jump begun before the jump is pressed so that the shine is kept, then at
    /// update 30 the jump held with nothing, the shot, the angle up or the angle down: her place matches the original
    /// CPU's every update, to the spark: Classic's shinespark exits from a spin (#465, <c>spark-aerial-465.zip</c>, 24
    /// cases).
    /// </summary>
    [Check(SplitsCases = true)]
    public void AerialSparksMatchTheCartridge() => RunSparkWindow("spark-aerial-465.zip", "spark-aerial-465-v2.csv", 24);

    /// <summary>
    /// A shine stored standing, a spin jump, the angle up at update 30 and the way ahead from 36 offsets: her place
    /// matches the original CPU's every update, to the spark: Classic's airborne shinespark direction window (#465,
    /// <c>spark-aerial-window-465.zip</c>, 216 cases).
    /// </summary>
    [Check(SplitsCases = true)]
    public void AerialSparkWindowsMatchTheCartridge() => RunSparkWindow("spark-aerial-window-465.zip", "spark-aerial-window-465-v2.csv", 216);

    /// <summary>
    /// A shine stored, then launches tried standing and crouched with the shot, the angle up and the angle down held in
    /// sixteen combinations: her place matches the original CPU's every update: Classic's grounded shinespark
    /// restrictions (#465, <c>spark-ground-restrictions-465.zip</c>, 96 cases).
    /// </summary>
    [Check(SplitsCases = true)]
    public void GroundedSparkRestrictionsMatchTheCartridge() => RunSparkWindow("spark-ground-restrictions-465.zip", "spark-ground-restrictions-465-v1.csv", 96);

    /// <summary>
    /// A shine stored, a spin begun moving, and eight ways of leaving it: her place matches the original CPU's every
    /// update: Classic's shinespark restrictions from a spin (#465, <c>spark-restrictions-465.zip</c>, 48 cases).
    /// </summary>
    [Check(SplitsCases = true)]
    public void SparkRestrictionsMatchTheCartridge() => RunSparkWindow("spark-restrictions-465.zip", "spark-restrictions-465-v1.csv", 48);

    /// <summary>
    /// A shine stored, then a spark launched across, straight up or diagonally, from six starting energies about the
    /// spark's least: her place and her energy match the original CPU's every update to the crash: Classic's
    /// shinespark energy cut-off and crashes (#465, <c>spark-energy-465.zip</c>, 36 cases).
    /// </summary>
    [Check(SplitsCases = true)]
    public void SparkEnergyMatchesTheCartridge()
    {
        int[] energies = [1, 28, 29, 30, 31, 99];
        RunSparkEnclosed("spark-energy-465.zip", "spark-energy-465-v2.csv", 36, "energycase", variant => (null, false, energies[variant], 99));
    }

    /// <summary>
    /// A spark launched three ways under water, with and without the Gravity Suit: her place and her energy match the
    /// original CPU's every update to the crash: Classic's shinesparks under water (#465, <c>spark-water-465.zip</c>, 12 cases).
    /// </summary>
    [Check(SplitsCases = true)]
    public void SparksUnderWaterMatchTheCartridge() =>
        RunSparkEnclosed("spark-water-465.zip", "spark-water-465-v1.csv", 12, "gravity", variant => (("liquids/water.json", 8), variant == 1, 99, 99));

    /// <summary>
    /// A spark launched two ways from under the surface of water, lava or acid at the room's middle, with and without
    /// the Gravity Suit: her place and her energy match the original CPU's every update to the crash: Classic's
    /// shinesparks through a liquid's surface (#465, <c>spark-surface-465.zip</c>, 24 cases: the probe launched two ways).
    /// </summary>
    [Check(SplitsCases = true)]
    public void SparksThroughASurfaceMatchTheCartridge() =>
        RunSparkEnclosed("spark-surface-465.zip", "spark-surface-465-v1.csv", 24, "liquidcase",
            variant => ((variant < 2 ? "liquids/water.json" : variant < 4 ? "liquids/lava.json" : "liquids/acid.json", 128), (variant & 1) == 1, 999, 999));

    /// <summary>
    /// A spark launched three ways in lava or acid, with and without the Gravity Suit: her place and her energy match
    /// the original CPU's every update to the crash: Classic's shinesparks in corrosive liquids (#465,
    /// <c>spark-corrosive-465.zip</c>, 24 cases).
    /// </summary>
    [Check(SplitsCases = true)]
    public void SparksInCorrosiveLiquidsMatchTheCartridge() =>
        RunSparkEnclosed("spark-corrosive-465.zip", "spark-corrosive-465-v2.csv", 24, "liquidcase",
            variant => ((variant < 2 ? "liquids/lava.json" : "liquids/acid.json", 8), (variant & 1) == 1, 999, 999));

    /// <summary>
    /// A shine stored standing in Maridia's sand under water, the surface sand or the submerging, with and without the
    /// Gravity Suit, and a spark tried three ways: her place and her energy match the original CPU's every update, to
    /// the shine's end or the crash: Classic's shinesparks from sand (#465, <c>spark-sand-465.zip</c>, 24 cases, the 8
    /// diagonal ones among them, #4260).
    /// </summary>
    [Check(SplitsCases = true)]
    public void SparksFromSandMatchTheCartridge() =>
        RunSparkEnclosed("spark-sand-465.zip", "spark-sand-465-v1.csv", 24, "sandcase", variant => (("liquids/water.json", 8), (variant & 1) == 1, 99, 99),
            (variant, left, column, row) => row is >= 13 and < 16 && column is >= 1 and < 15 ? SandOf(variant) : null);

    /// <summary>
    /// A spark launched outside the sand, then carried into the surface sand or the submerging three ways, with and
    /// without the Gravity Suit: her place and her energy match the original CPU's every update to the crash:
    /// Classic's shinesparks into sand (#465, <c>spark-sand-entry-465.zip</c>, 24 cases, the 8 diagonal ones among
    /// them, #4260).
    /// </summary>
    [Check(SplitsCases = true)]
    public void SparksIntoSandMatchTheCartridge() =>
        RunSparkEnclosed("spark-sand-entry-465.zip", "spark-sand-entry-465-v1.csv", 24, "sandcase", variant => (("liquids/water.json", 8), (variant & 1) == 1, 99, 99),
            (variant, left, column, row) => row is >= 8 and < 16 && column is >= 1 and < 15 && !(row >= 13 && (left ? column > 4 : column < 11)) ? SandOf(variant) : null);

    /// <summary>The sand of a sand capture's variant: the surface sand for the first two, the submerging for the rest.</summary>
    private static string SandOf(int variant) => variant < 2 ? "blocks/air_quicksand_surface.json" : "blocks/air_submerging_quicksand.json";

    /// <summary>
    /// Plays one of Classic's shinespark captures in the probe's closed room, 16 blocks by 32 with a ceiling along row
    /// 0, a floor along row 16 and walls at columns 0 and 15: the shine stored on update 20 as the game's
    /// <see cref="Samus.StoreShine"/> stores one, the input the probe recorded, and her place and energy compared on
    /// every update. Each case's third key names its variant, which <paramref name="variantOf"/> turns into the
    /// room's liquid, whether the Gravity Suit is worn, and her energy and its capacity.
    /// </summary>
    /// <param name="sandAt">The block, if any, a case's variant puts at a column and row of the room, for her side.</param>
    private static void RunSparkEnclosed(string zip, string entry, int cases, string variantColumn,
        Func<int, ((string TypeFile, int Surface)? Liquid, bool Gravity, int Energy, int Capacity)> variantOf,
        Func<int, bool, int, int, string?>? sandAt = null)
    {
        RunPositionMatrix(zip, entry, cases, ["direction", "left", variantColumn], (key, recorded) =>
        {
            var (liquid, gravity, energy, capacity) = variantOf(key[2]);
            bool left = key[1] == 1;
            var rows = new string[32];
            var tiles = new Dictionary<char, Dictionary<string, object>>();
            for (int row = 0; row < 32; row++)
            {
                rows[row] = string.Concat(Enumerable.Range(0, 16).Select(column =>
                {
                    if (row is 0 or 16 || (row < 16 && column is 0 or 15))
                        return '#';
                    if (sandAt?.Invoke(key[2], left, column, row) is not { } block)
                        return '.';
                    tiles['S'] = new() { ["kind"] = "block", ["block"] = block };
                    return 'S';
                }));
            }
            GlitchRoom room = new GlitchRoom($"spark_closed_{zip}_{key[2]}_{left}", rows)
            {
                Liquid = liquid,
                Tiles = tiles,
            };
            return (room, PixelPosition.FromWhole(128, 235), key[1] == 1, (play, samus) =>
            {
                samus.Inventory.Grant(Equipment.SpeedBooster);
                if (gravity)
                    samus.Inventory.Grant(Equipment.GravitySuit);
                samus.Inventory.SetCapacity(Amounts.Energy, capacity);
                samus.Inventory.Restore(Amounts.Energy, energy);
            }, (play, frame) =>
            {
                if (frame == 20)
                    play.Samus.StoreShine();
                return recorded.Held(frame);
            });
        }, ("health", samus => Hex(samus.Inventory.Amount(Amounts.Energy))));
    }

    /// <summary>
    /// Plays one of Classic's shinespark captures in an open room: the probe stored the shine on update 20 by the cartridge's
    /// own store, as the game's <see cref="Samus.StoreShine"/> stores one, and the check plays the input it recorded.
    /// The room is the probe's, 16 blocks by 32 with a floor along row 16, and water from pixel 8 down in its media.
    /// </summary>
    /// <summary>
    /// A shine stored by crouching at full boost lasts as on the cartridge, its sound heard on the update the cartridge
    /// asks for it, and crouching one stage short of full boost, or with none, stores none: Classic's shinespark storage
    /// (#465, its capture <c>shine-storage-465.zip</c>, the Power Suit's cases of the counters play reaches: none,
    /// $03FF and $0400). The capture ran the cartridge's crouch routine on a seeded counter and then its stored-shine
    /// palette handler; its first record is the store, before the handler's first count, so the update of the crouch
    /// in play is its second. The counters play never reaches ($04FF, $0500 and the negative ones) and the suits, which
    /// change only the palette, are not played. The room is 144 blocks by 32 with a floor along row 16.
    /// </summary>
    [Check]
    public void StoredShinesLastAsOnTheCartridge()
    {
        string[] lines = Lines("shine-storage-465.zip", "shine-storage-465-v1.csv");
        string[] header = lines[0].Split(',');
        int Column(string name) => Array.IndexOf(header, name) is var at and >= 0 ? at
            : throw new CheckFailedException($"The capture has no column \"{name}\".");
        (int counterColumn, int suitColumn, int frameColumn, int kindColumn, int soundColumn) =
            (Column("counter"), Column("suit"), Column("frame"), Column("kind"), Column("sound"));
        GlitchRoom room = GlitchRoom.Open("shine_storage", 144, 32, (column, row) => row == 16 || (row < 16 && column is 0 or 143));
        using var assets = new GlitchAssets();
        foreach (string counter in (string[])["0000", "03FF", "0400"])
        {
            string[][] rows = [.. lines.Skip(1).Select(line => line.Split(',')).Where(cells => cells[counterColumn] == counter && cells[suitColumn] == "0")
                .OrderBy(cells => int.Parse(cells[frameColumn], System.Globalization.CultureInfo.InvariantCulture))];
            Expect.Equal(183, rows.Length);
            using var play = new GlitchPlay(room, PixelPosition.FromWhole(64, 235), Facing.Right, assets: assets);
            Samus samus = play.Samus;
            samus.Inventory.Grant(Equipment.SpeedBooster);

            // A run from rest to the boost's stage the counter's high byte names, then a crouch.
            int stage = counter == "0000" ? 0 : int.Parse(counter[..2], System.Globalization.NumberStyles.HexNumber);
            Expect.Equal(4, samus.Values.BoostStrideCounts.Length - 1);
            for (int update = 0; samus.BoostStage < stage; update++)
            {
                if (update == 1000)
                    throw new CheckFailedException($"counter {counter}: the boost never reached stage {stage}.");
                play.Step(GameAction.Right, Actions.Run);
            }

            play.Session.Sounds.TakeAccepted();
            for (int update = 0; update < rows.Length - 1; update++)
            {
                play.Step(update == 0 ? [GameAction.Down] : []);
                bool heard = play.Session.Sounds.TakeAccepted().Any(sound => sound.Sound == Sounds.StoredShine);
                string[] row = rows[update + 1];
                string label = $"counter {counter} update {update} of the crouch";
                Expect.Equal(row[kindColumn] != "0000", samus.HasStoredShine, $"{label}: whether a shine is stored");
                Expect.Equal(row[soundColumn] != "0000", heard, $"{label}: whether the stored shine's sound starts");
            }
        }
    }

    /// <summary>
    /// A charged shot's glow ending while a shine is stored holds the shine's count back for that update, as on the
    /// cartridge, so each glow that ends before the shine runs out lengthens it by an update: Classic's charged-shot
    /// storage extension (#465, its capture <c>shine-charge-465.zip</c>, the Power Suit's cases of none to three
    /// glows). The probe seeded the glows on updates 20, 70 and 120; play cannot charge a beam that quickly, so the check
    /// fires its charged shots on update 20 and then as soon as each new charge is full, all of their glows ending well
    /// before the shine would run out, and compares, update by update, whether the shine is still stored, which
    /// depends only on how many glows have ended. Standing on the floor of a room 16 blocks by 32, the beam charged
    /// before the shine is stored.
    /// </summary>
    [Check]
    public void ChargedShotGlowsLengthenAStoredShineAsOnTheCartridge()
    {
        string[] lines = Lines("shine-charge-465.zip", "shine-charge-465-v1.csv");
        string[] header = lines[0].Split(',');
        int Column(string name) => Array.IndexOf(header, name) is var at and >= 0 ? at
            : throw new CheckFailedException($"The capture has no column \"{name}\".");
        (int shotsColumn, int suitColumn, int frameColumn, int kindColumn) = (Column("shots"), Column("suit"), Column("frame"), Column("kind"));
        GlitchRoom room = GlitchRoom.Open("shine_charge", 16, 32, (_, row) => row == 16);
        using var assets = new GlitchAssets();
        for (int shots = 0; shots <= 3; shots++)
        {
            string[][] rows = [.. lines.Skip(1).Select(line => line.Split(',')).Where(cells => cells[shotsColumn] == $"{shots}" && cells[suitColumn] == "0")
                .OrderBy(cells => int.Parse(cells[frameColumn], System.Globalization.CultureInfo.InvariantCulture))];
            Expect.Equal(190, rows.Length);
            using var play = new GlitchPlay(room, PixelPosition.FromWhole(128, 235), Facing.Right, assets: assets);
            Samus samus = play.Samus;
            samus.Inventory.Grant(Equipment.SpeedBooster);
            samus.Inventory.Grant(Equipment.ChargeBeam);
            for (int update = 0; shots > 0 && samus.Weapons.ChargedFor < 60; update++)
            {
                if (update == 200)
                    throw new CheckFailedException("The beam did not charge.");
                play.Step(GameAction.Attack);
            }

            samus.StoreShine();
            int fired = 0;
            for (int update = 0; update < rows.Length; update++)
            {
                // The charge is held until it is full, and from update 20 let go to fire it; the next is begun at once.
                bool holds = fired < shots && (samus.Weapons.ChargedFor < 60 || (fired == 0 && update < 20));
                play.Step(holds ? [GameAction.Attack] : []);
                if (!holds && fired < shots)
                {
                    fired++;
                    Expect.True(update < 160, $"glows {shots}: shot {fired} fired on update {update}, its glow ending before the shine runs out");
                }

                Expect.Equal(rows[update][kindColumn] != "0000", samus.HasStoredShine, $"glows {shots} update {update}: whether the shine is still stored");
            }

            Expect.Equal(shots, fired);
        }
    }

    /// <summary>
    /// Frozen-enemy stepping stones (https://wiki.supermetroid.run/14%25, its enemy climbing): a Super Missile's blast
    /// shakes a Zoomer off the ceiling, an Ice shot freezes it as it falls, and Samus jumps onto it and stands on it
    /// until it thaws. Samus stands at (200, 235) facing right with the Ice Beam and ten Super Missiles, the Super
    /// Missiles chosen; she fires one into the wall on update 0, lets them go on 13, turns left on 16, holds the attack
    /// for four updates from one of updates 26 to 41, jumps left on 60 to 109, and then does nothing to update 499. Her
    /// place, the Zoomer's and whether time of its freeze is left (the capture's count) match the original CPU's every
    /// update: Classic's frozen-enemy
    /// stepping stones (#444). Classic's capture began from a private export of Landing Site; its probe made again
    /// (<c>frozen-stepping-444.zip</c>, 16 cases) is the room Classic described, 32 blocks by 32 with a floor along row
    /// 16, walls along columns 0 and 18 and a ceiling along row 6 over columns 2 to 10, and a Zoomer from a population entry
    /// of its own, clinging to the ceiling at (128, 120) and crawling right; shots from 28 to 39 freeze it in the air,
    /// at heights 218 to 242, and she stands on it for 314 updates.
    /// </summary>
    [Check(SplitsCases = true)]
    public void FrozenEnemyStepsMatchTheCartridge()
    {
        Game.Enemies.Crawler? zoomer = null;
        GlitchRoom room = GlitchRoom.Open("frozen_stepping", 32, 32, (column, row) =>
            row == 16 || (row < 16 && column is 0 or 18) || (row == 6 && column is >= 2 and <= 10)) with
        {
            // The Zoomer stands in the room as it is entered, so that it takes its turns from the first update.
            Furnishing = () =>
            {
                zoomer = Godot.ResourceLoader.Load<Godot.PackedScene>("res://game/enemies/crawler/crawler.tscn").Instantiate<Game.Enemies.Crawler>();
                zoomer.DataFile = "enemies/zoomer.json";
                zoomer.StartsOn = Engine.Actors.Movement.SurfaceCrawl.Clings.Above;
                zoomer.PressesLeft = false;
                zoomer.PressesUp = true;
                zoomer.CrawlSpeed = 0.5;
                zoomer.Position = PixelPosition.FromWhole(128, 120);
                return [zoomer];
            },
        };
        string Place(Pixels pixels) => $"{Hex(pixels.Whole)}{Hex(pixels.Fraction)}";
        Game.Enemies.Crawler Zoomer() => zoomer ?? throw new CheckFailedException("The Zoomer was not made.");
        var run = new CaptureRun { Readings = new Dictionary<string, Func<string, string>> { ["frozen"] = value => value == "0000" ? "thawed" : "frozen" } };
        RunPositionMatrix("frozen-stepping-444.zip", "frozen-stepping-444.csv", 16, ["x0", "shoot"], run, (key, recorded) =>
            (room, PixelPosition.FromWhole(key[0], 235), false, (play, samus) =>
            {
                samus.Inventory.Grant(Equipment.IceBeam);
                samus.Inventory.SetCapacity(Amounts.SuperMissiles, 10);
                samus.Inventory.Fill(Amounts.SuperMissiles);
                samus.Select(Amounts.SuperMissiles);
            }, (play, frame) => recorded.Held(frame)),
            ("zx", _ => Place(Zoomer().Position.X)),
            ("zy", _ => Place(Zoomer().Position.Y)),
            ("frozen", _ => Zoomer().IsFrozen && Zoomer().StatusUpdatesLeft > 0 ? "frozen" : "thawed"));
    }

    /// <summary>
    /// Kagoing through a platform in the air: Samus with the Morph Ball falls at 3 pixels an update onto a platform
    /// enemy at (1024, 512), from (1024, 448) or 16 lower, upright or as the ball (12 lower again), facing either way,
    /// and turns, curls up or stands up on one of updates 0 to 24, to pass through its body or not. The platforms are a
    /// Kamer moving up a pixel an update after eight updates, a suspensor platform, and a Kzan that falls 128 pixels at 4
    /// after 24 updates. Her place and the platform's match the original CPU's every update of 80: Classic's Kago
    /// passage (#455, its native capture <c>kago-passage-455.zip</c>, 900 cases). The room is the probe's, 144 blocks
    /// by 80 with a floor along row 48 and the view at (896, 384). The probe wrote the platforms' words; they are the
    /// Kamer's timer trigger of 8, upward first at 1 over 128 with rests of 64; the suspensor's words of the retail
    /// platforms at rest across with a fastest mark of 40; and the Kzan's fall of 4 over 128 after 24.
    /// </summary>
    [Check(SplitsCases = true)]
    public void KagoPassagesMatchTheCartridge()
    {
        Enemy? platform = null;
        int actor = -1;
        GlitchRoom floor = GlitchRoom.Open("kago", 144, 80, (_, row) => row == 48);
        GlitchRoom RoomFor(int kind) => floor with
        {
            Name = $"kago_{kind}",
            // The platform stands in the room as it is entered, so that it takes its turns from the first update.
            Furnishing = () =>
            {
                Enemy made = kind switch
                {
                    0 => Godot.ResourceLoader.Load<Godot.PackedScene>("res://game/enemies/shutter/shutter.tscn").Instantiate<Enemy>(),
                    1 => Godot.ResourceLoader.Load<Godot.PackedScene>("res://game/enemies/tripper/tripper.tscn").Instantiate<Enemy>(),
                    _ => Godot.ResourceLoader.Load<Godot.PackedScene>("res://game/enemies/kzan/kzan.tscn").Instantiate<Enemy>(),
                };
                foreach ((string name, Godot.Variant value) in kind switch
                {
                    0 => (ReadOnlySpan<(string, Godot.Variant)>)[("DataFile", "enemies/kamer.json"), ("Trigger", 0), ("TriggerAmount", 8), ("MovesUpFirst", true),
                        ("Speed", 1.0), ("Travel", 128), ("RestAfterUp", 64), ("RestAfterDown", 64)],
                    1 => [("DataFile", "enemies/suspensor_platform.json"), ("StartsFacing", 0), ("Speed", 0.0), ("FastestMark", 40)],
                    _ => [("FallSpeed", 4.0), ("FallWait", 24), ("FallDistance", 128)],
                })
                    made.Set(name, value);
                made.AlwaysActive = true;
                made.Position = PixelPosition.FromWhole(1024, 512);
                platform = made;
                return [made];
            },
        };
        var rooms = new Dictionary<int, GlitchRoom>();
        string Place(Pixels pixels) => $"{Hex(pixels.Whole)}{Hex(pixels.Fraction)}";
        Enemy Platform() => platform ?? throw new CheckFailedException("The platform was not made.");
        RunPositionMatrix("kago-passage-455.zip", "kago-passage-455-v1.csv", 900, ["actor", "geometry", "left", "pattern", "delay"], new CaptureRun(), (key, recorded) =>
        {
            (actor, int geometry, bool left, int pattern) = (key[0], key[1], key[2] == 1, key[3]);
            GlitchRoom room = rooms.TryGetValue(actor, out GlitchRoom? made) ? made : rooms[actor] = RoomFor(actor);
            var at = PixelPosition.FromWhole(1024, 448 + geometry * 16 + (pattern == 2 ? 12 : 0));
            return (room, at, left, (play, samus) =>
            {
                samus.Inventory.Grant(Equipment.MorphBall);
                samus.Inventory.SetCapacity(Amounts.Energy, 999);
                samus.Inventory.Fill(Amounts.Energy);
                samus.ChangeState(pattern == 2 ? new CrawlingState() : new FallingState());
                samus.Position = at;
                samus.Velocity = new PixelVelocity(Pixels.Zero, Pixels.FromWhole(3));
                play.Session.Camera.MoveTo(896, 384);
            }, (play, frame) => recorded.Held(frame));
        },
            ("enemyX", _ => Place(Platform().Position.X)),
            ("enemyY", _ => Place(Platform().Position.Y)));
    }

    private static void RunSparkWindow(string zip, string entry, int cases)
    {
        RunPositionMatrix(zip, entry, cases, ["medium", "left", "offset"], (key, recorded) =>
        {
            int medium = key[0];
            GlitchRoom room = GlitchRoom.Open($"spark_window_{medium > 0}", 16, 32, (column, row) => row == 16) with
            {
                Liquid = medium > 0 ? ("liquids/water.json", 8) : null,
            };
            return (room, PixelPosition.FromWhole(128, 235), key[1] == 1, (play, samus) =>
            {
                samus.Inventory.Grant(Equipment.SpeedBooster);
                if (medium == 2)
                    samus.Inventory.Grant(Equipment.GravitySuit);
            }, (play, frame) =>
            {
                if (frame == 20)
                    play.Samus.StoreShine();
                return recorded.Held(frame);
            });
        });
    }

    /// <summary>
    /// From standing, a run of four lengths, a jump with up, the ball taken in the air at sixteen timings, and the jump
    /// held or let go: her place matches the original CPU's every update of 180, through the ball's bounces: Classic's
    /// complete run, jump and morph (#449, its native capture <c>run-jump-morph-449.zip</c>, 256 cases). The check
    /// plays the input the probe recorded. The room is the probe's, 144 blocks by 80 with a floor along row 16 and
    /// walls at its ends.
    /// </summary>
    [Check(SplitsCases = true)]
    public void RunJumpMorphsMatchTheCartridge()
    {
        GlitchRoom room = GlitchRoom.Open("run_jump_morph", 144, 80, (column, row) => row == 16 || (row < 16 && column is 0 or 143));
        RunPositionMatrix("run-jump-morph-449.zip", "run-jump-morph-449-v2.csv", 256, (key, recorded) =>
            (room, PixelPosition.FromWhole(1024, 235), key[0] == 1, samus => samus.Inventory.Grant(Equipment.MorphBall),
                frame => recorded.Held(frame)));
    }

    /// <summary>
    /// A boosted run into a speedball, at the speedball capture's timings: her place matches the original CPU's every
    /// update: Classic's speedball to a temporary Blue Suit (#470, its native capture <c>temporary-blue-470.zip</c>,
    /// 128 cases). The check plays the input the probe recorded. The room is the probe's speedball room, 144 blocks by
    /// 80 with a floor along row 32 and walls at its ends.
    /// </summary>
    [Check(SplitsCases = true)]
    public void TemporaryBlueSuitsMatchTheCartridge()
    {
        GlitchRoom room = GlitchRoom.Open("temporary_blue", 144, 80, (column, row) => row == 32 || (row < 32 && column is 0 or 143));
        RunPositionMatrix("temporary-blue-470.zip", "temporary-blue-470-v2.csv", 128, (key, recorded) =>
            (room, PixelPosition.FromWhole(key[0] == 1 ? 2176 : 128, 491), key[0] == 1, samus =>
            {
                samus.Inventory.Grant(Equipment.MorphBall);
                samus.Inventory.Grant(Equipment.SpeedBooster);
            }, frame => recorded.Held(frame)));
    }

    /// <summary>
    /// A run with the dash held for 60, 100, 140 or 180 updates, then a crouch with no angle held, either angle, or
    /// both, held on to the end: her place matches the original CPU's every update of 400, and whether her body is the
    /// speed boost's attack. An angle held keeps the boost past the crouch's charge, a temporary Blue Suit: Classic's
    /// controller-earned temporary Blue Suit (#429, its capture <c>temporary-blue-suit-429.zip</c>, entry
    /// <c>native.csv</c>, 32 cases). The room is the probe's, 144 blocks by 80 with a floor along row 32; she starts
    /// at 200 facing right or 2100 facing left. The check plays the input the probe recorded.
    /// </summary>
    [Check(SplitsCases = true)]
    public void TemporaryBlueSuitsFromACrouchMatchTheCartridge()
    {
        GlitchRoom room = GlitchRoom.Open("temporary_blue_crouch", 144, 80, (_, row) => row == 32);
        RunPositionMatrix("temporary-blue-suit-429.zip", "native.csv", 32, ["left", "stop", "aim"], (key, recorded) =>
            (room, PixelPosition.FromWhole(key[0] == 1 ? 2100 : 200, 491), key[0] == 1, (play, samus) =>
            {
                samus.Inventory.Grant(Equipment.MorphBall);
                samus.Inventory.Grant(Equipment.SpeedBooster);
            }, (play, frame) => recorded.Held(frame)),
            ("contact", BoostContact));
    }

    /// <summary>
    /// The temporary Blue Suit earned as <see cref="TemporaryBlueSuitsFromACrouchMatchTheCartridge"/> earns it after a
    /// run of 140, then a jump and the input after it: continuing, letting go, turning, or the jump alone; or a morph
    /// in the air and a stand at one of 36 timings onto a crouched landing, and a second jump: her place matches the
    /// original CPU's every update of 620, and whether her body is the speed boost's attack. Classic's temporary Blue
    /// Suit carried through a soft unmorph (#429, entry <c>carry.csv</c>, 80 cases).
    /// </summary>
    [Check(SplitsCases = true)]
    public void TemporaryBlueSuitsCarriedMatchTheCartridge() => RunTemporaryBlueSuit("carry.csv", 80, springBall: _ => false);

    /// <summary>
    /// The temporary Blue Suit earned and taken into the ball in the air, then the ball's bounces with the jump and
    /// the way held, the way alone, the jump let go of or taken up later, with and without the Spring Ball: her place
    /// matches the original CPU's every update of 800, and whether her body is the speed boost's attack. Classic's
    /// temporary Blue Suit through ball bounces (#429, entry <c>bounce.csv</c>, 16 cases).
    /// </summary>
    [Check(SplitsCases = true)]
    public void TemporaryBlueSuitsBouncedMatchTheCartridge() => RunTemporaryBlueSuit("bounce.csv", 16, springBall: mode => mode >= 4);

    /// <summary>
    /// The temporary Blue Suit earned and held crouched, then from update 400 the angle alone, with the way, with the
    /// way and the dash, or the dash alone, and the Speed Booster switched off at 400 (on again at 410 in one): her
    /// place matches the original CPU's every update of 460, and whether her body is the speed boost's attack. Only a
    /// run ends the boost; standing still with the booster off keeps it. Classic's temporary Blue Suit cancellation
    /// (#429, entry <c>cancel.csv</c>, 16 cases).
    /// </summary>
    [Check(SplitsCases = true)]
    public void TemporaryBlueSuitsCancelledMatchTheCartridge() =>
        RunTemporaryBlueSuit("cancel.csv", 16, springBall: _ => false, (samus, mode, frame) =>
        {
            if (mode is 3 or 4 or 5 or 6 && frame == 400)
                samus.Inventory.Switch(Equipment.SpeedBooster, on: false);
            if (mode == 6 && frame == 410)
                samus.Inventory.Switch(Equipment.SpeedBooster, on: true);
        });

    /// <summary>
    /// The temporary Blue Suit earned, then five whole cycles of a jump, a morph in the air, a stand onto a crouched
    /// landing and the next jump, the stand at eight timings, nothing set between them: her place matches the original
    /// CPU's every update of 1,000, and whether her body is the speed boost's attack. Classic's temporary Blue Suit
    /// chained (#429, entry <c>chain.csv</c>, 16 cases).
    /// </summary>
    [Check(SplitsCases = true)]
    public void TemporaryBlueSuitsChainedMatchTheCartridge() => RunTemporaryBlueSuit("chain.csv", 16, springBall: _ => false);

    /// <summary>
    /// The temporary Blue Suit earned and held crouched, then a pause on update 400 and, on the equipment page, nothing
    /// switched, the Speed Booster switched off, or off and on again, and play taken up with the angle, a jump forward,
    /// or a dashing run: her place matches the original CPU's on every update of play, whether her body is the speed
    /// boost's attack, and what she has switched on. The booster switched off ends the boost as play is taken up.
    /// Classic's temporary Blue Suit through the equipment page (#429, entry <c>menu.csv</c>, 12 cases). The check
    /// drives the game's pause screen as <see cref="GravityJumpsMatchTheCartridge"/> does: angle up to the equipment
    /// page, down from the Morph Ball to the Speed Booster and confirm, and pause held to leave.
    /// </summary>
    [Check]
    public void TemporaryBlueSuitsThroughTheEquipmentPageMatchTheCartridge()
    {
        string[] lines = Lines("temporary-blue-suit-429.zip", "menu.csv");
        string[] header = lines[0].Split(',');
        GlitchRoom room = GlitchRoom.Open("temporary_blue_crouch", 144, 80, (_, row) => row == 32);
        var cases = lines.Skip(1).Select(line => line.Split(',')).GroupBy(cells => (Left: cells[0] == "1", Mode: int.Parse(cells[2]))).ToList();
        Expect.Equal(12, cases.Count);
        using var assets = new GlitchAssets();
        foreach (var group in cases)
        {
            (bool left, int mode) = group.Key;
            using var play = new GlitchPlay(room, PixelPosition.FromWhole(left ? 2100 : 200, 491), left ? Facing.Left : Facing.Right, assets: assets);
            play.Samus.Inventory.Grant(Equipment.MorphBall);
            play.Samus.Inventory.Grant(Equipment.SpeedBooster);
            bool switchesOff = mode is 1 or 2 or 3 or 5;
            int inUse = 0;
            GameAction[] InThePause(PauseScreen screen)
            {
                if (screen.Doing != PauseScreen.Phase.InUse)
                    return [];
                inUse++;
                return inUse switch
                {
                    <= 40 => [Actions.AngleUp],
                    200 when switchesOff => [GameAction.MenuDown],
                    210 when switchesOff => [GameAction.Jump, GameAction.Confirm],
                    220 when mode == 2 => [GameAction.Jump, GameAction.Confirm],
                    > 240 => [GameAction.Pause],
                    _ => [],
                };
            }

            PlayAcrossThePause(play, new CaptureCase(header, [.. group]), $"case {(left ? 1 : 0)},{mode}", InThePause,
                ("contact", BoostContact), ("items", EquippedWord));
        }
    }

    /// <summary>
    /// The temporary Blue Suit earned after a run of 140 and held crouched, then from update 400 a jump forward held,
    /// with nothing in her way, a wall 40 pixels ahead, a ceiling 64 above her middle, or both: her place matches the
    /// original CPU's every update of 500, and whether her body is the speed boost's attack. A ceiling keeps the boost;
    /// a wall, or the landing after, ends it. Classic's temporary Blue Suit against walls and ceilings (#429, entry
    /// <c>obstacle.csv</c>, 8 cases). The probe built the wall, from the room's top to its bottom, and the ceiling, from
    /// its left to its right, as update 400 began, on the blocks those distances from her reached; the check patches
    /// the same blocks in then.
    /// </summary>
    [Check(SplitsCases = true)]
    public void TemporaryBlueSuitsAgainstWallsAndCeilingsMatchTheCartridge()
    {
        const string Wall = "wall", Ceiling = "ceiling";
        RunPositionMatrix("temporary-blue-suit-429.zip", "obstacle.csv", 8, ["left", "stop", "aim"], (key, recorded) =>
        {
            (bool left, int mode) = (key[0] == 1, key[2]);

            // Where she is as update 400 begins: where update 399 left her.
            string[] before = recorded.Rows.Single(row => row[Array.IndexOf(recorded.Header, "frame")] == "399");
            int x = Convert.ToInt32(before[Array.IndexOf(recorded.Header, "x")][..4], 16);
            int y = Convert.ToInt32(before[Array.IndexOf(recorded.Header, "y")][..4], 16);
            (int column, int row) = ((x + (left ? -40 : 40)) >> 4, (y - 64) >> 4);
            GlitchRoom room = GlitchRoom.Open($"blue_obstacle_{column}_{row}", 144, 80, (_, at) => at == 32) with
            {
                Patches = new Dictionary<string, (int Column, int Row, IReadOnlyList<string> Rows)>
                {
                    [Wall] = (column, 0, [.. Enumerable.Repeat("#", 80)]),
                    [Ceiling] = (0, row, [new string('#', 144)]),
                },
            };
            return (room, PixelPosition.FromWhole(left ? 2100 : 200, 491), left, (play, samus) =>
            {
                samus.Inventory.Grant(Equipment.MorphBall);
                samus.Inventory.Grant(Equipment.SpeedBooster);
            }, (play, frame) =>
            {
                if (frame == 400 && (mode & 1) != 0)
                    play.Room.Terrain.ApplyPatch(Wall);
                if (frame == 400 && (mode & 2) != 0)
                    play.Room.Terrain.ApplyPatch(Ceiling);
                return recorded.Held(frame);
            });
        }, ("contact", BoostContact));
    }

    /// <summary>
    /// The boost earned by a run of 60 or 140 and held crouched with an angle, the X-ray Scope chosen, and the scope
    /// taken up on update 200: her place matches the original CPU's every update, and as the scope opens she keeps
    /// the boost the run earned, half or full, while a shine stored from the full one is gone. Classic's temporary Blue
    /// Suit into the X-ray Scope (#429, entry <c>xray.csv</c>, 4 cases). The probe had the scope chosen from the start
    /// and ran its taking up on update 200; the game's scope is chosen with item select, here on update 190, after the
    /// run, and taken up by the dash pressed on update 200.
    /// </summary>
    [Check]
    public void TemporaryBlueSuitsIntoTheXrayScopeMatchTheCartridge()
    {
        string[] lines = Lines("temporary-blue-suit-429.zip", "xray.csv");
        string[] header = lines[0].Split(',');
        int Column(string name) => Array.IndexOf(header, name) is var at and >= 0 ? at
            : throw new CheckFailedException($"The capture has no column \"{name}\".");
        (int frameColumn, int xColumn, int yColumn, int boostColumn, int shineColumn) =
            (Column("frame"), Column("x"), Column("y"), Column("boost"), Column("shine"));
        GlitchRoom room = GlitchRoom.Open("temporary_blue_crouch", 144, 80, (_, row) => row == 32);
        var cases = lines.Skip(1).Select(line => line.Split(',')).GroupBy(cells => (Left: cells[0] == "1", Stop: int.Parse(cells[1]))).ToList();
        Expect.Equal(4, cases.Count);
        using var assets = new GlitchAssets();
        foreach (var group in cases)
        {
            (bool left, int stop) = group.Key;
            var recorded = new CaptureCase(header, [.. group]);
            using var play = new GlitchPlay(room, PixelPosition.FromWhole(left ? 2100 : 200, 491), left ? Facing.Left : Facing.Right, assets: assets);
            Samus samus = play.Samus;
            samus.Inventory.Grant(Equipment.MorphBall);
            samus.Inventory.Grant(Equipment.SpeedBooster);
            samus.Inventory.Grant(Equipment.XrayScope);
            string[] last = [];
            foreach (string[] fields in recorded.Rows)
            {
                int frame = int.Parse(fields[frameColumn]);
                GameAction[] held = recorded.Held(frame);
                if (frame == 190)
                    held = [.. held, Actions.ItemSelect];
                if (frame == 200)
                    held = [.. held.Where(action => action != Actions.Run), Actions.Run];
                bool shineBefore = samus.HasStoredShine;
                play.Step(held);
                string place = $"{Hex(samus.Position.X.Whole)}{Hex(samus.Position.X.Fraction)},{Hex(samus.Position.Y.Whole)}{Hex(samus.Position.Y.Fraction)}";
                Expect.Equal($"{fields[xColumn]},{fields[yColumn]}", place, $"case {(left ? 1 : 0)},{stop} frame {frame}: her place, in {samus.State.GetType().Name}");
                if (frame == 199)
                {
                    Expect.Equal(fields[shineColumn] != "0000", samus.HasStoredShine, $"case {(left ? 1 : 0)},{stop}: a shine stored before the scope");
                    Expect.Equal(Convert.ToInt32(fields[boostColumn], 16) >> 8, samus.BoostStage, $"case {(left ? 1 : 0)},{stop}: the boost kept before the scope");
                }
                last = fields;
            }

            Expect.True(samus.State is XrayState, $"case {(left ? 1 : 0)},{stop}: the scope is open, in {samus.State.GetType().Name}");
            Expect.Equal(Convert.ToInt32(last[boostColumn], 16) >> 8, samus.BoostStage, $"case {(left ? 1 : 0)},{stop}: the boost kept into the scope");
            Expect.Equal(last[shineColumn] != "0000", samus.HasStoredShine, $"case {(left ? 1 : 0)},{stop}: a shine stored into the scope");
        }
    }

    /// <summary>
    /// Draygon's death in the middle of a shinespark leaves her the Blue Suit: his death stands her up wherever she is and
    /// whatever she does, a spark among it, and the boost the spark ran on is still hers. A run with the Speed Booster
    /// to update 140 in the runway, a charge stored crouching with the angle up (held to the jump or let go, which
    /// keeps or clears her running momentum), a jump on 150 and a spark straight up with the jump and Up held to 185;
    /// Draygon dies on update 175 or, in the odd modes, 180; she lands, walks the way she ran from 340 to 349, and then
    /// rests (modes 0 to 3), runs again with Run held from 360 (4 to 7), or stores another charge on 360 and sparks up
    /// on 370 (8 to 11). Her place matches the original CPU's every update of 400, and her body's contact power:
    /// Classic's Draygon-generated Blue Suit (#426, its native capture <c>draygon-blue-suit-426.zip</c>, entry
    /// <c>death.csv</c>, 24 cases). The probe ran Draygon's fatal callback (<c>$A5:960D</c>) after her update on that
    /// one; here a Draygon at the far end of the runway, still in his opening wait, takes a lethal hit on his belly
    /// then. The room is the probes' of #429.
    /// </summary>
    [Check(SplitsCases = true)]
    public void DraygonsDeathInASparkLeavesABlueSuitAsOnTheCartridge() =>
        RunDraygonDeathBlueSuit("death.csv", 24, mode => (mode & 1) == 0 ? 175 : 180);

    /// <summary>
    /// As <see cref="DraygonsDeathInASparkLeavesABlueSuitAsOnTheCartridge"/>, the spark activated in mid-air by the
    /// probe's input for each mode, and Draygon dying after her update on 180: her place matches the original CPU's
    /// every update of 400, and her body's contact power: Classic's mid-air activation (#426, entry
    /// <c>midair.csv</c>, 16 cases). The capture's echo columns are her echoes' drawing, which no check compares.
    /// </summary>
    [Check(SplitsCases = true)]
    public void DraygonsDeathInAMidairSparkLeavesABlueSuitAsOnTheCartridge() =>
        RunDraygonDeathBlueSuit("midair.csv", 16, _ => 180);

    /// <summary>
    /// Plays one of Classic's Draygon Blue Suit captures (#426, <c>draygon-blue-suit-426.zip</c>) whose Draygon dies
    /// after her update on the one <paramref name="diesAfter"/> gives for the case's mode: in the probes' room of #429,
    /// from 200 facing right or 2100 facing left with the Morph Ball and the Speed Booster, the probe's input played.
    /// A Draygon at the far end of the runway, still in his opening wait, takes a lethal hit on his belly then, where
    /// the probe ran his fatal callback (<c>$A5:960D</c>). Her place and her body's contact power are compared on
    /// every update.
    /// </summary>
    private static void RunDraygonDeathBlueSuit(string entry, int cases, Func<int, int> diesAfter)
    {
        Game.Enemies.Draygon? draygon = null;
        GlitchRoom Room(bool left) => GlitchRoom.Open($"draygon_blue_suit_{left}", 144, 80, (_, row) => row == 32) with
        {
            Furnishing = () =>
            {
                var made = ResourceLoader.Load<PackedScene>("res://game/bosses/draygon/draygon.tscn").Instantiate<Game.Enemies.Draygon>();
                made.Position = PixelPosition.FromWhole(left ? 100 : 2200, 300);
                draygon = made;
                return [made];
            },
        };
        GlitchRoom[] rooms = [Room(false), Room(true)];
        RunPositionMatrix("draygon-blue-suit-426.zip", entry, cases, ["left", "stop", "aim"], (key, recorded) =>
            (rooms[key[0]], PixelPosition.FromWhole(key[0] == 1 ? 2100 : 200, 491), key[0] == 1, (play, samus) =>
            {
                samus.Inventory.Grant(Equipment.MorphBall);
                samus.Inventory.Grant(Equipment.SpeedBooster);
            }, (play, frame) =>
            {
                // His death comes after her update on the one given, before her next.
                if (frame == diesAfter(key[2]) + 1)
                {
                    Game.Enemies.Draygon dying = draygon ?? throw new CheckFailedException("Draygon was not made.");
                    Engine.World.HitResult result = dying.TakeHit(new Hit(100_000, HitSide.Player, new HitKind(HitKinds.SuperMissile)), dying.GetNode<Engine.Collision.Collider>("Belly"));
                    Expect.True(dying.IsDead || dying.Health.IsEmpty, $"Draygon dies of the hit ({result})");
                }

                return recorded.Held(frame);
            }),
            ("contact", BoostContact));
    }

    /// <summary>
    /// Draygon's grab of a Samus winding a spark up: the same run and charge as
    /// <see cref="DraygonsDeathInASparkLeavesABlueSuitAsOnTheCartridge"/>, her running momentum kept (modes 0 to 3) or
    /// cleared (4 to 7), and Draygon's claws taking her on update 150 to 153 (the mode's last two bits): before the
    /// windup, in it, or as it launches. He holds her at 440 down, and Left and Right in turn struggle her free on 218
    /// or 219; she falls, lands, walks and runs again. Only a grab of the windup or the launch with her momentum cleared
    /// leaves her the boost. Her place matches the original CPU's every update of 400, and her body's contact power:
    /// Classic's Draygon grab Blue Suit (#426, <c>draygon-blue-suit-426.zip</c>, entry <c>grab.csv</c>, 16 cases). The
    /// probe ran Draygon's chase admission after her update on that one and held his body at 400 down; here a grip of
    /// 60 struggles seizes her then, and she is held where his claws held her.
    /// </summary>
    [Check(SplitsCases = true)]
    public void DraygonsGrabOfASparkLeavesABlueSuitAsOnTheCartridge()
    {
        GlitchRoom room = GlitchRoom.Open("draygon_grab_blue_suit", 144, 80, (_, row) => row == 32);
        RunPositionMatrix("draygon-blue-suit-426.zip", "grab.csv", 16, ["left", "stop", "aim"], (key, recorded) =>
            (room, PixelPosition.FromWhole(key[0] == 1 ? 2100 : 200, 491), key[0] == 1, (play, samus) =>
            {
                samus.Inventory.Grant(Equipment.MorphBall);
                samus.Inventory.Grant(Equipment.SpeedBooster);
            }, (play, frame) =>
            {
                Samus samus = play.Samus;
                // The claws take her after her update on 150 to 153, and hold her 440 down from then until she is free.
                if (frame == 151 + (key[2] & 3))
                    samus.Seize(new Grip(60));
                if (samus.Grip is { IsBroken: false })
                    samus.Position = samus.Position with { Y = samus.Position.Y.WithWhole(440) };
                return recorded.Held(frame);
            }),
            ("contact", BoostContact));
    }

    /// <summary>
    /// A crystal flash taken in the windup of a spark: the run to update 140 with the Speed Booster, a charge stored
    /// and her running momentum let go, the windup begun, and a Power Bomb's blast ending as update 152 opens where
    /// the probe put it: exactly where she is (mode 0), a pixel right, left, down or up of her (1 to 4); or where she is
    /// with 51 energy (5), nine missiles (6), or the jump held as well (7). Only mode 0 starts the flash, which leaves
    /// her the boost; the rest spark on. Her place, her body's contact power, her energy and her ammunition match the
    /// original CPU's every update of 500: Classic's Crystal Spark (#427, its native capture
    /// <c>crystal-spark-427.zip</c>, entry <c>native.csv</c>, 16 cases). The probe built the bomb at the end of its
    /// blast; here one is laid by hand early enough that its blast ends then, before her first update, with what of
    /// its life is longer than that played out with her standing still. The room is the probes' of #429.
    /// </summary>
    [Check(SplitsCases = true)]
    public void CrystalSparksMatchTheCartridge() => RunCrystalSparks("native.csv", 16);

    /// <summary>
    /// As <see cref="CrystalSparksMatchTheCartridge"/>, the charge stored and the windup begun from each of the
    /// probe's three heights (the mode's bits above its last three, which say the bomb's case as before): Classic's
    /// Crystal Spark heights (#427, entry <c>heights.csv</c>, 48 cases).
    /// </summary>
    [Check(SplitsCases = true)]
    public void CrystalSparksFromEachHeightMatchTheCartridge() => RunCrystalSparks("heights.csv", 48);

    /// <summary>Plays one of Classic's Crystal Spark captures (#427, <c>crystal-spark-427.zip</c>) as <see cref="CrystalSparksMatchTheCartridge"/> says.</summary>
    private static void RunCrystalSparks(string entry, int cases)
    {
        GlitchRoom room = GlitchRoom.Open("crystal_spark", 144, 80, (_, row) => row == 32);
        int lifetime = PowerBombLifetime(room);
        Expect.True(lifetime >= 152, $"a Power Bomb's blast lasts at least the probe's updates before the flash ({lifetime})");
        RunPositionMatrix("crystal-spark-427.zip", entry, cases, ["left", "stop", "aim"], (key, recorded) =>
        {
            int mode = key[2] & 7;
            // The bomb lies where she was as update 152 began, or a pixel off it.
            string[] before = recorded.Rows.Single(row => row[Array.IndexOf(recorded.Header, "frame")] == "151");
            int x = Convert.ToInt32(before[Array.IndexOf(recorded.Header, "x")][..4], 16) + mode switch { 1 => 1, 2 => -1, _ => 0 };
            int y = Convert.ToInt32(before[Array.IndexOf(recorded.Header, "y")][..4], 16) + mode switch { 3 => 1, 4 => -1, _ => 0 };
            return (room, PixelPosition.FromWhole(key[0] == 1 ? 2100 : 200, 491), key[0] == 1, (play, samus) =>
            {
                samus.Inventory.Grant(Equipment.MorphBall);
                samus.Inventory.Grant(Equipment.SpeedBooster);
                samus.Inventory.SetCapacity(Amounts.Energy, 99);
                samus.Inventory.Restore(Amounts.Energy, mode == 5 ? 51 : 49);
                foreach (string amount in new[] { Amounts.Missiles, Amounts.SuperMissiles, Amounts.PowerBombs })
                {
                    samus.Inventory.SetCapacity(amount, 10);
                    samus.Inventory.Restore(amount, amount == Amounts.Missiles && mode == 6 ? 9 : 10);
                }

                // A bomb's blast ends further on from its laying than update 152 is from the probe's first: it is laid
                // that much before 152, the updates before the first played with her standing still.
                LayPowerBomb(samus, PixelPosition.FromWhole(x, y));
                for (int update = 0; update < lifetime - 152; update++)
                    play.Step();
            }, (play, frame) => recorded.Held(frame));
        },
            ("contact", BoostContact),
            ("health", samus => Hex(samus.Inventory.Amount(Amounts.Energy))),
            ("missiles", samus => Hex(samus.Inventory.Amount(Amounts.Missiles) & 0xFFFF)),
            ("supers", samus => Hex(samus.Inventory.Amount(Amounts.SuperMissiles) & 0xFFFF)),
            ("powerbombs", samus => Hex(samus.Inventory.Amount(Amounts.PowerBombs) & 0xFFFF)));
    }

    /// <summary>
    /// A horizontal shinespark in flight, facing right at (256, 400) with 99 of 99 energy and the Speed Booster, taken
    /// out of its movement by what takes it in play, the Blue Suit glitch's ways in
    /// (https://wiki.supermetroid.run/Blue_Suit_Glitch): let fall drained, as the baby Metroid's drain lets her fall
    /// (<c>drained-f7</c>); shoved aside by Ceres Ridley's getaway (<c>ceres-ridley</c>); an elevator she stands at
    /// started by a fresh Down (<c>elevator-command</c>, at (136, 235) over one at (136, 256)); and, as a control, her
    /// reserve tanks refilling her, her energy gone while it flies, after which the spark flies on
    /// (<c>reserve-unlock-control</c>); and the X-ray scope's beam holding time still about her own control (X-Mode),
    /// run let go, closed, and finishing as the spark flies, which stands her up (<c>xray-teardown</c>). What she is
    /// in, and whether she keeps the spark's boost and its speed across, match the original CPU's: Classic's
    /// forced-state Blue Suit (#428, <c>forced-blue-428.zip</c>, entry <c>forced-blue.csv</c>, 5 of its 6 cases; the
    /// sixth, Reserve Mode's forced stand, is <see cref="ReserveModeStandsASparkUpAsOnTheCartridge"/>). As the probe
    /// put the spark under way once the beam had closed, the check's is launched afresh then, along the floor.
    /// </summary>
    [Check]
    public void SparksTakenOutOfTheirMovementMatchTheCartridge()
    {
        string[] lines = Lines("forced-blue-428.zip", "forced-blue.csv");
        string[] header = lines[0].Split(',');
        int Column(string name) => Array.IndexOf(header, name) is var at and >= 0 ? at
            : throw new CheckFailedException($"The capture has no column \"{name}\".");
        (int owner, int boost, int extra, int extraPart) = (Column("owner"), Column("boost"), Column("extra_speed"), Column("extra_subspeed"));
        // What carried her across as she was taken out: read at once, or, for a refill whose last update plays the spark
        // on, as it stood under the refill, where the probe read it as the refill let go.
        Pixels? across = null;
        var expected = new Dictionary<string, (Type State, Action<GlitchPlay, Samus> TakeOut)>
        {
            ["drained-f7"] = (typeof(DrainedState), (play, samus) =>
            {
                samus.TakeFormOutright(Player.Standing, feetKept: true);
                samus.ChangeState(DrainedState.LetFall(samus.Facing, canStand: false));
            }),
            ["ceres-ridley"] = (typeof(ShovedState), (play, samus) => samus.ChangeState(new ShovedState())),
            ["elevator-command"] = (typeof(RidingElevatorState), (play, samus) =>
            {
                ElevatorJourney.Of(play.Session).NoteStand();
                play.Step([GameAction.Down]);
            }),
            ["xray-teardown"] = (typeof(StandingState), (play, samus) =>
            {
                samus.Inventory.Grant(Equipment.XrayScope);
                samus.Xray!.Open(samus, holdsTime: true);
                for (int update = 0; !samus.Xray.HasClosed; update++)
                {
                    if (update == 200)
                        throw new CheckFailedException("The beam did not close.");
                    play.Step();
                }

                // The probe read her as the teardown left her, before she moved; the check's spark flies along the
                // floor, so that standing she stays so through the update.
                samus.Position = PixelPosition.FromWhole(256, play.RestingY(256, 32));
                samus.ChangeState(ShinesparkState.Launched(1, 0));
                across = samus.DashSpeed;
                play.Step();
            }),
            ["reserve-unlock-control"] = (typeof(ShinesparkState), (play, samus) =>
            {
                samus.Inventory.Grant(Equipment.ReserveTank);
                samus.Inventory.SetCapacity(Amounts.ReserveEnergy, 100);
                samus.Inventory.Restore(Amounts.ReserveEnergy, 60);
                // Her energy gone with the spark under way, as nothing in play can take it there, the refill holds her as
                // it does whenever her energy is found gone (Samus.SurvivesEmptyEnergy).
                samus.Inventory.Restore(Amounts.Energy, 0);
                samus.CoverWith(new RefillingFromReservesState());
                for (int update = 0; samus.State is RefillingFromReservesState; update++)
                {
                    if (update == 200)
                        throw new CheckFailedException("The refill did not end.");
                    across = samus.DashSpeed;
                    play.Step();
                }
            }),
        };
        using var assets = new GlitchAssets();
        var failures = new List<string>();
        int cases = 0;
        foreach (string[] fields in lines.Skip(1).Select(line => line.Split(',')))
        {
            if (!expected.TryGetValue(fields[owner], out var way))
                continue;
            cases++;
            bool elevator = fields[owner] == "elevator-command";
            GlitchRoom room = GlitchRoom.Open($"forced_blue_{fields[owner].Replace('-', '_')}", 128, 40, (_, row) => row == 32 || (elevator && row == 16)) with
            {
                Furnishing = elevator ? () =>
                {
                    var lift = ResourceLoader.Load<PackedScene>("res://game/objects/elevator/elevator.tscn").Instantiate<Game.Elevator>();
                    lift.Position = PixelPosition.FromWhole(136, 256);
                    lift.GoesDown = true;
                    lift.TurnsWithEnemies = true;
                    lift.RestsOn = new Rect2I(128, 256, 16, 16);
                    // Its shaft's door, at the room's foot: an elevator whose shaft has none takes no ride (#4941).
                    var shaft = new Game.Door { Name = "Shaft", Travel = Game.Door.Way.Down, Size = new Vector2I(32, 16), Position = new Vector2(120, 624) };
                    return [lift, shaft];
                } : () => [],
            };
            using var play = new GlitchPlay(room, PixelPosition.FromWhole(elevator ? 136 : 256, elevator ? 235 : 400), Facing.Right, assets: assets);
            Samus samus = play.Samus;
            samus.Inventory.Grant(Equipment.SpeedBooster);
            samus.Inventory.SetCapacity(Amounts.Energy, 99);
            samus.Inventory.Fill(Amounts.Energy);
            samus.ChangeState(ShinesparkState.Launched(1, 0));
            across = null;
            way.TakeOut(play, samus);
            Pixels dash = across ?? samus.DashSpeed;
            string actual = string.Join(",", samus.State.GetType().Name, samus.IsBoosting ? "0400" : "0000", Hex(dash.Whole), Hex(dash.Fraction));
            string recorded = string.Join(",", way.State.Name, fields[boost], fields[extra], fields[extraPart]);
            if (actual != recorded)
                failures.Add($"{fields[owner]}: state,boost,speed expected {recorded}, got {actual}");
        }

        Expect.Equal(5, cases);
        Expect.Equal(0, failures.Count, string.Join("; ", failures));
    }

    /// <summary>
    /// Reserve Mode's way into the Blue Suit (https://wiki.supermetroid.run/Shinespark_Suit#Reserve_Mode): the X-ray
    /// scope's beam stranded open by a refill from her reserves (<see cref="StrandTheScopeByARefill"/>), a horizontal
    /// shinespark under way on the ground, and a second refill as her energy is gone: the stranded beam ends as the
    /// refill holds time still, and stands her up beneath it, so that she comes out of the refill standing, keeping the
    /// spark's boost and its speed across, as the original CPU's does: Classic's forced-state Blue Suit (#428,
    /// <c>forced-blue-428.zip</c>, entry <c>forced-blue.csv</c>, its case <c>reserve-mode-forced-stand</c>).
    /// </summary>
    [Check]
    public void ReserveModeStandsASparkUpAsOnTheCartridge()
    {
        string[] lines = Lines("forced-blue-428.zip", "forced-blue.csv");
        string[] header = lines[0].Split(',');
        string[] fields = lines.Skip(1).Select(line => line.Split(',')).Single(cells => cells[Array.IndexOf(header, "owner")] == "reserve-mode-forced-stand");
        using var play = new GlitchPlay(ReserveModeRoom, PixelPosition.FromWhole(128, 235), Facing.Right);
        Samus samus = play.Samus;
        samus.Inventory.Grant(Equipment.SpeedBooster);
        StrandTheScopeByARefill(play, samus);
        samus.ChangeState(ShinesparkState.Launched(1, 0));
        samus.Inventory.Restore(Amounts.ReserveEnergy, 5);
        samus.Inventory.Restore(Amounts.Energy, 0);
        samus.CoverWith(new RefillingFromReservesState());
        Pixels across = samus.DashSpeed;
        for (int update = 0; samus.State is RefillingFromReservesState; update++)
        {
            if (update == 200)
                throw new CheckFailedException("The second refill did not end.");
            across = samus.DashSpeed;
            play.Step();
        }

        Expect.False(samus.Xray is { IsOpen: true }, "the stranded beam ends as the refill holds time still");
        string actual = string.Join(",", samus.State.GetType().Name, samus.IsBoosting ? "0400" : "0000", Hex(across.Whole), Hex(across.Fraction));
        string expected = string.Join(",", nameof(StandingState), fields[Array.IndexOf(header, "boost")], fields[Array.IndexOf(header, "extra_speed")], fields[Array.IndexOf(header, "extra_subspeed")]);
        Expect.Equal(expected, actual);
    }

    /// <summary>
    /// Reserve Mode, the greyout (https://wiki.supermetroid.run/Shinespark_Suit#Reserve_Mode): with the X-ray scope
    /// looked through, her energy gone with five in her reserves, the refill takes its hold of time from the scope and
    /// lets her go at rest with time running, so that the beam, closed as Run is let go, is stranded open, the room
    /// suspended (row <c>0</c>); a scope closed in her own hands puts itself away (row <c>1</c>). Whether the beam is
    /// still there, at its end, matches the original CPU's: Classic's Reserve Mode (#433,
    /// <c>reserve-mode-433.zip</c>, entry <c>reserve-mode.csv</c>, both rows). From the greyout, as Classic's own
    /// verification went on, a crystal flash begins and a crouch with the boost stores a charge, the beam stranded still.
    /// </summary>
    [Check]
    public void ReserveModeMatchesTheCartridge()
    {
        string[] lines = Lines("reserve-mode-433.zip", "reserve-mode.csv");
        string[] header = lines[0].Split(',');
        int Column(string name) => Array.IndexOf(header, name) is var at and >= 0 ? at
            : throw new CheckFailedException($"The capture has no column \"{name}\".");
        (int frozen, int hdma, int phase) = (Column("frozen_before"), Column("hdma_mask"), Column("xray_phase"));
        var failures = new List<string>();
        foreach (string[] fields in lines.Skip(1).Select(line => line.Split(',')))
        {
            using var play = new GlitchPlay(ReserveModeRoom, PixelPosition.FromWhole(128, 235), Facing.Right);
            Samus samus = play.Samus;
            if (fields[frozen] == "0")
            {
                StrandTheScopeByARefill(play, samus);
            }
            else
            {
                samus.Inventory.Grant(Equipment.XrayScope);
                samus.Select(Equipment.XrayScope);
                TakeUpTheScope(play, samus);
                CloseTheScope(play, samus);
            }

            string actual = samus.Xray is { IsOpen: true, IsStranded: true } ? "04,0005" : samus.Xray is { IsOpen: false } ? "00,0000" : "open,unstranded";
            if (actual != $"{fields[hdma]},{fields[phase]}")
                failures.Add($"frozen {fields[frozen]}: beam,phase expected {fields[hdma]},{fields[phase]}, got {actual}");
        }

        Expect.Equal(0, failures.Count, string.Join("; ", failures));

        // A crystal flash from the greyout: a Power Bomb's blast ends where she crouches with the chord held.
        int lifetime = PowerBombLifetime(ReserveModeRoom);
        using (var play = new GlitchPlay(ReserveModeRoom, PixelPosition.FromWhole(128, 235), Facing.Right))
        {
            Samus samus = play.Samus;
            StrandTheScopeByARefill(play, samus);
            samus.Inventory.Grant(Equipment.MorphBall);
            foreach (string amount in new[] { Amounts.Missiles, Amounts.SuperMissiles, Amounts.PowerBombs })
            {
                samus.Inventory.SetCapacity(amount, 10);
                samus.Inventory.Fill(amount);
            }

            GameAction[] chord = [Actions.AngleUp, Actions.AngleDown, GameAction.Down, GameAction.Attack];
            for (int update = 0; samus.State is not CrouchingState; update++)
            {
                if (update == 30)
                    throw new CheckFailedException($"She did not crouch from the greyout; she is in {samus.State.GetType().Name}.");
                play.Step([GameAction.Down]);
            }

            LayPowerBomb(samus, samus.Position);
            for (int update = 0; update <= lifetime && samus.State is not CrystalFlashState; update++)
                play.Step(chord);
            Expect.True(samus.State is CrystalFlashState, $"a crystal flash begins from the greyout (she is in {samus.State.GetType().Name})");
            Expect.True(samus.Xray is { IsOpen: true, IsStranded: true }, "the greyout goes on through the crystal flash");
        }

        // A crouch with the boost from the greyout stores a charge.
        using (var play = new GlitchPlay(ReserveModeRoom, PixelPosition.FromWhole(128, 235), Facing.Right))
        {
            Samus samus = play.Samus;
            samus.Inventory.Grant(Equipment.SpeedBooster);
            StrandTheScopeByARefill(play, samus);
            samus.BoostFully();
            for (int update = 0; !samus.HasStoredShine; update++)
            {
                if (update == 30)
                    throw new CheckFailedException($"A crouch with the boost stored no charge from the greyout; she is in {samus.State.GetType().Name}.");
                play.Step([GameAction.Down]);
            }

            Expect.True(samus.Xray is { IsOpen: true, IsStranded: true }, "the greyout goes on through the stored charge");
        }
    }

    /// <summary>
    /// The three cinematic interruptions of a crystal flash the Shinespark Suit glitch names
    /// (https://wiki.supermetroid.run/Shinespark_Suit), standing with 49 of 99 energy and ten of each ammunition, the
    /// flash begun and played for 0, 5, 12, 240 or 250 of its updates, or none: Mother Brain's great beam pins her
    /// (<see cref="Samus.PinInBeam"/>), holding a flash off beneath it; the giant Metroid's drain lets her fall
    /// (<see cref="Samus.LetFallDrained"/>), a flash going on beneath the fall; Ceres Ridley's getaway shoves her aside,
    /// on its request and its first update, which ends a flash. What she is moved by (the flash, the shove, the drain or
    /// her own), her energy and her missiles match the original CPU's: Classic's cinematic crystal flash interruptions
    /// (#432, <c>cinematic-flash-432.zip</c>, entry <c>cinematic-flash.csv</c>, all 41 rows), the last a flash begun
    /// from the drained fall, which frees her. The probe's drain took a tick of energy as it let her fall, where the
    /// game lets her fall once its drain has left her almost none; her energy is not compared there. The probe ran the
    /// flash's movement without play's clock, whose beat of eight its drains keep, and its flash was over by its 250th
    /// movement, its completed flash's control: here that flash is played to its end.
    /// </summary>
    [Check]
    public void CinematicInterruptionsOfACrystalFlashMatchTheCartridge()
    {
        string[] lines = Lines("cinematic-flash-432.zip", "cinematic-flash.csv");
        string[] header = lines[0].Split(',');
        int Column(string name) => Array.IndexOf(header, name) is var at and >= 0 ? at
            : throw new CheckFailedException($"The capture has no column \"{name}\".");
        (int encounter, int flash, int calls, int after, int health, int missiles) =
            (Column("encounter"), Column("flash"), Column("movement_calls"), Column("handler_after"), Column("health"), Column("missiles"));
        int lifetime = PowerBombLifetime(ReserveModeRoom);
        var failures = new List<string>();
        int rows = 0;
        foreach (string[] fields in lines.Skip(1).Select(line => line.Split(',')))
        {
            rows++;
            using var play = new GlitchPlay(ReserveModeRoom, PixelPosition.FromWhole(128, 235), Facing.Right);
            Samus samus = play.Samus;
            samus.Inventory.Grant(Equipment.MorphBall);
            samus.Inventory.SetCapacity(Amounts.Energy, 99);
            samus.Inventory.Restore(Amounts.Energy, 49);
            foreach (string amount in new[] { Amounts.Missiles, Amounts.SuperMissiles, Amounts.PowerBombs })
            {
                samus.Inventory.SetCapacity(amount, 10);
                samus.Inventory.Fill(amount);
            }

            string met = fields[encounter];
            if (fields[flash] == "1" && met != "super-metroid-before-flash")
            {
                samus.ChangeState(new CrystalFlashState());
                for (int update = 0; update < int.Parse(fields[calls]); update++)
                    play.Step();

                // The completed flash's control: played out to its end.
                if (fields[calls] == "250")
                {
                    for (int update = 0; samus.State is CrystalFlashState; update++)
                    {
                        if (update == 100)
                            throw new CheckFailedException("The flash did not end within 350 updates.");
                        play.Step();
                    }
                }
            }

            switch (met)
            {
                case "mother-brain":
                    samus.PinInBeam(canStand: true);
                    break;
                case "super-metroid":
                    samus.LetFallDrained(canStand: false);
                    break;
                case "ceres-request":
                    samus.ChangeState(new ShovedState());
                    break;
                case "ceres-first-frame":
                    samus.ChangeState(new ShovedState());
                    play.Step();
                    break;
                case "super-metroid-before-flash":
                    // Let fall drained, and once on her knees a Power Bomb's blast ends where she lies, the chord held:
                    // the flash begins, and plays out.
                    samus.LetFallDrained(canStand: false);
                    for (int update = 0; update < 30; update++)
                        play.Step();
                    PixelPosition laidAt = samus.Position;
                    LayPowerBomb(samus, samus.Position);
                    GameAction[] chord = [Actions.AngleUp, Actions.AngleDown, GameAction.Down, GameAction.Attack];
                    for (int update = 0; update <= lifetime && samus.State is not CrystalFlashState; update++)
                        play.Step(chord);
                    Expect.True(samus.State is CrystalFlashState, $"a crystal flash begins from the drained fall (she is in {samus.State.GetType().Name} at {samus.Position}, the bomb laid at {laidAt}, moving {samus.Velocity})");
                    for (int update = 0; update < int.Parse(fields[calls]) && samus.State is CrystalFlashState; update++)
                        play.Step();
                    break;
                default:
                    throw new CheckFailedException($"The capture names an encounter \"{met}\" the check does not know.");
            }

            string kind = samus.State is ShovedState ? "shoved"
                : samus.State is CrystalFlashState || samus.Covered is CrystalFlashState ? "flash"
                : samus.State is DrainedState ? "drained" : "her own";
            string expectedKind = fields[after] switch
            {
                "E90E" => "shoved",
                "D678" or "D6CE" => "flash",
                "A337" => met is "mother-brain" or "super-metroid" ? "drained" : "her own",
                var other => throw new CheckFailedException($"The capture's movement {other} is none the check knows."),
            };
            bool energyCompared = met != "super-metroid";
            string actual = string.Join(",", kind, energyCompared ? Hex(samus.Inventory.Amount(Amounts.Energy)) : "-", Hex(samus.Inventory.Amount(Amounts.Missiles)));
            string expected = string.Join(",", expectedKind, energyCompared ? fields[health] : "-", fields[missiles]);
            if (actual != expected)
                failures.Add($"{met} flash {fields[flash]} after {fields[calls]}: moved by,energy,missiles expected {expected}, got {actual} in {samus.State.GetType().Name}");
        }

        Expect.Equal(41, rows);
        Expect.Equal(0, failures.Count, string.Join("; ", failures));
    }

    /// <summary>An empty room with a floor at block row 16, in which she stands at (128, 235).</summary>
    private static GlitchRoom ReserveModeRoom => GlitchRoom.Open("reserve_mode", 32, 20, (_, row) => row == 16);

    /// <summary>
    /// Takes up the X-ray scope with Run held, from her stand with the scope chosen, and has her energy found gone with
    /// five in her reserves while she looks through it: the refill lets her go at rest, time running, and the beam,
    /// closed as Run is let go on the refill's last update, is left stranded open: Reserve Mode.
    /// </summary>
    private static void StrandTheScopeByARefill(GlitchPlay play, Samus samus)
    {
        samus.Inventory.Grant(Equipment.XrayScope);
        samus.Inventory.Grant(Equipment.ReserveTank);
        samus.Inventory.SetCapacity(Amounts.Energy, 99);
        samus.Inventory.SetCapacity(Amounts.ReserveEnergy, 100);
        samus.Inventory.Restore(Amounts.ReserveEnergy, 5);
        samus.Select(Equipment.XrayScope);
        TakeUpTheScope(play, samus);
        samus.Inventory.Restore(Amounts.Energy, 0);
        play.Step([Actions.Run]);
        Expect.True(samus.State is RefillingFromReservesState, $"the refill holds her once her energy is found gone (she is in {samus.State.GetType().Name})");
        // Run is held through the refill and let go on its last update, as its hold of time ends: held then, it would
        // take the scope up again, which finishes a beam still open.
        for (int update = 0; samus.State is RefillingFromReservesState; update++)
        {
            if (update == 200)
                throw new CheckFailedException("The refill did not end.");
            play.Step(samus.Inventory.Amount(Amounts.ReserveEnergy) > 1 ? [Actions.Run] : []);
        }

        Expect.False(samus.State is XrayState, "the refill lets her go out of the scope");
        CloseTheScope(play, samus);
    }

    /// <summary>Holds Run until she looks through the X-ray scope.</summary>
    private static void TakeUpTheScope(GlitchPlay play, Samus samus)
    {
        for (int update = 0; samus.Xray is not { IsLooking: true }; update++)
        {
            if (update == 60)
                throw new CheckFailedException($"She did not look through the scope; she is in {samus.State.GetType().Name}.");
            play.Step([Actions.Run]);
        }
    }

    /// <summary>Lets Run go until the scope's beam has closed and taken its last step.</summary>
    private static void CloseTheScope(GlitchPlay play, Samus samus)
    {
        for (int update = 0; samus.Xray is { IsOpen: true, IsStranded: false }; update++)
        {
            if (update == 60)
                throw new CheckFailedException("The scope's beam did not close.");
            play.Step();
        }
    }

    /// <summary>
    /// A suit collected in a spark's windup: the run to update 140 with the Speed Booster, a charge stored, the jump on
    /// 150 that begins the windup, and the suit's light laid over the windup after update 151, the view's top at 355 so
    /// that it puts her at (120, 491). The windup is held off beneath the light, and goes on from where it was once she
    /// is let go. Facing either way, the Varia Suit or the Gravity Suit (the mode's bit 4), and after the windup's start
    /// no input (mode 0), Run and forward (1), Run and backward (2), or Run alone (3), with the X-ray Scope chosen: her
    /// place across and down, to the part of a pixel, and her body's contact power match the original CPU's every update
    /// of 330: Classic's suit collected in a windup (#427, its native capture <c>suit-spark-427.zip</c>, entry
    /// <c>native.csv</c>, 16 cases). The probe called the suit's routine at once; the game's collection, as play's,
    /// holds her two updates longer, so those are played before the probe's update 152, with its input.
    /// </summary>
    [Check(SplitsCases = true)]
    public void SuitsCollectedInASparksWindupMatchTheCartridge() => RunSuitsInAWindup("native.csv", 16, xray: true, ceiling: false, _ => null);

    /// <summary>
    /// As <see cref="SuitsCollectedInASparksWindupMatchTheCartridge"/>, its cases of Run with a way (modes 1 and 2) to
    /// update 430: the X-ray Scope the turn lets her look through ends as Run is let go on 330, and she keeps the
    /// windup's boost, so that Down on 390 stores a charge with no run, and a jump on 400 with Up after it sparks her:
    /// Classic's X-ray release after a suit in a windup (#427, entry <c>release.csv</c>, 8 cases).
    /// </summary>
    [Check(SplitsCases = true)]
    public void XraysAfterASuitInASparksWindupMatchTheCartridge() => RunSuitsInAWindup("release.csv", 8, xray: true, ceiling: false, _ => null);

    /// <summary>
    /// As <see cref="SuitsCollectedInASparksWindupMatchTheCartridge"/>, with no X-ray Scope and no input after the
    /// windup's start, to update 430, a ceiling at block row 16: a bomb of hers whose fuse asks for its throw on update
    /// 314, the first she is let go, where she is, to her right or left (the mode's last two bits 0 to 2), which throws
    /// her out of the windup, keeping its boost for a charge on 390 and a spark on 401; or thirteen pixels to her right
    /// (3), which misses her, and the windup launches her up to the ceiling. Classic's bomb after a suit in a windup
    /// (#427, entry <c>bomb.csv</c>, 16 cases). The probe's bomb was a stand-in sixteen pixels wide, twelve pixels to
    /// her side; a bomb's fuse is eight wide, and reaches her from eight, which throws her the same way.
    /// </summary>
    [Check(SplitsCases = true)]
    public void BombsAfterASuitInASparksWindupMatchTheCartridge() => RunSuitsInAWindup("bomb.csv", 16, xray: false, ceiling: true, mode =>
        (mode & 3) switch { 0 => 0, 1 => 8, 2 => -8, _ => 13 });

    /// <summary>
    /// Plays one of Classic's captures of a suit collected in a spark's windup (#427, <c>suit-spark-427.zip</c>) as
    /// <see cref="SuitsCollectedInASparksWindupMatchTheCartridge"/> says, with a bomb <paramref name="bombAcross"/> gives,
    /// from where she is, or none.
    /// </summary>
    private static void RunSuitsInAWindup(string entry, int expectedCases, bool xray, bool ceiling, Func<int, int?> bombAcross)
    {
        string[] lines = Lines("suit-spark-427.zip", entry);
        string[] header = lines[0].Split(',');
        int Column(string name) => Array.IndexOf(header, name) is var at and >= 0 ? at
            : throw new CheckFailedException($"The capture has no column \"{name}\".");
        (int left, int aim, int frame, int input, int x, int y, int contact) =
            (Column("left"), Column("aim"), Column("frame"), Column("input"), Column("x"), Column("y"), Column("contact"));
        var groups = lines.Skip(1).Select(line => line.Split(',')).GroupBy(fields => (Left: fields[left] == "1", Mode: int.Parse(fields[aim]))).ToList();
        Expect.Equal(expectedCases, groups.Count);
        GlitchRoom room = GlitchRoom.Open(ceiling ? "suit_spark_ceiling" : "suit_spark", 144, 80, (_, row) => row == 32 || (ceiling && row == 16));
        using var assets = new GlitchAssets();
        foreach ((var group, int caseIndex) in groups.Select((group, at) => (group, at)))
        {
            if (!Engine.Tests.CheckShard.Takes(caseIndex))
                continue;
            using var play = new GlitchPlay(room, PixelPosition.FromWhole(group.Key.Left ? 2100 : 200, 491), group.Key.Left ? Facing.Left : Facing.Right, assets: assets);
            Samus samus = play.Samus;
            samus.Inventory.Grant(Equipment.MorphBall);
            samus.Inventory.Grant(Equipment.SpeedBooster);
            if (xray)
                samus.Inventory.Grant(Equipment.XrayScope);

            samus.Inventory.SetCapacity(Amounts.Energy, 99);
            samus.Inventory.Fill(Amounts.Energy);
            WeaponStats bombs = samus.Weapons.Named(Arsenal.Bomb);
            int? across = bombAcross(group.Key.Mode);
            string label = $"{(group.Key.Left ? "left" : "right")} mode {group.Key.Mode}";
            string[]? last = null;
            foreach (string[] fields in group)
            {
                int update = int.Parse(fields[frame]);
                if (update == 152)
                {
                    for (int held = 0; held < 2; held++)
                        play.Step(ActionsHeld(fields[input]));
                }

                // Her bomb, laid where the suit holds her, or to her side, so that its fuse asks for its throw on update 314.
                ProjectileSettings fuse = bombs.ShotsFor(samus.Inventory, charged: false)[0].Projectile;
                if (across is int offset && update == 315 - (fuse.LastsUpdates - samus.Values.BombJumpFuseLeft))
                    samus.Weapons.Launch(samus, bombs, PixelPosition.FromWhole(120 + offset, 491), PixelVelocity.Zero, fuse);

                play.Step(ActionsHeld(fields[input]));
                if (update == 151)
                {
                    // The suit becomes hers as the update ends, its message passed, as the windup goes on: the view's top at 355.
                    play.Session.Camera.MoveTo(0, 355);
                    samus.Inventory.Grant(group.Key.Mode >= 4 ? Equipment.GravitySuit : Equipment.VariaSuit);
                    samus.OnItemCollected();
                    samus.OnItemPickupEnded();
                    // The probe chose the scope then.
                    if (xray)
                        samus.Select(Equipment.XrayScope);
                }

                string actual = string.Join(",", $"{Hex(samus.Position.X.Whole)}{Hex(samus.Position.X.Fraction)}", $"{Hex(samus.Position.Y.Whole)}{Hex(samus.Position.Y.Fraction)}", BoostContact(samus));
                string expected = string.Join(",", fields[x], fields[y], fields[contact]);
                if (actual != expected)
                {
                    throw new CheckFailedException($"{label} update {update}: x,y,contact expected {expected}, got {actual} in {samus.State.GetType().Name}" +
                        $"{(samus.Covered is { } covered ? $" over {covered.GetType().Name}" : "")}; the update before was {last?[x]},{last?[y]}.");
                }

                last = fields;
            }
        }
    }

    /// <summary>
    /// A crystal flash begun on the update an elevator starts: the flash's Power Bomb ends its blast as the update opens
    /// and the flash begins, and then the elevator, taking its turn among the enemies, starts on the chord's fresh Down
    /// where her stand has armed it, and takes her out of the flash, its charge kept. An upward elevator, one she does
    /// not stand on, or a Down held from before starts nothing, and the flash goes on. Facing either way, with 49 of 99
    /// energy and ten of each ammunition, at (136, 235) on the block an elevator at (136, 256) rests on: whether she
    /// rides, whether she is in the flash and whether she holds a charge match the original CPU's after that update. Her
    /// height is not the probe's to compare: it ran the flash's admission and the elevator's own routines, not her
    /// movement, so its flash made no first rise: Classic's elevator start in a crystal flash (#434, <c>flash-interruptions-434.zip</c>, entry
    /// <c>elevator-entry.csv</c>, the 16 cases of its order 0, of 32). Left out: the 16 of its order 1, the flash
    /// admitted after the elevator's turn, which no update of play has: the cartridge runs a Power Bomb's cleanup, which
    /// admits the flash, before its enemies.
    /// </summary>
    [Check]
    public void ElevatorsStartedInACrystalFlashMatchTheCartridge()
    {
        string[] lines = Lines("flash-interruptions-434.zip", "elevator-entry.csv");
        string[] header = lines[0].Split(',');
        int Column(string name) => Array.IndexOf(header, name) is var at and >= 0 ? at
            : throw new CheckFailedException($"The capture has no column \"{name}\".");
        (int up, int right, int contact, int newDown, int order, int status, int flash, int shine) =
            (Column("up"), Column("right"), Column("contact"), Column("newdown"), Column("order"), Column("status"), Column("flash"), Column("shine"));
        string[][] cases = [.. lines.Skip(1).Select(line => line.Split(',')).Where(fields => fields[order] == "0")];
        Expect.Equal(16, cases.Length);
        GlitchRoom open = GlitchRoom.Open("elevator_flash", 64, 32, (_, row) => row == 16);
        int lifetime = PowerBombLifetime(open);
        using var assets = new GlitchAssets();
        var failures = new List<string>();
        foreach (string[] fields in cases)
        {
            (bool goesDown, bool touches) = (fields[up] == "0", fields[contact] == "1");
            GlitchRoom room = open with
            {
                Name = $"elevator_flash_{goesDown}_{touches}",
                Furnishing = () =>
                {
                    var elevator = ResourceLoader.Load<PackedScene>("res://game/objects/elevator/elevator.tscn").Instantiate<Game.Elevator>();
                    elevator.Position = PixelPosition.FromWhole(136, 256);
                    elevator.GoesDown = goesDown;
                    elevator.TurnsWithEnemies = true;
                    // The blocks it rests on are hers to stand on, or another's, far off, which she does not.
                    elevator.RestsOn = touches ? new Rect2I(128, 256, 16, 16) : new Rect2I(512, 256, 16, 16);
                    // Its shaft's door over it, at the room's top or foot, as every elevator has: one whose shaft has no
                    // door takes no ride (#4941).
                    var shaft = new Game.Door
                    {
                        Name = "Shaft", Travel = goesDown ? Game.Door.Way.Down : Game.Door.Way.Up, Size = new Vector2I(32, 16),
                        Position = new Vector2(120, goesDown ? 496 : 0),
                    };
                    return [elevator, shaft];
                },
            };
            using var play = new GlitchPlay(room, PixelPosition.FromWhole(136, 235), fields[right] == "1" ? Facing.Right : Facing.Left, assets: assets);
            Samus samus = play.Samus;
            samus.Inventory.Grant(Equipment.MorphBall);
            samus.Inventory.SetCapacity(Amounts.Energy, 99);
            samus.Inventory.Restore(Amounts.Energy, 49);
            foreach (string amount in new[] { Amounts.Missiles, Amounts.SuperMissiles, Amounts.PowerBombs })
            {
                samus.Inventory.SetCapacity(amount, 10);
                samus.Inventory.Fill(amount);
            }

            // Her Power Bomb's blast ends as the update played opens, she standing where it lies all the while.
            LayPowerBomb(samus, PixelPosition.FromWhole(136, 235));
            for (int update = 0; update < lifetime; update++)
                play.Step();
            GameAction[] chord = [Actions.AngleUp, Actions.AngleDown, GameAction.Down, GameAction.Attack];
            play.HoldAlready(fields[newDown] == "1" ? [.. chord.Where(action => action != GameAction.Down)] : chord);
            play.Step(chord);
            string actual = string.Join(",", samus.State is RidingElevatorState ? "0001" : "0000", samus.State is CrystalFlashState ? "1" : "0",
                samus.ReadsAsHoldingShine ? "charged" : "none");
            string expected = string.Join(",", fields[status], fields[flash], fields[shine] == "0000" ? "none" : "charged");
            if (actual != expected)
                failures.Add($"up {fields[up]} right {fields[right]} contact {fields[contact]} new Down {fields[newDown]}: riding,flash,charge expected {expected}, got {actual} in {samus.State.GetType().Name}");

            // The ride goes on, the flash's colouring turning on her, with the Power Bomb the elevator took gone from the room.
            play.Steps(30);
        }

        Expect.Equal(0, failures.Count, string.Join("; ", failures));
    }

    /// <summary>
    /// The temporary Blue Suit breaks speed and bomb blocks: a run of 60 or 140 with the Speed Booster, a crouch with the
    /// angle up held, and on update 400 a row of speed blocks (modes 0 and 1, regrowing or not) or bomb blocks (4 and 5,
    /// one block or two wide) written under the floor of her crouch, or four pixels over her head (2, 3, 6 and 7). The
    /// full boost a run of 140 leaves her breaks them as her body meets them; the half boost of a run of 60 does not.
    /// Her place matches the original CPU's every update to 400, and whether the blocks break on it: Classic's
    /// temporary Blue Suit against terrain (#429, <c>temporary-blue-suit-429.zip</c>, entry <c>terrain.csv</c>, 32 cases).
    /// The probe moved her four pixels toward the blocks (<c>$94:9763</c>); here her crouch's press onto the floor meets
    /// those under her, and they break where they no longer stand solid after the update. Those over her head (modes
    /// 2, 3, 6 and 7) are compared to update 399 only: a crouch makes no move up four pixels, its jump and its stand
    /// fitting a taller body instead, which is not what the probe recorded. The room is the probes'.
    /// </summary>
    [Check]
    public void TemporaryBlueSuitsBreakBlocksAsOnTheCartridge()
    {
        string[] lines = Lines("temporary-blue-suit-429.zip", "terrain.csv");
        string[] header = lines[0].Split(',');
        int Column(string name) => Array.IndexOf(header, name) is var at and >= 0 ? at
            : throw new CheckFailedException($"The capture has no column \"{name}\".");
        (int left, int stop, int aim, int frame, int input, int x, int y, int tile) =
            (Column("left"), Column("stop"), Column("aim"), Column("frame"), Column("input"), Column("x"), Column("y"), Column("tileleft"));
        string[] kinds = ["blocks/special_respawning_speed_block.json", "blocks/special_permanent_speed_block.json",
            "blocks/bomb_block_respawning_break1x1.json", "blocks/bomb_block_respawning_break2x1.json"];
        using var assets = new GlitchAssets();
        var failures = new List<string>();
        int cases = 0;
        foreach (var group in lines.Skip(1).Select(line => line.Split(',')).GroupBy(fields => (Left: fields[left] == "1", Stop: fields[stop], Mode: int.Parse(fields[aim]))))
        {
            cases++;
            (bool facesLeft, int mode) = (group.Key.Left, group.Key.Mode);
            bool over = (mode & 2) != 0;
            string[][] rows = [.. group];
            // Where her crouch lies as update 400 begins: the blocks span her body's columns, in the floor's row under
            // her or four pixels over her head.
            string[] before = rows.Single(row => row[frame] == "399");
            (int atX, int atY) = (Convert.ToInt32(before[x][..4], 16), Convert.ToInt32(before[y][..4], 16));
            const int Half = 16, HalfWidth = 5;
            int row = over ? (atY - Half - 4) >> 4 : (atY + Half + 3) >> 4;
            (int first, int last) = ((atX - HalfWidth) >> 4, (atX + HalfWidth - 1) >> 4);
            GlitchRoom room = GlitchRoom.Open($"blue_terrain_{first}_{row}", 144, 80, (_, at) => at == 32) with
            {
                Tiles = new Dictionary<char, Dictionary<string, object>> { ['B'] = new() { ["kind"] = "block", ["block"] = kinds[(mode >> 2) * 2 + (mode & 1)] } },
                Patches = new Dictionary<string, (int Column, int Row, IReadOnlyList<string> Rows)> { ["blocks"] = (first, row, [new string('B', last - first + 1)]) },
            };
            using var play = new GlitchPlay(room, PixelPosition.FromWhole(facesLeft ? 2100 : 200, 491), facesLeft ? Facing.Left : Facing.Right, assets: assets);
            Samus samus = play.Samus;
            samus.Inventory.Grant(Equipment.MorphBall);
            samus.Inventory.Grant(Equipment.SpeedBooster);
            string label = $"{(facesLeft ? "left" : "right")} run {group.Key.Stop} mode {mode}";
            bool played = true;
            foreach (string[] fields in rows)
            {
                int update = int.Parse(fields[frame]);
                GameAction[] held = ActionsHeld(fields[input]);
                if (update == 400)
                {
                    // A crouch moves up into nothing over her head: its jump and its stand fit a taller body, which is
                    // not the probe's move. Only those under her are compared.
                    if (over)
                        break;
                    var place = new PixelRect(first * 16, row * 16, (last - first + 1) * 16, 16);
                    play.Room.Terrain.ApplyPatch("blocks");
                    play.Step(held);
                    bool broken = !play.Room.Terrain.IsSolidIn(place, Engine.Collision.SlopeTreatment.Wall);
                    bool expected = fields[tile] is not ("B123" or "F123");
                    if (broken != expected)
                        failures.Add($"{label}: the blocks broken {broken}, expected {expected}");
                    break;
                }

                play.Step(held);
                string actual = $"{Hex(samus.Position.X.Whole)}{Hex(samus.Position.X.Fraction)},{Hex(samus.Position.Y.Whole)}{Hex(samus.Position.Y.Fraction)}";
                if (actual != $"{fields[x]},{fields[y]}")
                {
                    failures.Add($"{label} update {update}: x,y expected {fields[x]},{fields[y]}, got {actual}");
                    played = false;
                    break;
                }
            }

            Expect.True(played || failures.Count > 0, label);
        }

        Expect.Equal(32, cases);
        if (failures.Count > 0)
            throw new CheckFailedException($"{failures.Count} cases differ: {string.Join("; ", failures)}.");
    }

    /// <summary>
    /// The temporary Blue Suit meets Maridia's sand: after a run of 140 with the Speed Booster and a crouch with the angle
    /// up held, a block is written on update 400 where her feet are as she crouches (or her head, in mode 2): none (0),
    /// the quicksand surface (1, 2, and 6, where the probe wrote a block that copies the surface beside it), submerging
    /// quicksand (3), a slow or fast sandfall (4, 5), or a solid block (7). The surface's touch ends her boost; the
    /// rest leave it. Her place matches the original CPU's every update to 400, and whether she is boosting: Classic's
    /// temporary Blue Suit in sand (#429, <c>temporary-blue-suit-429.zip</c>, entry <c>sand.csv</c>, 16 cases). The
    /// probe ran the blocks' touch alone on that update; here she plays it. The room is the probes'.
    /// </summary>
    [Check(SplitsCases = true)]
    public void TemporaryBlueSuitsMeetSandAsOnTheCartridge()
    {
        string[] blocks = ["", "blocks/air_quicksand_surface.json", "blocks/air_quicksand_surface.json", "blocks/air_submerging_quicksand.json",
            "blocks/air_slow_sandfall.json", "blocks/air_fast_sandfall.json", "blocks/air_quicksand_surface.json", "solid"];
        // The boost's count is read for whether it stands at its full stage.
        var run = new CaptureRun { Readings = new Dictionary<string, Func<string, string>> { ["boost"] = count => (Convert.ToInt32(count, 16) & 0xFF00) == 0x400 ? "full" : "none" } };
        RunPositionMatrix("temporary-blue-suit-429.zip", "sand.csv", 16, ["left", "stop", "aim"], run, (key, recorded) =>
        {
            int mode = key[2];
            // Where her crouch lies as update 400 begins: her feet in the row above the floor's, her head two above.
            string[] before = recorded.Rows.Single(row => row[Array.IndexOf(recorded.Header, "frame")] == "399");
            int column = Convert.ToInt32(before[Array.IndexOf(recorded.Header, "x")][..4], 16) >> 4;
            int y = Convert.ToInt32(before[Array.IndexOf(recorded.Header, "y")][..4], 16);
            const int Half = 16;
            int row = (mode == 2 ? y - Half : y + Half - 1) >> 4;
            char tile = mode == 7 ? '#' : 'S';
            GlitchRoom room = GlitchRoom.Open($"blue_sand_{column}_{mode}", 144, 80, (_, at) => at == 32) with
            {
                Tiles = mode is 0 or 7 ? new Dictionary<char, Dictionary<string, object>>()
                    : new Dictionary<char, Dictionary<string, object>> { ['S'] = new() { ["kind"] = "block", ["block"] = blocks[mode] } },
                Patches = mode == 0 ? new Dictionary<string, (int Column, int Row, IReadOnlyList<string> Rows)>()
                    : new Dictionary<string, (int Column, int Row, IReadOnlyList<string> Rows)> { ["sand"] = (column, row, [mode == 6 ? $"{tile}{tile}" : $"{tile}"]) },
            };
            return (room, PixelPosition.FromWhole(key[0] == 1 ? 2100 : 200, 491), key[0] == 1, (play, samus) =>
            {
                samus.Inventory.Grant(Equipment.MorphBall);
                samus.Inventory.Grant(Equipment.SpeedBooster);
            }, (play, frame) =>
            {
                if (frame == 400 && mode != 0)
                    play.Room.Terrain.ApplyPatch("sand");
                return recorded.Held(frame);
            });
        }, ("boost", samus => samus.IsBoosting ? "full" : "none"));
    }

    /// <summary>
    /// Plays one of Classic's temporary Blue Suit matrices (#429) from <c>temporary-blue-suit-429.zip</c>, keyed by
    /// facing, run length and mode, in the probes' room, 144 blocks by 80 with a floor along row 32, from 200 facing
    /// right or 2100 facing left with the Morph Ball and the Speed Booster, and the Spring Ball where
    /// <paramref name="springBall"/> says so for the mode; <paramref name="equip"/> makes the probe's switches of
    /// equipment before the update it names.
    /// </summary>
    private static void RunTemporaryBlueSuit(string entry, int cases, Func<int, bool> springBall, Action<Samus, int, int>? equip = null)
    {
        GlitchRoom room = GlitchRoom.Open("temporary_blue_crouch", 144, 80, (_, row) => row == 32);
        RunPositionMatrix("temporary-blue-suit-429.zip", entry, cases, ["left", "stop", "aim"], (key, recorded) =>
            (room, PixelPosition.FromWhole(key[0] == 1 ? 2100 : 200, 491), key[0] == 1, (play, samus) =>
            {
                samus.Inventory.Grant(Equipment.MorphBall);
                samus.Inventory.Grant(Equipment.SpeedBooster);
                if (springBall(key[2]))
                    samus.Inventory.Grant(Equipment.SpringBall);
            }, (play, frame) =>
            {
                equip?.Invoke(play.Samus, key[2], frame);
                return recorded.Held(frame);
            }),
            ("contact", BoostContact));
    }

    /// <summary>
    /// A spin jump in the air, falling from rest at 1.25 across and slowing, with an extra speed of nought, two or four,
    /// at 17 distances from a door's block ahead of her, the way reversed at one of nine timings: her place matches the
    /// original CPU's every update of 24 or until the door is met, and the update it is met on. A move tried into the
    /// door meets it though her body never lies in it: Classic's moving remote door trigger (#463, its native capture
    /// <c>moving-door-463.zip</c>, 918 cases). The room is the probe's, 144 blocks by 80 with a floor along row 48 and
    /// the one door block at row 29, column 61 to the left or 66 to the right.
    /// </summary>
    [Check(SplitsCases = true)]
    public void MovingDoorTriggersMatchTheCartridge()
    {
        GlitchRoom[] rooms = [.. new[] { false, true }.Select(left =>
            WithDoor(GlitchRoom.Open($"moving_door_{(left ? "left" : "right")}", 144, 80, (_, row) => row == 48), left ? 61 : 66, 29, 1))];
        RunPositionMatrix("moving-door-463.zip", "moving-door-463-v1.csv", 918, ["left", "speed", "gap", "delay"], DoorReadings, (key, recorded) =>
        {
            (bool left, int speed, int gap) = (key[0] == 1, key[1], key[2]);
            GlitchRoom room = rooms[left ? 1 : 0];
            PixelPosition at = PixelPosition.FromWhole(left ? 997 + gap : 1051 - gap, 472);
            return (room, at, left, (play, samus) => SeedMovingSpin(play, samus, at, left, speed, momentum: false), (play, frame) => recorded.Held(frame));
        }, DoorMet);
    }

    /// <summary>
    /// The spin turn of <see cref="MovingDoorTriggersMatchTheCartridge"/>, with a missile tank on the block where the
    /// door was: her place matches the original CPU's every update of 24 or until the tank is taken, and her missiles
    /// and their most on every update, five of each from the update it is taken on. A move tried into the tank takes it
    /// though her body never lies on it: Classic's moving remote item trigger (#463, its native capture
    /// <c>moving-item-463.zip</c>, 918 cases). The tank is an exposed one, as the probe's.
    /// </summary>
    [Check(SplitsCases = true)]
    public void MovingItemTriggersMatchTheCartridge()
    {
        RunPositionMatrix("moving-item-463.zip", "moving-item-463-v1.csv", 918, ["left", "speed", "gap", "delay"], (key, recorded) =>
        {
            (bool left, int speed, int gap) = (key[0] == 1, key[1], key[2]);
            int column = left ? 61 : 66;
            GlitchRoom room = WithMissileTank(GlitchRoom.Open($"moving_item_{(left ? "left" : "right")}", 144, 80, (_, row) => row == 48), column, 29);
            PixelPosition at = PixelPosition.FromWhole(left ? 997 + gap : 1051 - gap, 472);
            return (room, at, left, (play, samus) => SeedMovingSpin(play, samus, at, left, speed, momentum: false), (play, frame) => recorded.Held(frame));
        },
        ("ammo", samus => Hex(samus.Inventory.Amount(Amounts.Missiles))),
        ("maxammo", samus => Hex(samus.Inventory.Capacity(Amounts.Missiles))));
    }

    /// <summary>
    /// A spin jump rising at four, 1.25 across and slowing with her run's momentum, an extra speed of nought, two or
    /// four, at nine heights under a door's block in row 28 straight above her, with a solid block beside the door or
    /// not: her place matches the original CPU's every update of 64 or until the door is met, and the update it is met
    /// on. The scan of her rise meets the door before the solid beside it clips her out of it: Classic's ceiling remote
    /// door trigger (#463, its native capture <c>ceiling-door-463.zip</c>, 108 cases). The room is the probe's, 144
    /// blocks by 80 with a floor along row 48, the door in column 64 (63 facing left), the solid in the other.
    /// </summary>
    [Check(SplitsCases = true)]
    public void CeilingDoorTriggersMatchTheCartridge()
    {
        GlitchRoom Room(bool left, bool ceiling) => WithDoor(GlitchRoom.Open($"ceiling_door_{(left ? "left" : "right")}_{ceiling}", 144, 80,
            (column, row) => row == 48 || (ceiling && row == 28 && column == (left ? 64 : 63))), left ? 63 : 64, 28, 1);
        GlitchRoom[] rooms = [Room(false, false), Room(false, true), Room(true, false), Room(true, true)];
        // Each case in a play of its own: a bonk against the ceiling in one is no part of the next's seed.
        RunPositionMatrix("ceiling-door-463.zip", "ceiling-door-463-v3.csv", 108, ["left", "speed", "ceiling", "height"], DoorReadings with { Plays = CasePlay.Fresh }, (key, recorded) =>
        {
            (bool left, int speed, bool ceiling, int height) = (key[0] == 1, key[1], key[2] == 1, key[3]);
            GlitchRoom room = rooms[(left ? 2 : 0) + (ceiling ? 1 : 0)];
            PixelPosition at = PixelPosition.FromWhole(1024, 476 + height);
            return (room, at, left, (play, samus) =>
            {
                SeedMovingSpin(play, samus, at, left, speed, momentum: true);
                samus.Velocity = samus.Velocity.WithY(Pixels.FromWhole(-4));
            }, (play, frame) => recorded.Held(frame));
        }, DoorMet);
    }

    /// <summary>
    /// A spin jump falling from rest at 1.25 across and slowing with her run's momentum, an extra speed of nought, two
    /// or four, at 17 heights over a row of door blocks along row 30, the way ahead held, or from one of nine timings
    /// down and the way back: her place matches the original CPU's every update of 24 or until the door is met, and the
    /// update it is met on. Down and back break the spin into the short pose aiming down, and its turn's taller body
    /// meets the door above where her body reached: Classic's down/back remote door trigger (#463, its native capture
    /// <c>downback-door-463.zip</c>, 1,836 cases). The room is the probe's, 144 blocks by 80 with a floor along row 48.
    /// </summary>
    [Check(SplitsCases = true)]
    public void DownBackDoorTriggersMatchTheCartridge()
    {
        GlitchRoom room = WithDoor(GlitchRoom.Open("downback_door", 144, 80, (_, row) => row == 48), 0, 30, 144);
        RunPositionMatrix("downback-door-463.zip", "downback-door-463-v2.csv", 1836, ["left", "speed", "gap", "delay", "pattern"], DoorReadings, (key, recorded) =>
        {
            (bool left, int speed, int gap) = (key[0] == 1, key[1], key[2]);
            PixelPosition at = PixelPosition.FromWhole(1024, 461 - gap);
            return (room, at, left, (play, samus) => SeedMovingSpin(play, samus, at, left, speed, momentum: true), (play, frame) => recorded.Held(frame));
        }, DoorMet);
    }

    /// <summary>
    /// The door captures' door word, read as whether a door was met: a door's pointer, or none. A room's cases are played
    /// in one play, restarted for each: each seeds all of her the probe set.
    /// </summary>
    private static CaptureRun DoorReadings { get; } = new(CasePlay.Restarted)
    {
        Readings = new Dictionary<string, Func<string, string>> { ["door"] = word => word == "0000" ? "none" : "met" },
    };

    /// <summary>
    /// The remote door trigger of the wall jump's check: a spin feels 8 pixels to the side away from the way held for a
    /// wall to jump off, and a door's block that feeling reaches is met, from as far away as that: Classic's remote door
    /// trigger (#463, its native capture <c>remote-door-463.zip</c>, the cases at the check's own distance of 8: 306),
    /// as <see cref="RunWallCheckReach"/> plays them, the door on the block.
    /// </summary>
    [Check]
    public void RemoteDoorTriggersOfTheWallCheckMatchTheCartridge() =>
        RunWallCheckReach("remote-door-463.zip", "remote-door-463-v1.csv", "door", "door",
            (room, column) => WithDoor(room, column, 8, 1), samus => samus.Room.ExitEntered is not null);

    /// <summary>
    /// The remote item trigger of the wall jump's check: the same feeling reaches an item's block and takes the item, from
    /// as far away as that: Classic's remote item trigger (#463, its native capture <c>remote-item-463.zip</c>, the
    /// cases at the check's own distance of 8: 306), as <see cref="RunWallCheckReach"/> plays them, an exposed missile
    /// tank on the block as the probe's, taken where her missiles' most is 5 after the update.
    /// </summary>
    [Check]
    public void RemoteItemTriggersOfTheWallCheckMatchTheCartridge() =>
        RunWallCheckReach("remote-item-463.zip", "remote-item-463-v1.csv", "item", "trigger",
            (room, column) => WithMissileTank(room, column, 8), samus => samus.Inventory.Capacity(Amounts.Missiles) > 0);

    /// <summary>
    /// The tank the wall check reaches is taken on the update it is reached, whatever part of its drawing loop it is
    /// in: her missiles and their most are 5, its message is shown and it is remembered, where the original CPU's item
    /// handler, run once after the check, awarded them: Classic's remote item acquisition (#463, its native capture
    /// <c>item-acquisition-463.zip</c>, 408 cases). The cases are those of <see cref="RemoteItemTriggersOfTheWallCheckMatchTheCartridge"/>
    /// at no part of a pixel across, as <see cref="FeelTowardTheBlock"/> plays them, with the tank's drawing loop at one
    /// of its four updates: here the room plays one to three updates more before her spin, so that the tank's loop
    /// is at another part of itself as she reaches it.
    /// </summary>
    [Check]
    public void RemoteItemsAreTakenOnTheUpdateTheyAreReachedAsOnTheCartridge()
    {
        string[] lines = Lines("item-acquisition-463.zip", "item-acquisition-463-v1.csv");
        string[] header = lines[0].Split(',');
        int Column(string name) => Array.IndexOf(header, name) is var at and >= 0 ? at
            : throw new CheckFailedException($"The capture has no column \"{name}\".");
        (int leftColumn, int gapColumn, int blockerColumn, int timerColumn, int messageColumn, int ammoColumn, int mostColumn, int bitColumn) =
            (Column("left"), Column("gap"), Column("blocker"), Column("timer"), Column("message"), Column("ammo"), Column("maxammo"), Column("bit"));
        string[][] cases = [.. lines.Skip(1).Select(line => line.Split(','))];
        Expect.Equal(408, cases.Length);
        using var assets = new GlitchAssets();
        var rooms = new Dictionary<(bool Left, int Blocker), GlitchRoom>();
        var failures = new List<string>();
        foreach (string[] row in cases)
        {
            (bool left, int gap, int blocker, int timer) =
                (row[leftColumn] == "1", int.Parse(row[gapColumn]), int.Parse(row[blockerColumn]), int.Parse(row[timerColumn]));
            if (!rooms.TryGetValue((left, blocker), out GlitchRoom? room))
                room = rooms[(left, blocker)] = WithMissileTank(WallCheckRoom("item_acquisition", left, blocker), WallCheckColumn(left), 8);
            using GlitchPlay play = FeelTowardTheBlock(room, assets, left, gap, fraction: 0, earlierUpdates: timer - 1);
            Samus samus = play.Samus;
            string actual = string.Join(",", play.Session.Mode is Engine.Core.PlayingMode ? "none" : "message",
                samus.Inventory.Amount(Amounts.Missiles), samus.Inventory.Capacity(Amounts.Missiles),
                play.Session.Progress.Has(RemoteTank) ? "remembered" : "not");
            bool taken = row[bitColumn] != "0000";
            Expect.True(taken == (row[messageColumn] != "0000") && Convert.ToInt32(row[ammoColumn], 16) == (taken ? 5 : 0)
                && Convert.ToInt32(row[mostColumn], 16) == (taken ? 5 : 0), $"the probe's record is of a tank taken whole or not at all: {string.Join(',', row)}");
            string expected = taken ? "message,5,5,remembered" : "none,0,0,not";
            if (actual != expected)
                failures.Add($"left {left} gap {gap} blocker {blocker} timer {timer}: {actual}, expected {expected}");
        }

        Expect.Equal(0, failures.Count, string.Join("; ", failures.Take(12)));
    }

    /// <summary>What the missile tanks of the wall check's checks are remembered as.</summary>
    private const string RemoteTank = "remote_item_missile_tank";

    /// <summary>
    /// <paramref name="room"/> with an exposed missile tank, remembered as <see cref="RemoteTank"/>, on the block in
    /// <paramref name="column"/> of <paramref name="row"/>, as the probes' item blocks.
    /// </summary>
    private static GlitchRoom WithMissileTank(GlitchRoom room, int column, int row) => room with
    {
        Furnishing = () =>
        {
            var tank = ResourceLoader.Load<PackedScene>("res://game/objects/item/item.tscn").Instantiate<Node2D>();
            tank.Position = new Vector2(column * 16 + 8, row * 16 + 8);
            tank.Set("TypeFile", "items/missile_tank.json");
            tank.Set("RememberedAs", RemoteTank);
            return [tank];
        },
    };

    /// <summary>
    /// The remote door and item triggers of a pose's taller body: falling aiming down, Samus's body is short; holding
    /// the way ahead, she takes the plain fall's taller body, and what its fitting reaches above or below her is met, a door
    /// or an item on a block, though her body never lay on it. Falling from rest at 1.25 across, aiming down, at one of
    /// 13 gaps over a door's or a missile tank's block or under it, on an even or an odd update, she holds the way
    /// ahead for an update: she meets the door or takes the tank as the original CPU's pose fitting does (<c>$91:F404</c>):
    /// Classic's pose-change remote trigger (#463, its native capture <c>pose-trigger-463.zip</c>, 104 cases). The room
    /// is the probe's, 16 blocks square, the block in row 10 of column 8, Samus at 136 across.
    /// </summary>
    [Check]
    public void PoseExpansionTriggersMatchTheCartridge()
    {
        string[] lines = Lines("pose-trigger-463.zip", "pose-trigger-463-v1.csv");
        string[] header = lines[0].Split(',');
        int Column(string name) => Array.IndexOf(header, name) is var at and >= 0 ? at
            : throw new CheckFailedException($"The capture has no column \"{name}\".");
        (int itemColumn, int aboveColumn, int gapColumn, int parityColumn, int doorColumn, int triggerColumn) =
            (Column("item"), Column("above"), Column("gap"), Column("parity"), Column("door"), Column("trigger"));
        string[][] cases = [.. lines.Skip(1).Select(line => line.Split(','))];
        Expect.Equal(104, cases.Length);
        using var assets = new GlitchAssets();
        GlitchRoom open = GlitchRoom.Open("pose_trigger", 16, 16, (_, _) => false);
        GlitchRoom withDoor = WithDoor(open with { Name = "pose_trigger_door" }, 8, 10, 1);
        GlitchRoom withItem = WithMissileTank(open with { Name = "pose_trigger_item" }, 8, 10);
        var failures = new List<string>();
        foreach (string[] row in cases)
        {
            (bool item, bool above, int gap, int parity) = (row[itemColumn] == "1", row[aboveColumn] == "1", int.Parse(row[gapColumn]), int.Parse(row[parityColumn]));
            var at = new PixelPosition(Pixels.FromWhole(136), Pixels.FromParts(above ? 185 + gap : 150 - gap, 0x3456));
            // Play begins away from the block, where an update played to bring the clock to the case's parity meets nothing.
            using var play = new GlitchPlay(item ? withItem : withDoor, PixelPosition.FromWhole(40, 40), Facing.Right, assets: assets);
            Samus samus = play.Samus;
            samus.Inventory.Grant(Equipment.MorphBall);
            if (play.Session.Clock.Updates % 2 != parity)
                play.Step();
            samus.Aim = Aim.Down;
            samus.ChangeState(new FallingState());
            Expect.True(samus.TrySetForm(Player.AimingDown), "the short body of a fall aiming down fits");
            samus.Position = at;
            samus.Velocity = new PixelVelocity(Pixels.FromParts(1, 0x4000), Pixels.Zero);
            samus.FallFromRest();
            // The way ahead held takes the aim-down fall to the plain one (its transition list: Right held, $2D to $29).
            play.Step(GameAction.Right);
            bool met = item ? samus.Inventory.Capacity(Amounts.Missiles) > 0 : samus.Room.ExitEntered is not null;
            bool expected = item ? row[triggerColumn] != "0000" : row[doorColumn] != "0000";
            if (met != expected)
                failures.Add($"{(item ? "item" : "door")} {(above ? "above" : "below")} gap {gap} parity {parity}: reached {met}, expected {expected}");
        }

        Expect.Equal(0, failures.Count, string.Join("; ", failures.Take(12)));
    }

    /// <summary>
    /// The fitting of <see cref="PoseExpansionTriggersMatchTheCartridge"/> over a crumble block: the taller body's
    /// fitting is stopped by the block as by any solid, and does not start its crumbling. Falling from rest at 1.25
    /// across, aiming down, at one of 13 gaps over a crumble block of any of its eight kinds (regrowing or not, one to
    /// four blocks), on an even or an odd update, she holds the way ahead for an update; then the terrain's timers alone
    /// are moved on for 120 updates, longer than any crumbling takes, and the block stands: Classic's pose-change
    /// crumble probe (#463, its native capture <c>pose-crumble-463.zip</c>, 208 cases, in all of which the block
    /// stays whole and no crumbling begins). The room is the probe's, 16 blocks square, the block in row 10 of
    /// column 8, Samus at 136 across.
    /// </summary>
    [Check]
    public void PoseExpansionsDoNotCrumbleBlocksAsOnTheCartridge()
    {
        string[] lines = Lines("pose-crumble-463.zip", "pose-crumble-463-v1.csv");
        string[] header = lines[0].Split(',');
        int Column(string name) => Array.IndexOf(header, name) is var at and >= 0 ? at
            : throw new CheckFailedException($"The capture has no column \"{name}\".");
        (int gapColumn, int parityColumn, int btsColumn, int blockColumn, int activeColumn) =
            (Column("gap"), Column("parity"), Column("bts"), Column("block"), Column("active"));
        string[][] cases = [.. lines.Skip(1).Select(line => line.Split(','))];
        Expect.Equal(208, cases.Length);
        string[] kinds = ["respawning_crumble1x1", "respawning_crumble2x1", "respawning_crumble1x2", "respawning_crumble2x2",
            "permanent_crumble1x1", "permanent_crumble2x1", "permanent_crumble1x2", "permanent_crumble2x2"];
        using var assets = new GlitchAssets();
        var rooms = new Dictionary<int, GlitchRoom>();
        var failures = new List<string>();
        foreach (string[] row in cases)
        {
            (int gap, int parity, int bts) = (int.Parse(row[gapColumn]), int.Parse(row[parityColumn]), int.Parse(row[btsColumn]));
            Expect.True(row[blockColumn] == "B000" && row[activeColumn] == "0", $"the probe's block stands unstarted in case {string.Join(',', row)}");
            if (!rooms.TryGetValue(bts, out GlitchRoom? room))
            {
                var tiles = new Dictionary<char, Dictionary<string, object>>
                {
                    ['C'] = new() { ["kind"] = "block", ["block"] = $"blocks/special_{kinds[bts]}.json" },
                };
                string[] rows = [.. Enumerable.Range(0, 16).Select(down => string.Concat(Enumerable.Range(0, 16).Select(across => down == 10 && across == 8 ? 'C' : '.')))];
                room = rooms[bts] = new GlitchRoom($"pose_crumble_{bts}", rows) { Tiles = tiles };
            }

            var at = new PixelPosition(Pixels.FromWhole(136), Pixels.FromParts(150 - gap, 0x3456));
            // Play begins away from the block, where an update played to bring the clock to the case's parity meets nothing.
            using var play = new GlitchPlay(room, PixelPosition.FromWhole(40, 40), Facing.Right, assets: assets);
            Samus samus = play.Samus;
            samus.Inventory.Grant(Equipment.MorphBall);
            if (play.Session.Clock.Updates % 2 != parity)
                play.Step();
            samus.Aim = Aim.Down;
            samus.ChangeState(new FallingState());
            Expect.True(samus.TrySetForm(Player.AimingDown), "the short body of a fall aiming down fits");
            samus.Position = at;
            samus.Velocity = new PixelVelocity(Pixels.FromParts(1, 0x4000), Pixels.Zero);
            samus.FallFromRest();
            play.HoldAlready(GameAction.Down);
            play.Step(GameAction.Right);
            // The terrain's timers alone are moved on, so that only what the update started can crumble it.
            for (int tick = 0; tick < 120; tick++)
                play.Room.Terrain.StepChanges();
            if (play.Room.Terrain.Blocks.Any(block => block.Broken))
                failures.Add($"bts {bts} gap {gap} parity {parity}: the block crumbled");
        }

        Expect.Equal(0, failures.Count, string.Join("; ", failures.Take(12)));
    }

    /// <summary>
    /// Maridia's quicksand surface against a body moved or fitted up or down by 7 pixels into it, her vertical direction
    /// and her body's contact power as the probe set them, at 136 across in the probe's room (16 blocks square, the surface
    /// in row 10 of column 8), the spin's body at 149 over it or 185 under it. A move down at rest is the press of a stand on
    /// it, held to the surface's limit, 0.1875, or stopped dead with her body the boost's weapon; falling, the move is
    /// kept and held, or stopped dead; on the way up, a rise slowed past its top included, it passes. A move up is a rise
    /// and passes. A fitting's try is stopped dead only while she falls with the power, up or down. Whether the move or try
    /// is stopped or held, and how far it goes, match the original CPU's: Classic's sand probe (#463,
    /// <c>sand-probe-463.zip</c>, entry <c>sand-probe-463-v1.csv</c>, 22 of its 32 cases). The probe's sand flag for a
    /// fitting is cleared by her next move before anything reads it. Left out: its vertical direction 3, which the
    /// cartridge reads as 0 (the capture's 8 such rows equal those of 0, as the check confirms) and the game has no
    /// counterpart for; and a move up while falling (2 cases), which the game's play has none of, a speed up being a rise.
    /// </summary>
    [Check]
    public void QuicksandSurfacesMeetMovesAndFittingsAsOnTheCartridge()
    {
        string[] lines = Lines("sand-probe-463.zip", "sand-probe-463-v1.csv");
        string[] header = lines[0].Split(',');
        int Column(string name) => Array.IndexOf(header, name) is var at and >= 0 ? at
            : throw new CheckFailedException($"The capture has no column \"{name}\".");
        (int probeColumn, int upColumn, int ydirColumn, int damageColumn, int collisionColumn, int amountColumn) =
            (Column("probe"), Column("up"), Column("ydir"), Column("damage"), Column("collision"), Column("amount"));
        string[][] cases = [.. lines.Skip(1).Select(line => line.Split(','))];
        Expect.Equal(32, cases.Length);
        string Outcome(string[] fields) => $"{fields[collisionColumn]},{fields[amountColumn]}";
        foreach (string[] three in cases.Where(fields => fields[ydirColumn] == "3"))
        {
            string[] zero = cases.Single(fields => fields[probeColumn] == three[probeColumn] && fields[upColumn] == three[upColumn]
                && fields[damageColumn] == three[damageColumn] && fields[ydirColumn] == "0");
            Expect.Equal(Outcome(zero), Outcome(three), "the cartridge reads its vertical direction 3 as 0");
        }

        var tiles = new Dictionary<char, Dictionary<string, object>> { ['S'] = new() { ["kind"] = "block", ["block"] = "blocks/air_quicksand_surface.json" } };
        string[] rows = [.. Enumerable.Range(0, 16).Select(down => string.Concat(Enumerable.Range(0, 16).Select(across => down == 10 && across == 8 ? 'S' : '.')))];
        var room = new GlitchRoom("sand_probe", rows) { Tiles = tiles };
        using var assets = new GlitchAssets();
        var failures = new List<string>();
        int compared = 0;
        foreach (string[] fields in cases)
        {
            (bool fitting, bool up, int ydir, bool damage) = (fields[probeColumn] == "1", fields[upColumn] == "1", int.Parse(fields[ydirColumn]), fields[damageColumn] == "1");
            if (ydir == 3 || (!fitting && up && ydir == 2))
                continue;
            compared++;
            using var play = new GlitchPlay(room, PixelPosition.FromWhole(40, 40), Facing.Right, assets: assets);
            Samus samus = play.Samus;
            samus.Inventory.Grant(Equipment.SpeedBooster);
            bool pressed = !fitting && !up && ydir == 0 && !damage;
            samus.TakeFormOutright(pressed ? Player.Standing : Samus.Spinning, atOnce: true);
            // Her feet in the surface's top row, or her head in its bottom row.
            samus.Position = PixelPosition.FromWhole(136, up ? 175 + samus.HalfHeight : 160 - samus.HalfHeight + 1);
            samus.Velocity = PixelVelocity.Zero;
            samus.ComeToRestLanded();
            PixelPosition before = samus.Position;
            Engine.Collision.MoveResult result;
            PixelPosition after;
            if (pressed)
            {
                // At rest, the move down is the press of her stand onto it.
                samus.ChangeState(new StandingState());
                samus.Position = before;
                play.Step();
                result = new Engine.Collision.MoveResult(Pixels.Zero, samus.IsOnGround, samus.IsOnGround, null);
                after = samus.Position;
            }
            else
            {
                if (ydir == 1)
                    samus.Rise(Pixels.FromWhole(up ? 7 : -7));
                if (ydir == 2)
                    samus.FallFromRest();
                if (damage)
                    (samus.Power(HitKinds.SpeedBoost) ?? throw new CheckFailedException("Her data gives her no speed boost.")).IsActive = true;
                if (fitting)
                {
                    result = samus.TryBodyDown(Pixels.FromWhole(up ? -7 : 7), samus.BodyMoves, out after);
                }
                else
                {
                    if (ydir != 1)
                        samus.Velocity = samus.Velocity.WithY(Pixels.FromWhole(up ? -7 : 7));
                    result = samus.MoveDownUnderGravity();
                    after = samus.Position;
                }
            }

            Pixels moved = (after.Y - before.Y).Abs();
            string actual = $"{(result.Blocked ? 1 : 0)},{Hex(moved.Whole)}{Hex(moved.Fraction)}";
            if (actual != Outcome(fields))
                failures.Add($"{(fitting ? "fitting" : "move")} {(up ? "up" : "down")} direction {ydir} power {(damage ? 1 : 0)}: stopped,distance expected {Outcome(fields)}, got {actual}");
        }

        Expect.Equal(22, compared);
        Expect.Equal(0, failures.Count, string.Join("; ", failures));
    }

    /// <summary>
    /// The fitting of <see cref="PoseExpansionTriggersMatchTheCartridge"/> over quicksand: the taller body's fitting
    /// that reaches submerging sand stops her fall's speed, as the sand's touch does (<c>$84:B541</c>), and one that
    /// reaches the sand's surface, not speed boosting, goes into it and keeps her speed; neither lifts her. Speed
    /// boosting, the surface stops the fitting outright, and the taller body is lifted out of it by its whole growth.
    /// Falling
    /// from rest at 1.25 across, aiming down, at one of 13 gaps over a quicksand surface or submerging quicksand block,
    /// speed boosting or not, on an even or an odd update, she holds the way ahead for an update: her speed down is
    /// stopped where the original CPU's pose fitting stops it, and kept where it keeps it, and she is lifted where it
    /// lifts her: Classic's pose-change sand probe (#463, its native capture <c>pose-sand-463.zip</c>, 104 cases). The room is the probe's, 16 blocks
    /// square, the block in row 10 of column 8, Samus at 136 across.
    /// </summary>
    [Check]
    public void PoseExpansionsIntoSandMatchTheCartridge()
    {
        string[] lines = Lines("pose-sand-463.zip", "pose-sand-463-v1.csv");
        string[] header = lines[0].Split(',');
        int Column(string name) => Array.IndexOf(header, name) is var at and >= 0 ? at
            : throw new CheckFailedException($"The capture has no column \"{name}\".");
        (int gapColumn, int parityColumn, int kindColumn, int damageColumn, int speedColumn, int yColumn) =
            (Column("gap"), Column("parity"), Column("kind"), Column("damage"), Column("yspeed"), Column("y"));
        string[][] cases = [.. lines.Skip(1).Select(line => line.Split(','))];
        Expect.Equal(104, cases.Length);
        using var assets = new GlitchAssets();
        var rooms = new Dictionary<int, GlitchRoom>();
        var failures = new List<string>();
        foreach (string[] row in cases)
        {
            (int gap, int parity, int kind, bool boosting) = (int.Parse(row[gapColumn]), int.Parse(row[parityColumn]), int.Parse(row[kindColumn]), row[damageColumn] == "1");
            if (!rooms.TryGetValue(kind, out GlitchRoom? room))
            {
                var tiles = new Dictionary<char, Dictionary<string, object>>
                {
                    ['S'] = new() { ["kind"] = "block", ["block"] = kind == 0 ? "blocks/air_quicksand_surface.json" : "blocks/air_submerging_quicksand.json" },
                };
                string[] rows = [.. Enumerable.Range(0, 16).Select(down => string.Concat(Enumerable.Range(0, 16).Select(across => down == 10 && across == 8 ? 'S' : '.')))];
                room = rooms[kind] = new GlitchRoom($"pose_sand_{kind}", rows) { Tiles = tiles };
            }

            var at = new PixelPosition(Pixels.FromWhole(136), Pixels.FromParts(150 - gap, 0x3456));
            // Play begins away from the block, where an update played to bring the clock to the case's parity meets nothing.
            using var play = new GlitchPlay(room, PixelPosition.FromWhole(40, 40), Facing.Right, assets: assets);
            Samus samus = play.Samus;
            samus.Inventory.Grant(Equipment.MorphBall);
            if (play.Session.Clock.Updates % 2 != parity)
                play.Step();
            if (boosting)
            {
                samus.Inventory.Grant(Equipment.SpeedBooster);
                samus.BoostFully();
            }

            samus.Aim = Aim.Down;
            samus.ChangeState(new FallingState());
            Expect.True(samus.TrySetForm(Player.AimingDown), "the short body of a fall aiming down fits");
            samus.Position = at;
            samus.Velocity = new PixelVelocity(Pixels.FromParts(1, 0x4000), Pixels.Zero);
            samus.FallFromRest();
            play.HoldAlready(GameAction.Down);
            play.Step(GameAction.Right);
            bool stopped = samus.Velocity.Y == Pixels.Zero, expected = row[speedColumn] == "00000000";
            if (stopped != expected)
                failures.Add($"kind {kind} boosting {boosting} gap {gap} parity {parity}: her fall's speed stopped {stopped}, expected {expected} (speed {samus.Velocity.Y})");
            // Held up by the surface, her body's fitting puts her above where she began; her fall takes her below it.
            bool raised = samus.Position.Y < at.Y, lifted = Convert.ToInt32(row[yColumn][..4], 16) < at.Y.Whole;
            if (raised != lifted)
                failures.Add($"kind {kind} boosting {boosting} gap {gap} parity {parity}: raised {raised}, expected {lifted} (y {samus.Position.Y})");
        }

        Expect.Equal(0, failures.Count, string.Join("; ", failures.Take(12)));
    }

    /// <summary>
    /// Quicksand met from the side: a move across into submerging sand, or the wall check of a spin that reaches it,
    /// stops her speed up and down and the gravity of that update (<c>$84:B541</c>), so that her speed up and down is
    /// nought after it; the sand's surface does neither. A spin rising or falling with her body against a quicksand
    /// surface or submerging quicksand block beside her, the way toward it held (a move across into it) or the way
    /// away (the wall check's feeling toward it), speed boosting or not: her speed up and down is nought after the
    /// update where the original CPU's left it at nought; and where a falling spin's wall check met the block as a
    /// wall, the surface while she speed boosts, a fresh press of the jump once the spin is ready jumps off it: Classic's
    /// horizontal sand probe (#463, its native capture
    /// <c>wall-sand-463.zip</c>, the 32 cases of a spin, rising or falling, of 64). The probe called the move across
    /// (<c>$94:971E</c>) and the wall check (<c>$94:967F</c>) alone, at 7 pixels; any move or feeling from her place
    /// against the block reaches it. Left out: the cases on the ground or at rest up and down, which no spin is. The
    /// room is the probe's, 16 blocks square, the block in row 8 of column 6 (9 when it is to her
    /// right).
    /// </summary>
    [Check]
    public void QuicksandMetFromTheSideMatchesTheCartridge()
    {
        string[] lines = Lines("wall-sand-463.zip", "wall-sand-463-v1.csv");
        string[] header = lines[0].Split(',');
        int Column(string name) => Array.IndexOf(header, name) is var at and >= 0 ? at
            : throw new CheckFailedException($"The capture has no column \"{name}\".");
        (int probeColumn, int leftColumn, int kindColumn, int directionColumn, int damageColumn, int speedColumn, int collisionColumn) =
            (Column("probe"), Column("left"), Column("kind"), Column("ydir"), Column("damage"), Column("yspeed"), Column("collision"));
        string[][] cases = [.. lines.Skip(1).Select(line => line.Split(',')).Where(cells => cells[directionColumn] is "1" or "2")];
        Expect.Equal(32, cases.Length);
        using var assets = new GlitchAssets();
        var rooms = new Dictionary<(bool Left, int Kind), GlitchRoom>();
        var failures = new List<string>();
        foreach (string[] row in cases)
        {
            (bool feels, bool left, int kind, bool rising, bool boosting) =
                (row[probeColumn] == "1", row[leftColumn] == "1", int.Parse(row[kindColumn]), row[directionColumn] == "1", row[damageColumn] == "1");
            int block = left ? 6 : 9;
            if (!rooms.TryGetValue((left, kind), out GlitchRoom? room))
            {
                var tiles = new Dictionary<char, Dictionary<string, object>>
                {
                    ['S'] = new() { ["kind"] = "block", ["block"] = kind == 0 ? "blocks/air_quicksand_surface.json" : "blocks/air_submerging_quicksand.json" },
                };
                string[] rows = [.. Enumerable.Range(0, 16).Select(down => string.Concat(Enumerable.Range(0, 16).Select(across => down == 8 && across == block ? 'S' : '.')))];
                room = rooms[(left, kind)] = new GlitchRoom($"wall_sand_{left}_{kind}", rows) { Tiles = tiles };
            }

            // Her body lies against the block, where the probe's did.
            var at = new PixelPosition(Pixels.FromParts(left ? 117 : 139, 0x4000), Pixels.FromParts(136, 0x3456));
            Facing facing = left ? Facing.Left : Facing.Right;
            using var play = new GlitchPlay(room, at, facing, assets: assets);
            Samus samus = play.Samus;
            samus.Inventory.Grant(Equipment.MorphBall);
            if (boosting)
            {
                samus.Inventory.Grant(Equipment.SpeedBooster);
                samus.BoostFully();
            }

            void Spin()
            {
                samus.Position = at;
                samus.Facing = facing;
                samus.Velocity = PixelVelocity.Zero;
                if (rising)
                    samus.Rise(Pixels.FromWhole(2));
                else
                    samus.FallFromRest();
            }

            // The spin has had its first update, on which it looks for no wall, and is set against the block.
            samus.ChangeState(new SpinJumpingState());
            Spin();
            play.Step();
            Spin();
            GameAction held = feels == left ? GameAction.Right : GameAction.Left;
            play.HoldAlready(held);
            play.Step(held);
            bool stopped = samus.Velocity.Y == Pixels.Zero, expected = row[speedColumn] == "00000000";
            if (stopped != expected)
                failures.Add($"{(feels ? "feeling" : "moving")} {(left ? "left" : "right")} kind {kind} {(rising ? "rising" : "falling")} boosting {boosting}: her speed up and down stopped {stopped}, expected {expected} (speed {samus.Velocity.Y})");
            if (!feels)
                continue;

            // A rising spin's wall check met no wall, which no press can show: a fresh press needs the jump let go,
            // and that ends the rise.
            if (rising)
            {
                Expect.Equal("0", row[collisionColumn]);
                continue;
            }

            // Where the wall check met the block as a wall the spin is made ready, from its next picture, and a fresh
            // press of the jump while it is, the way away still held, jumps off it: pressed on every other update
            // of the next eight, while she falls by the block.
            bool jumped = false;
            for (int update = 0; update < 8 && !jumped; update++)
            {
                play.Step(update % 2 == 0 ? [held, GameAction.Jump] : [held]);
                jumped = samus.State is WallJumpingState;
            }

            bool wall = row[collisionColumn] == "1";
            if (jumped != wall)
                failures.Add($"feeling {(left ? "left" : "right")} kind {kind} {(rising ? "rising" : "falling")} boosting {boosting}: jumped off it {jumped}, expected {wall}");
        }

        Expect.Equal(0, failures.Count, string.Join("; ", failures.Take(12)));
    }

    /// <summary>
    /// A refill or map station is started by running into its side, and not by a spin's wall check that reaches it:
    /// Classic's station access probe (#463, its native capture <c>station-probe-463.zip</c>, 120 cases). A map, energy
    /// or missile station's side in row 8, at one of 10 gaps from her body to her right or left, Samus standing on the
    /// floor below with her body beside it. The probe moved her across by 8 pixels (<c>$94:9543</c>): here she runs
    /// toward it until she has run 8 pixels or started it, and starts it where the probe's move did, a move stopped
    /// against its side. The probe called the wall check at 8 (<c>$94:967F</c>), which met the side as a wall and
    /// started nothing: here a spin falling from rest where she stood, the way away from the station held, plays an
    /// update, and starts nothing. The room is the probe's, 16 blocks square, with a floor along row 10, the station's
    /// near side in column 9 to her right or 6 to her left.
    /// </summary>
    [Check]
    public void StationsStartOnlyFromAMoveIntoThemAsOnTheCartridge()
    {
        string[] lines = Lines("station-probe-463.zip", "station-probe-463-v2.csv");
        string[] header = lines[0].Split(',');
        int Column(string name) => Array.IndexOf(header, name) is var at and >= 0 ? at
            : throw new CheckFailedException($"The capture has no column \"{name}\".");
        (int kindColumn, int leftColumn, int probeColumn, int gapColumn, int activatedColumn) =
            (Column("kind"), Column("left"), Column("probe"), Column("gap"), Column("activated"));
        string[][] cases = [.. lines.Skip(1).Select(line => line.Split(','))];
        Expect.Equal(120, cases.Length);
        string[] scenes = ["map_station", "energy_station", "missile_station"];
        using var assets = new GlitchAssets();
        var rooms = new Dictionary<(int Kind, bool Left), GlitchRoom>();
        var failures = new List<string>();
        foreach (string[] row in cases)
        {
            (int kind, bool left, bool feels, int gap) =
                (int.Parse(row[kindColumn]), row[leftColumn] == "1", row[probeColumn] == "1", int.Parse(row[gapColumn]));
            if (!rooms.TryGetValue((kind, left), out GlitchRoom? room))
            {
                room = rooms[(kind, left)] = GlitchRoom.Open($"station_probe_{kind}_{left}", 16, 16, (_, down) => down == 10) with
                {
                    Furnishing = () =>
                    {
                        var station = ResourceLoader.Load<PackedScene>($"res://game/objects/station/{scenes[kind]}.tscn").Instantiate<Engine.World.Objects.Station>();
                        station.Position = PixelPosition.FromWhole(left ? 112 - station.Size.X : 144, 128);
                        return [station];
                    },
                };
            }

            var at = PixelPosition.FromWhole(left ? 117 + gap : 139 - gap, 139);
            Facing facing = left ? Facing.Left : Facing.Right;
            using var play = new GlitchPlay(room, at, facing, assets: assets);
            Samus samus = play.Samus;
            samus.Inventory.Grant(Equipment.MorphBall);
            // As the probe's: 50 of 99 energy and none of 5 missiles, so that each refill has something to fill.
            samus.Inventory.SetCapacity(Amounts.Energy, 99);
            samus.Inventory.Restore(Amounts.Energy, 50);
            samus.Inventory.SetCapacity(Amounts.Missiles, 5);
            samus.Inventory.Restore(Amounts.Missiles, 0);
            if (feels)
            {
                void Spin()
                {
                    samus.Position = at;
                    samus.Facing = facing;
                    samus.Velocity = PixelVelocity.Zero;
                    samus.FallFromRest();
                }

                // The spin has had its first update, on which it looks for no wall, and is set where she stood.
                samus.ChangeState(new SpinJumpingState());
                Spin();
                play.Step();
                Spin();
                GameAction away = left ? GameAction.Right : GameAction.Left;
                play.HoldAlready(away);
                play.Step(away);
            }
            else
            {
                GameAction toward = left ? GameAction.Left : GameAction.Right;
                for (int update = 0; samus.State is not UsingStationState && Math.Abs(samus.Position.X.Whole - at.X.Whole) < 8; update++)
                {
                    if (update == 120)
                        throw new CheckFailedException($"kind {kind} left {left} gap {gap}: she neither ran 8 pixels nor started the station in 120 updates");
                    play.Step(toward);
                }
            }

            bool started = samus.State is UsingStationState, expected = row[activatedColumn] == "1";
            if (started != expected)
                failures.Add($"{scenes[kind]} {(left ? "left" : "right")} {(feels ? "felt" : "run into")} gap {gap}: started {started}, expected {expected}");
        }

        Expect.Equal(0, failures.Count, string.Join("; ", failures.Take(12)));
    }

    /// <summary>
    /// A save station is started by standing on its block, centred over it, and not by the fitting of a standing
    /// body that reaches it: Classic's save station probe (#463, its native capture <c>save-probe-463.zip</c>, 80
    /// cases). Samus at 136 across, centred, or 132, at one of 10 gaps above the save block, on an even or an odd
    /// update. The probe moved her down by 7 pixels (<c>$94:9763</c>) or called the fitting's probe of a body moving
    /// down (<c>$94:96AB</c>), in the standing pose. Where its move or probe did not reach the block (gaps 8 and 9),
    /// she falls from rest above it for an update, and starts nothing. Where its move reached it, she stands on the
    /// block, and starts the station where the probe's move did, centred; the cartridge's trigger takes her place
    /// less 8 in the block's column (<c>$84:B590</c>), which the game's station, 16 wide from the block's middle,
    /// is. Where its fitting's probe reached it, she stands up from a crouch on the block, and starts nothing on the
    /// update she stands, as the fitting of her standing body is all that reaches the block on it. The room is the
    /// probe's, 16 blocks square, the save block in row 10 of column 8 and a floor along row 10.
    /// </summary>
    [Check]
    public void SaveStationsStartOnlyFromAStandAsOnTheCartridge()
    {
        string[] lines = Lines("save-probe-463.zip", "save-probe-463-v1.csv");
        string[] header = lines[0].Split(',');
        int Column(string name) => Array.IndexOf(header, name) is var at and >= 0 ? at
            : throw new CheckFailedException($"The capture has no column \"{name}\".");
        (int probeColumn, int centreColumn, int gapColumn, int parityColumn, int collisionColumn, int activatedColumn) =
            (Column("probe"), Column("center"), Column("gap"), Column("parity"), Column("collision"), Column("activated"));
        string[][] cases = [.. lines.Skip(1).Select(line => line.Split(','))];
        Expect.Equal(80, cases.Length);
        using var assets = new GlitchAssets();
        GlitchRoom room = GlitchRoom.Open("save_probe", 16, 16, (_, down) => down == 10) with
        {
            Furnishing = () =>
            {
                var station = ResourceLoader.Load<PackedScene>("res://game/objects/station/save_station.tscn").Instantiate<Engine.World.Objects.Station>();
                station.Position = PixelPosition.FromWhole(8 * 16 + 8, 10 * 16 - station.Size.Y);
                return [station];
            },
        };
        var failures = new List<string>();
        foreach (string[] row in cases)
        {
            (bool fitting, bool centred, int gap, int parity, bool reached) =
                (row[probeColumn] == "1", row[centreColumn] == "1", int.Parse(row[gapColumn]), int.Parse(row[parityColumn]), row[collisionColumn] == "1");
            int x = centred ? 136 : 132;
            // Play begins away from the block, where an update played to bring the clock to the case's parity meets nothing.
            using var play = new GlitchPlay(room, PixelPosition.FromWhole(40, 40), Facing.Right, assets: assets);
            Samus samus = play.Samus;
            samus.Inventory.Grant(Equipment.MorphBall);
            if (play.Session.Clock.Updates % 2 != parity)
                play.Step();
            // The station starts by asking whether to save, and play gives way to the question.
            bool asked = false;
            bool Asked() => asked |= play.Session.Mode is not Engine.Core.PlayingMode;
            bool started;
            if (!reached)
            {
                // Her feet where the probe's were, 160 less the gap, in the air.
                samus.ChangeState(new FallingState());
                samus.Position = PixelPosition.FromWhole(x, 160 - gap - samus.HalfHeight);
                samus.FallFromRest();
                play.Step();
                started = Asked();
            }
            else if (!fitting)
            {
                samus.ChangeState(new StandingState());
                samus.Position = PixelPosition.FromWhole(x, 160 - samus.HalfHeight);
                for (int update = 0; update < 3 && !Asked(); update++)
                    play.Step();
                started = Asked();
            }
            else
            {
                samus.ChangeState(new StandingState());
                samus.Position = PixelPosition.FromWhole(x, 160 - samus.HalfHeight);
                samus.ChangeState(new CrouchingState());
                play.Step();
                started = false;
                for (int update = 0; update < 30 && samus.State is not StandingState; update++)
                {
                    play.Step(GameAction.Up);
                    started |= Asked();
                }

                Expect.True(samus.State is StandingState, $"she stands up from the crouch (gap {gap}, centred {centred})");
            }

            bool expected = row[activatedColumn] == "1";
            if (started != expected)
                failures.Add($"{(fitting ? "fitting" : "move")} centred {centred} gap {gap} parity {parity}: started {started}, expected {expected}");
        }

        Expect.Equal(0, failures.Count, string.Join("; ", failures.Take(12)));
    }

    /// <summary>
    /// A Chozo statue's hand takes the ball that comes down onto it, facing right or with the spring ball either way,
    /// once what the statue waits for has happened, and not the plain ball facing left; and not by the fitting of the
    /// ball's body as she curls up on it: Classic's Chozo hand probe (#463, its native capture <c>hand-probe-463.zip</c>,
    /// 32 cases). Lower Norfair's statue, which waits for the Space Jump, and the Wrecked Ship's, which waits for
    /// Phantoon's defeat, each with that done or not, and the ball facing right or left, plain or the spring ball's. The
    /// probe moved the ball down onto the hand's block (<c>$94:9763</c>): here the ball rests on the hand and the room
    /// plays three updates, and the statue takes her where the cartridge's hand did, Lower Norfair's lowering its acid.
    /// The probe called the fitting's probe of a body moving down (<c>$94:96AB</c>), which took nothing: here she
    /// crouches on the hand and curls up, the ball's body fitted onto the hand as the curl begins, and nothing takes
    /// her while she curls. The ball's own press as the curl ends is the move's, and takes her where it may, as the
    /// full playthrough's curl on Lower Norfair's hand shows. Lower Norfair's hand lies under power bomb blocks, which a
    /// power bomb clears first, as the movies' did, with those about it. The rooms are the game's.
    /// </summary>
    [Check]
    public void ChozoHandsTakeABallThatComesDownAsOnTheCartridge()
    {
        string[] lines = Lines("hand-probe-463.zip", "hand-probe-463-v1.csv");
        string[] header = lines[0].Split(',');
        int Column(string name) => Array.IndexOf(header, name) is var at and >= 0 ? at
            : throw new CheckFailedException($"The capture has no column \"{name}\".");
        (int shipColumn, int probeColumn, int poseColumn, int eligibleColumn, int parameterColumn, int eventColumn) =
            (Column("ship"), Column("probe"), Column("poseIndex"), Column("eligible"), Column("parameter"), Column("event"));
        string[][] cases = [.. lines.Skip(1).Select(line => line.Split(','))];
        Expect.Equal(32, cases.Length);
        var failures = new List<string>();
        foreach (string[] row in cases)
        {
            (bool ship, bool fitting, int pose, bool eligible) =
                (row[shipColumn] == "1", row[probeColumn] == "1", int.Parse(row[poseColumn]), row[eligibleColumn] == "1");
            // The probe's poses: the ball facing right ($1D) and left ($41), and the spring ball's facing right ($79) and left ($7A).
            (Facing facing, bool spring) = pose switch
            {
                0 => (Facing.Right, false),
                1 => (Facing.Left, false),
                2 => (Facing.Right, true),
                _ => (Facing.Left, true),
            };
            using var play = new GlitchPlay(ship ? "res://game/rooms/wrecked_ship/bowling_alley.tscn" : "res://game/rooms/norfair/acid_statue.tscn",
                PixelPosition.FromWhole(40, 40), facing);
            Samus samus = play.Samus;
            Game.Enemies.ChozoStatue statue = play.Room.Enemies.OfType<Game.Enemies.ChozoStatue>().Single();
            PixelRect hand = statue.GetNode<Engine.Collision.Collider>("Hand").RoomRect;
            // Lower Norfair's hand lies among power bomb blocks, about it and above it, which the movies' power bomb
            // cleared before she climbed onto it.
            var cleared = new PixelRect(hand.Left - 64, hand.Top - 64, 160, 128);
            play.Room.Terrain.TakeHit(new Hit(0, HitSide.Player, new HitKind(HitKinds.PowerBomb)), cleared, atOnce: true);
            play.Step();
            Expect.False(play.Room.Terrain.IsSolidIn(new PixelRect(hand.Left, hand.Top - 32, hand.Width, 48), Engine.Collision.SlopeTreatment.Wall),
                "nothing of the room's own fills the hand or the place above it");
            samus.Inventory.Grant(Equipment.MorphBall);
            if (spring)
                samus.Inventory.Grant(Equipment.SpringBall);
            if (eligible && ship)
                play.Session.Progress.Record("phantoon_defeated");
            else if (eligible)
                samus.Inventory.Grant(Equipment.SpaceJump);
            samus.Facing = facing;
            bool taken;
            if (!fitting)
            {
                samus.ChangeState(new CrawlingState());
                samus.Position = PixelPosition.FromWhole(hand.Left + hand.Width / 2, hand.Top - samus.HalfHeight);
                samus.Velocity = PixelVelocity.Zero;
                for (int update = 0; update < 3; update++)
                    play.Step();
                taken = samus.State is HeldState;
            }
            else
            {
                samus.ChangeState(new StandingState());
                samus.Position = PixelPosition.FromWhole(hand.Left + hand.Width / 2, hand.Top - samus.HalfHeight);
                samus.Velocity = PixelVelocity.Zero;
                samus.ChangeState(new CrouchingState());
                play.Step();
                Expect.True(samus.State is CrouchingState && samus.BodyRect.Bottom == hand.Top, $"she crouches on the hand (ship {ship}, pose {pose})");
                for (int update = 0; update < 40 && samus.State is not CrawlingState and not HeldState; update++)
                    play.Step(update % 2 == 0 ? [GameAction.Down] : []);
                Expect.True(samus.State is CrawlingState or HeldState, $"she curls up into the ball on the hand (ship {ship}, pose {pose})");
                Expect.Equal(hand.Top, samus.BodyRect.Bottom);
                // Taken while she curled is held from the curl; one held as the ball is taken by the ball's own press.
                taken = samus.State is HeldState { Was: not CrawlingState };
            }

            bool lowered = !ship && play.Session.Progress.Has("lower_norfair_acid_lowered");
            string actual = $"{(taken ? "taken" : "not")},{(lowered ? "lowered" : "not")}";
            string expected = $"{(row[parameterColumn] == "0001" ? "taken" : "not")},{(row[eventColumn] == "1" ? "lowered" : "not")}";
            if (actual != expected)
                failures.Add($"{(ship ? "Wrecked Ship" : "Lower Norfair")} {(fitting ? "curl" : "rest")} pose {pose} eligible {eligible}: {actual}, expected {expected}");
        }

        Expect.Equal(0, failures.Count, string.Join("; ", failures.Take(12)));
    }

    /// <summary>
    /// Plays the cases of one of Classic's wall check probes at the check's own distance: at one of 17 gaps from the
    /// block in row 8 of column 6 (9 when she faces right), with a solid block over or under it or neither, at three
    /// parts of a pixel across, as <see cref="FeelTowardTheBlock"/> plays them. What stands on the block (<paramref name="furnish"/>) is
    /// reached, as <paramref name="reached"/> reads it after the update, where the probe's <paramref name="column"/> is
    /// not nought. The probes called the check alone (<c>$94:967F</c>) at distances from 1 to 9; play calls it only at
    /// 8 (<c>Samus_WallJumpCheck</c> with <c>$90:9E9F</c>), so the other distances are not reached. The room is the
    /// probes', 16 blocks square.
    /// </summary>
    private static void RunWallCheckReach(string zip, string entry, string what, string column, Func<GlitchRoom, int, GlitchRoom> furnish, Func<Samus, bool> reached)
    {
        string[] lines = Lines(zip, entry);
        string[] header = lines[0].Split(',');
        int Column(string name) => Array.IndexOf(header, name) is var at and >= 0 ? at
            : throw new CheckFailedException($"The capture has no column \"{name}\".");
        (int leftColumn, int gapColumn, int blockerColumn, int fractionColumn, int distanceColumn, int reachedColumn) =
            (Column("left"), Column("gap"), Column("blocker"), Column("fraction"), Column("distance"), Column(column));
        string[][] cases = [.. lines.Skip(1).Select(line => line.Split(',')).Where(cells => cells[distanceColumn] == "8")];
        Expect.Equal(306, cases.Length);
        using var assets = new GlitchAssets();
        var rooms = new Dictionary<(bool Left, int Blocker), GlitchRoom>();
        var failures = new List<string>();
        foreach (string[] row in cases)
        {
            (bool left, int gap, int blocker, int fraction) =
                (row[leftColumn] == "1", int.Parse(row[gapColumn]), int.Parse(row[blockerColumn]), int.Parse(row[fractionColumn]));
            if (!rooms.TryGetValue((left, blocker), out GlitchRoom? room))
                room = rooms[(left, blocker)] = furnish(WallCheckRoom($"wall_check_{what}", left, blocker), WallCheckColumn(left));
            using GlitchPlay play = FeelTowardTheBlock(room, assets, left, gap, fraction);
            bool met = reached(play.Samus), expected = row[reachedColumn] != "0000";
            if (met != expected)
                failures.Add($"left {left} gap {gap} blocker {blocker} fraction {fraction}: the {what} reached {met}, expected {expected}");
        }

        Expect.Equal(0, failures.Count, string.Join("; ", failures.Take(12)));
    }

    /// <summary>The column of the wall check probes' block: 6 to her left, 9 to her right.</summary>
    private static int WallCheckColumn(bool left) => left ? 6 : 9;

    /// <summary>
    /// The wall check probes' room, 16 blocks square, with a solid block over the probes' block (<paramref name="blocker"/>
    /// 1), under it (2) or neither (0).
    /// </summary>
    private static GlitchRoom WallCheckRoom(string name, bool left, int blocker) =>
        GlitchRoom.Open($"{name}_{left}_{blocker}", 16, 16, (across, down) =>
            blocker != 0 && across == WallCheckColumn(left) && down == (blocker == 1 ? 7 : 9));

    /// <summary>
    /// Plays a wall check probe's case in <paramref name="room"/>: after <paramref name="earlierUpdates"/> updates of
    /// the room, a spin falling from rest has its first update, on which it looks for no wall, and is set where the
    /// probe's Samus was, at <paramref name="gap"/> from the block, at no part of a pixel across (<paramref name="fraction"/>
    /// 0), half (1) or all but one 65536th (2), at height 136 and 0x3456 of a pixel; then the way away from the block is
    /// held for one update, on which the spin feels toward it for a wall. The play is the caller's to read and dispose of.
    /// </summary>
    private static GlitchPlay FeelTowardTheBlock(GlitchRoom room, GlitchAssets assets, bool left, int gap, int fraction, int earlierUpdates = 0)
    {
        var at = new PixelPosition(Pixels.FromParts(left ? 117 + gap : 139 - gap, fraction == 0 ? 0 : fraction == 1 ? 0x8000 : 0xFFFF),
            Pixels.FromParts(136, 0x3456));
        Facing facing = left ? Facing.Left : Facing.Right;
        var play = new GlitchPlay(room, at, facing, assets: assets);
        Samus samus = play.Samus;
        samus.Inventory.Grant(Equipment.MorphBall);
        for (int update = 0; update < earlierUpdates; update++)
            play.Step();
        void Spin()
        {
            samus.Position = at;
            samus.Facing = facing;
            samus.Velocity = PixelVelocity.Zero;
            samus.FallFromRest();
        }

        samus.ChangeState(new SpinJumpingState());
        Spin();
        play.Step();
        Spin();
        GameAction away = left ? GameAction.Right : GameAction.Left;
        play.HoldAlready(away);
        play.Step(away);
        return play;
    }

    /// <summary>Whether she met a door on the update just played: in a synthetic room, one is noted, and its passage begun none.</summary>
    private static (string Column, Func<Samus, string> Actual) DoorMet { get; } =
        ("door", samus => samus.Room.ExitEntered is not null ? "met" : "none");

    /// <summary>
    /// The door probes' spin jump: in the air at <paramref name="at"/>, falling from rest, at 1.25 across the way she
    /// faces and slowing, with an extra speed of twice <paramref name="speed"/>, the jump and the way ahead held into it.
    /// With her run's <paramref name="momentum"/> the extra speed goes on as her dash beside the slowing speed; without,
    /// it slows with it.
    /// </summary>
    private static void SeedMovingSpin(GlitchPlay play, Samus samus, PixelPosition at, bool left, int speed, bool momentum)
    {
        samus.Inventory.Grant(Equipment.MorphBall);
        samus.Inventory.Grant(Equipment.SpeedBooster);
        samus.EndBoost();
        samus.ChangeState(new SpinJumpingState(SpinJumpingState.Start.FromGround));
        samus.Position = at;
        samus.FallFromRest();
        samus.Velocity = new PixelVelocity(Signed(Pixels.FromParts(1, 0x4000), left), Pixels.Zero);
        samus.BeGivenDash(Pixels.FromWhole(speed * 2));
        if (!momentum)
            samus.FoldDash();
        samus.Steering = Steering.Unsteered;
        samus.HasMomentum = momentum;
        play.HoldAlready(GameAction.Jump, left ? GameAction.Left : GameAction.Right);
    }

    /// <summary>
    /// <paramref name="room"/> with a door on <paramref name="width"/> blocks from <paramref name="column"/> in
    /// <paramref name="row"/>, as the probes' door blocks: it leads back into the room, which no check plays on to.
    /// </summary>
    private static GlitchRoom WithDoor(GlitchRoom room, int column, int row, int width) => room with
    {
        Furnishing = () => [new Door
        {
            Name = "Door", Position = new Vector2(column * 16, row * 16), Size = new Vector2I(width * 16, 16),
            LeadsToRoom = GlitchRoom.ScenePath, LeadsToExit = "Door",
        }],
    };

    /// <summary>
    /// The ball in the air inside spike air with a shine stored, struck by it, the jump pressed on update 0, 1 or 2 to
    /// stand in the knockback, and again on one of updates 6 to 12 as the knockback runs out: her place, the part of a
    /// pixel of her height and her energy match the original CPU's every update of 15. The probe's ball was the ground's,
    /// with no ground under it: the check's stands on a floor in that block and curls there, and the block is spike air
    /// from its first update. The jump on update 9 after a
    /// stand on 1 or 2 keeps the Shinespark Suit; on 8 it winds a shinespark up, and on 10 it has missed: Classic's spike
    /// Shinespark Suit (#435, its capture <c>spike-suit-435.zip</c>, entry <c>spike-suit.csv</c>, 21 cases). The room is
    /// the probe's, 32 blocks by 32 and empty but for the spike air she starts in, at (200, 166).
    /// </summary>
    [Check(SplitsCases = true)]
    public void SpikeShinesparkSuitsMatchTheCartridge()
    {
        // The block she starts in holds a floor under her ball as she curls, and is spike air from her first update.
        const string Spike = "spike";
        (int column, int row) = (200 / 16, 166 / 16);
        var room = new GlitchRoom("spike_suit", [.. Enumerable.Range(0, 32).Select(at =>
            string.Concat(Enumerable.Range(0, 32).Select(across => at == row && across == column ? 'g' : '.')))])
        {
            Tiles = new Dictionary<char, Dictionary<string, object>>
            {
                ['x'] = new() { ["kind"] = "block", ["block"] = "blocks/spike_air_damaging_spike_air.json" },
                ['g'] = GlitchRoom.Slope([.. Enumerable.Repeat((166 + 7) % 16, 16)], 256, mirrored: false),
            },
            Patches = new Dictionary<string, (int Column, int Row, IReadOnlyList<string> Rows)> { [Spike] = (column, row, ["x"]) },
        };
        var run = new CaptureRun { Parts = false };
        RunPositionMatrix("spike-suit-435.zip", "spike-suit.csv", 21, ["unmorph", "launch"], run, (key, recorded) =>
            (room, PixelPosition.FromWhole(200, 173 - 21), false, (play, samus) =>
            {
                samus.Inventory.Grant(Equipment.MorphBall);
                samus.Inventory.Grant(Equipment.SpeedBooster);
                samus.Inventory.SetCapacity(Amounts.Energy, 199);
                samus.Inventory.Fill(Amounts.Energy);

                // The probe's ball is the ground's (its movement type 4) with no ground under it, as a ball is for the
                // update it has just lost its ground: it curls on a floor that then becomes the spike air, so its first
                // move is the ground's press, which finds nothing.
                samus.ChangeState(new CrawlingState());
                Expect.Equal(166, samus.Position.Y.Whole);
                play.Room.Terrain.ApplyPatch(Spike);
                samus.Velocity = PixelVelocity.Zero;
                samus.StoreShine();
            }, (play, frame) => recorded.Held(frame)),
            ("ysub", samus => Hex(samus.Position.Y.Fraction)),
            ("health", samus => Hex(samus.Inventory.Amount(Amounts.Energy))));
    }

    /// <summary>
    /// The spike Shinespark Suit's start of <see cref="SpikeShinesparkSuitsMatchTheCartridge"/> in a room all spike air
    /// and all under water, the jump pressed on update 1 to stand; after 6 to 12 updates her energy gone with 60 in
    /// her reserve tanks, which refill her, the hurt's counts running on through it; and the jump pressed again 4 to 8
    /// updates after: her place, the part of a pixel of her height, her energy and her reserve match the original CPU's
    /// on every update of 25: Classic's underwater Reserve Shinespark Suit (#435, its capture
    /// <c>spike-suit-435.zip</c>, entry <c>underwater-reserve.csv</c>, 35 cases). The probe emptied her energy and
    /// locked her for the refill between two updates; the check empties it as the probe's last update before the lock
    /// begins, and the game finds it gone once she has moved on that update, as when a hit empties it. The probe's first
    /// update is the refill's last, which the game plays whole as the cartridge does.
    /// </summary>
    [Check]
    public void UnderwaterReserveShinesparkSuitsMatchTheCartridge()
    {
        string[] lines = Lines("spike-suit-435.zip", "underwater-reserve.csv");
        string[] header = lines[0].Split(',');
        int Column(string name) => Array.IndexOf(header, name) is var at and >= 0 ? at
            : throw new CheckFailedException($"The capture has no column \"{name}\".");
        (int frameColumn, int xColumn, int yColumn, int ysubColumn, int healthColumn, int reserveColumn) =
            (Column("frame"), Column("x"), Column("y"), Column("ysub"), Column("health"), Column("reserve"));

        // Every block spike air; the one she starts in holds a floor under her ball as she curls (see the spike suit).
        const string Spike = "spike";
        (int column, int row) = (200 / 16, 166 / 16);
        var room = new GlitchRoom("spike_suit_reserve", [.. Enumerable.Range(0, 32).Select(at =>
            string.Concat(Enumerable.Range(0, 32).Select(across => at == row && across == column ? 'g' : 'x')))])
        {
            Tiles = new Dictionary<char, Dictionary<string, object>>
            {
                ['x'] = new() { ["kind"] = "block", ["block"] = "blocks/spike_air_damaging_spike_air.json" },
                ['g'] = GlitchRoom.Slope([.. Enumerable.Repeat((166 + 7) % 16, 16)], 256, mirrored: false),
            },
            Patches = new Dictionary<string, (int Column, int Row, IReadOnlyList<string> Rows)> { [Spike] = (column, row, ["x"]) },
            Liquid = ("liquids/water.json", 0),
        };
        var cases = lines.Skip(1).Select(line => line.Split(',')).GroupBy(cells => (Freeze: int.Parse(cells[0]), Launch: int.Parse(cells[1]))).ToList();
        Expect.Equal(35, cases.Count);
        using var assets = new GlitchAssets();
        var failures = new List<string>();
        foreach (var group in cases)
        {
            (int freeze, int launch) = group.Key;
            string label = $"case {freeze},{launch}";

            using var play = new GlitchPlay(room, PixelPosition.FromWhole(200, 173 - 21), Facing.Right, assets: assets);
            Samus samus = play.Samus;
            samus.Inventory.Grant(Equipment.MorphBall);
            samus.Inventory.Grant(Equipment.SpeedBooster);
            samus.Inventory.Grant(Equipment.ReserveTank);
            samus.Inventory.SetCapacity(Amounts.Energy, 199);
            samus.Inventory.Fill(Amounts.Energy);
            samus.Inventory.SetCapacity(Amounts.ReserveEnergy, 100);
            samus.ChangeState(new CrawlingState());
            Expect.Equal(166, samus.Position.Y.Whole);
            play.Room.Terrain.ApplyPatch(Spike);
            samus.Velocity = PixelVelocity.Zero;
            samus.StoreShine();
            // Her energy gone, of 99 at most, with 60 in the tanks, as the probe's last update before its lock begins:
            // the game finds it gone once she has moved on that update, as when a hit empties it, and the refill holds
            // her from then. Its last update, which the game plays whole, is the probe's first after its lock.
            for (int frame = 0; frame < freeze; frame++)
            {
                if (frame == freeze - 1)
                {
                    samus.Inventory.SetCapacity(Amounts.Energy, 99);
                    samus.Inventory.Restore(Amounts.Energy, 0);
                    samus.Inventory.Restore(Amounts.ReserveEnergy, 60);
                }

                play.Step(frame == 1 ? [GameAction.Jump] : []);
            }

            Expect.True(samus.State is RefillingFromReservesState, $"{label}: the refill holds her once her energy is found gone");
            play.HoldAlready();
            string[][] rows = [.. group];
            for (int update = 0; samus.State is RefillingFromReservesState; update++)
            {
                if (update == 200)
                    throw new CheckFailedException($"{label}: the refill did not end.");
                play.Step(launch == 0 ? [GameAction.Jump] : []);
            }

            foreach (string[] fields in rows)
            {
                int frame = int.Parse(fields[frameColumn]);
                if (frame > 0)
                    play.Step(frame == launch ? [GameAction.Jump] : []);
                string actual = $"{Hex(samus.Position.X.Whole)},{Hex(samus.Position.Y.Whole)},{Hex(samus.Position.Y.Fraction)}," +
                    $"{Hex(samus.Inventory.Amount(Amounts.Energy))},{Hex(samus.Inventory.Amount(Amounts.ReserveEnergy))}";
                string expected = $"{fields[xColumn]},{fields[yColumn]},{fields[ysubColumn]},{fields[healthColumn]},{fields[reserveColumn]}";
                if (actual != expected)
                {
                    failures.Add($"{label} frame {frame}: x,y,ysub,health,reserve expected {expected}, got {actual}, " +
                        $"in {samus.State.GetType().Name}, moving {samus.Velocity.X},{samus.Velocity.Y}, " +
                        $"{(samus.Thrown is { } carrying ? $"thrown for {carrying.UpdatesLeft} more" : "not thrown")}");
                    break;
                }
            }
        }

        if (failures.Count > 0)
            throw new CheckFailedException($"{failures.Count} cases differ: {string.Join("; ", failures)}.");
    }

    /// <summary>
    /// The ball rolling at three with a dash of two and its run's momentum, either way, into each of the eight kinds of
    /// bomb block a pixel ahead, with no boost, a boost three stages on, or the full boost: after an update her place,
    /// her speed across and dash, whether the block stands and her boost match the original CPU's. The full boost rolls
    /// through the block and breaks it, keeping everything; short of it she is stopped against it, her speed and boost
    /// gone: Classic's speedball block contact (#470, its native capture <c>speedball-block-470.zip</c>, 48 cases).
    /// </summary>
    [Check]
    public void SpeedballBlockContactsMatchTheCartridge() =>
        RunSpeedballContacts("speedball-block-470.csv", 48,
        [
            "bomb_block_respawning_break1x1", "bomb_block_respawning_break2x1", "bomb_block_respawning_break1x2", "bomb_block_respawning_break2x2",
            "bomb_block_permanent_break1x1", "bomb_block_permanent_break2x1", "bomb_block_permanent_break1x2", "bomb_block_permanent_break2x2",
        ]);

    /// <summary>
    /// The same roll into each of nineteen kinds of tile: air, solid ground, the speed blocks, shot blocks, the grapple's
    /// anchor, a bomb block, and the tiles whose reaction the cartridge skips. Air lets her through at every stage,
    /// keeping her speed; the speed blocks and the bomb block give way to the full boost alone; the rest stop her:
    /// Classic's speedball block families (#470, its native capture <c>speedball-families-470-v2.csv</c>, 114 cases).
    /// Nine of the probe's kinds are in no room of the cartridge's, so the game has no such tile and they are not
    /// played: the air a bomb breaks (type 7 with a reaction, eight kinds) and the shot block that only a power bomb
    /// breaks and that grows back. The air whose reaction is skipped is air to the game, and the solid tile whose
    /// reaction is skipped is solid ground.
    /// </summary>
    [Check]
    public void SpeedballBlockFamiliesMatchTheCartridge() =>
        RunSpeedballContacts("speedball-families-470-v2.csv", 60,
        [
            ".", null, "#", "special_respawning_speed_block", "shot_block_respawning_break1x1", null,
            "shot_block_permanent_power_bomb_block", "grapple_anchor", "bomb_block_respawning_break1x1",
            null, null, null, null, null, null, null, ".", "#", "special_permanent_speed_block",
        ]);

    /// <summary>
    /// Plays one of Classic's speedball contact captures (#470), each of its rows a roll into the tile
    /// <paramref name="tiles"/> names by the row's index: a block kind, "." for air or "#" for solid ground, or null for
    /// a kind the game has none of, whose rows are not played. The room is the probe's, 16 blocks by 32 with a floor
    /// along row 16, the tile in row 15, column 8 (7 leftward). The probe ran the ball's movement once, with no input;
    /// the game's ball, asked nothing, would stop, so the way ahead is held. The game's boost is full or not: the
    /// probe's boost three stages on is played as none. A tile is broken when the probe's level word lost its kind.
    /// </summary>
    private static void RunSpeedballContacts(string capture, int played, string?[] tiles)
    {
        string[] lines = Lines("speedball-block-470.zip", capture);
        string[] header = lines[0].Split(',');
        int Column(string name) => Array.IndexOf(header, name) is var at and >= 0 ? at
            : throw new CheckFailedException($"The capture has no column \"{name}\".");
        (int leftColumn, int btsColumn, int stageColumn, int xColumn, int yColumn, int baseColumn, int extraColumn, int levelColumn, int boostColumn) =
            (Column("left"), Column("bts"), Column("stage"), Column("x"), Column("y"), Column("base"), Column("extra"), Column("level"), Column("boost"));
        using var assets = new GlitchAssets();
        int cases = 0;
        var failures = new List<string>();
        foreach (string[] fields in lines.Skip(1).Select(line => line.Split(',')))
        {
            (bool left, int index, int stage) = (fields[leftColumn] == "1", int.Parse(fields[btsColumn]), int.Parse(fields[stageColumn]));
            if (tiles[index] is not { } tile)
                continue;
            int column = left ? 7 : 8;
            char mark = tile is "." or "#" ? tile[0] : 'B';
            var room = new GlitchRoom($"speedball_{index}_{left}", [.. Enumerable.Range(0, 32).Select(row =>
                string.Concat(Enumerable.Range(0, 16).Select(at => row == 16 ? '#' : row == 15 && at == column ? mark : '.')))])
            {
                Tiles = mark == 'B'
                    ? new Dictionary<char, Dictionary<string, object>> { ['B'] = new() { ["kind"] = "block", ["block"] = $"blocks/{tile}.json" } }
                    : new Dictionary<char, Dictionary<string, object>>(),
            };
            using var play = new GlitchPlay(room, PixelPosition.FromWhole(left ? 132 : 124, 235), left ? Facing.Left : Facing.Right, assets: assets);
            Samus samus = play.Samus;
            samus.Inventory.Grant(Equipment.MorphBall);
            samus.Inventory.Grant(Equipment.SpeedBooster);
            samus.ChangeState(new CrawlingState());
            // The probe's pose is the rolling ball's: the game's ball rolls once a way has been held, so it is rolled
            // one update far from the tile before it is put where the probe had it.
            GameAction forward = left ? GameAction.Left : GameAction.Right;
            samus.Position = PixelPosition.FromWhole(left ? 200 : 56, 249);
            play.HoldAlready(forward);
            play.Step(forward);
            samus.Position = PixelPosition.FromWhole(left ? 132 : 124, 249);
            samus.Velocity = new PixelVelocity(Signed(Pixels.FromWhole(3), left), Pixels.Zero);
            samus.BeGivenDash(Pixels.FromWhole(2));
            samus.HasMomentum = true;
            if (stage == 2)
                samus.BoostFully();
            else
                samus.EndBoost();
            var cell = new PixelRect(column * 16, 15 * 16, 16, 16);
            bool stoodBefore = play.Room.Terrain.IsSolidIn(cell, Engine.Collision.SlopeTreatment.Ignore);
            play.Step(forward);

            bool kept = play.Room.Terrain.IsSolidIn(cell, Engine.Collision.SlopeTreatment.Ignore) == stoodBefore;
            string actual = string.Join(",",
                $"{Hex(samus.Position.X.Whole)}{Hex(samus.Position.X.Fraction)}", $"{Hex(samus.Position.Y.Whole)}{Hex(samus.Position.Y.Fraction)}",
                $"{Hex(samus.Velocity.X.Abs().Whole)}{Hex(samus.Velocity.X.Abs().Fraction)}", $"{Hex(samus.DashSpeed.Whole)}{Hex(samus.DashSpeed.Fraction)}",
                kept ? "kept" : "broken", samus.IsBoosting ? "full" : "none");
            string expected = string.Join(",", fields[xColumn], fields[yColumn], fields[baseColumn], fields[extraColumn],
                fields[levelColumn].EndsWith("123", StringComparison.Ordinal) ? "kept" : "broken", fields[boostColumn] == "0400" ? "full" : "none");
            if (actual != expected)
                failures.Add($"case {(left ? 1 : 0)},{index},{stage}: x,y,speed,dash,tile,boost expected {expected}, got {actual}, in {samus.State.GetType().Name}");
            cases++;
        }

        Expect.Equal(played, cases, "the capture's cases played");
        if (failures.Count > 0)
            throw new CheckFailedException($"{failures.Count} cases differ: {string.Join("; ", failures)}.");
    }

    /// <summary>Her body's attack as the cartridge's contact word writes it: the speed boost's is 1, none 0.</summary>
    private static string BoostContact(Samus samus) =>
        samus.BodyPowers.Where(power => power.IsActive).Select(power => power.Name).SingleOrDefault() switch
        {
            null => "0000",
            "speed_boost" => "0001",
            "shinespark" => "0002",
            var other => throw new CheckFailedException($"Her body is the {other}'s attack, which the capture's contact word does not write."),
        };

    /// <summary>
    /// Falling at one and a half, carried across at 1.25 with an extra speed of nought to two, the ball taken at eight
    /// timings (or rolling on the ground for a ninth), the jump held or not: her place matches the original CPU's every
    /// update of 96: Classic's morph timing before a bounce (#449, its native capture <c>morph-timing-449.zip</c>, 144
    /// cases; its 96 falls seeded with momentum and an extra speed are not imported, a state no play reaches, the
    /// reachable run, jump and morph being <see cref="RunJumpMorphsMatchTheCartridge"/>). Each start is the state the
    /// probe seeded: the fall, or the rolling ball, her speed across and her dash.
    /// The check plays the input the probe recorded. The room is the probe's, 144 blocks by 80 with a floor along row
    /// 16 and walls at its ends.
    /// </summary>
    [Check(SplitsCases = true)]
    public void MorphTimingsMatchTheCartridge()
    {
        uint[] extras = [0, 0xC000, 0x14000, 0x20000];
        GlitchRoom room = GlitchRoom.Open("morph_timing", 144, 80, (column, row) => row == 16 || (row < 16 && column is 0 or 143));
        RunPositionMatrix("morph-timing-449.zip", "morph-timing-449-v2.csv", 144, 4, (key, recorded) =>
        {
            (bool left, bool grounded, int carry) = (key[0] == 1, key[1] == 8, key[2]);
            // A fall seeded with the momentum flag and an extra speed is one no fall of the game's play holds: those
            // cases are not imported (#4259).
            if (!grounded && carry != 0)
                return null;
            return (room, PixelPosition.FromWhole(512, 235), left, (play, samus) =>
            {
                samus.Inventory.Grant(Equipment.MorphBall);
                if (grounded)
                {
                    samus.ChangeState(new CrawlingState());
                    Expect.Equal(249, samus.Position.Y.Whole);
                }
                else
                {
                    samus.ChangeState(new FallingState());
                    samus.Position = PixelPosition.FromWhole(512, 180);
                }

                samus.Velocity = new PixelVelocity(Signed(Parts(0x14000), left), grounded ? Pixels.Zero : Parts(0x18000));
                if (carry != 0)
                    samus.BeGivenDash(Parts(extras[carry]));
            }, (play, frame) => recorded.Held(frame));
        });
    }

    /// <summary>
    /// Short chains of bombs laid from the ball at rest, with and without a low ceiling, the way taken or not: Classic's
    /// bomb jumps (#412, <c>bomb-chain-412.zip</c>, 72 cases).
    /// </summary>
    [Check(SplitsCases = true)]
    public void BombChainsMatchTheCartridge() => RunBombChain("bomb-chain-412.zip", "bomb-chain-412.csv", 72);

    /// <summary>Repeated bomb jumps at nine spacings (#412, <c>repeated-bomb-chain-412.zip</c>, 108 cases).</summary>
    [Check(SplitsCases = true)]
    public void RepeatedBombChainsMatchTheCartridge() => RunBombChain("repeated-bomb-chain-412.zip", "repeated-bomb-chain-412.csv", 108);

    /// <summary>Bomb jumps with the way pressed at their tops and the ball rolled on (#412, <c>horizontal-bomb-chain-412.zip</c>, 624 cases).</summary>
    [Check(SplitsCases = true)]
    public void HorizontalBombChainsMatchTheCartridge() => RunBombChain("horizontal-bomb-chain-412.zip", "horizontal-bomb-chain-412.csv", 624);

    /// <summary>Bomb jumps steered along a low ceiling (#412, <c>ceiling-steering-bomb-chain-412.zip</c>, 288 cases).</summary>
    [Check(SplitsCases = true)]
    public void CeilingSteeredBombChainsMatchTheCartridge() => RunBombChain("ceiling-steering-bomb-chain-412.zip", "ceiling-travel-bomb-chain-412-v2.csv", 288);

    /// <summary>Bomb jumps climbed by a second bomb laid at each top (#412, <c>ladder-bomb-chain-412.zip</c>, 60 cases).</summary>
    [Check(SplitsCases = true)]
    public void LadderBombChainsMatchTheCartridge() => RunBombChain("ladder-bomb-chain-412.zip", "ladder-bomb-chain-412.csv", 60);

    /// <summary>Three bombs laid at spacings across a bomb jump (#412, <c>triple-bomb-chain-412.zip</c>, 408 cases).</summary>
    [Check(SplitsCases = true)]
    public void TripleBombChainsMatchTheCartridge() => RunBombChain("triple-bomb-chain-412.zip", "triple-bomb-chain-412.csv", 408);

    /// <summary>
    /// A recorded run of bomb jumps along a low ceiling, both ways: her place matches the original CPU's every update
    /// of 600: Classic's ceiling bomb traversal (#412, <c>ceiling-traversal-bomb-412.zip</c>, 2 cases).
    /// </summary>
    [Check(SplitsCases = true)]
    public void CeilingBombTraversalsMatchTheCartridge() =>
        RunBombTraversal("ceiling-traversal-bomb-412.zip", "bomb-traversal-412-native.csv");

    /// <summary>
    /// As <see cref="CeilingBombTraversalsMatchTheCartridge"/>, the recorded run that misses its chain (#412,
    /// <c>ceiling-traversal-bomb-miss-412.zip</c>, 2 cases).
    /// </summary>
    [Check(SplitsCases = true)]
    public void MissedCeilingBombTraversalsMatchTheCartridge() =>
        RunBombTraversal("ceiling-traversal-bomb-miss-412.zip", "bomb-traversal-412-native-miss.csv");

    /// <summary>
    /// Plays one of Classic's bomb traversal captures: the ball at rest at (128, 249) with the Morph Ball and Bombs, the
    /// input the probe recorded, in the probe's room, 144 blocks by 80 with a ceiling along row 12 and a floor along row 16.
    /// </summary>
    private static void RunBombTraversal(string zip, string entry)
    {
        GlitchRoom room = GlitchRoom.Open("bomb_traversal", 144, 80, (column, row) => row is 12 or 16);
        RunPositionMatrix(zip, entry, 2, ["left"], (key, recorded) =>
            (room, PixelPosition.FromWhole(128, 235), key[0] == 1, (play, samus) =>
            {
                samus.Inventory.Grant(Equipment.MorphBall);
                samus.Inventory.Grant(Equipment.Bombs);
                samus.ChangeState(new CrawlingState());
                Expect.Equal(249, samus.Position.Y.Whole);
            }, (play, frame) => recorded.Held(frame)));
    }

    /// <summary>
    /// A bomb laid by the ball at rest, a stand out of the ball, a shot at one of 26 updates or none, and a curl into a
    /// low tunnel or not: her place matches the original CPU's every update of 100: Classic's shot animation holding a
    /// bomb jump off (#458, its native capture <c>shot-bomb-458.zip</c>, 208 cases). The check plays the input the probe
    /// recorded. The room is the probe's, 16 blocks by 32 with a ceiling along row 0, a floor along row 16, walls at its
    /// ends, and in the tunnel cases a ledge along row 14 over columns 9 to 14 (1 to 6 to the left).
    /// </summary>
    [Check(SplitsCases = true)]
    public void ShotsOverBombsMatchTheCartridge()
    {
        RunPositionMatrix("shot-bomb-458.zip", "shot-bomb-458-v3.csv", 208, 4, (key, recorded) =>
        {
            (bool left, bool tunnel) = (key[0] == 1, key[1] == 1);
            GlitchRoom room = GlitchRoom.Open($"shot_bomb_{left}_{tunnel}", 16, 32, (column, row) => row is 0 or 16 || (row < 16 && column is 0 or 15)
                || (tunnel && row == 14 && (left ? 15 - column : column) is >= 9 and < 15));
            return (room, PixelPosition.FromWhole(128, 235), left, (play, samus) =>
            {
                samus.Inventory.Grant(Equipment.MorphBall);
                samus.Inventory.Grant(Equipment.Bombs);
                samus.ChangeState(new CrawlingState());
                Expect.Equal(249, samus.Position.Y.Whole);
            }, (play, frame) => recorded.Held(frame));
        });
    }

    /// <summary>
    /// A bomb laid by the ball, then Samus standing over it, an enemy's shot touching her beside it at one of ten
    /// updates and the jump with the way behind from one of sixteen: her place matches the original CPU's every update
    /// of 100 as the bomb goes off under her hurt: Classic's bomb jump keeping the hurt pose (#413, its native capture
    /// <c>live-hurt-bomb-413.zip</c>, 320 cases). The probe laid the bomb by the ball's own shot on an update of its
    /// own, the bomb's first, as the check does, stood her over it, and ran the shot's contact on its update, which in play
    /// is the enemies' turn after her movement: the check lands the shot's hit as that update ends. The check plays the input the probe recorded.
    /// The room is the probe's, 16 blocks by 32 with a floor along row 16, a ceiling along row 0 and walls at its ends.
    /// </summary>
    [Check(SplitsCases = true)]
    public void HurtBombJumpsMatchTheCartridge()
    {
        GlitchRoom room = GlitchRoom.Open("live_hurt_bomb", 16, 32, (column, row) => row is 0 or 16 || (row < 16 && column is 0 or 15));
        RunPositionMatrix("live-hurt-bomb-413.zip", "live-hurt-bomb-413-v2.csv", 320, ["left", "contactFrame", "jumpFrame"], (key, recorded) =>
        {
            (bool left, int contact) = (key[0] == 1, key[1]);
            return (room, PixelPosition.FromWhole(128, 235), left, (play, samus) =>
            {
                samus.Inventory.Grant(Equipment.MorphBall);
                samus.Inventory.Grant(Equipment.Bombs);
                samus.ChangeState(new CrawlingState());
                Expect.Equal(249, samus.Position.Y.Whole);

                // The probe's ball laid the bomb by its shot on an update of its own, which was the bomb's first.
                play.Step(GameAction.Attack);
                Expect.Equal(1, play.Room.Projectiles.Count(projectile => projectile is Bomb));
                samus.ChangeState(new StandingState());
                samus.Position = PixelPosition.FromWhole(128, 235);
            }, (play, frame) =>
            {
                // The shot meets her in the enemies' turn, after her movement of its update: its hit lands as that
                // update ends, before the next.
                if (frame == contact + 1)
                {
                    Samus samus = play.Samus;
                    var at = PixelPosition.FromWhole(samus.Position.X.Whole + (left ? -8 : 8), samus.Position.Y.Whole);
                    samus.TakeHit(new Hit(20, HitSide.Enemies, HitKind.Contact) { At = at }, samus.Hurtbox);
                }
                return recorded.Held(frame);
            });
        });
    }

    /// <summary>
    /// Samus standing in the air, hurt by an enemy's shot in front of her, a bomb's blast at her middle on one of ten
    /// updates and the jump with the way behind held from one of sixteen: her place matches the original CPU's every
    /// update of 40: Classic's constructed check of the bomb jump keeping the hurt pose (#413, its native capture
    /// <c>hurt-bomb-413.zip</c>, 320 cases). The probe admitted the shot's hit and put her in the knockback on an update
    /// of its own that moved nothing: the check plays that update with the knockback asked, and undoes what it moved her. The
    /// probe made the bomb at her middle on its update, after her input was read and before she moved: the check lays a
    /// bomb there as the update before ends, with fuse enough to throw her on its first. The room is the probe's, 16
    /// blocks by 32 with a floor along row 16, a ceiling along row 0 and walls at its ends.
    /// </summary>
    [Check(SplitsCases = true)]
    public void ConstructedHurtBombJumpsMatchTheCartridge()
    {
        GlitchRoom room = GlitchRoom.Open("hurt_bomb", 16, 32, (column, row) => row is 0 or 16 || (row < 16 && column is 0 or 15));
        RunPositionMatrix("hurt-bomb-413.zip", "hurt-bomb-413.csv", 320, ["left", "bombFrame", "jumpFrame"], (key, recorded) =>
        {
            (bool left, int bombFrame) = (key[0] == 1, key[1]);
            return (room, PixelPosition.FromWhole(128, 160), left, (play, samus) =>
            {
                samus.Inventory.Grant(Equipment.MorphBall);
                samus.Inventory.Grant(Equipment.Bombs);
                samus.ChangeState(new FallingState());
                samus.Position = PixelPosition.FromWhole(128, 160);
                // The probe's knockback, of five updates from its set-up, moves her on six: the game's moves her on all
                // but one of its updates after the one it is entered on, which is the set-up update here.
                samus.KnockBack(left ? Facing.Left : Facing.Right, 7);
                play.Step();
                Expect.True(samus.State is KnockedBackState);
                samus.Position = PixelPosition.FromWhole(128, 160);
            }, (play, frame) =>
            {
                if (frame == bombFrame)
                {
                    Samus samus = play.Samus;
                    WeaponStats bomb = samus.Weapons.Named(Arsenal.Bomb);
                    ProjectileSettings settings = bomb.ShotsFor(samus.Inventory, charged: false)[0].Projectile;
                    samus.Weapons.Launch(samus, bomb, samus.Position, PixelVelocity.Zero, settings with { LastsUpdates = samus.Values.BombJumpFuseLeft + 1 });
                }

                return recorded.Held(frame);
            });
        });
    }

    /// <summary>
    /// Samus standing on a floor with the Charge Beam, the Morph Ball and bombs, charging from the start, crouching,
    /// curling and winding a bomb spread up with down held, and on update 100 the jump pressed with down and the attack
    /// held, with down let go, with the attack let go, or with no jump, and with Power Bombs selected the jump with down
    /// or the attack let go: her place, her charge, her bombs, each bomb's place and her Power Bombs match the original
    /// CPU's every update of 220, either way: Classic's grounded Bomb Spread into an unmorph (#414, its native
    /// transition probe, made again on the original CPU as <c>grounded-spread-414.zip</c>, 12 cases). Down let go with the
    /// jump spreads five bombs as she stands up and keeps no charge, which fly, bounce on the floor and burst, the one
    /// that lies under her throwing her nowhere; the attack let go clears the charge with no bombs; with both held the
    /// charge is kept through the unmorph. With Power Bombs selected the ball drops the charge on its first update and
    /// winds nothing up, as Classic's admission matrix found of the cartridge: no spread, and no Power Bomb either. The
    /// probe is Classic's, its 120 updates played on to 220, the bombs' places written, and two cases added with two
    /// Power Bombs selected. The probe's first updates set her down on the floor from
    /// the place it gave her, by a short fall and a landing: the check stands her there and compares from update 8, her
    /// first on the floor. The room is the probe's, 64 blocks
    /// by 64, with a floor four blocks deep along rows 32 to 35 over columns 24 to 39.
    /// </summary>
    [Check(SplitsCases = true)]
    public void GroundedBombSpreadsIntoAnUnmorphMatchTheCartridge()
    {
        GlitchRoom room = GlitchRoom.Open("grounded_spread", 64, 64, (column, row) => row is >= 32 and < 36 && column is >= 24 and < 40);
        RunBombSpreads("grounded-spread-414.zip", "grounded-spread-414.csv", 12, ["left", "scenario"], _ => room, (key, samus) =>
        {
            if (key[1] < 4)
                return;
            samus.Inventory.SetCapacity(Amounts.PowerBombs, 2);
            samus.Inventory.Fill(Amounts.PowerBombs);
            samus.Select(Amounts.PowerBombs);
        }, ("powerBombs", samus => Hex(samus.Inventory.Amount(Amounts.PowerBombs))));
    }

    /// <summary>
    /// Samus charging standing, crouching and curling as the grounded spread's probe has her, and from update 86 the ball
    /// held at (896, 512) in the air, over nothing or over a floor along row 40, with down and the attack held for 0, 1,
    /// 63, 64, 127, 128, 191 or 192 updates, then down let go, or kept past 192: her place, her charge, her bombs and
    /// each bomb's place match the original CPU's every update from 86 to 150 after down is let go, through their flight,
    /// their bounces on the floor or their fall, and their bursts: Classic's grounded Bomb Spread trajectory slice (#414,
    /// 18 cases), whose charged ball at (512, 512) never moved, made from play on the original CPU with the ball held
    /// where it was put before each update (<c>spread-held-414.zip</c>). The spread winds up no further than 192, held or
    /// not.
    /// </summary>
    [Check(SplitsCases = true)]
    public void HeldBombSpreadsMatchTheCartridge()
    {
        GlitchRoom bare = GlitchRoom.Open("held_spread", 64, 128, (column, row) => row is >= 32 and < 36 && column is >= 24 and < 40);
        GlitchRoom floored = GlitchRoom.Open("held_spread_floor", 64, 128,
            (column, row) => (row is >= 32 and < 36 && column is >= 24 and < 40) || (row == 40 && column is >= 48 and < 64));
        RunBombSpreads("spread-held-414.zip", "spread-held-414.csv", 18, ["floor", "hold", "keepDown"], key => key[0] == 1 ? floored : bare,
            (_, _) => { }, 86, (key, play, frame) =>
            {
                if (frame < 86)
                    return;
                play.Samus.Position = PixelPosition.FromWhole(896, 512);
                play.Samus.Velocity = PixelVelocity.Zero;
            });
    }

    /// <summary>
    /// The held spread of hold 1 over nothing, and on the update one of its five bombs reaches its throwing count, 8, the
    /// ball put 1 pixel left of it, on it or 1 pixel right of it, where the bomb lies once it has moved on that update: no
    /// bomb of a spread throws her, as the technique's page has it (https://wiki.supermetroid.run/Bomb_Spread). And its
    /// control: the ball at rest on the platform lays an ordinary bomb on update 30 and is put so beside it on the update
    /// its count reaches 8, which throws her left, straight up or right. Her place, her charge, her bombs and each bomb's
    /// place match the original CPU's from 8 to 12 updates after: Classic's spread overlap slice (#414, 18 cases), made
    /// from play on the original CPU (<c>spread-overlap-414.zip</c>).
    /// </summary>
    [Check(SplitsCases = true)]
    public void SpreadBombsThrowHerNowhereAsOnTheCartridge()
    {
        GlitchRoom bare = GlitchRoom.Open("held_spread", 64, 128, (column, row) => row is >= 32 and < 36 && column is >= 24 and < 40);
        RunBombSpreads("spread-overlap-414.zip", "spread-overlap-414.csv", 18, ["ordinary", "slot", "dx", "put", "putX", "putY"], _ => bare,
            (_, _) => { }, 8, (key, play, frame) =>
            {
                Samus samus = play.Samus;
                bool ordinary = key[0] == 1;
                // The control's ball rests on the platform from the start, where the probe set it.
                if (ordinary && frame == 0)
                {
                    samus.ChangeState(new CrawlingState());
                    samus.Position = PixelPosition.FromWhole(512, 505);
                }

                if (frame == key[3])
                    samus.Position = PixelPosition.FromWhole(key[4], key[5]);
                else if (!ordinary && frame >= 86)
                    samus.Position = PixelPosition.FromWhole(896, 512);
                else
                    return;
                samus.Velocity = PixelVelocity.Zero;
            });
    }

    /// <summary>
    /// Samus with the Charge Beam, the Morph Ball, bombs and two Power Bombs charging standing and curling, with nothing
    /// out, with a first spread's five bombs out as she stands, charges and curls again, or with a Power Bomb she laid
    /// as the ball out as she walks clear of it, charges and curls; then, with the Power Bombs chosen or not, asked one of
    /// four ways: down let go with the attack held; the attack let go with down held; or the attack let go as her curl
    /// begins, which keeps the charge, and pressed afresh on the update the curl completes, with down held or with down
    /// let go: her place, her charge, her bombs and each bomb's place, and her Power Bombs, match the original CPU's every
    /// update from 8 to 40 after the asking: Classic's spread admission slice (#414), made from play on the original CPU,
    /// each state given its real cause (<c>spread-admission-414.zip</c>, 24 cases). As the technique's page has it
    /// (https://wiki.supermetroid.run/Bomb_Spread), only the ball with nothing out and the Power Bombs not chosen spreads,
    /// with down let go or the attack pressed afresh without it; pressed afresh with down held it winds up; a bomb or
    /// Power Bomb out has the ball drop the charge, and choosing the Power Bombs takes it. The fresh press is the route the
    /// page gives for the wall jump, the attack let go and pressed again with the charge kept.
    /// </summary>
    [Check(SplitsCases = true)]
    public void BombSpreadAdmissionsMatchTheCartridge()
    {
        GlitchRoom room = GlitchRoom.Open("spread_admission", 64, 64, (column, row) => row is >= 32 and < 36 && column is >= 24 and < 40);
        RunBombSpreads("spread-admission-414.zip", "spread-admission-414.csv", 24, ["occupied", "pb", "action"], _ => room, (_, samus) =>
        {
            samus.Inventory.SetCapacity(Amounts.PowerBombs, 2);
            samus.Inventory.Fill(Amounts.PowerBombs);
        }, ("powerBombs", samus => Hex(samus.Inventory.Amount(Amounts.PowerBombs))));
    }

    /// <summary>
    /// Samus standing on a floor with the Charge Beam, the Morph Ball and bombs, charging from the start, jumping, aiming
    /// down and turning about in the air, down let go for one update at one of ten, and the jump and the way held until
    /// update 125: her place, her charge, her bombs and each bomb's place match the original CPU's every update of 260,
    /// either way: Classic's aerial Bomb Spread by the down-aim turnaround (#415, its native probe, made again on the
    /// original CPU as <c>aerial-spread-415.zip</c>, 20 cases). Only down let go on update 84 and pressed again on 85
    /// curls her in the air with the charge kept; she winds the spread up from 92 and spreads five bombs as down is let
    /// go on 105, which fly, bounce on the floor and burst; every other update of the ten spreads nothing. The probe's
    /// first updates set her down on the floor from the place it gave her: the check stands her there and compares from
    /// update 8. The room is the probe's, 64 blocks by 64, with a floor along rows 32 to 35 over columns 16 to 47.
    /// </summary>
    [Check(SplitsCases = true)]
    public void AerialBombSpreadsByTheTurnaroundMatchTheCartridge()
    {
        GlitchRoom room = GlitchRoom.Open("aerial_spread", 64, 64, (column, row) => row is >= 32 and < 36 && column is >= 16 and < 48);
        RunBombSpreads("aerial-spread-415.zip", "aerial-spread-415.csv", 20, ["left", "delay"], _ => room, (_, _) => { });
    }

    /// <summary>
    /// Samus standing on a floor beside a wall with the Charge Beam, the Morph Ball and bombs, charging, running to the
    /// wall and jumping, letting the attack go and turning away to wall jump, and then the attack and down pressed at one
    /// of twelve delays to curl and wind a spread up, down let go 21 updates later; or the attack never let go, or a turn
    /// back to the wall before the curl: her place, her charge, her bombs and each bomb's place match the original CPU's
    /// every update of 300, either way: Classic's aerial Bomb Spread out of a charged wall jump (#415, its native probe,
    /// made again on the original CPU as <c>wall-spread-415.zip</c>, 28 cases). Every delay spreads five bombs, the latest
    /// as she already falls; with the attack held the wall jump gives way to a plain jump and nothing curls, and the turn
    /// back fires the charge. The room is the probe's, with a wall along column 33 from row 16 to 31, or 29 facing left.
    /// </summary>
    [Check(SplitsCases = true)]
    public void AerialBombSpreadsFromAWallJumpMatchTheCartridge()
    {
        GlitchRoom right = GlitchRoom.Open("wall_spread_right", 64, 64, (column, row) => (row is >= 32 and < 36 && column is >= 16 and < 48) || (row is >= 16 and < 32 && column == 33));
        GlitchRoom left = GlitchRoom.Open("wall_spread_left", 64, 64, (column, row) => (row is >= 32 and < 36 && column is >= 16 and < 48) || (row is >= 16 and < 32 && column == 29));
        RunBombSpreads("wall-spread-415.zip", "wall-spread-415.csv", 28, ["left", "delay"], key => key[0] == 1 ? left : right, (_, _) => { });
    }

    /// <summary>
    /// Plays a capture of a Bomb Spread probe made again on the original CPU: Samus standing at the probe's place on its
    /// floor with the Charge Beam, the Morph Ball and bombs, equipped further as <paramref name="equip"/> says, her input
    /// the probe's. Her place, her charge, the bomb places she holds and where each of her bombs and bursts lies are
    /// compared on every update from 8, her first on the floor once the probe has set her down, with the
    /// <paramref name="more"/> columns besides. The cartridge's bomb bursts in its own place, which it holds until the
    /// burst is over; the game's goes on into a burst that holds it. Her bombs are compared as the places they hold and
    /// as where they lie, in no order, as the cartridge's places are its slots and the game's burst is a projectile of its
    /// own.
    /// </summary>
    private static void RunBombSpreads(string zip, string entry, int cases, string[] keyColumns, Func<int[], GlitchRoom> room,
        Action<int[], Samus> equip, params (string Column, Func<Samus, string> Actual)[] more) =>
        RunBombSpreads(zip, entry, cases, keyColumns, room, equip, 8, (_, _, _) => { }, more);

    /// <summary>
    /// Plays a capture of a Bomb Spread probe as <see cref="RunBombSpreads(string, string, int, string[], Func{int[], GlitchRoom}, Action{int[], Samus}, ValueTuple{string, Func{Samus, string}}[])"/>
    /// does, compared from <paramref name="firstFrame"/>, with <paramref name="beforeUpdate"/> done to the play before each
    /// update the probe recorded, as where it held her.
    /// </summary>
    private static void RunBombSpreads(string zip, string entry, int cases, string[] keyColumns, Func<int[], GlitchRoom> room,
        Action<int[], Samus> equip, int firstFrame, Action<int[], GlitchPlay, int> beforeUpdate, params (string Column, Func<Samus, string> Actual)[] more)
    {
        static string Sorted(string places) => string.Join(";", places.Split(';', StringSplitOptions.RemoveEmptyEntries).Order(StringComparer.Ordinal));
        CaptureRun run = new() { FirstFrame = firstFrame, Readings = new Dictionary<string, Func<string, string>> { ["bombsAt"] = Sorted } };
        RunPositionMatrix(zip, entry, cases, keyColumns, run, (key, recorded) =>
            (room(key), PixelPosition.FromWhole(512, 491), key[0] == 1, (play, samus) =>
            {
                samus.Inventory.Grant(Equipment.ChargeBeam);
                samus.Inventory.Grant(Equipment.MorphBall);
                samus.Inventory.Grant(Equipment.Bombs);
                equip(key, samus);
                samus.ChangeState(new StandingState());
            }, (play, frame) =>
            {
                beforeUpdate(key, play, frame);
                return recorded.Held(frame);
            }),
        [
            // The cartridge's count of the charge stops at 120, where nothing in play reads it past the full charge:
            // the game's goes on, and is compared as far as the cartridge's goes.
            ("charge", samus => Hex(Math.Min(samus.Weapons.ChargedFor, 0x78))),
            ("bombs", samus => Hex(samus.Weapons.PlacesHeld(samus.Weapons.Named(Arsenal.Bomb).Pool))),
            ("bombsAt", samus => Sorted(string.Join(";", samus.Room.Projectiles.Where(projectile => projectile.Hit.CarriesAny([new HitKind(HitKinds.Bomb), new HitKind(HitKinds.PowerBomb)])).Select(bomb =>
                $"{Hex(bomb.Position.X.Whole)}{Hex(bomb.Position.X.Fraction)}:{Hex(bomb.Position.Y.Whole)}{Hex(bomb.Position.Y.Fraction)}")))),
            .. more,
        ]);
    }

    /// <summary>
    /// A knockback in the air with five or ten updates left, standing or as the ball, either way and from either side,
    /// the way held into it or not, and the damage boost's input from one of twelve delays: her place matches the
    /// original CPU's every update: Classic's damage boost (#472, its native capture <c>damageboost-472.zip</c>, entries
    /// <c>damageboost-472-medium-0-release-0.csv</c> and <c>-release-1.csv</c>, the way let go after three boost
    /// updates or not, in air, and the same in water and in lava from pixel 8 down, the probe's mediums 1 and 2, 2,304
    /// cases, each compared from its first update after the probe's set-up). The probe seeded the knockback with its time left on
    /// an update of its own, which moved nothing; the check knocks her back for as long, away from the side the hit came
    /// from, the game's entering it taking that update. The check plays the input the
    /// probe recorded. The room is the probe's, 16 blocks by 32 with a ceiling along row 0, a floor along row 16 and
    /// walls at its ends.
    /// </summary>
    [Check(SplitsCases = true)]
    public void DamageBoostsMatchTheCartridge()
    {
        RunDamageBoost("damageboost-472-medium-0-release-0.csv", 0);
        RunDamageBoost("damageboost-472-medium-0-release-1.csv", 0);
        RunDamageBoost("damageboost-472-medium-1-release-0-v2.csv", 1);
        RunDamageBoost("damageboost-472-medium-1-release-1-v2.csv", 1);
        RunDamageBoost("damageboost-472-medium-2-release-0-v2.csv", 2);
        RunDamageBoost("damageboost-472-medium-2-release-1-v2.csv", 2);
    }

    /// <summary>
    /// Plays one release setting's capture of <see cref="DamageBoostsMatchTheCartridge"/>, in air (medium 0), or with
    /// water (1) or lava (2) from pixel 8 down as the probe's room had.
    /// </summary>
    private static void RunDamageBoost(string entry, int medium)
    {
        GlitchRoom room = GlitchRoom.Open("damage_boost", 16, 32, (column, row) => row is 0 or 16 || (row < 16 && column is 0 or 15)) with
        {
            Liquid = medium switch { 1 => ("liquids/water.json", 8), 2 => ("liquids/lava.json", 8), _ => null },
        };

        // The probe's ball is the ground's (pose $1D) in the air: the check's ball curls on a floor under it, which
        // holds it through the set-up update as the probe's moved nothing, and is gone from its first update.
        const string Cleared = "cleared";
        GlitchRoom ballRoom = new GlitchRoom("damage_boost_ball", [.. room.Rows.Select((line, row) => row == 10 ? line[..7] + "gg" + line[9..] : line)])
        {
            Liquid = room.Liquid,
            Tiles = new Dictionary<char, Dictionary<string, object>> { ['g'] = GlitchRoom.Slope([.. Enumerable.Repeat(167 % 16, 16)], 256, mirrored: false) },
            Patches = new Dictionary<string, (int Column, int Row, IReadOnlyList<string> Rows)> { [Cleared] = (7, 10, [".."]) },
        };
        // With the way held into the set-up, the cartridge's knockback is its low one, which the game gives a knockback
        // entered with the way held. The game's entering of it steers her on that update, which the probe's set-up did
        // not: the set-up update is played with the way held and not compared, and what it moved her is undone as the
        // first update begins.
        RunPositionMatrix("damageboost-472.zip", entry, 384, ["timer", "ball", "left", "source", "forward", "delay"], new CaptureRun { FirstFrame = 0 }, (key, recorded) =>
        {
            (int timer, bool ball, bool left, bool fromLeft, bool forward) = (key[0], key[1] == 1, key[2] == 1, key[3] == 1, key[4] == 1);
            return (ball ? ballRoom : room, PixelPosition.FromWhole(128, ball ? 167 - 21 : 160), left, (play, samus) =>
            {
                samus.Inventory.Grant(Equipment.MorphBall);
                samus.Inventory.Fill(Amounts.Energy);
                samus.BeGivenDash(Pixels.Zero);
                samus.HasMomentum = false;
                samus.ChangeState(ball ? new CrawlingState() : new FallingState());

                samus.Position = PixelPosition.FromWhole(128, 160);
                // The probe's knockback of so many updates moves her on as many and one more after its set-up update;
                // the game's moves her on all but one of its updates after the one it is entered on, which is that
                // set-up update here.
                samus.KnockBack(fromLeft ? Facing.Left : Facing.Right, timer + 2);
                play.HoldAlready(recorded.Held(-1));
            }, (play, frame) =>
            {
                // The probe's held input is held already as its first update begins, pressed afresh in none of it. Its
                // set-up update moved nothing: with no way held the game's entering of the knockback takes none, and
                // with the way held what it steered her is undone.
                if (frame == -1)
                    return forward ? recorded.Held(-1) : [.. recorded.Held(-1).Where(action => action != GameAction.Left && action != GameAction.Right)];
                if (frame == 0)
                {
                    play.HoldAlready(recorded.Held(-1));
                    if (ball)
                        play.Room.Terrain.ApplyPatch(Cleared);
                    if (forward)
                    {
                        play.Samus.Position = PixelPosition.FromWhole(128, 160);
                        play.Samus.Velocity = play.Samus.Velocity.WithX(Pixels.Zero);
                    }
                }

                return recorded.Held(frame);
            });
        });
    }

    /// <summary>
    /// A Ripper's touch from either side, standing in the air or as the ball, either way, the way she faces held into
    /// it or not, in air, water or lava from pixel 8 down, and the damage boost's input from one of twelve delays, the
    /// way let go after three boost updates or not: her place matches the original CPU's every update after the touch:
    /// Classic's damage boost by an enemy's contact (#472, <c>damageboost-forward-472-c4-*.csv</c> in
    /// <c>damageboost-472.zip</c>, 576 cases standing and 576 as the ball). The probe's Ripper stood at 120
    /// or 136 beside her at 128, 160, with 200 health and its radii of 8 by 4, as the game's Ripper has them; the
    /// check's is held off its own movement.
    /// </summary>
    [Check(SplitsCases = true)]
    public void DamageBoostsFromARippersTouchMatchTheCartridge() => RunForwardContacts(4);

    /// <summary>
    /// An enemy's shot meeting her from either side as she stands in the air, otherwise as
    /// <see cref="DamageBoostsFromARippersTouchMatchTheCartridge"/>: her place matches the original CPU's every update
    /// after its update: Classic's damage boost by an enemy's shot (#472, <c>damageboost-forward-472-c1-*.csv</c> in
    /// <c>damageboost-472.zip</c>, 576 cases standing and 576 as the ball). The probe's shot was Ridley's
    /// fireball held still at 120 or 136 beside her, its touch of 20 met in the enemies' turn after her movement of the
    /// first update; the check's hit lands as that update ends, before the next, as an enemy's shot's does.
    /// </summary>
    [Check(SplitsCases = true)]
    public void DamageBoostsFromAnEnemysShotMatchTheCartridge() => RunForwardContacts(1);

    /// <summary>
    /// A spike of the damaging spike air about her as she stands in the air, at row 10 or, from the other side, row
    /// 9 of column 8; or a floor of heavy or light spikes along row 11, or of the turret's spikes, under her standing
    /// or as the ball: as <see cref="DamageBoostsFromARippersTouchMatchTheCartridge"/>, her place matches the original
    /// CPU's every update, in air, water and lava, both release settings: Classic's damage boost by blocks (#472,
    /// <c>damageboost-forward-472-c2-*.csv</c>, <c>-c3-*.csv</c> and <c>damageboost-turret-472-*.csv</c>). The probe's
    /// blocks were the cartridge's spike air of BTS 2 and spike blocks of BTS 0, 1 and 3, the game's kinds of them.
    /// The probe's ball stood in the ground's pose in the air: the check's stands on a floor that is cleared as the
    /// first update begins, the spike air laid where its floor was.
    /// </summary>
    [Check(SplitsCases = true)]
    public void DamageBoostsFromSpikesMatchTheCartridge()
    {
        RunForwardContacts(2);
        RunForwardContacts(3);
        for (int medium = 0; medium < 3; medium++)
        {
            for (int release = 0; release < 2; release++)
                RunDamageBoostContact($"damageboost-turret-472-m{medium}-r{release}.csv", medium, DamageBoostContactOf(7));
        }
    }

    /// <summary>
    /// The same contacts with the jump disabled, in air, the way held on: no damage boost comes of the input, and her
    /// place matches the original CPU's every update as above: Classic's negative damage boost input (#472,
    /// <c>damageboost-no-jump-472-c1.csv</c> to <c>-c4.csv</c> and <c>-c7.csv</c>).
    /// </summary>
    [Check(SplitsCases = true)]
    public void DamageBoostsWithNoJumpMatchTheCartridge()
    {
        foreach (int contact in new[] { 1, 2, 3, 4, 7 })
            RunDamageBoostContact($"damageboost-no-jump-472-c{contact}.csv", 0, DamageBoostContactOf(contact));
    }

    /// <summary>
    /// The same contacts with the jump held from before the hit, in air, water and lava, both release settings: her
    /// place matches the original CPU's every update as above: Classic's pre-held Jump damage boosts (#472,
    /// <c>damageboost-preheld-472-c1-*.csv</c> to <c>-c4-*.csv</c> and <c>-c7-*.csv</c>).
    /// </summary>
    [Check(SplitsCases = true)]
    public void DamageBoostsWithTheJumpHeldBeforeMatchTheCartridge()
    {
        foreach (int contact in new[] { 1, 2, 3, 4, 7 })
        {
            for (int medium = 0; medium < 3; medium++)
            {
                for (int release = 0; release < 2; release++)
                    RunDamageBoostContact($"damageboost-preheld-472-c{contact}-m{medium}-r{release}.csv", medium, DamageBoostContactOf(contact));
            }
        }
    }

    /// <summary>
    /// A Ripper's touch as she spins falling from rest with a speed of 1.25 across and a kept dash of 2, or of 7 with the
    /// Speed Booster, with momentum: the knockback carries her dash back the other way, and her place matches the
    /// original CPU's every update, in air, water and lava, both release settings, the jump held from before or not:
    /// Classic's carried-speed damage boosts (#472, <c>damageboost-carry-472-c5-*.csv</c>, <c>-c6-*.csv</c> and
    /// <c>damageboost-preheld-472-c5-*.csv</c>, <c>-c6-*.csv</c>, the ball's cases with them). Her spin is one play
    /// has, so she is compared from the first update; the probe's set-up moved her not at all, so her place and speeds
    /// are set again as that update begins. The probe's ball rolled in the ground's pose in the air, falling from rest:
    /// the check's is taken as on the ground in the air and made to roll on the set-up update.
    /// </summary>
    [Check(SplitsCases = true)]
    public void DamageBoostsCarryingADashMatchTheCartridge()
    {
        foreach (int contact in new[] { 5, 6 })
        {
            for (int medium = 0; medium < 3; medium++)
            {
                for (int release = 0; release < 2; release++)
                {
                    RunDamageBoostContact($"damageboost-carry-472-c{contact}-m{medium}-r{release}.csv", medium, DamageBoostContactOf(contact));
                    RunDamageBoostContact($"damageboost-preheld-472-c{contact}-m{medium}-r{release}.csv", medium, DamageBoostContactOf(contact));
                }
            }
        }
    }

    /// <summary>
    /// A run from rest along a floor, the jump from update 124, and Ridley's fireball, held still, meeting her 16 pixels
    /// ahead or behind as update 128 ends, then the damage boost's input from one of twelve delays; with the Speed
    /// Booster or without: her place matches the original CPU's every update of 160: Classic's run-up damage boosts
    /// (#472, <c>damageboost-runup-472-c8.csv</c> and <c>-c9-v2.csv</c>, 48 cases each). The room is the probe's, 144
    /// blocks by 80 with a ceiling along row 0, a floor along row 16 and walls at columns 0 and 143 above it; she starts
    /// at 128, or 2176 facing left, standing on the floor.
    /// </summary>
    [Check(SplitsCases = true)]
    public void DamageBoostsAfterARunMatchTheCartridge()
    {
        GlitchRoom room = GlitchRoom.Open("damage_boost_run", 144, 80, (column, row) => row is 0 or 16 || (row < 16 && column is 0 or 143));
        foreach ((string entry, bool booster) in new[] { ("damageboost-runup-472-c8.csv", false), ("damageboost-runup-472-c9-v2.csv", true) })
        {
            RunPositionMatrix("damageboost-472.zip", entry, 48, ["timer", "ball", "left", "source", "forward", "delay"], new CaptureRun { FirstFrame = 0 }, (key, recorded) =>
            {
                (bool left, bool fromLeft) = (key[2] == 1, key[3] == 1);
                return (room, PixelPosition.FromWhole(left ? 2176 : 128, 235), left, (play, samus) =>
                {
                    if (booster)
                        samus.Inventory.Grant(Equipment.SpeedBooster);
                    play.HoldAlready(recorded.Held(-1));
                }, (play, frame) =>
                {
                    // The shot meets her in the enemies' turn after her movement of update 128: its hit lands as that
                    // update ends, before the next.
                    if (frame == 129)
                    {
                        Samus samus = play.Samus;
                        samus.TakeHit(new Hit(20, HitSide.Enemies, HitKind.Contact)
                        {
                            At = PixelPosition.FromWhole(samus.Position.X.Whole + (fromLeft ? -16 : 16), samus.Position.Y.Whole),
                        }, samus.Hurtbox);
                    }

                    return frame < 0 ? [] : recorded.Held(frame);
                });
            });
        }
    }

    /// <summary>
    /// Left and Right held together, the chord no controller's pad gives but some do: standing, running with Run held,
    /// in a spin jump, as the ball on the floor and as the ball rolled off a ledge, and in a spin jump into a wall with
    /// the jump pressed afresh against it, facing either way: her place matches
    /// the original CPU's every update to 100 from update 8: Classic's simultaneous directions (#639, made as whole
    /// updates on the original CPU, <c>left-right-639.zip</c>, 12 cases), at rest on the floor from the start. Standing,
    /// the chord turns her back and forth;
    /// running or spinning she goes on as she went. The room is 64 blocks square with a floor along rows 32 to 35, over
    /// columns 24 to 39 for the ledge, and a wall at column 35, or 28 facing left, from row 20 to 31; the probe's first updates set her down on the floor, which the check's stands
    /// her on.
    /// </summary>
    [Check(SplitsCases = true)]
    public void LeftAndRightHeldTogetherMatchTheCartridge()
    {
        GlitchRoom floor = GlitchRoom.Open("left_right", 64, 64, (_, row) => row is >= 32 and < 36);
        GlitchRoom ledge = GlitchRoom.Open("left_right_ledge", 64, 64, (column, row) => row is >= 32 and < 36 && column is >= 24 and < 40);
        GlitchRoom[] walls = [.. new[] { 35, 28 }.Select(wall => GlitchRoom.Open($"left_right_wall_{wall}", 64, 64, (column, row) => row is >= 32 and < 36 || column == wall && row is >= 20 and < 32))];
        RunPositionMatrix("left-right-639.zip", "left-right-639.csv", 12, ["scenario", "left"], new CaptureRun(), (key, recorded) =>
            (key[0] switch { 4 => ledge, 5 => walls[key[1]], _ => floor }, PixelPosition.FromWhole(512, 491), key[1] == 1, (play, samus) =>
            {
                samus.Inventory.Grant(Equipment.MorphBall);
                samus.ChangeState(new StandingState());
            }, (play, frame) => recorded.Held(frame)));
    }

    /// <summary>
    /// A spin falling from rest beside a wall, facing it, the way away held, and the jump from one of 13 delays; then
    /// one of ten things: nothing more (0), Up (1), Down (2), Up with the jump let go (3), back to the wall and off it
    /// again (4), a block over her at the wall (5), or a block higher (6), a charge held into the spin (7), the jump
    /// off the wall again beneath the block (8), or the block cleared, the way turned and the jump again (9); the spin
    /// fresh or older: her place matches the original CPU's every update: Classic's ordinary wall jump (#473, its
    /// probe <c>native-walljump-probe.h</c> run again on the original CPU, <c>walljump-473.zip</c>, 520 cases). The
    /// room is the probe's, 16 blocks by 32 with a floor along row 16, a wall along column 7 (8 facing right) from
    /// row 0, and the modes' blocks. The probe seeded the pose history: an older spin is a spin that has had an update.
    /// </summary>
    [Check(SplitsCases = true)]
    public void WallJumpsMatchTheCartridge()
    {
        var rooms = new Dictionary<(int Mode, bool Left), GlitchRoom>();
        GlitchRoom RoomFor(int mode, bool left)
        {
            if (rooms.TryGetValue((mode, left), out GlitchRoom? made))
                return made;
            int wall = left ? 8 : 7, over = left ? 7 : 8;
            return rooms[(mode, left)] = GlitchRoom.Open($"walljump_{mode}_{left}", 16, 32, (column, row) =>
                row == 16 || (row <= 16 && column == wall) || (mode == 5 && row == 7 && column == over)
                || (mode is 6 or 8 or 9 && row == 6 && column == over) || (mode == 9 && row == 0));
        }

        RunPositionMatrix("walljump-473.zip", "walljump-473.csv", 520, ["postInput", "history", "left", "delay"], new CaptureRun(), (key, recorded) =>
        {
            (int mode, bool older, bool left) = (key[0], key[1] == 1, key[2] == 1);
            PixelPosition at = PixelPosition.FromWhole(left ? 122 : 134, 160);
            return (RoomFor(mode, left), at, !left, (play, samus) =>
            {
                samus.Inventory.Grant(Equipment.MorphBall);
                if (mode == 7)
                {
                    // The charge held into the spin: built standing, and held on.
                    samus.Inventory.Grant(Equipment.ChargeBeam);
                    for (int update = 0; samus.Weapons.ChargedFor < 60; update++)
                    {
                        if (update == 200)
                            throw new CheckFailedException("The beam did not charge.");
                        play.Step(GameAction.Attack);
                    }
                }

                void Spin()
                {
                    samus.Position = at;
                    samus.Facing = left ? Facing.Right : Facing.Left;
                    samus.Velocity = PixelVelocity.Zero;
                    samus.FallFromRest();
                }

                samus.ChangeState(new SpinJumpingState());
                Spin();
                // An older spin has had an update of its own.
                if (older)
                {
                    play.Step(mode == 7 ? [GameAction.Attack] : []);
                    Spin();
                }

                play.HoldAlready(mode == 7 ? [GameAction.Attack] : []);
            }, (play, frame) => recorded.Held(frame));
        });
    }

    /// <summary>
    /// Standing at rest, dry or under water, either way: the way and the jump from one of nine delays apart, in either
    /// order; the jump held as play takes her back after an update it did not play her on (as an elevator's or a door's
    /// is); or falling from rest just above the floor with the way held and the jump from one of the delays: her place
    /// matches the original CPU's every update of 40: Classic's spin jump input timing (#474, its probe
    /// <c>native-spinjump-probe.h</c> run again on the original CPU, <c>spinjump-474.zip</c>, 144 cases). The room is the
    /// probe's, 16 blocks by 32 with a floor along row 16, and water from pixel 8 down for the wet cases.
    /// </summary>
    [Check(SplitsCases = true)]
    public void SpinJumpInputTimingsMatchTheCartridge()
    {
        GlitchRoom dry = GlitchRoom.Open("spinjump", 16, 32, (_, row) => row == 16);
        GlitchRoom wet = dry with { Name = "spinjump_water", Liquid = ("liquids/water.json", 8) };
        var resting = new PixelPosition(Pixels.FromWhole(200), Pixels.FromParts(235, 0xFFFF));
        RunPositionMatrix("spinjump-474.zip", "spinjump-474.csv", 144, ["water", "left", "scenario", "delay"], new CaptureRun(), (key, recorded) =>
        {
            (bool water, bool facingRight, int scenario) = (key[0] == 1, key[1] == 1, key[2]);
            return (water ? wet : dry, PixelPosition.FromWhole(200, 235), !facingRight, (play, samus) =>
            {
                samus.Position = resting;
                // The jump held on an update play did not play her on, as an elevator's or a door's: seen, not played.
                if (scenario == 2)
                {
                    samus.SeeInput(new GameInput([GameAction.Jump], [GameAction.Jump]));
                    play.HoldAlready(GameAction.Jump);
                }
            }, (play, frame) =>
            {
                // Falling from rest just above the floor from the first update.
                if (scenario == 3 && frame == 0)
                {
                    Samus samus = play.Samus;
                    samus.ChangeState(new FallingState());
                    samus.Position = new PixelPosition(Pixels.FromWhole(200), Pixels.FromParts(233, 0xFFFF));
                    samus.Velocity = PixelVelocity.Zero;
                    samus.FallFromRest();
                }

                return recorded.Held(frame);
            });
        });
    }

    /// <summary>
    /// The damage boost slopespark (https://wiki.supermetroid.run/Shinespark_Suit): in Parlor, dry or fully under
    /// water, Samus with the Speed Booster and a shine stored, at rest on the slope at (652.25, 185) facing right with
    /// Right held, is touched by a Ripper just to her left and knocked to the right; then the inputs of the movie Classic
    /// took it from, a damage boost (Left and the jump, two updates), nothing, the jump on landing (or an update late),
    /// and Left; and 30 updates with nothing pressed: her place matches the original CPU's every update. Dry and on
    /// time the windup holds her as the Shinespark Suit; under water it launches; late it misses: Classic's damage boost
    /// slopespark (#436). Classic's probe began from a checkpoint of a private movie that the repository never held; its
    /// probe made again (<c>slopespark-436.zip</c>, 4 cases) loads Parlor from the cartridge and begins with the touch
    /// that movie's knockback began with, an enemy's, which the cartridge takes before her movement.
    /// </summary>
    [Check(SplitsCases = true)]
    public void DamageBoostSlopesparksMatchTheCartridge()
    {
        // Parlor's own layout, its tiles without their pictures.
        var layout = System.Text.Json.Nodes.JsonNode.Parse(File.ReadAllText(Godot.ProjectSettings.GlobalizePath("res://assets/rooms/crateria/parlor_in_upper_crateria.json")))!;
        var tiles = layout["tiles"]!.AsObject().ToDictionary(
            tile => tile.Key.Single(),
            tile => tile.Value!.AsObject().Where(field => field.Key is not ("picture" or "seen")).ToDictionary(field => field.Key, field => (object)field.Value!.DeepClone()));
        GlitchRoom dry = new GlitchRoom("slopespark_parlor", [.. layout["rows"]!.AsArray().Select(row => (string)row!)])
        {
            Graphics = "upper_crateria",
            Tiles = tiles,
        };
        GlitchRoom wet = dry with { Name = "slopespark_parlor_water", Liquid = ("liquids/water.json", 0) };
        var start = new PixelPosition(Pixels.FromParts(652, 0x4000), Pixels.FromWhole(185));
        RunPositionMatrix("slopespark-436.zip", "slopespark-436.csv", 4, ["medium", "delayed"], new CaptureRun(), (key, recorded) =>
            (key[0] == 1 ? wet : dry, start, false, (play, samus) =>
            {
                samus.Inventory.Grant(Equipment.SpeedBooster);
                // The probe's Ripper, just to her left and standing still. The probe's stood there before its first
                // update; the game's takes its turns from the update after it is placed, so a set-up update is played
                // first, nothing meeting her on it, and what it moved her is undone.
                Enemy ripper = Godot.ResourceLoader.Load<Godot.PackedScene>("res://game/enemies/ripper/ripper.tscn").Instantiate<Enemy>();
                ripper.Position = PixelPosition.FromWhole(644, 185);
                Expect.True(play.Room.Spawn(ripper), "the Ripper placed");
                ripper.HoldOff(100_000);
                samus.BeInvincibleFor(1);
                play.Step(GameAction.Right);
                samus.ChangeState(new FallingState());
                samus.Position = start;
                samus.Velocity = PixelVelocity.Zero;
                samus.FallFromRest();
                samus.StoreShine();
                play.HoldAlready(GameAction.Right);
            }, (play, frame) => recorded.Held(frame)));
    }

    /// <summary>Plays the forward captures of the probe's contact <paramref name="contact"/> in each medium and release setting.</summary>
    private static void RunForwardContacts(int contact)
    {
        for (int medium = 0; medium < 3; medium++)
        {
            for (int release = 0; release < 2; release++)
                RunDamageBoostContact($"damageboost-forward-472-c{contact}-m{medium}-r{release}.csv", medium, DamageBoostContactOf(contact));
        }
    }

    /// <summary>
    /// The probe's contact <paramref name="contact"/> of Classic's damage boost captures (#472): 1, Ridley's fireball held
    /// still beside her, its touch of 20; 2, the damaging spike air at row 10, or 9 from the other side, of column 8;
    /// 3, a floor of heavy spikes, or light from the other side; 4, a Ripper beside her; 5 and 6, that Ripper as she
    /// spins carrying a dash of 2, or of 7 with the Speed Booster; 7, a floor of the turret's spikes.
    /// </summary>
    private static DamageBoostContact DamageBoostContactOf(int contact) => contact switch
    {
        1 => DamageBoostContact.InTheAir((play, fromLeft) => frame =>
        {
            // The shot meets her in the enemies' turn after her movement of the first update: its hit lands as that
            // update ends, before the next.
            if (frame == 1)
            {
                Samus samus = play.Samus;
                samus.TakeHit(new Hit(20, HitSide.Enemies, HitKind.Contact) { At = PixelPosition.FromWhole(fromLeft ? 120 : 136, 160) }, samus.Hurtbox);
            }
        }),
        2 => DamageBoostContact.InTheAir(LayContact) with
        {
            // Until the spike air is laid its place is the room's own: the floor the ball stands on in the ground's pose.
            Room = (room, fromLeft) => WithContact(room, 8, fromLeft ? 9 : 10, 1, room.Rows[fromLeft ? 9 : 10][8], "spike_air_damaging_spike_air"),
        },
        3 => DamageBoostContact.OnAFloor((room, fromLeft) => WithContact(room, 1, 11, 14, '#', fromLeft ? "spike_block_light_spike" : "spike_block_heavy_spike")),
        4 => DamageBoostContact.InTheAir(PlaceRipper),
        5 => DamageBoostContact.InTheAir(PlaceRipper) with { CarriedDash = 2 },
        6 => DamageBoostContact.InTheAir(PlaceRipper) with { CarriedDash = 7 },
        7 => DamageBoostContact.OnAFloor((room, _) => WithContact(room, 1, 11, 14, '#', "spike_block_turret_spike")),
        _ => throw new ArgumentOutOfRangeException(nameof(contact), contact, "The probe has no such contact."),
    };

    /// <summary>The probe's Ripper, beside her at 120 or 136, 160.</summary>
    private static Action<int> PlaceRipper(GlitchPlay play, bool fromLeft)
    {
        // Where the probe's stood, from the set-up, so that it takes its turns from the first update.
        Enemy ripper = Godot.ResourceLoader.Load<Godot.PackedScene>("res://game/enemies/ripper/ripper.tscn").Instantiate<Enemy>();
        ripper.Position = PixelPosition.FromWhole(fromLeft ? 120 : 136, 160);
        Expect.True(play.Room.Spawn(ripper), "the Ripper placed");
        ripper.HoldOff(100_000);
        return _ => { };
    }

    /// <summary>
    /// <paramref name="room"/> with <paramref name="width"/> blocks of <paramref name="block"/> laid from column
    /// <paramref name="column"/> of row <paramref name="row"/> by its <see cref="ContactPatch"/> as her first update
    /// begins, as the probe met none on its set-up update: until then <paramref name="before"/> stands there, air or
    /// a plain floor where she stands on them.
    /// </summary>
    private static GlitchRoom WithContact(GlitchRoom room, int column, int row, int width, char before, string block)
    {
        const char Mark = 'S';
        return room with
        {
            Rows = [.. room.Rows.Select((line, at) => at == row ? line[..column] + new string(before, width) + line[(column + width)..] : line)],
            Tiles = new Dictionary<char, Dictionary<string, object>>(room.Tiles) { [Mark] = new() { ["kind"] = "block", ["block"] = $"blocks/{block}.json" } },
            Patches = new Dictionary<string, (int Column, int Row, IReadOnlyList<string> Rows)>(room.Patches) { [ContactPatch] = (column, row, [new string(Mark, width)]) },
        };
    }

    /// <summary>The patch of a damage boost room that lays what hurts her (<see cref="DamageBoostsFromSpikesMatchTheCartridge"/>).</summary>
    private const string ContactPatch = "contact";

    /// <summary>Readies blocks the room lays by its <see cref="ContactPatch"/>: they are laid as her first update begins.</summary>
    private static Action<int> LayContact(GlitchPlay play, bool fromLeft) => frame =>
    {
        if (frame == 0)
            play.Room.Terrain.ApplyPatch(ContactPatch);
    };

    /// <summary>
    /// What hurts her in a damage boost capture of a contact, and where she is as it does (<see cref="RunDamageBoostContact"/>).
    /// </summary>
    /// <param name="Room">The room the case plays in, given the room of the medium and the side of the source.</param>
    /// <param name="Ready">Readies what she meets as the case is set up, from the side of the source, and hands back what it does as each update begins, given the update.</param>
    /// <param name="OnFloor">
    /// Whether she stands on the room's floor, at 155 standing or 169 as the ball, as the probe stood her on a floor of
    /// spikes, and is compared from the first update; otherwise she stands in the air at 128, 160, as the probe's did.
    /// </param>
    private sealed record DamageBoostContact(Func<GlitchRoom, bool, GlitchRoom> Room, Func<GlitchPlay, bool, Action<int>> Ready, bool OnFloor)
    {
        /// <summary>
        /// The dash she keeps as she spins falling from rest at 1.25 across with momentum, the Speed Booster hers for a
        /// dash past 2; null where she stands in the air or on a floor.
        /// </summary>
        public int? CarriedDash { get; init; }

        /// <summary>A contact she meets standing in the air: what <paramref name="ready"/> readies, in the medium's room.</summary>
        public static DamageBoostContact InTheAir(Func<GlitchPlay, bool, Action<int>> ready) => new((room, _) => room, ready, OnFloor: false);

        /// <summary>A floor she stands on in the room <paramref name="room"/> gives, laid by its patch, which hurts her.</summary>
        public static DamageBoostContact OnAFloor(Func<GlitchRoom, bool, GlitchRoom> room) => new(room, LayContact, OnFloor: true);
    }

    /// <summary>
    /// Plays one of Classic's damage boost captures whose hurt comes of a contact (#472): the room of
    /// <see cref="RunDamageBoost"/>, with its liquid for <paramref name="medium"/>, and what she meets readied by
    /// <paramref name="contact"/> in the set-up, from the side the case's source names, and put where she meets it by
    /// what it hands back as her first update begins; she is at 128, 160, standing in the air or as the ball. The
    /// probe's set-up update moved nothing and met nothing: the check's is played with the input held as the case
    /// begins, nothing meeting her, and what it moved her is undone as the first update begins. On that first update
    /// she is hurt by what she meets, as on the cartridge; but the probe's Samus stood in the air in a standing pose,
    /// which play never leaves her in, and the cartridge's standing routine spent that update dropping her a pixel and
    /// taking her falling pose, its input read only by the hurt (the way held gives the low knockback): where nothing
    /// hurt her on it, as the capture's first record says, the check plays it with nothing pressed, the input held from
    /// it counted held on the next; what it moved her is undone as the next begins, her place and her speed down set to
    /// the cartridge's, and she is compared from that next update on.
    /// </summary>
    private static void RunDamageBoostContact(string entry, int medium, DamageBoostContact contact)
    {
        GlitchRoom room = GlitchRoom.Open("damage_boost", 16, 32, (column, row) => row is 0 or 16 || (row < 16 && column is 0 or 15)) with
        {
            Liquid = medium switch { 1 => ("liquids/water.json", 8), 2 => ("liquids/lava.json", 8), _ => null },
        };
        const string Cleared = "cleared";
        GlitchRoom ballRoom = new GlitchRoom("damage_boost_ball", [.. room.Rows.Select((line, row) => row == 10 ? line[..7] + "gg" + line[9..] : line)])
        {
            Liquid = room.Liquid,
            Tiles = new Dictionary<char, Dictionary<string, object>> { ['g'] = GlitchRoom.Slope([.. Enumerable.Repeat(167 % 16, 16)], 256, mirrored: false) },
            Patches = new Dictionary<string, (int Column, int Row, IReadOnlyList<string> Rows)> { [Cleared] = (7, 10, [".."]) },
        };
        var rooms = new Dictionary<(bool Ball, bool FromLeft), GlitchRoom>();
        var run = new CaptureRun { FirstFrame = contact.OnFloor || contact.CarriedDash is not null ? 0 : 1 };
        RunPositionMatrix("damageboost-472.zip", entry, 192, ["timer", "ball", "left", "source", "forward", "delay"], run, (key, recorded) =>
        {
            (bool ball, bool left, bool fromLeft) = (key[1] == 1, key[2] == 1, key[3] == 1);

            bool carried = contact.CarriedDash is not null;

            // A spin carrying a dash is one play has: it is set as the probe set it, again as the first update begins.
            // The probe's ball rolled in the ground's pose in the air, falling from rest: the check's is taken as on
            // the ground in the air (CrawlingState.TakeAsOnGround), made to roll on the set-up update by the way it
            // faces held, and set again as the first update begins.
            void Spin(Samus samus)
            {
                samus.Position = PixelPosition.FromWhole(128, 160);
                samus.Velocity = new PixelVelocity(Signed(Pixels.FromParts(1, 0x4000), left), Pixels.Zero);
                samus.FallFromRest();
                samus.BeGivenDash(Pixels.FromWhole(contact.CarriedDash!.Value));
                samus.HasMomentum = true;
                if (samus.State is CrawlingState rolling)
                    rolling.TakeAsOnGround();
                else
                    samus.SteerAfresh();
            }
            Action<int>? meet = null;
            int stands = contact.OnFloor ? ball ? 169 : 155 : 160;
            // The ball standing in the ground's pose in the air stands on a floor cleared as the first update begins.
            bool onClearedFloor = ball && !contact.OnFloor && !carried;
            // Each case's room is made once for the capture.
            GlitchRoom played = rooms.TryGetValue((onClearedFloor, fromLeft), out GlitchRoom? made) ? made
                : rooms[(onClearedFloor, fromLeft)] = contact.Room(onClearedFloor ? ballRoom : room, fromLeft);
            return (played, PixelPosition.FromWhole(128, contact.OnFloor ? 155 : ball ? 167 - 21 : 160), left, (play, samus) =>
            {
                samus.Inventory.Grant(Equipment.MorphBall);
                samus.Inventory.Fill(Amounts.Energy);
                samus.BeGivenDash(Pixels.Zero);
                samus.HasMomentum = false;
                if (contact.CarriedDash > 2)
                    samus.Inventory.Grant(Equipment.SpeedBooster);
                // She is put where she stands before her state is entered, which finds the ground under her there: the
                // probe's ball stood in the ground's pose.
                samus.Position = PixelPosition.FromWhole(128, stands);
                samus.ChangeState(ball ? new CrawlingState() : carried ? new SpinJumpingState() : contact.OnFloor ? new StandingState() : new FallingState());
                samus.Position = PixelPosition.FromWhole(128, stands);
                if (carried)
                    Spin(samus);
                // The ball's set-up update only makes it roll: rising by the least there is, it meets nothing and stays
                // taken as on the ground through it.
                if (carried && ball)
                    samus.Rise(Pixels.FromParts(0, 1));
                meet = contact.Ready(play, fromLeft);
                // Nothing meets her on the set-up update, as the probe's met nothing on it.
                samus.BeInvincibleFor(1);
                play.HoldAlready(recorded.Held(-1));
            }, (play, frame) =>
            {
                if (frame >= 0 && meet is null)
                    throw new InvalidOperationException("The contact was not readied.");

                // Standing in the air, unless she takes her knockback's pose on the first update, its input is unread,
                // as the cartridge's standing routine there read none; the ball's reads it, rolling as it asks.
                string[] first = recorded.Rows.Single(row => row[Array.IndexOf(recorded.Header, "frame")] == "0");
                bool hurtFirst = ball || first[Array.IndexOf(recorded.Header, "pose")] is "53" or "54";
                if (frame == 0)
                {
                    play.HoldAlready(recorded.Held(-1));
                    if (onClearedFloor)
                        play.Room.Terrain.ApplyPatch(Cleared);
                    play.Samus.Position = PixelPosition.FromWhole(128, stands);
                    play.Samus.Velocity = PixelVelocity.Zero;
                    if (carried)
                        Spin(play.Samus);
                }

                if (frame == 1 && !contact.OnFloor && !carried)
                {
                    if (!hurtFirst)
                        play.HoldAlready(recorded.Held(0));
                    static Pixels Word(string recordedWord) => Pixels.FromParts(Convert.ToInt32(recordedWord[..4], 16), Convert.ToInt32(recordedWord[4..], 16));
                    play.Samus.Position = new PixelPosition(Word(first[Array.IndexOf(recorded.Header, "x")]), Word(first[Array.IndexOf(recorded.Header, "y")]));
                    Pixels down = Word(first[Array.IndexOf(recorded.Header, "ySpeed")]);
                    play.Samus.Velocity = new PixelVelocity(Pixels.Zero, first[Array.IndexOf(recorded.Header, "yDirection")] == "0001" ? -down : down);
                }

                if (frame >= 0)
                    meet!(frame);

                // On a floor the set-up update reads nothing, as the probe's, so that she is still standing as the
                // first update begins with the way held into it.
                if (frame == -1 && contact.OnFloor || frame == 0 && !contact.OnFloor && !carried && !hurtFirst)
                    return [];
                if (frame == -1 && carried && ball)
                    return [left ? GameAction.Left : GameAction.Right];
                return recorded.Held(frame);
            });
        });
    }

    /// <summary>
    /// Samus crouched in the X-ray Scope, its beam looked along, either way, dry or under water, turning on update 16
    /// and letting go of Run from 8 updates before the turn to 12 after: her place matches the original CPU's every
    /// update of 48, and whether time stands still: Classic's X-ray climb timing (#437, its native capture
    /// <c>xray-climb-timing-437.zip</c>, 84 cases). Let go within the turn's window, the scope ends with her standing,
    /// five pixels higher; let go before it she crouches as she was, after it crouches turned. The probe's room had no
    /// blocks and ran no movement once time ran again; the check's room has a floor under her feet, along row 33, which
    /// holds her where she is, and the check compares her as far as the update time runs again, in whole pixels: the
    /// probe ran none of her movement on that update either, where the floor holds her a part of a pixel into it. The check opens the scope
    /// by its input, then plays the input the probe recorded.
    /// </summary>
    [Check(SplitsCases = true)]
    public void XrayClimbsMatchTheCartridge()
    {
        GlitchRoom dry = GlitchRoom.Open("xray_climb", 32, 64, (_, row) => row == 33);
        GlitchRoom wet = dry with { Name = "xray_climb_water", Liquid = ("liquids/water.json", 8) };
        // The probe ran no movement once time ran again, on that update too, where the cartridge presses her to the
        // floor: its rows go as far as that update, in whole pixels.
        var run = new CaptureRun
        {
            Parts = false,
            LastFrame = recorded => recorded.Rows.First(row => row[Array.IndexOf(recorded.Header, "frozen")] == "0000") is var thawed
                ? int.Parse(thawed[Array.IndexOf(recorded.Header, "frame")]) : throw new CheckFailedException("Time never ran again."),
        };
        RunPositionMatrix("xray-climb-timing-437.zip", "xray-timing-437-v4.csv", 84, ["left", "water", "offset"], run, (key, recorded) =>
            (key[1] == 1 ? wet : dry, PixelPosition.FromWhole(256, 507), key[0] == 1, (play, samus) =>
            {
                samus.Inventory.Grant(Equipment.XrayScope);
                samus.ChangeState(new CrouchingState());
                play.Step(Actions.ItemSelect);
                for (int update = 0; update < 40; update++)
                    play.Step(Actions.Run);
                Expect.True(samus.State is XrayState, $"the scope is open, in {samus.State.GetType().Name}");
                Expect.Equal(512, samus.Position.Y.Whole);

                play.HoldAlready(Actions.Run);
            }, (play, frame) => recorded.Held(frame)),
            ("frozen", samus => samus.State is XrayState ? "0001" : "0000"));
    }

    /// <summary>
    /// The X-ray Scope ending with her crouched in it, turning crouched, standing, or turning standing, either way, dry,
    /// in water or in lava, at sixteen places: she is left as on the original CPU, moved as far, as tall, and facing the
    /// same way. A turn's end stands her, five pixels higher from a crouch; the cartridge's teardown reads neither the
    /// liquid nor where she is: Classic's X-ray climb teardown (#438, its native capture <c>xray-climb-438.zip</c>, 384
    /// cases). The probe ran the teardown on the pose it set; the check opens the scope by its input on a floor along
    /// row 33, turns her the way the probe's turn went or not, and lets go of Run as the turn begins, so that the scope
    /// ends within it (<see cref="XrayClimbsMatchTheCartridge"/>), and compares her on the update it ends.
    /// </summary>
    [Check]
    public void XrayTeardownsMatchTheCartridge()
    {
        string[] lines = Lines("xray-climb-438.zip", "xray-climb-438-v3.csv");
        string[] header = lines[0].Split(',');
        int Column(string name) => Array.IndexOf(header, name) is var at and >= 0 ? at
            : throw new CheckFailedException($"The capture has no column \"{name}\".");
        (int kind, int left, int medium, int depth, int x, int y, int yRadius, int xDir) =
            (Column("kind"), Column("left"), Column("medium"), Column("depth"), Column("x"), Column("y"), Column("yradius"), Column("xdir"));
        GlitchRoom dry = GlitchRoom.Open("xray_teardown", 32, 64, (_, row) => row == 33);
        GlitchRoom[] rooms =
        [
            dry,
            dry with { Name = "xray_teardown_water", Liquid = ("liquids/water.json", 8) },
            dry with { Name = "xray_teardown_lava", Liquid = ("liquids/lava.json", 8) },
        ];
        int cases = 0;
        foreach (IGrouping<string, string[]> byMedium in lines.Skip(1).Select(line => line.Split(',')).GroupBy(cells => cells[medium]))
        {
            using var play = new GlitchPlay(rooms[int.Parse(byMedium.Key)], PixelPosition.FromWhole(256, 507), Facing.Right);
            foreach (string[] cells in byMedium)
            {
                (int kindOf, bool endsLeft, int across) = (int.Parse(cells[kind]), cells[left] == "1", int.Parse(cells[depth]));
                bool turns = kindOf is 0 or 2, crouched = kindOf is 0 or 1;
                // The probe's left is the way she faces once its turn is over: a turn begins the other way.
                Facing facing = (endsLeft != turns) ? Facing.Left : Facing.Right;
                int startX = 256 + (endsLeft ? -across : across), startY = crouched ? 512 : 507;
                play.Restart(PixelPosition.FromWhole(startX, startY), facing);
                Samus samus = play.Samus;
                samus.Inventory.Grant(Equipment.XrayScope);
                samus.Inventory.Fill(Amounts.Energy);
                if (crouched)
                    samus.ChangeState(new CrouchingState());
                // Each case of the capture begins with the beam alone chosen, and item select pressed once chooses the
                // scope: the case before leaves it chosen, as the cartridge keeps it, and a press would put it away.
                samus.SelectBeam();
                play.Step(Actions.ItemSelect);
                for (int update = 0; update < 40; update++)
                    play.Step(Actions.Run);
                string Case() => string.Join(',', cells.Take(4));
                Expect.True(samus.State is XrayState, $"case {Case()}: the scope is open, in {samus.State.GetType().Name}");
                (int seenX, int seenY) = (samus.Position.X.Whole, samus.Position.Y.Whole);
                play.Step(turns ? [facing == Facing.Right ? GameAction.Left : GameAction.Right] : []);
                for (int update = 0; samus.State is XrayState; update++)
                {
                    if (update == 10)
                        throw new CheckFailedException($"case {Case()}: the scope did not end.");
                    play.Step();
                }

                string expected = $"{int.Parse(cells[x][..4], System.Globalization.NumberStyles.HexNumber) - startX},{int.Parse(cells[y][..4], System.Globalization.NumberStyles.HexNumber) - 512},{cells[yRadius]},{cells[xDir]}";
                string actual = $"{samus.Position.X.Whole - seenX},{samus.Position.Y.Whole - seenY},{Hex(samus.HalfHeight)},{(samus.Facing == Facing.Left ? "04" : "08")}";
                Expect.Equal(expected, actual, $"case {Case()}: moved across and down, half height and facing, in {samus.State.GetType().Name}");
                cases++;
            }
        }

        Expect.Equal(384, cases, "the capture's cases");
    }

    /// <summary>
    /// The ball dropped onto a floor from 201, 202 or 203, either way and from two places a pixel apart, Up pressed for
    /// one update at 19, 20 or 21 to stand, and the way ahead held from update 60 down a run of 45-degree slopes: her
    /// place matches the original CPU's every update of 150. A stand at the right moment keeps a speed down, which
    /// takes her down the slopes at the flat's speed: Classic's Slopekiller (#425, its native capture
    /// <c>slopekiller-425.zip</c>, 36 cases). The room is the probe's, 144 blocks by 80, a floor along row 16 and from
    /// column 68 rightward, or 59 leftward, a slope of the cartridge's shape $12 a block lower each column, solid below.
    /// </summary>
    [Check(SplitsCases = true)]
    public void SlopekillersMatchTheCartridge()
    {
        // The cartridge's slope shape $12, a pixel a column, from its catalog: flipped ($52) for the descent rightward.
        int[] unitRise = [16, 15, 14, 13, 12, 11, 10, 9, 8, 7, 6, 5, 4, 3, 2, 1];
        GlitchRoom Room(bool left) => new($"slopekiller_{(left ? "left" : "right")}", [.. Enumerable.Range(0, 80).Select(row =>
            string.Concat(Enumerable.Range(0, 144).Select(column =>
            {
                int distance = left ? 59 - column : column - 68, floor = 16 + Math.Max(distance, 0);
                return row < floor ? '.' : row == floor && distance >= 0 ? 's' : '#';
            })))])
        {
            Tiles = new Dictionary<char, Dictionary<string, object>> { ['s'] = GlitchRoom.Slope(unitRise, 192, mirrored: !left) },
        };
        GlitchRoom right = Room(left: false), leftward = Room(left: true);
        RunPositionMatrix("slopekiller-425.zip", "slopekiller-425.csv", 36, 4, (key, recorded) =>
        {
            (bool left, int height, int phase) = (key[0] == 1, key[1], key[3]);
            PixelPosition at = PixelPosition.FromWhole(1024 + (left ? -phase : phase), height);
            return (left ? leftward : right, at, left, (play, samus) =>
            {
                samus.Inventory.Grant(Equipment.MorphBall);
                samus.ChangeState(new CrawlingState(inAir: true));
                samus.Position = at;
                samus.Velocity = PixelVelocity.Zero;
            }, (play, frame) => recorded.Held(frame));
        });
    }

    /// <summary>
    /// Samus standing under water with the Gravity Suit on, pausing, jumping on one of the last updates of the pause's
    /// darkening or the first after it, and in the pause keeping the suit on, switching it off on the equipment page,
    /// or never having had it: her place matches the original CPU's on every update of play, and whether the suit is on,
    /// through the darkening, after the pause and through the jump: Classic's Gravity Jump (#439, its capture
    /// <c>gravity-jump-439.zip</c>, 15 cases). A jump begun with the suit on and finished without it keeps the suit's
    /// speed up and loses the water's pull down. The room is the probe's, 144 blocks by 80 with a floor along row 32,
    /// under water from 8 down. The check plays the probe's input on each update of play, and drives the pause screen
    /// between: angle up to the equipment page, confirm on the suit where the case switches it off, and pause held to
    /// leave, the jump held through where it was begun before.
    /// </summary>
    [Check]
    public void GravityJumpsMatchTheCartridge()
    {
        string[] lines = Lines("gravity-jump-439.zip", "gravity-jump-439.csv");
        string[] header = lines[0].Split(',');
        GlitchRoom room = GlitchRoom.Open("gravity_jump", 144, 80, (_, row) => row >= 32) with { Liquid = ("liquids/water.json", 8) };
        var cases = lines.Skip(1).Select(line => line.Split(',')).GroupBy(cells => (Mode: int.Parse(cells[0]), Jump: int.Parse(cells[1]))).ToList();
        Expect.Equal(15, cases.Count);
        using var assets = new GlitchAssets();
        foreach (var group in cases)
        {
            (int mode, int jump) = group.Key;
            var recorded = new CaptureCase(header, [.. group]);
            using var play = new GlitchPlay(room, PixelPosition.FromWhole(1000, 491), Facing.Right, assets: assets);
            Samus samus = play.Samus;
            if (mode != 2)
                samus.Inventory.Grant(Equipment.GravitySuit);

            // In the pause: the jump stays held where it was begun before it; angle up turns to the equipment page;
            // confirm, pressed afresh, switches off the suit the selector begins on; pause held leaves. The jump's
            // button is the one that confirms: held, both are held.
            bool jumpHeld = jump <= 30;
            int inUse = 0;
            GameAction[] InThePause(PauseScreen screen)
            {
                var held = new List<GameAction>();
                if (screen.Doing == PauseScreen.Phase.InUse)
                {
                    inUse++;
                    if (inUse <= 40)
                        held.Add(Actions.AngleUp);
                    if (inUse > 220)
                        held.Add(GameAction.Pause);
                    if (mode == 1 && inUse == 200)
                        return [.. held, GameAction.Jump, GameAction.Confirm];
                    if (mode == 1 && inUse == 199)
                        return [.. held];
                }

                if (jumpHeld)
                    held.AddRange([GameAction.Jump, GameAction.Confirm]);
                return [.. held];
            }

            PlayAcrossThePause(play, recorded, $"case {mode},{jump}", InThePause, ("items", EquippedWord));
        }
    }

    /// <summary>
    /// Plays one of Classic's bomb chain captures: the ball at rest, bombs laid and the way taken by the input the probe
    /// recorded, her place compared with the original CPU's on every update. The room is the probe's, 16 blocks by 32
    /// with a floor along row 16, walls at its ends, and a ceiling along row 12 in the cases that have one.
    /// </summary>
    private static void RunBombChain(string zip, string entry, int cases)
    {
        GlitchRoom open = GlitchRoom.Open("bomb_chain_open", 16, 32, (column, row) => row == 16 || (row < 16 && column is 0 or 15));
        GlitchRoom low = GlitchRoom.Open("bomb_chain_low", 16, 32, (column, row) => row is 12 or 16 || (row < 16 && column is 0 or 15));
        RunPositionMatrix(zip, entry, cases, ["left", "ceiling", "travel", "spacing"], (key, recorded) =>
            (key[1] == 1 ? low : open, PixelPosition.FromWhole(128, 235), key[0] == 1, (play, samus) =>
            {
                samus.Inventory.Grant(Equipment.MorphBall);
                samus.Inventory.Grant(Equipment.Bombs);
                samus.ChangeState(new CrawlingState());
                Expect.Equal(249, samus.Position.Y.Whole);
            }, (play, frame) => recorded.Held(frame)));
    }


    /// <summary>A 16.16 word pair as pixels.</summary>
    private static Pixels Parts(uint value) => Pixels.FromParts((int)(value >> 16), (int)(value & 0xFFFF));

    /// <summary>A speed across, leftward when <paramref name="left"/>.</summary>
    private static Pixels Signed(Pixels speed, bool left) => left ? -speed : speed;

}
