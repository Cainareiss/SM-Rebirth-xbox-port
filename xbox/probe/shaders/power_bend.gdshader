shader_type canvas_item;
render_mode unshaded;
uniform sampler2D screen : hint_screen_texture, filter_linear;
uniform vec2 radii = vec2(1.0);
uniform float pull;
uniform float wave_at;
uniform float wave_push;
varying vec2 local;
void vertex() {
    local = VERTEX;
}
void fragment() {
    // How far the screen's reading moves for a pixel of the game, across and down.
    vec2 per = vec2(dFdx(SCREEN_UV.x) / dFdx(local.x), dFdy(SCREEN_UV.y) / dFdy(local.y));
    vec2 q = local / radii;
    float r = length(q);
    vec2 from = local;
    vec3 added = vec3(0.0);

    // Drawn in: within the full reach each point shows what lay further out, most toward the bomb; let go
    // within the release's ring as it runs out.
    if (r < 1.0 && r > wave_at) {
        float drawn = pull * 0.6 * (1.0 - r) * (1.0 - r);
        from *= 1.0 + drawn;
        added += vec3(0.75, 0.45, 1.0) * pull * pull * 0.35 * pow(1.0 - r, 3.0);
    }

    // The release: about its ring the picture swings to and fro as the pinch springs back, a ripple on a
    // pond, the crests running out ahead of the trough at the ring itself, dying away behind it.
    if (wave_at >= 0.0 && r > 0.0001) {
        float d = r - wave_at;
        float ring = exp(-(d * d) / 0.012);
        from -= normalize(local) * sin(d * 28.0 + 1.5708) * ring * wave_push;
    }

    COLOR = vec4(texture(screen, SCREEN_UV + (from - local) * per).rgb + added, 1.0);
}
