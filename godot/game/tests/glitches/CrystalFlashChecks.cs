using Engine.Actors;
using Engine.Input;
using Engine.Shared;
using Engine.Tests;
using Game.Data;
using static Game.Tests.Glitches.Captures;

namespace Game.Tests.Glitches;

/// <summary>
/// The crystal flash as the cartridge's starts and runs, glitches included: Classic's technique verifications, each
/// against the original CPU's records its capture keeps.
/// </summary>
public sealed class CrystalFlashChecks
{
    /// <summary>Where she lays the bomb, as a ball on the floor of <see cref="Room"/>.</summary>
    private static readonly PixelPosition LaidAt = PixelPosition.FromWhole(128, 249);

    /// <summary>A room of one screen with a floor along row 16.</summary>
    private static GlitchRoom Room { get; } = GlitchRoom.Open("crystal_flash", 16, 32, (_, row) => row == 16);

    /// <summary>
    /// A Power Bomb laid by the ball, facing either way, and its blast ending with her as the probe set her: energy 49,
    /// 50, 51; each ammunition at 9, 10 or 11, or none; a reserve of one, or an empty reserve owned; moving down by a
    /// pixel or a part of one; a pixel or a part of one off the bomb either way; Down let go, Jump held besides, and
    /// every set of Down, the two angle actions and the attack held; with her hit immunity at 96. The flash starts
    /// exactly where the original CPU's did (the cartridge's pose $D3/$D4), and her energy, ammunition and immunity,
    /// cleared by a flash that starts, match: Classic's crystal flash admission (#408, its probe
    /// <c>native-crystal-flash-probe.h</c> run again on the original CPU, <c>admission.csv</c>, 88 cases). The probe
    /// ran the bomb's cleanup on her state as set; the check lays the bomb and sets what the case changes on the update
    /// before the blast ends, whose answer is the cleanup's. The probe's two cases with its shoot button moved to B are
    /// played as the actions they come to, the game's attack being the attack wherever it is: B held with Down and both
    /// angles is the chord with the attack, and X held with them, no longer the attack, is the chord without it. Not
    /// played: no energy, which the cartridge never leaves her with as a blast ends (an update that ends with none ends
    /// her, $82:DB69, before her Power Bomb's blast can); and the knockback the probe set, which only a hit gives and the
    /// hit's immunity, set besides, already stands for.
    /// </summary>
    [Check]
    public void CrystalFlashesStartAsOnTheCartridge()
    {
        string[] lines = Lines("crystal-flash-408.zip", "admission.csv");
        Expect.Equal("case,left,pose,flag,immunity,knockback,health,missiles,supers,pbs", lines[0]);
        int decidedOn = UpdatesToTheBlastsEnd();
        var failures = new List<string>();
        int played = 0;
        foreach (string[] fields in lines.Skip(1).Select(line => line.Split(',')))
        {
            (int test, bool left) = (int.Parse(fields[0]), fields[1] == "1");
            if (test is 17)
                continue;
            bool starts = fields[2] is "00D3" or "00D4";
            var expected = string.Join(",", starts ? "flash" : "ball", starts ? "none" : "immune",
                Convert.ToInt32(fields[6], 16), Convert.ToInt32(fields[7], 16), Convert.ToInt32(fields[8], 16), Convert.ToInt32(fields[9], 16));

            using var play = new GlitchPlay(Room, PixelPosition.FromWhole(LaidAt.X.Whole, 235), left ? Facing.Left : Facing.Right);
            Samus samus = play.Samus;
            Arm(samus, test);
            GameAction[] chord = Chord(test);
            play.HoldAlready([.. chord.Where(action => action != GameAction.Attack)]);
            play.Step([.. chord.Where(action => action != GameAction.Attack), GameAction.Attack]);
            for (int update = 1; update < decidedOn; update++)
                play.Step(chord);

            // What the case changes stands as the blast ends: set at the end of the update before.
            Offset(samus, test);
            samus.BeInvincibleFor(96);
            play.Step(chord);
            string actual = string.Join(",", samus.State is CrystalFlashState ? "flash" : "ball", samus.IsInvincible ? "immune" : "none",
                samus.Inventory.Amount(Amounts.Energy), samus.Inventory.Amount(Amounts.Missiles), samus.Inventory.Amount(Amounts.SuperMissiles),
                samus.Inventory.Amount(Amounts.PowerBombs));
            if (actual != expected)
                failures.Add($"case {test} {(left ? "left" : "right")}: state,immunity,energy,missiles,supers,pbs expected {expected}, got {actual}, in {samus.State.GetType().Name}");
            played++;
        }

        Expect.Equal(86, played, "the cases played");
        if (failures.Count > 0)
            throw new CheckFailedException($"{failures.Count} cases differ: {string.Join("; ", failures)}.");
    }

    /// <summary>
    /// The chord pressed on the standard buttons, a controller's and a keyboard's, starts a crystal flash: the buttons
    /// give the menus' actions beside play's (down the menus' down, the keyboard's attack their cancel), and those are
    /// nothing held besides the chord.
    /// </summary>
    [Check]
    public void TheChordOnTheStandardButtonsStartsACrystalFlash()
    {
        int decidedOn = UpdatesToTheBlastsEnd();
        foreach (bool keyboard in new[] { false, true })
        {
            using var play = new GlitchPlay(Room, PixelPosition.FromWhole(LaidAt.X.Whole, 235), Facing.Right);
            Arm(play.Samus, 0);
            GameAction[] chord = Chord(0), given = GivenWith(play, chord, keyboard), before = [.. given.Where(action => action != GameAction.Attack)];
            Expect.True(given.Length > chord.Length, "the buttons of the chord give actions of the menus too");
            play.HoldAlready(before);
            for (int update = 0; update <= decidedOn; update++)
                play.Step(given);
            Expect.True(play.Samus.State is CrystalFlashState, $"a crystal flash starts on the {(keyboard ? "keyboard" : "controller")}, not {play.Samus.State.GetType().Name}");
        }
    }

    /// <summary>Every action the game is given while the buttons of <paramref name="actions"/>, on the keyboard or on a controller, are held.</summary>
    private static GameAction[] GivenWith(GlitchPlay play, GameAction[] actions, bool keyboard)
    {
        Engine.Core.Options options = play.Session.Options;
        var buttons = actions.SelectMany(action => options.ButtonsOf(action.Name)).Where(button => button.StartsWith("key:", StringComparison.Ordinal) == keyboard).ToHashSet();
        return [.. play.Session.Definition.AllActions.Where(action => options.ButtonsOf(action.Name).Any(buttons.Contains))];
    }

