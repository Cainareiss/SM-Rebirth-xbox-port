using Engine.Core;
using Engine.Input;
using Game.Compatibility;

namespace Game.Menus;

/// <summary>
/// The update a game is loaded on, as the cartridge spends one in black: the update's random number is drawn, then
/// the game is set up and play is made, its room with it. Play does not begin at once: what is made is laid under
/// an <see cref="Arrival"/>, which holds the black and then brings play up.
/// </summary>
public partial class GameLoad : GameMode
{
    private readonly Func<GameSession, GameMode> _makes;

    private GameLoad(Func<GameSession, GameMode> makes) => _makes = makes;

    /// <summary>
    /// The game in the session's save slot. <paramref name="appears"/> says Samus appears where she saved, as when
    /// the game is taken up from its map: she faces out of the screen while her suit comes to its colours
    /// (<see cref="AppearingState"/>), her fanfare plays, and the room's music behind it. A game saved at the
    /// arrival on Ceres does not. A game saved as she left Ceres is taken up with Ceres blowing up behind her, and
    /// she lands from there as she did then. With nothing in the slot a new game begins as this game's new games do.
    /// Its own layer of settings is as it was saved, the cartridge's file loaded again, as at the game over.
    /// </summary>
    public static GameLoad OfSlot(bool appears) => OfSlot(appears, new Dictionary<string, string>());

    /// <summary>
    /// The game in the session's save slot, as <see cref="OfSlot(bool)"/>, its own layer of settings as it was saved
    /// with <paramref name="chosen"/> over it: the settings chosen for it as it was chosen, which the cartridge's
    /// options change for the file before it starts, and which hold over what loading the file gives back.
    /// </summary>
    public static GameLoad OfSlot(bool appears, IReadOnlyDictionary<string, string> chosen)
    {
        ArgumentNullException.ThrowIfNull(chosen);
        var over = new Dictionary<string, string>(chosen);
        return new(session => Loaded(session, appears, over));
    }

    private static GameMode Loaded(GameSession session, bool appears, Dictionary<string, string> chosen)
    {
        if (session.LoadSlot() is not { } save)
            return session.Definition.CreateModeForNewGame(session);
        SwitchOnUnswitchable(session);
        foreach ((string name, string value) in chosen)
            session.GameLayer[name] = value;

        // Loading the game sets the copies of the explored map the cartridge keeps from it; the live map stays.
        KeptExploredMaps.Of(session).LoadFile(session, save);

        // The tester's assists act on the game just loaded before any room is made from it.
        Assists.TesterAssists.Of(session).AfterLoad(session);

        // Nothing of Ceres is set up for the game saved as Ceres was left.
        if (SavedLeavingCeres(session))
            return new Cinematics.CeresDestruction { LandingRoom = save.Room, LandingEntry = save.EntryPoint };
        CartridgeSounds.Of(session).SavedGameAppears = appears;
        return new Arrival(new PlayingMode(save.Room, save.EntryPoint), Arrival.OrdinaryWaits, samusAppears: appears);
    }

    /// <summary>
    /// What Samus owns that the equipment page has no switch for is on, as its pickup left it: a reset on 1.2.3 or 1.2.4
    /// switched the Grapple Beam and X-ray Scope off with no way back on, and a game saved after it is mended as it is
    /// loaded (#4702).
    /// </summary>
    private static void SwitchOnUnswitchable(GameSession session)
    {
        Engine.Actors.Inventory inventory = session.Player.Inventory;
        foreach (string equipment in inventory.Owned.Except(PauseScreen.SwitchedEquipment(session.Content)).ToList())
            inventory.Switch(equipment, true);
    }

    /// <summary>
    /// Where the game chosen on the file select starts, its settings chosen for it there (the game's layer): the map
    /// of where it was saved, which then loads it; a game saved at no place the map marks, loaded; or, with nothing in
    /// the slot, a new game as this game's begin.
    /// </summary>
    public static GameMode OfChosen(GameSession session)
    {
        ArgumentNullException.ThrowIfNull(session);
        if (SaveMapMode.Of(session, session.GameLayer) is { } map)
            return map;
        return session.Saves.Has(session.Slot) ? OfSlot(appears: false, session.GameLayer) : session.Definition.CreateModeForNewGame(session);
    }

