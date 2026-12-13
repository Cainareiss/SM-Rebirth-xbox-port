namespace Engine.Input;

/// <summary>
/// Where the player's actions come from: their devices, or a recording. The <see cref="InputSampler"/> asks it once
/// per update.
/// </summary>
public interface IInputSource
{
    /// <summary>
    /// The actions down right now, together with every action that went down since the last call even if it has come
    /// up again, so a tap that begins and ends between two updates is still seen once.
    /// </summary>
    IReadOnlySet<GameAction> TakeActionsDown();

    /// <summary>
    /// The devices' buttons that went down since the last call, in the order they went down, each as a binding writes
    /// it (<see cref="Core.Options.ButtonOf"/>); none for a source that gives actions alone.
    /// </summary>
    IReadOnlyList<string> TakeButtonsPressed();

    /// <summary>
    /// The pointer as it stands now, with what was asked of it since the last call (<see cref="Pointer"/>); a pointer
    /// never seen for a source that gives no pointer, as a demo or a scripted run gives none.
    /// </summary>
    Pointer TakePointer() => Pointer.None;

    /// <summary>
    /// Each finger on a touch screen now, by its number, where it stands in the game's pixels across the whole display,
    /// together with each that went down since the last call and has come up again, where it came up, so that a tap between
    /// two updates is still seen once (#4814, #4846); none for a source that gives no fingers.
    /// </summary>
    IReadOnlyList<Touch> TakeTouches() => [];

    /// <summary>
    /// Has the player feel <paramref name="rumble"/> on the device their actions come from, in place of whatever rumble
    /// is felt there; nothing for a source with no device in the player's hands, as a recording played has none.
    /// </summary>
    void Feel(Rumble rumble)
    {
    }
}