    /// <summary>
    /// A crystal flash from its start to her being let go, facing either way and at each of the eight places on the
    /// clock's count of eight its updates may begin from, with energy 49 of 1,499 and ten of each ammunition, and her
    /// hit immunity set to 77 before each update: on every update her height from where she began, her energy and
    /// ammunition, whether she is immune and whether she is still in the flash match the original CPU's, ten updates
    /// of rising two pixels, a kind of ammunition drained on each eighth, her immunity cleared from the tenth rise on,
    /// and the finish. Classic's crystal flash lifetime (#408, its probe <c>native-crystal-flash-probe.h</c> run again
    /// on the original CPU, <c>lifetime.csv</c>, 4,088 updates). The probe's count of eight is the game's clock, whose
    /// place the check sets by the updates it plays before the bomb is laid. Her immunity is not compared on the
    /// first update: the probe set it after running the bomb's cleanup, which clears it, and before the flash's first
    /// rise, where in the game the flash's start and its first rise are one update. Her knockback, which the probe
    /// set before each update too, has no counterpart outside a hit.
    /// </summary>
    [Check]
    public void CrystalFlashesRunAsOnTheCartridge() => RunFlashes("lifetime.csv", touched: false, 4088);

    /// <summary>
    /// The same flash, in no suit, the Varia Suit or the Gravity Suit, touched once by a Ripper (5 of contact damage)
    /// on its thirtieth update and not set immune before each update: the touch takes 5, 2 or 1 of her energy and
    /// nothing else, the flash going on as it was, and every update matches the original CPU's as above. Classic's
    /// crystal flash contact (#408, its probe run again on the original CPU, <c>contact.csv</c>, 12,264 updates). The
    /// probe ran the enemy's touch before the flash's update; the check lands it on her as that update begins.
    /// </summary>
    [Check]
    public void CrystalFlashesTakeATouchAsOnTheCartridge() => RunFlashes("contact.csv", touched: true, 12264);

    /// <summary>
    /// A crystal flash in Draygon's grip: the grip counts her struggles on the word the flash counts each kind of her
    /// ammunition's drains down on, so struggles in a flash's drain keep it on one kind past its last, and the count
    /// runs on below nought; a grip taken during a flash ends the flash and starts the count again. As
    /// <see cref="RunFlashesInDraygonsGrip"/> plays them, her state, her height from where she began, her ammunition of
    /// each kind and her energy match the original CPU's every update of 120, or to the update Left and Right in turn
    /// have struggled her free on, after which the probe moved her by nothing of her own: Classic's Draygon crystal
    /// flash (#431, its native capture <c>draygon-crystal-431.zip</c>, 16 cases). The probe ran the flash's movement
    /// and the grip's own turn alone.
    /// </summary>
    [Check]
    public void CrystalFlashesInDraygonsGripMatchTheCartridge() =>
        RunFlashesInDraygonsGrip("draygon-crystal-431.zip", "draygon-crystal-431-native.csv", 16, 120, firstDrain: 16, wholePlay: false);

    /// <summary>
    /// The same 16 cases played on with all of her own play, 430 updates: the flash done or the grip broken, she falls
    /// to the floor, lands, and later jumps with Up held where the probe's input has her, which sparks her up into the
    /// ceiling where the flash has left her its charge. Her state, her place across
    /// and down to the part of a pixel, her ammunition and her energy match the original CPU's every update: Classic's
    /// Draygon crystal flash runtime continuation (#431, <c>draygon-crystal-431-runtime.csv</c>, 6,880 updates).
    /// </summary>
    [Check]
    public void CrystalFlashesInDraygonsGripPlayOnAsOnTheCartridge() =>
        RunFlashesInDraygonsGrip("draygon-crystal-431.zip", "draygon-crystal-431-runtime.csv", 16, 430, firstDrain: 14, wholePlay: true);

    /// <summary>
    /// The flash cut short by Left and Right in turn, gripped first or twelve updates in, facing either way, and then
    /// nothing pressed from update 300 to 1,000, as <see cref="RunFlashesInDraygonsGrip"/> plays them: her place, state,
    /// ammunition and energy match the original CPU's every update while the charge the flash kept runs its course:
    /// Classic's Shinespark Suit lifetime (#430, its native capture <c>flash-lifetime-430.zip</c>, 4 cases).
    /// </summary>
    [Check]
    public void CrystalFlashChargesKeptInDraygonsGripLastAsOnTheCartridge() =>
        RunFlashesInDraygonsGrip("flash-lifetime-430.zip", "flash-lifetime-430-lifetime.csv", 4, 1000, firstDrain: 14, wholePlay: true, comparesCharge: true);

    /// <summary>
    /// As <see cref="CrystalFlashChargesKeptInDraygonsGripLastAsOnTheCartridge"/> to update 350: Classic's kept charge's
    /// beam (#430, entry <c>flash-lifetime-430-beam.csv</c>, 4 cases of 351), whose play matches the original CPU's every
    /// update. The capture's last columns are the colours and sprite of a shot fired on 350, which the kept charge's
    /// colouring greys, as her beams' colours are laid over while it shows (<c>Colours.LayOverBeams</c>): presentation,
    /// not compared here.
    /// </summary>
    [Check]
    public void CrystalFlashChargesKeptPlayAsOnTheCartridgeUnderTheBeamCapture() =>
        RunFlashesInDraygonsGrip("flash-lifetime-430.zip", "flash-lifetime-430-beam.csv", 4, 351, firstDrain: 14, wholePlay: true, comparesCharge: true);

    /// <summary>
    /// As <see cref="CrystalFlashChargesKeptInDraygonsGripLastAsOnTheCartridge"/> to update 350, and then the game saved
    /// where she stands, as a save station saves it (<see cref="Engine.Core.GameSession.RequestSave"/>), which keeps the
    /// charge she holds; her energy then gone, she dies, and the game over's continue takes the saved game up again,
    /// with no charge and none of the flash, her energy as it was saved: Classic's save and reload of a kept charge
    /// (#430, entry <c>flash-lifetime-430-save.csv</c>, 4 cases of 351). The room is given a place play begins at where
    /// she stands, as a save station's room has one.
    /// </summary>
    [Check]
    public void CrystalFlashChargesKeptAreLostToAReloadAsOnTheCartridge()
    {
        string[] header = Lines("flash-lifetime-430.zip", "flash-lifetime-430-save.csv")[0].Split(',');
        int Column(string name) => Array.IndexOf(header, name) is var at and >= 0 ? at
            : throw new CheckFailedException($"The capture has no column \"{name}\".");
        (int savedTimer, int reloadedTimer, int health, int x) = (Column("saved_timer"), Column("reloaded_timer"), Column("health"), Column("x"));
        const string SavePoint = "flash_save";
        RunFlashesInDraygonsGrip("flash-lifetime-430.zip", "flash-lifetime-430-save.csv", 4, 351, firstDrain: 14, wholePlay: true, comparesCharge: true,
            roomOf: (right, _) => DraygonFlashRoom with
            {
                Name = $"flash_save_{right}",
                Furnishing = () => [new Engine.World.EntryPoint { Name = SavePoint, Position = new Godot.Vector2(right ? 0x13F : 0xC1, 491) }],
            },
            afterwards: (play, last) =>
            {
                Samus samus = play.Samus;
                play.Session.RequestSave(GlitchRoom.ScenePath, SavePoint);
                play.Step();
                Expect.Equal(last[savedTimer] != "0000", samus.ReadsAsHoldingShine, "saving keeps the charge she holds");
                int saved = samus.Inventory.Amount(Amounts.Energy);
                Expect.Equal(Convert.ToInt32(last[health], 16), saved);

                // Her energy gone, she dies, and the game over's continue takes the saved game up.
                samus.Inventory.Restore(Amounts.Energy, 0);
                for (int update = 0; play.Session.Mode is not Engine.Core.PlayingMode || ReferenceEquals(play.Samus, samus) || play.Samus.State is AppearingState; update++)
                {
                    if (update == 5000)
                        throw new CheckFailedException($"The saved game was not taken up again; the game is in {play.Session.Mode.GetType().Name}.");
                    play.Step(update % 2 == 0 ? [GameAction.Confirm] : []);
                }

                Samus again = play.Samus;
                Expect.Equal(last[reloadedTimer] != "0000", again.ReadsAsHoldingShine, "the game taken up again keeps no charge");
                Expect.False(again.State is CrystalFlashState or ShinesparkState, $"the game taken up again has none of the flash ({again.State.GetType().Name})");
                Expect.Equal(saved, again.Inventory.Amount(Amounts.Energy));
                Expect.Equal(Convert.ToInt32(last[x], 16), again.Position.X.Whole);
            });
    }

