namespace Engine.Core;

/// <summary>
/// What one frame drawn in a diagnostic run cost (<see cref="FrameTimes"/>), in milliseconds but for the counts: where
/// the game was (its mode, and the room in play, empty for none), how many updates of the game were played in it and
/// their time, the time of every node's processing after them, the CPU's drawing of every viewport, the GPU's (Godot
/// knows it a frame or two late: it is the one known as this frame was processed), the time from the start of the
/// frame before to the start of this one, the garbage collector's pauses and collections since the frame before, the
/// draw calls of the last frame drawn, and the lights on, with those that cast shadows (counted every so many frames).
/// </summary>
public readonly record struct FrameTime(
    int Frame,
    string Mode,
    string Room,
    int Updates,
    double UpdateMs,
    double ProcessMs,
    double CpuDrawMs,
    double GpuMs,
    double FrameMs,
    double GcMs,
    int Gcs,
    int DrawCalls,
    int LightsOn,
    int Shadowed)
{
    /// <summary>Where the frame was, as the summary groups frames: the room in play, or the mode where none is.</summary>
    public string Place => Room.Length > 0 ? Room : Mode;
}
