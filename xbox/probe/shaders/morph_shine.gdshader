shader_type canvas_item;
render_mode blend_add, unshaded;
uniform float shining = 1.0;
void fragment() {
    vec4 seen = texture(TEXTURE, UV);
    COLOR = vec4(seen.rgb * max(1.0 - 1.0 / shining, 0.0), seen.a);
}