    /// <summary>
    /// As <see cref="CrystalFlashChargesKeptInDraygonsGripLastAsOnTheCartridge"/>, nothing pressed from update 300, and
    /// a fresh crystal flash offered as update 351 opens (the probe's admission at the end of 350): gripped in the
    /// flash, she still has the energy and ammunition for it, and it begins, runs its course and ends the charge the first
    /// kept; gripped first, her missiles are spent, and it is refused, the kept charge going on. Her state, ammunition,
    /// energy, charge and, but for a refused offer, her place match the original CPU's every update of 800: Classic's
    /// fresh crystal flash after a kept charge (#430, entry <c>flash-lifetime-430-repeat.csv</c>, 4 cases).
    /// </summary>
    [Check]
    public void FreshCrystalFlashesAfterAKeptChargeMatchTheCartridge() =>
        RunFlashesInDraygonsGrip("flash-lifetime-430.zip", "flash-lifetime-430-repeat.csv", 4, 800, firstDrain: 14, wholePlay: true, comparesCharge: true, flashOfferedOn: 351);

    /// <summary>
    /// As <see cref="CrystalFlashChargesKeptInDraygonsGripLastAsOnTheCartridge"/>, with the Speed Booster, from 1,152
    /// across, Left and Right in turn (<c>mode</c> 2) or one press of Right then held (3): nothing pressed to update 350,
    /// then a run with Run held the way she faces, to 490 with a store of the charge by Down and the angle up there, or
    /// stopped at 390 before the boost's fourth stage; nothing after. Her place, state, ammunition and energy match the
    /// original CPU's every update of 700: Classic's recharge of a kept flash charge (#430, 8 cases).
    /// </summary>
    [Check]
    public void CrystalFlashChargesKeptInDraygonsGripRechargeAsOnTheCartridge() =>
        RunFlashesInDraygonsGrip("flash-lifetime-430.zip", "flash-lifetime-430-recharge.csv", 8, 700, firstDrain: 14, wholePlay: true, comparesCharge: true, startX: 1152, speedBooster: true);

    /// <summary>
    /// As <see cref="CrystalFlashChargesKeptInDraygonsGripLastAsOnTheCartridge"/>, with the X-ray Scope chosen and Run
    /// held on update 350: the scope is taken up, and the charge the flash kept is gone with it. Her place, state,
    /// ammunition, energy and whether she holds a charge match the original CPU's every update of 351: Classic's X-ray
    /// cancellation of a kept flash charge (#430, 4 cases). The probe called the scope's admission itself on that
    /// update; here her input asks for it.
    /// </summary>
    [Check]
    public void CrystalFlashChargesKeptInDraygonsGripEndInTheScopeAsOnTheCartridge() =>
        RunFlashesInDraygonsGrip("flash-lifetime-430.zip", "flash-lifetime-430-xray.csv", 4, 351, firstDrain: 14, wholePlay: true, comparesCharge: true, scopeOn: 350);

    /// <summary>
    /// As <see cref="CrystalFlashChargesKeptInDraygonsGripLastAsOnTheCartridge"/>, with a block of Maridia's sand
    /// written into the room on update 350, in the block of her feet as she stands on the floor (or of her head, in
    /// <c>mode</c> 2): none (0), the quicksand surface (1, 2, and 6, where the probe wrote a block that copies the
    /// surface beside it), submerging quicksand (3), a slow or fast sandfall (4, 5), or a solid block (7). Her place,
    /// state, ammunition, energy and the charge the flash kept match the original CPU's every update of 351: no sand
    /// takes the charge. Classic's sand and a kept flash charge (#430, 32 cases); the probe ran the blocks' touch alone
    /// on that update.
    /// </summary>
    [Check]
    public void CrystalFlashChargesKeptInDraygonsGripSurviveSandAsOnTheCartridge()
    {
        string[] blocks = ["", "blocks/air_quicksand_surface.json", "blocks/air_quicksand_surface.json", "blocks/air_submerging_quicksand.json",
            "blocks/air_slow_sandfall.json", "blocks/air_fast_sandfall.json", "blocks/air_quicksand_surface.json", "solid"];
        GlitchRoom Room(bool right, int mode)
        {
            GlitchRoom room = DraygonFlashRoom with { Name = $"draygon_crystal_sand_{right}_{mode}" };
            if (mode == 0)
                return room;
            // Where she stands from 300 on, on the floor along row 32: 193 across (319 facing right), her feet in row 31
            // and her head in row 29.
            int column = (right ? 319 : 193) >> 4, row = mode == 2 ? 29 : 31;
            char tile = mode == 7 ? '#' : 'S';
            return room with
            {
                Tiles = mode == 7 ? room.Tiles : new Dictionary<char, Dictionary<string, object>> { ['S'] = new() { ["kind"] = "block", ["block"] = blocks[mode] } },
                Patches = new Dictionary<string, (int Column, int Row, IReadOnlyList<string> Rows)>
                {
                    ["sand"] = (column, row, [mode == 6 ? $"{tile}{tile}" : $"{tile}"]),
                },
            };
        }

        RunFlashesInDraygonsGrip("flash-lifetime-430.zip", "flash-lifetime-430-sand.csv", 32, 351, firstDrain: 14, wholePlay: true, comparesCharge: true,
            roomOf: (right, mode) => Room(right, mode),
            beforeUpdate: (play, mode, update) =>
            {
                if (update == 350 && mode != 0)
                    play.Room.Terrain.ApplyPatch("sand");
            });
    }

