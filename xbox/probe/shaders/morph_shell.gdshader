shader_type spatial;
render_mode unshaded, cull_disabled, depth_draw_always;
uniform vec3 band : source_color;
uniform vec3 rim : source_color;
void fragment() {
    if (!FRONT_FACING) {
        // Its inside, seen past the core: the black ring.
        ALBEDO = vec3(0.0);
        ALPHA = 1.0;
    } else {
        // Seen straight on it is clear, and toward its edge the band's blue and then the rim's colour.
        float edge = 1.0 - abs(dot(NORMAL, VIEW));
        // As the pictures draw it: the band from some five and a half pixels out, the rim from some six and a half.
        ALBEDO = mix(band, rim, smoothstep(0.45, 0.58, edge));
        ALPHA = smoothstep(0.24, 0.34, edge);
    }
}