    /// <summary>
    /// Whether the game in <paramref name="session"/>'s save slot is the one the cartridge saved by itself as Ceres
    /// was left: it is saved for the place she lands, which is no place the map marks and not where a game begins.
    /// </summary>
    public static bool SavedLeavingCeres(GameSession session)
    {
        ArgumentNullException.ThrowIfNull(session);
        return session.Saves.Has(session.Slot) && session.Saves.Read(session.Slot).Room != session.Definition.FirstRoom && !SaveMapMode.Shows(session);
    }

    /// <summary>
    /// The area the game in <paramref name="session"/>'s save slot is kept in by the cartridge: that of the room it
    /// resumes in, but Ceres for the game saved as Ceres was left, which the cartridge keeps at Ceres's elevator.
    /// </summary>
    public static string SavedArea(GameSession session)
    {
        ArgumentNullException.ThrowIfNull(session);
        if (SavedLeavingCeres(session))
            return Data.Areas.Ceres;
        SaveData save = session.Saves.Read(session.Slot);
        return save.LayoutIn(session.WorldIndex).PlaceOf(save.Room).Area;
    }

    /// <summary>
    /// A new game, in the game's first room. Whatever came before did with Samus is forgotten: she is as she starts.
    /// The game's own layer of settings begins as <paramref name="layer"/> has it: its difficulty, chosen for it before
    /// its opening (#3038). Its world is laid out as <paramref name="layout"/> says. The game is saved to the session's
    /// slot as it is made, so that it is taken up again at its arrival there, with its layer and its world.
    /// </summary>
    public static GameLoad OfNewGame(IReadOnlyDictionary<string, string> layer, Engine.World.WorldLayout layout)
    {
        ArgumentNullException.ThrowIfNull(layer);
        ArgumentNullException.ThrowIfNull(layout);
        return OfNewGameWith(new Dictionary<string, string>(layer), layout,
            static session => (new PlayingMode(), session.Definition.FirstRoom, session.Definition.FirstEntryPoint));
    }

    /// <summary>
    /// A new game, as <see cref="OfNewGame"/>, begun in Samus's gunship (<see cref="Data.Gunship"/>) with no opening and
    /// no Ceres: a randomizer game's (#4925). It is a game saved in the gunship: she comes up out of it, the game is saved
    /// there and remembers being saved there (so the save stations' map names Crateria), and the live map is loaded from
    /// the Landing Site's area's, as at the landing on Zebes. Every item lies in every state of its room
    /// (<see cref="Data.StoryEvents.AllItemsSpawn"/>, #4931), as the randomizer's logic counts on.
    /// </summary>
    public static GameLoad OfNewGameAtGunship(IReadOnlyDictionary<string, string> layer, Engine.World.WorldLayout layout)
    {
        ArgumentNullException.ThrowIfNull(layer);
        ArgumentNullException.ThrowIfNull(layout);
        return OfNewGameWith(new Dictionary<string, string>(layer), layout, static session =>
        {
            KeptExploredMaps.Of(session).LoadLive(session.Layout.PlaceOf(Data.Gunship.Room).Area);
            session.Progress.Record(SaveData.SavedAtFact(Data.Gunship.EntryPoint));
            session.Progress.Record(Data.StoryEvents.AllItemsSpawn);
            return (new PlayingMode(Data.Gunship.Room, Data.Gunship.EntryPoint), Data.Gunship.Room, Data.Gunship.EntryPoint);
        });
    }

    /// <summary>A new game whose play <paramref name="begins"/> gives, with the room and entry point its arrival is saved at.</summary>
    private static GameLoad OfNewGameWith(Dictionary<string, string> layer, Engine.World.WorldLayout layout,
        Func<GameSession, (PlayingMode Playing, string Room, string EntryPoint)> begins) => new(session =>
    {
        session.BeginAgain();
        session.UseLayout(layout);
        foreach ((string name, string value) in layer)
            session.GameLayer[name] = value;
        Assists.TesterAssists.Of(session).AfterNewGame(session);
        (PlayingMode playing, string room, string entryPoint) = begins(session);
        return new Arrival(playing, Arrival.OrdinaryWaits, savesAt: (room, entryPoint));
    });