    /// <summary>The probe's room for the Draygon flash captures: 144 blocks by 80, a ceiling along row 16 and a floor along row 32.</summary>
    private static GlitchRoom DraygonFlashRoom { get; } = GlitchRoom.Open("draygon_crystal", 144, 80, (_, row) => row is 16 or 32);

    /// <summary>
    /// Plays one of Classic's Draygon crystal flash captures: gripped and then flashing (<c>order</c> 0), or flashing
    /// and gripped twelve updates in (1), facing either way, with no pad input, one press of Right, Left and Right in
    /// turn, or Right held, as the capture's input words have it. A grip of 60 struggles holds her where she is, and she
    /// lets herself go as a struggle breaks it, as she does from Draygon's. She has 49 of 99 energy and ten of each kind
    /// of ammunition, at (<paramref name="startX"/>, 400), with the Speed Booster where <paramref name="speedBooster"/>, in the probe's room, 144 blocks by 80 with a ceiling along row 16 and a floor along
    /// row 32, the clock's count of eight reading nought
    /// on <paramref name="firstDrain"/>, the update of the flash's first drain in the capture. Each update compares her state (flashing, held or free), her height from where
    /// she began, her ammunition and her energy; with <paramref name="wholePlay"/> her place across and down to the
    /// part of a pixel too, and with <paramref name="comparesCharge"/> whether she holds a charge (the cartridge's shine
    /// timer at work, the game's <see cref="Samus.ReadsAsHoldingShine"/>): the captures of the charge a cut-short flash
    /// keeps, where that timer is the charge, and not the runtime one's, where it also counts a finished flash's
    /// colours and a spark's windup, through all <paramref name="updates"/>, and otherwise only to her release.
    /// </summary>
    /// <param name="flashOfferedOn">
    /// The update as which a crystal flash is offered afresh, the probe's admission at the end of the update before it:
    /// a Power Bomb laid where she stood then, early enough that its blast ends as this update opens, and the chord held
    /// on it. The capture's state on the update before is read as the one before it, which play shows its admission
    /// from. Where the capture refuses the flash, the bomb may throw her and the chord crouches her, where the probe had
    /// no bomb and pressed nothing: her place is compared no further from the bomb's laying.
    /// </param>
    private static void RunFlashesInDraygonsGrip(string zip, string entry, int expectedCases, int updates, int firstDrain, bool wholePlay, bool comparesCharge = false, int startX = 256, bool speedBooster = false, int? scopeOn = null,
        Func<bool, int, GlitchRoom>? roomOf = null, Action<GlitchPlay, int, int>? beforeUpdate = null, int? flashOfferedOn = null,
        Action<GlitchPlay, string[]>? afterwards = null)
    {
        int bombLife = flashOfferedOn is null ? 0 : PowerBombLifetime(DraygonFlashRoom);
        string[] lines = Lines(zip, entry);
        string[] header = lines[0].Split(',');
        int Column(string name) => Array.IndexOf(header, name) is var at and >= 0 ? at
            : throw new CheckFailedException($"The capture has no column \"{name}\".");
        (int order, int right, int mode, int frame, int input, int handler, int y, int health, int missiles, int supers, int pbs) =
            (Column("order"), Column("right"), Column("mode"), Column("frame"), Column("input"), Column("handler"), Column("y"),
                Column("health"), Column("missiles"), Column("supers"), Column("pbs"));
        (int x, int xsub, int ysub) = wholePlay ? (Column("x"), Column("xsub"), Column("ysub")) : (-1, -1, -1);
        int shine = comparesCharge ? Column("shine") : -1;
        using var assets = new GlitchAssets();
        var failures = new List<string>();
        int cases = 0;
        foreach (var group in lines.Skip(1).Select(line => line.Split(',')).GroupBy(fields => (Order: fields[order], Right: fields[right], Mode: fields[mode])))
        {
            cases++;
            string[][] rows = [.. group];
            Expect.Equal(updates, rows.Length);
            bool gripFirst = group.Key.Order == "0";
            GlitchRoom room = roomOf?.Invoke(group.Key.Right == "1", int.Parse(group.Key.Mode)) ?? DraygonFlashRoom;
            using var play = new GlitchPlay(room, PixelPosition.FromWhole(startX, 400), group.Key.Right == "1" ? Facing.Right : Facing.Left, assets: assets);
            Samus samus = play.Samus;
            if (speedBooster)
                samus.Inventory.Grant(Equipment.SpeedBooster);
            if (scopeOn is not null)
            {
                samus.Inventory.Grant(Equipment.XrayScope);
                samus.Select(Equipment.XrayScope);
            }
            samus.Inventory.SetCapacity(Amounts.Energy, 99);
            samus.Inventory.Restore(Amounts.Energy, 49);
            foreach (string amount in new[] { Amounts.Missiles, Amounts.SuperMissiles, Amounts.PowerBombs })
            {
                samus.Inventory.SetCapacity(amount, 10);
                samus.Inventory.Fill(amount);
            }

            // The drains fall on the probe's updates from firstDrain, eight apart: the clock is put where its count of eight
            // reads nought on that update.
            while ((play.Session.Clock.Updates + firstDrain) % 8 != 0)
                play.Step();
            samus.Position = PixelPosition.FromWhole(startX, 400);
            samus.Velocity = PixelVelocity.Zero;
            samus.FallFromRest();
            if (gripFirst)
                samus.Seize(new Grip(60));
            samus.ChangeState(new CrystalFlashState());
            int? startY = null;
            int expectedStartY = Convert.ToInt32(rows[0][y], 16);
            bool placeCompared = wholePlay;
            foreach (string[] fields in rows)
            {
                int update = int.Parse(fields[frame]);
                if (!gripFirst && update == 12)
                    samus.Seize(new Grip(60));
                beforeUpdate?.Invoke(play, int.Parse(group.Key.Mode), update);
                if (flashOfferedOn is int offered && update == offered - bombLife)
                {
                    string[] before = rows.Single(row => int.Parse(row[frame]) == offered - 1);
                    LayPowerBomb(samus, PixelPosition.FromWhole(Convert.ToInt32(before[x], 16), Convert.ToInt32(before[y], 16)));

                    // Where the capture refuses the flash, the bomb, which the probe had none of, is free to throw her
                    // as she stands on it, and the chord to crouch her: her place is compared no further.
                    if (rows.Single(row => int.Parse(row[frame]) == offered)[handler] is not ("D678" or "D6CE" or "D75B"))
                        placeCompared = false;
                }

                GameAction[] held = update == flashOfferedOn ? [Actions.AngleUp, Actions.AngleDown, GameAction.Down, GameAction.Attack] : ActionsHeld(fields[input]);
                play.Step(update == scopeOn ? [.. held, Actions.Run] : held);
                startY ??= samus.Position.Y.Whole;
                string place = placeCompared ? $",{Hex(samus.Position.X.Whole)}{Hex(samus.Position.X.Fraction)},{Hex(samus.Position.Y.Whole)}{Hex(samus.Position.Y.Fraction)}" : "";
                place += comparesCharge ? $",{(samus.ReadsAsHoldingShine ? "charged" : "none")}" : "";
                string actual = string.Join(",", samus.State is CrystalFlashState ? "flash" : samus.State is GrabbedState ? "held" : "free",
                    placeCompared || !wholePlay ? samus.Position.Y.Whole - startY.Value : "-", Hex(samus.Inventory.Amount(Amounts.Missiles) & 0xFFFF),
                    Hex(samus.Inventory.Amount(Amounts.SuperMissiles) & 0xFFFF), Hex(samus.Inventory.Amount(Amounts.PowerBombs) & 0xFFFF),
                    Hex(samus.Inventory.Amount(Amounts.Energy))) + place;
                string handlerRead = update == flashOfferedOn - 1 ? rows.Single(row => int.Parse(row[frame]) == update - 1)[handler] : fields[handler];
                string state = handlerRead is "D678" or "D6CE" or "D75B" ? "flash" : handlerRead == "E90E" ? "held" : "free";
                string expectedPlace = placeCompared ? $",{fields[x]}{fields[xsub]},{fields[y]}{fields[ysub]}" : "";
                expectedPlace += comparesCharge ? $",{(fields[shine] == "0000" ? "none" : "charged")}" : "";
                string expected = string.Join(",", state, placeCompared || !wholePlay ? (Convert.ToInt32(fields[y], 16) - expectedStartY).ToString(System.Globalization.CultureInfo.InvariantCulture) : "-",
                    fields[missiles], fields[supers], fields[pbs], fields[health]) + expectedPlace;
                if (actual != expected)
                {
                    failures.Add($"order {group.Key.Order} right {group.Key.Right} mode {group.Key.Mode} update {update}: state,risen,missiles,supers,pbs,energy{(wholePlay ? ",x,y" : "")}{(comparesCharge ? ",charge" : "")} expected {expected}, got {actual} in {samus.State.GetType().Name}");
                    break;
                }

                // The probe moved her by nothing of her own once let go.
                if (!wholePlay && state == "free")
                    break;
            }

            if (failures.Count == 0)
                afterwards?.Invoke(play, rows[^1]);
        }

        Expect.Equal(expectedCases, cases);
        if (failures.Count > 0)
            throw new CheckFailedException($"{failures.Count} cases differ: {string.Join("; ", failures)}.");
    }

