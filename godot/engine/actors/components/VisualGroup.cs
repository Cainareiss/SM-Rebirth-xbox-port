using Engine.Core;
using Godot;

namespace Engine.Actors.Components;

/// <summary>
/// A group of an actor's visuals drawn as one picture (Godot's <see cref="CanvasGroup"/>), for what is done to the
/// picture they make together and not to each of them: its opacity, which is the group's own (its self-modulate), so
/// that one visual lying over another covers it; its rows moved across, line of the screen by line; its being shown
/// in blocks; its being shown all in one colour, as a flash of the whole thing; and its being added to what lies
/// behind it, as something seen through that brightens what it lies over. An actor of several visuals that is seen
/// through, flashed, drawn out or broken up as a whole stands them in one, and <see cref="Enemy"/> looks in it for
/// its visuals.
/// </summary>
/// <remarks>
/// The rows and the blocks are of the screen, as a console's layer has them: a block is so many pixels each way,
/// counted from the screen's top-left corner; every line of a block shows the row of the picture that lies on the
/// block's top line, each line moved across by that line's own shift; and across, every pixel of a line takes the
/// colour of the pixel at the left edge of its block. A row moved off the screen is gone from it: nothing comes
/// round. The group's margins in its scene must reach as far as its rows are moved, since what it draws is cut to
/// its own picture and those margins. The screen is the game's, in its pixels, whatever the resolution of the picture
/// the game is drawn into (<see cref="GamePicture"/>): drawn at the window's resolution, each of the game's pixels is
/// several of the picture's, and counted in the picture's the rows below the game's own count of lines took no shift
/// and the blocks were a fraction of their size, so Phantoon neither wavered nor broke up as he died (#4510).
/// </remarks>
[Tool]
public partial class VisualGroup : CanvasGroup
{
    /// <summary>
    /// Its looks' uniforms, each named once: a name given as text is made a new name each time it is set, an
    /// object the collector must finalize.
    /// </summary>
    private static readonly StringName BlockUniform = "block";
    private static readonly StringName InOneColourUniform = "in_one_colour";
    private static readonly StringName OneColourUniform = "one_colour";
    private static readonly StringName ShiftsUniform = "shifts";
    private static readonly StringName ScaleUniform = "scale";

    /// <summary>The shader's code but for how its picture is laid over what lies behind it, which is its first line's to say.</summary>
    private const string Code = """
        uniform sampler2D screen_texture : hint_screen_texture, repeat_disable, filter_nearest;
        uniform sampler2D shifts : repeat_disable, filter_nearest;
        uniform int block = 1;
        uniform bool in_one_colour = false;
        uniform vec3 one_colour = vec3(1.0);
        uniform float scale = 1.0;

        void fragment() {
            // In the game's pixels: the picture drawn into has scale of its own pixels to each of the game's.
            vec2 here = floor(FRAGCOORD.xy / scale);
            float size = float(max(block, 1));
            vec2 corner = here - mod(here, vec2(size));
            float shift = texelFetch(shifts, ivec2(0, int(here.y)), 0).r;
            vec2 from = vec2(corner.x - shift, corner.y);
            vec2 screen = floor(1.0 / SCREEN_PIXEL_SIZE / scale);
            vec4 shown = vec4(0.0);
            if (from.x >= 0.0 && from.x < screen.x && from.y >= 0.0 && from.y < screen.y) {
                shown = textureLod(screen_texture, (from + vec2(0.5)) * scale * SCREEN_PIXEL_SIZE, 0.0);
            }
            if (shown.a > 0.0001) {
                shown.rgb /= shown.a;
            }
            if (in_one_colour) {
                shown.rgb = one_colour;
            }
            COLOR *= shown;
        }
        """;

    /// <summary>The shader of a group laid over what lies behind it.</summary>
    private const string LaidOverCode = "shader_type canvas_item;\nrender_mode unshaded;\n" + Code;

    /// <summary>The shader of a group added onto what lies behind it.</summary>
    private const string AddedOnCode = "shader_type canvas_item;\nrender_mode unshaded, blend_add;\n" + Code;

    private Func<int, int>? _rowShift;
    private int _blockWidth = 1;
    private Color? _oneColour;
    private bool _added;
    private ShaderMaterial? _material;
    private Shader? _laidOver, _addedOn;
    private Image? _shiftImage;
    private ImageTexture? _shiftTexture;

    /// <summary>
    /// Shows the picture with its rows moved across by whole pixels: <paramref name="acrossAtLine"/> gives, for a
    /// line of the screen, how far what lies on it is moved, to the right when positive. Null shows it as it lies.
    /// </summary>
    public void ShiftRows(Func<int, int>? acrossAtLine)
    {
        _rowShift = acrossAtLine;
        Apply();
    }

    /// <summary>Shows the picture in blocks of the screen <paramref name="width"/> of the game's pixels each way; one shows it as it is.</summary>
    public void ShowInBlocks(int width)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(width, 1);
        _blockWidth = width;
        Apply();
    }

    /// <summary>Shows every pixel of the picture in <paramref name="colour"/>, keeping its shape; null shows its own colours.</summary>
    public void ShowInOneColour(Color? colour)
    {
        if (_oneColour == colour)
            return;
        _oneColour = colour;
        Apply();
    }

    /// <summary>
    /// Adds the picture's colours to those of what lies behind it, or lays it over them as any picture is laid: added,
    /// it covers nothing and brightens what it lies over, and what lies behind shows through it.
    /// </summary>
    public void ShowAdded(bool added)
    {
        if (_added == added)
            return;
        _added = added;
        Apply();
    }

    /// <summary>Hands the shader what is asked of the picture, or takes the shader away when nothing is.</summary>
    private void Apply()
    {
        if (_rowShift is null && _blockWidth == 1 && _oneColour is null && !_added)
        {
            if (ReferenceEquals(Material, _material))
                Material = null;
            return;
        }

        // Out of the scene tree nothing is drawn, and there is no screen to count the lines of.
        if (!IsInsideTree())
            return;
        int lines = (int)GetViewportRect().Size.Y;
        if (_shiftImage is null || _shiftImage.GetHeight() != lines)
        {
            _shiftImage = Image.CreateEmpty(1, lines, false, Image.Format.Rf);
            _shiftTexture = ImageTexture.CreateFromImage(_shiftImage);
        }

        for (int line = 0; line < lines; line++)
            _shiftImage.SetPixel(0, line, new Color(_rowShift?.Invoke(line) ?? 0, 0, 0));
        _shiftTexture!.Update(_shiftImage);
        _material ??= new ShaderMaterial();
        _material.Shader = _added
            ? _addedOn ??= new Shader { Code = AddedOnCode }
            : _laidOver ??= new Shader { Code = LaidOverCode };
        _material.SetShaderParameter(ShiftsUniform, _shiftTexture);
        _material.SetShaderParameter(ScaleUniform, GamePicture.PixelsAround(this).Y / GetViewportRect().Size.Y);
        _material.SetShaderParameter(BlockUniform, _blockWidth);
        _material.SetShaderParameter(InOneColourUniform, _oneColour is not null);
        Color one = _oneColour ?? Colors.White;
        _material.SetShaderParameter(OneColourUniform, new Vector3(one.R, one.G, one.B));
        if (!ReferenceEquals(Material, _material))
            Material = _material;
    }
}
