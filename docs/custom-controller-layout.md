# Custom controller layout (Windows)

Some controllers report their buttons wrongly: L reads as R, A and B are swapped, a shoulder button reads as a trigger,
or a button does nothing at all. A custom layout fixes this by recording which button you actually press for each
control.

## Making a layout

1. Open **Options → Controls → Gamepad → Advanced** from the title screen, or **Gamepad → Advanced** on the pause
   screen's **Config** page.
2. Choose **Continue**.
3. Press any button on the controller you want to map. This only picks the controller and does not count as an answer.
4. The game asks for each control in turn: L1, L2, L3, R1, R2, R3, the D-pad, both sticks, Start, Select, then the
   bottom, right, left and top face buttons. Press each one as it is asked for. For a stick, push it the way it says.
5. Each control waits 5 seconds, counting down on screen. If your controller doesn't have that control (a SNES-style
   pad has no L2, L3, R2, R3 or sticks), let the countdown run out and it is skipped.

The layout is saved when the last control has been asked for, and is used straight away. Press the face buttons by
**position** (bottom, right, left, top), not by the letters printed on them.

## Notes

- A layout belongs to that kind of controller. Every controller of the same make and model uses it; other controllers
  are not affected.
- Controls you skipped do nothing on that controller.
- Your button bindings under **Options → Controls** still apply on top of the layout.
- To redo a layout, run the setup again; the new one replaces the old.
- Windows only for now.