    /// <summary>
    /// A suit collected as a crystal flash begins: its collecting is laid over the flash, which is held off until the
    /// suit's light has gone out, and then rises, drains and finishes from where it was. The light keeps its stage in
    /// the count the flash drains on, and leaves it at nought, so the flash's first drain ends the missiles' turn at
    /// one. Facing either way, the Varia Suit or the Gravity Suit, with 49 of 99 energy and ten of each ammunition, a
    /// jump on update 400 and Up with it after: her place across and down to the part of a pixel, her energy and her
    /// ammunition match the original CPU's every update of 440: Classic's suit collected in a crystal flash (#434, its
    /// native capture <c>flash-interruptions-434.zip</c>, entry <c>suit-flow.csv</c>, 12 cases). A bomb of hers bursting
    /// at her as the light goes out throws her out of the flash, whose charge she keeps, so that the jump at 400 sparks
    /// her up into the ceiling with no Speed Booster: the Shinespark Suit. One thirteen pixels to her side misses her,
    /// and the flash finishes. The suit puts her at (120, 136) of the view, here with its top at 355, as the probe's
    /// was; the room is the probe's, with a ceiling along row 16 and a floor along row 32.
    /// </summary>
    [Check]
    public void SuitsCollectedInACrystalFlashMatchTheCartridge() => RunSuitsInAFlash("suit-flow.csv", 12, (samus, bomb, bombs, fuse) =>
    {
        // A bomb of hers, where she is or thirteen pixels to her side, laid so that its fuse throws her on update 162,
        // as the probe's bomb, built at the light's end, did.
        int laid = 163 - (fuse.LastsUpdates - samus.Values.BombJumpFuseLeft);
        return update =>
        {
            if (bomb != 0 && update == laid)
                samus.Weapons.Launch(samus, bombs, PixelPosition.FromWhole(120 + (bomb == 2 ? 13 : 0), 491), PixelVelocity.Zero, fuse);
        };
    });

    /// <summary>
    /// As <see cref="SuitsCollectedInACrystalFlashMatchTheCartridge"/>, with a bomb of hers laid where she is before the
    /// flash begins, 7 to 11 updates of its fuse left (<c>bomb</c> 0 to 4). With 9 to 11 left its throw is asked for
    /// while the suit's light holds her, and waits for her to be let go: it throws her out of the flash then, keeping
    /// its charge, and the jump at 400 sparks her. With 7 or 8 its throw has passed before the flash, which finishes.
    /// Classic's bomb fuse around a suit (#434, entry <c>suit-fuse.csv</c>, 20 cases).
    /// </summary>
    [Check]
    public void BombsLaidBeforeASuitInACrystalFlashMatchTheCartridge() => RunSuitsInAFlash("suit-fuse.csv", 20, (samus, bomb, bombs, fuse) =>
    {
        samus.Weapons.Launch(samus, bombs, PixelPosition.FromWhole(120, 491), PixelVelocity.Zero, fuse with { LastsUpdates = 7 + bomb });
        return _ => { };
    });

