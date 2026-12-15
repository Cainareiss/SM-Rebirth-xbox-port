namespace Game.Effects;

/// <summary>
/// Godot's lighting of a 3D thing worked out in the thing's own shader, for the cards whose driver cannot be given
/// Godot's (<see cref="Engine.Core.CardFault.LightingIn3D"/>): what the Compatibility renderer makes of a scene lit by
/// one light from one way over white light from all about, as the game's 3D scenes are, so an <c>unshaded</c> shader that
/// shows it looks as the lit one does.
/// </summary>
public static class WorkedOutLight
{
    /// <summary>
    /// <c>worked_out_light</c>: the colour to show, as ALBEDO, for a surface of <c>paint</c> glowing with <c>shine</c>.
    /// <c>toward</c> is the way to the light, as the camera sees it, and <c>energy</c> its energy; <c>about</c> the energy
    /// of the light from all about; <c>rough</c>, <c>specular</c>, <c>rim</c> and <c>rim_tint</c> are the material's, and
    /// <c>burley</c> whether it is Godot's standard material, whose light falls off so, or a shader's, whose falls off
    /// evenly. Colours are as the renderer takes them, in sRGB.
    /// </summary>
    public const string Code = """
        vec3 light_of(vec3 c) {
            return c * (c * (c * 0.305306011 + 0.682171111) + 0.012522878);
        }
        float fifth(float u) {
            float m = 1.0 - u;
            return m * m * m * m * m;
        }
        vec3 worked_out_light(vec3 paint, vec3 shine, vec3 normal, vec3 view, vec3 toward, float energy, float about,
                float rough, float specular, float rim, float rim_tint, bool burley) {
            vec3 surface = light_of(paint);
            vec3 between = normalize(view + toward);
            float facing = max(dot(normal, toward), 0.0);
            float seen = max(dot(normal, view), 0.0001);
            float glint = clamp(dot(normal, between), 0.0, 1.0);
            float bend = clamp(dot(toward, between), 0.0, 1.0);
            float falls = facing;
            if (burley) {
                float most = 2.0 * bend * bend * rough - 0.5;
                falls *= (1.0 + most * fifth(seen)) * (1.0 + most * fifth(facing));
            }
            vec3 lit = surface * (falls * energy + about);
            lit += surface * pow(max(0.0001, 1.0 - seen), (1.0 - rough) * 16.0) * rim * mix(vec3(1.0), surface, rim_tint) * energy * PI;
            // Its glint, Godot's GGX: how the surface's grain spreads it, hides it and bends it.
            float grain = rough * rough;
            float a = glint * grain;
            float k = grain / (1.0 - glint * glint + a * a);
            float hidden = 0.5 / mix(2.0 * facing * seen, facing + seen, grain);
            float straight = 0.16 * specular * specular;
            float bent = straight + (clamp(50.0 * straight, 0.0, 1.0) - straight) * fifth(bend);
            lit += vec3(facing * k * k * bent * hidden * energy);
            lit += light_of(shine);
            // The colour Godot reads back as this light: sRGB's own, brought twice nearer by the slope of what Godot reads with.
            vec3 shown = max(1.055 * pow(lit, vec3(1.0 / 2.4)) - 0.055, vec3(0.0));
            for (int i = 0; i < 2; i++) {
                shown -= (light_of(shown) - lit) / (shown * (shown * 0.915918033 + 1.364342222) + 0.012522878);
            }
            return max(shown, vec3(0.0));
        }
        """;
}
