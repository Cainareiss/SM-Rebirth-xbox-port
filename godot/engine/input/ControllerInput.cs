using Engine.Core;
using Godot;

namespace Engine.Input;

/// <summary>What a controller's buttons and axes are now, by Godot's numbers.</summary>
public interface IPadState
{
    /// <summary>Whether button <paramref name="button"/> is pressed.</summary>
    bool IsPressed(int button);

    /// <summary>Where axis <paramref name="axis"/> is.</summary>
    float Axis(int axis);
}

/// <summary>
/// The controllers as the game reads them (#4753): Godot's own state of each controller's buttons and axes passed
/// through, but changed where the player made a layout for the controller's kind (<see cref="Options.Layouts"/>), so
/// that what the bindings, the sticks and the menus read is what the player meant each control to be
/// (<see cref="LaidOutPad"/>). Everything of the game that reads a controller reads it here, never from Godot.
/// </summary>
public sealed class ControllerInput(Options options)
{
    /// <summary>How many buttons and axes Godot reads of a controller.</summary>
    public const int Buttons = (int)JoyButton.Max, Axes = (int)JoyAxis.Max;

    /// <summary>The id of <paramref name="device"/>'s kind, which a layout is kept by.</summary>
    public static string IdOf(int device) => Godot.Input.GetJoyGuid(device);

    /// <summary>
    /// The family <paramref name="device"/>'s face buttons are read as on this platform: what the player chose for its
    /// kind in <paramref name="options"/>, or what its name and the platform suggest (<see cref="FaceButtons.Resolve"/>).
    /// </summary>
    public static FaceLabels LabelsOf(Options options, int device)
    {
        ArgumentNullException.ThrowIfNull(options);
        return FaceButtons.Resolve(options.ChosenLabels(IdOf(device)), FaceButtons.ReadByLetter, Godot.Input.GetJoyName(device));
    }

    /// <summary>Where <paramref name="device"/>'s axis <paramref name="axis"/> is: Godot's answer, through the device's layout where it has one.</summary>
    public float GetJoyAxis(int device, int axis) => Pad(device).Axis(axis);

    /// <summary>
    /// What is down on <paramref name="device"/>, as bindings write it: each button pressed, a face button both by where
    /// it lies (<see cref="Options.FaceButton"/>) and by the number it is given as bindings made before #4896 read it
    /// (<see cref="Options.IsOldFaceButton"/>), and each axis pushed at least <paramref name="least"/> one way.
    /// </summary>
    public IEnumerable<string> Down(int device, float least)
    {
        IPadState pad = Pad(device);
        for (int button = 0; button < Buttons; button++)
        {
            if (pad.IsPressed(button))
                yield return $"pad:{button}";
        }

        IPadState placed = Placed(device, pad);
        for (int place = 0; place < FaceButtons.Count; place++)
        {
            if (placed.IsPressed(place))
                yield return Options.FaceButton(place);
        }

        for (int axis = 0; axis < Axes; axis++)
        {
            float pushed = pad.Axis(axis);
            if (pushed != 0 && Math.Abs(pushed) >= least)
                yield return Options.AxisButton(axis, pushed > 0);
        }
    }

    /// <summary><paramref name="device"/> as Godot gives it, read through the layout kept for its kind where there is one.</summary>
    private IPadState Pad(int device)
    {
        var given = new GodotPad(device);
        return options.Layouts.TryGetValue(IdOf(device), out Dictionary<string, PadSource>? layout)
            ? new LaidOutPad(given, layout, options.Stick.Deadzone)
            : given;
    }

    /// <summary>
    /// <paramref name="device"/>, read as <paramref name="pad"/> (<see cref="Pad"/>), with its face buttons where they
    /// lie: a layout already takes each control from where it lies; otherwise its face buttons are swapped back where
    /// Godot reads them by their letters and its name does not say they lie where they are printed (<see cref="FaceButtons.Mirrored"/>).
    /// </summary>
    private IPadState Placed(int device, IPadState pad) =>
        options.Layouts.ContainsKey(IdOf(device)) || !FaceButtons.Mirrored(FaceButtons.ReadByLetter, Godot.Input.GetJoyName(device))
            ? pad
            : new FacedPad(pad);
}

/// <summary>A controller as Godot gives it: what <see cref="ControllerInput"/> passes through, and what a layout is made from.</summary>
public sealed class GodotPad(int controller) : IPadState
{
    /// <inheritdoc/>
    public bool IsPressed(int button) => Godot.Input.IsJoyButtonPressed(controller, (JoyButton)button);

    /// <inheritdoc/>
    public float Axis(int axis) => Godot.Input.GetJoyAxis(controller, (JoyAxis)axis);
}