    /// <summary>
    /// Plays one of Classic's captures of a suit collected in a crystal flash (#434, <c>flash-interruptions-434.zip</c>),
    /// as <see cref="SuitsCollectedInACrystalFlashMatchTheCartridge"/> says, with the bomb its <c>bomb</c> column
    /// gives laid by <paramref name="layBomb"/>: as the case is set up, or on the updates the action it returns lays it.
    /// </summary>
    private static void RunSuitsInAFlash(string entry, int expectedCases, Func<Samus, int, WeaponStats, ProjectileSettings, Action<int>> layBomb)
    {
        string[] lines = Lines("flash-interruptions-434.zip", entry);
        string[] header = lines[0].Split(',');
        int Column(string name) => Array.IndexOf(header, name) is var at and >= 0 ? at
            : throw new CheckFailedException($"The capture has no column \"{name}\".");
        (int right, int gravity, int bomb, int frame, int x, int y, int ysub, int health, int missiles, int supers, int pbs) =
            (Column("right"), Column("gravity"), Column("bomb"), Column("frame"), Column("x"), Column("y"), Column("ysub"),
                Column("health"), Column("missiles"), Column("supers"), Column("pbs"));
        GlitchRoom room = DraygonFlashRoom with { Name = "suit_flash" };
        using var assets = new GlitchAssets();
        var failures = new List<string>();
        int cases = 0;
        foreach (var group in lines.Skip(1).Select(line => line.Split(',')).GroupBy(fields => (Right: fields[right] == "1", Gravity: fields[gravity] == "1", Bomb: fields[bomb])))
        {
            cases++;
            using var play = new GlitchPlay(room, PixelPosition.FromWhole(120, 491), group.Key.Right ? Facing.Right : Facing.Left, assets: assets);
            Samus samus = play.Samus;
            samus.Inventory.Grant(Equipment.MorphBall);
            samus.Inventory.Grant(Equipment.Bombs);
            samus.Inventory.SetCapacity(Amounts.Energy, 99);
            samus.Inventory.Restore(Amounts.Energy, 49);
            foreach (string amount in new[] { Amounts.Missiles, Amounts.SuperMissiles, Amounts.PowerBombs })
            {
                samus.Inventory.SetCapacity(amount, 10);
                samus.Inventory.Fill(amount);
            }

            play.Session.Camera.MoveTo(0, 355);
            WeaponStats bombs = samus.Weapons.Named(Arsenal.Bomb);
            Action<int> lays = layBomb(samus, int.Parse(group.Key.Bomb), bombs, bombs.ShotsFor(samus.Inventory, charged: false)[0].Projectile);
            // The flash begins, and the suit becomes hers on the same update, its message passed.
            samus.ChangeState(new CrystalFlashState());
            samus.Inventory.Grant(group.Key.Gravity ? Equipment.GravitySuit : Equipment.VariaSuit);
            samus.OnItemCollected();
            samus.OnItemPickupEnded();
            // The probe called the suit's setup routine three updates after the pickup puts her in the light's place, as
            // the cartridge's play does: the game's collecting, begun as the pickup ends, is two updates on as the
            // probe's first is played.
            play.Step();
            play.Step();
            string label = $"{(group.Key.Right ? "right" : "left")} {(group.Key.Gravity ? "Gravity" : "Varia")} bomb {group.Key.Bomb}";
            foreach (string[] fields in group)
            {
                int update = int.Parse(fields[frame]);
                lays(update);
                play.Step(update < 400 ? [] : update == 400 ? [GameAction.Jump] : [GameAction.Up, GameAction.Jump]);
                string actual = string.Join(",", Hex(samus.Position.X.Whole), Hex(samus.Position.Y.Whole), Hex(samus.Position.Y.Fraction),
                    Hex(samus.Inventory.Amount(Amounts.Energy)), Hex(samus.Inventory.Amount(Amounts.Missiles) & 0xFFFF),
                    Hex(samus.Inventory.Amount(Amounts.SuperMissiles) & 0xFFFF), Hex(samus.Inventory.Amount(Amounts.PowerBombs) & 0xFFFF));
                string expected = string.Join(",", fields[x], fields[y], fields[ysub], fields[health], fields[missiles], fields[supers], fields[pbs]);
                if (actual != expected)
                {
                    failures.Add($"{label} update {update}: x,y,part,energy,missiles,supers,pbs expected {expected}, got {actual} in {samus.State.GetType().Name}");
                    break;
                }
            }
        }

        Expect.Equal(expectedCases, cases);
        if (failures.Count > 0)
            throw new CheckFailedException($"{failures.Count} cases differ: {string.Join("; ", failures)}.");
    }

    /// <summary>
    /// The rule of a struggle against Draygon's grip: a press of the pad's ways, newly pressed, that is not the last
    /// counted, counts one on the count a crystal flash shares, and frees her once that reaches 60, read by its sign.
    /// Gripped afresh, the last counted pattern (any of the sixteen of the four ways, or none) pressed and let go, the
    /// count then put at one of twelve seeds (0, 1, 58 to 61, $7FFF, $8000, $803A, $803B, $FFFE, $FFFF) as a crystal flash
    /// puts it, and the case's ways pressed with Shoot: the count, and whether she is still held, match the original
    /// CPU's: Classic's grip edges (#431, <c>draygon-crystal-431.zip</c>, entry <c>draygon-crystal-431-edges.csv</c>,
    /// all 12,288 cases, facing either way). The capture's grapple lock changes only a pose the cartridge would take
    /// next, which the game's grip holds her out of: count, last pattern and release are the same locked or not, and
    /// its cases are played alike.
    /// </summary>
    [Check(SplitsCases = true)]
    public void StrugglesAgainstDraygonsGripCountAsOnTheCartridge()
    {
        string[] lines = Lines("draygon-crystal-431.zip", "draygon-crystal-431-edges.csv");
        string[] header = lines[0].Split(',');
        int Column(string name) => Array.IndexOf(header, name) is var at and >= 0 ? at
            : throw new CheckFailedException($"The capture has no column \"{name}\".");
        (int right, int seed, int previous, int input, int counter, int active) =
            (Column("right"), Column("seed"), Column("previous"), Column("input"), Column("counter"), Column("active"));
        string[][] rows = [.. lines.Skip(1).Select(line => line.Split(','))];
        Expect.Equal(12288, rows.Length);
        using var assets = new GlitchAssets();
        var failures = new List<string>();
        foreach (bool facingRight in new[] { false, true })
        {
            using var play = new GlitchPlay(DraygonFlashRoom, PixelPosition.FromWhole(256, 491), facingRight ? Facing.Right : Facing.Left, assets: assets);
            Samus samus = play.Samus;
            var count = Compatibility.EscapeAndDrainCount.Of(play.Session);
            foreach ((string[] fields, int index) in rows.Select((fields, at) => (fields, at)))
            {
                if ((fields[right] == "1") != facingRight || !Engine.Tests.CheckShard.Takes(index))
                    continue;
                // Gripped afresh, with nothing held from the case before.
                samus.Seize(new Grip(60));
                play.Step();
                if (fields[previous] != "0000")
                {
                    play.Step(ActionsHeld(fields[previous]));
                    play.Step();
                }

                count.StartDrainCountdown(Convert.ToInt32(fields[seed], 16));
                play.Step(ActionsHeld(fields[input]));
                int expected = Convert.ToInt32(fields[counter], 16);
                bool counted = count.StrugglesReach(expected) && !count.StrugglesReach((expected + 1) & 0xFFFF);
                bool held = samus.State is GrabbedState;
                if (!counted || held != (fields[active] == "1"))
                    failures.Add($"{(facingRight ? "right" : "left")} seed {fields[seed]} previous {fields[previous]} input {fields[input]}: count {fields[counter]} {(counted ? "matched" : "differs")}, held expected {fields[active]}, got {(held ? 1 : 0)}");
                if (failures.Count >= 10)
                    break;
            }
        }

        Expect.Equal(0, failures.Count, string.Join("; ", failures));
    }