    /// <summary>
    /// The Spacetime Beam's warp (<see cref="SpacetimeTravel"/>): play going on in <paramref name="room"/>, Samus as she
    /// is, put at the place <paramref name="findsPlace"/> finds in the room as it is set up, facing as she faced.
    /// Nothing of the game is saved.
    /// </summary>
    public static GameLoad OfSpacetimeWarp(string room, Func<Engine.World.Room, Engine.Shared.PixelPosition> findsPlace)
    {
        ArgumentException.ThrowIfNullOrEmpty(room);
        ArgumentNullException.ThrowIfNull(findsPlace);
        return new(session =>
        {
            var entry = new Engine.World.RoomEntry("", Engine.Shared.PixelVelocity.Zero, session.Player.Facing) { AtFoundBy = findsPlace };
            return new Arrival(new PlayingMode(room, entry), Arrival.OrdinaryWaits);
        });
    }

    /// <summary>
    /// The Spacetime Beam's reset (<see cref="SpacetimeTravel"/>): the world begins again as a new game's does, but
    /// Samus carries over all she carries, her equipment and every amount of it, with the equipment the pause screen
    /// switches switched off (#4689), and comes down Ceres's elevator as at the game's beginning. What she carried over
    /// is hers to use and not the new world's doing: what the world does once she has something (Zebes waking, the eye by
    /// the Morph Ball watching her) waits for her to collect it again, and collecting it adds nothing to
    /// what she carried. Unlike a new game's arrival, this one is not saved: the file stays as it was until she
    /// saves again at a save location, so that quitting before then loses nothing of it.
    /// </summary>
    public static GameLoad OfSpacetimeReset() => new(session =>
    {
        var carried = new Engine.Actors.Inventory();
        carried.TakeAllOf(session.Player.Inventory);
        session.BeginAgain();
        Engine.Actors.Inventory inventory = session.Player.Inventory;
        inventory.CarryOver(carried);
        // She keeps all she carries with what the equipment page switches switched off (#4689, #4719): she fires the
        // plain beam and wears nothing, and the Spacetime Beam, whose beams are switched off with the rest, is off on the
        // debug page. Everything else stays as it was.
        foreach (string equipment in PauseScreen.SwitchedEquipment(session.Content).Where(inventory.Owns))
            inventory.Switch(equipment, false);
        return new Arrival(new PlayingMode(), Arrival.OrdinaryWaits);
    });

    /// <summary>
    /// Play going on in <paramref name="room"/>, entered at <paramref name="entryPoint"/>, with the game as it
    /// stands and Samus made anew: the landing on Zebes after Ceres, whose black lasts longer than any other load's.
    /// </summary>
    public static GameLoad OfLanding(string room, string entryPoint)
    {
        ArgumentException.ThrowIfNullOrEmpty(room);
        return new(session =>
        {
            // She is made anew for the landing, as the cartridge's is: only what she carries comes with her, with her
            // energy full, and whatever else Ceres left her (her speeds, a charge held, the safety of a hurt, what
            // she had selected) is gone. That starts the view's measure of her last move across again too.
            session.RenewPlayer();
            session.Player.Inventory.Fill(Engine.Actors.Inventory.Energy);

            // Landing moves the game to the landing's area, whose copy of the explored map the live map is loaded from.
            KeptExploredMaps.Of(session).LoadLive(session.Layout.PlaceOf(room).Area);
            return new Arrival(new PlayingMode(room, entryPoint), Arrival.LandingWaits);
        });
    }

    /// <inheritdoc/>
    public override GameMode Step(GameInput input)
    {
        // The number is drawn before anything is set up, so what is set up reads this update's.
        Session.OpenUpdate();
        return _makes(Session);
    }
}