    /// <summary>
    /// The Power Bombs a crystal flash in Draygon's grip needs: as a ball at rest on the floor with 49 of 99 energy, ten
    /// missiles and super missiles and the Power Bombs chosen, she lays one, is gripped, and holds the chord until its
    /// blast ends. With ten, the bomb leaves her nine and the flash is refused (mode 0); a Power Bomb dropped where she
    /// lies and taken before the laying is lost to her full count (1), and one taken after it makes ten again, and the
    /// flash begins (2); one dropped a hundred pixels off is not taken (3); with nine at most, the laying leaves eight
    /// and the drop makes nine (4); with eleven and no drop the laying leaves ten (5). With a drop taken after the
    /// laying, Jump held with the chord (6) or her place a pixel off the bomb's (7) refuses it. Her Power Bombs,
    /// missiles and super missiles at each of the five stages, and whether the flash began, match the original CPU's:
    /// Classic's ten-capacity refill (#431, <c>draygon-crystal-431.zip</c>, entry <c>draygon-crystal-431-refill.csv</c>,
    /// all 80 rows of 16 cases). The probe's grip is Draygon's; here a grip of 60 struggles, which the held chord does
    /// not loosen.
    /// </summary>
    [Check]
    public void PowerBombDropsBeforeACrystalFlashInDraygonsGripMatchTheCartridge()
    {
        string[] lines = Lines("draygon-crystal-431.zip", "draygon-crystal-431-refill.csv");
        string[] header = lines[0].Split(',');
        int Column(string name) => Array.IndexOf(header, name) is var at and >= 0 ? at
            : throw new CheckFailedException($"The capture has no column \"{name}\".");
        (int right, int mode, int stage, int pbs, int missiles, int supers, int flash) =
            (Column("right"), Column("mode"), Column("stage"), Column("pbs"), Column("missiles"), Column("supers"), Column("flash"));
        int lifetime = PowerBombLifetime(DraygonFlashRoom);
        using var assets = new GlitchAssets();
        var failures = new List<string>();
        int cases = 0;
        foreach (var group in lines.Skip(1).Select(line => line.Split(',')).GroupBy(fields => (Right: fields[right] == "1", Mode: int.Parse(fields[mode]))))
        {
            cases++;
            int caseMode = group.Key.Mode;
            using var play = new GlitchPlay(DraygonFlashRoom, PixelPosition.FromWhole(256, 491), group.Key.Right ? Facing.Right : Facing.Left, assets: assets);
            Samus samus = play.Samus;
            samus.Inventory.Grant(Equipment.MorphBall);
            samus.Inventory.SetCapacity(Amounts.Energy, 99);
            samus.Inventory.Restore(Amounts.Energy, 49);
            foreach (string amount in new[] { Amounts.Missiles, Amounts.SuperMissiles, Amounts.PowerBombs })
            {
                samus.Inventory.SetCapacity(amount, amount != Amounts.PowerBombs ? 10 : caseMode switch { 4 => 9, 5 => 11, _ => 10 });
                samus.Inventory.Fill(amount);
            }

            samus.ChangeState(new CrawlingState());
            for (int update = 0; update < 8; update++)
                play.Step();
            samus.Select(Amounts.PowerBombs);
            PixelPosition lies = samus.Position;
            void Drop(int across) => play.Room.Spawn(Pickup.Of(PickupType.Read(play.Room.Content, "pickups/power_bomb.json"),
                PixelPosition.FromWhole(lies.X.Whole + across, lies.Y.Whole)));
            var seen = new List<string>();
            void Note() => seen.Add(string.Join(",", Hex(samus.Inventory.Amount(Amounts.PowerBombs)), Hex(samus.Inventory.Amount(Amounts.Missiles)),
                Hex(samus.Inventory.Amount(Amounts.SuperMissiles)), samus.State is CrystalFlashState ? "1" : "0"));

            Note();
            if (caseMode == 1)
                Drop(0);
            play.Step();
            Note();
            play.Step([GameAction.Attack]);
            Note();
            if (caseMode is 2 or 3 or 4 or 6 or 7)
                Drop(caseMode == 3 ? 100 : 0);
            play.Step();
            Note();
            if (caseMode == 7)
                samus.Position += PixelOffset.FromWhole(1, 0);
            samus.Seize(new Grip(60));
            GameAction[] chord = [Actions.AngleUp, Actions.AngleDown, GameAction.Down, GameAction.Attack, .. caseMode == 6 ? new[] { GameAction.Jump } : []];
            play.HoldAlready(chord);
            for (int update = 0; update <= lifetime && samus.State is not CrystalFlashState; update++)
                play.Step(chord);
            Note();

            string expected = string.Join(";", group.OrderBy(fields => int.Parse(fields[stage])).Select(fields => string.Join(",", fields[pbs], fields[missiles], fields[supers], fields[flash])));
            if (string.Join(";", seen) != expected)
                failures.Add($"{(group.Key.Right ? "right" : "left")} mode {caseMode}: pbs,missiles,supers,flash by stage expected {expected}, got {string.Join(";", seen)}");
        }

        Expect.Equal(16, cases);
        Expect.Equal(0, failures.Count, string.Join("; ", failures));
    }

    /// <summary>
    /// Plays each case of one of Classic's crystal flash runs (<paramref name="entry"/> in <c>crystal-flash-408.zip</c>),
    /// keyed by its suit where it has one, its facing and the place on the clock's count of eight its first update
    /// reads, and compares every update, as <see cref="CrystalFlashesRunAsOnTheCartridge"/> says.
    /// </summary>
    private static void RunFlashes(string entry, bool touched, int expectedUpdates)
    {
        string[] lines = Lines("crystal-flash-408.zip", entry);
        Expect.Equal((touched ? "suit," : "") + "left,offset,frame,phase,pose,anim,timer,y,health,missiles,supers,pbs,immunity,knockback", lines[0]);
        int first = touched ? 1 : 0;
        int decidedOn = UpdatesToTheBlastsEnd();
        var failures = new List<string>();
        int updates = 0;
        foreach (var group in lines.Skip(1).Select(line => line.Split(','))
            .GroupBy(fields => (Suit: touched ? int.Parse(fields[0]) : 0, Left: fields[first] == "1", Offset: int.Parse(fields[first + 1]))))
        {
            (int suit, bool left, int offset) = group.Key;
            string label = $"suit {suit} {(left ? "left" : "right")} {offset}";
            using var play = new GlitchPlay(Room, PixelPosition.FromWhole(LaidAt.X.Whole, 235), left ? Facing.Left : Facing.Right);
            Samus samus = play.Samus;
            Arm(samus, 0);
            samus.Inventory.SetCapacity(Amounts.Energy, 1499);
            if (suit > 0)
                samus.Inventory.Grant(suit == 1 ? Equipment.VariaSuit : Equipment.GravitySuit);
            GameAction[] chord = Chord(0);
            play.HoldAlready([.. chord.Where(action => action != GameAction.Attack)]);

            // The flash's first update reads the clock where the probe's count stood at its first.
            long startsOn = play.Session.Clock.Updates + decidedOn;
            for (long idle = ((offset - startsOn) % 8 + 8) % 8; idle > 0; idle--)
                play.Step([.. chord.Where(action => action != GameAction.Attack)]);
            play.Step(chord);
            for (int update = 1; update < decidedOn; update++)
                play.Step(chord);
            Expect.Equal(offset % 8L, play.Session.Clock.Updates % 8, $"{label}: the clock as the flash begins");

            int startY = samus.Position.Y.Whole;
            foreach (string[] fields in group)
            {
                int frame = int.Parse(fields[first + 2]);
                if (!touched)
                    samus.BeInvincibleFor(77);
                if (touched && frame == 30)
                    samus.TakeHit(new Hit(5, HitSide.Enemies, HitKind.Contact), samus.Hurtbox);
                play.Step(chord);
                bool immunityCompared = touched || frame != 0;
                string actual = string.Join(",", samus.State is CrystalFlashState ? "flash" : "done", samus.Position.Y.Whole - startY,
                    samus.Inventory.Amount(Amounts.Energy), samus.Inventory.Amount(Amounts.Missiles), samus.Inventory.Amount(Amounts.SuperMissiles),
                    samus.Inventory.Amount(Amounts.PowerBombs), !immunityCompared ? "-" : samus.IsInvincible ? "immune" : "none");
                string expected = string.Join(",", fields[first + 3] == "0" ? "done" : "flash", Convert.ToInt32(fields[first + 7], 16) - 128,
                    Convert.ToInt32(fields[first + 8], 16), Convert.ToInt32(fields[first + 9], 16), Convert.ToInt32(fields[first + 10], 16),
                    Convert.ToInt32(fields[first + 11], 16), !immunityCompared ? "-" : fields[first + 12] == "0000" ? "none" : "immune");
                updates++;
                if (actual != expected)
                {
                    failures.Add($"{label} update {frame}: flash,risen,energy,missiles,supers,pbs,immunity expected {expected}, got {actual}, in {samus.State.GetType().Name}");
                    break;
                }
            }
        }

        if (failures.Count > 0)
            throw new CheckFailedException($"{failures.Count} cases differ: {string.Join("; ", failures)}.");
        Expect.Equal(expectedUpdates, updates, "the updates compared");
    }

    /// <summary>The updates from laying the bomb to the one its blast ends on, with the flash then starting, as the plain case has it.</summary>
    private static int UpdatesToTheBlastsEnd()
    {
        using var play = new GlitchPlay(Room, PixelPosition.FromWhole(LaidAt.X.Whole, 235), Facing.Right);
        Samus samus = play.Samus;
        Arm(samus, 0);
        GameAction[] chord = Chord(0);
        play.HoldAlready([.. chord.Where(action => action != GameAction.Attack)]);
        play.Step(chord);
        for (int update = 1; update < 600; update++)
        {
            play.Step(chord);
            if (samus.State is CrystalFlashState)
                return update;
        }

        throw new CheckFailedException("The plain case's flash did not start within 600 updates of the bomb.");
    }

    /// <summary>
    /// Gives her the ball, its Power Bombs chosen, and what the probe's case gave her: energy, ammunition, reserves. She
    /// has a Power Bomb more than the case's, for the one she lays.
    /// </summary>
    private static void Arm(Samus samus, int test)
    {
        samus.Inventory.Grant(Equipment.MorphBall);
        samus.ChangeState(new CrawlingState());
        Expect.Equal(LaidAt, samus.Position, "the ball's place");
        int energy = test switch { 1 => 50, 2 => 51, _ => 49 };
        (int missiles, int supers, int bombs) = test switch
        {
            3 => (9, 10, 10), 4 => (10, 9, 10), 5 => (10, 10, 9),
            38 => (11, 10, 10), 39 => (10, 11, 10), 40 => (10, 10, 11),
            41 => (0, 10, 10), 42 => (10, 0, 10), 43 => (10, 10, 0),
            _ => (10, 10, 10),
        };
        Fill(samus, Amounts.Energy, 99, energy);
        Fill(samus, Amounts.Missiles, missiles, missiles);
        Fill(samus, Amounts.SuperMissiles, supers, supers);
        Fill(samus, Amounts.PowerBombs, bombs + 1, bombs + 1);
        if (test == 6)
            Fill(samus, Amounts.ReserveEnergy, 100, 1);
        if (test == 15)
            Fill(samus, Amounts.ReserveEnergy, 100, 0);
        samus.Select(Amounts.PowerBombs);
    }

    /// <summary>Gives her <paramref name="capacity"/> of <paramref name="name"/> to hold and <paramref name="amount"/> of it.</summary>
    private static void Fill(Samus samus, string name, int capacity, int amount)
    {
        samus.Inventory.SetCapacity(name, capacity);
        samus.Inventory.Restore(name, amount);
    }

    /// <summary>What the probe's case held: Down, the attack and both angle actions, or what the case changes of them.</summary>
    private static GameAction[] Chord(int test)
    {
        GameAction[] all = [GameAction.Down, Actions.AngleDown, Actions.AngleUp, GameAction.Attack];
        if (test == 13)
            return [Actions.AngleDown, Actions.AngleUp, GameAction.Attack];
        if (test == 14)
            return [.. all, GameAction.Jump];
        if (test is >= 18 and < 34)
        {
            int chord = test - 18;
            return [.. all.Where((_, bit) => (chord & (1 << bit)) != 0)];
        }

        // The shoot button moved to B: B held is the attack; X held is no longer.
        if (test == 35)
            return [.. all.Where(action => action != GameAction.Attack)];
        return all;
    }

    /// <summary>What the probe's case changed of her place and her speed down, from where she laid the bomb at rest.</summary>
    private static void Offset(Samus samus, int test)
    {
        Pixels part = Pixels.FromParts(0, 0xffff);
        (samus.Position, samus.Velocity) = test switch
        {
            7 => (samus.Position, samus.Velocity.WithY(Pixels.FromWhole(1))),
            8 => (samus.Position, samus.Velocity.WithY(Pixels.FromParts(0, 1))),
            9 => (samus.Position + PixelOffset.FromWhole(1, 0), samus.Velocity),
            10 => (samus.Position + PixelOffset.FromWhole(0, 1), samus.Velocity),
            11 => (new PixelPosition(samus.Position.X.WithFraction(part.Fraction), samus.Position.Y), samus.Velocity),
            12 => (new PixelPosition(samus.Position.X, samus.Position.Y.WithFraction(part.Fraction)), samus.Velocity),
            36 => (samus.Position + PixelOffset.FromWhole(-1, 0), samus.Velocity),
            37 => (samus.Position + PixelOffset.FromWhole(0, -1), samus.Velocity),
            _ => (samus.Position, samus.Velocity),
        };
    }
}
