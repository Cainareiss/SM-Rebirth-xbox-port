shader_type canvas_item;
render_mode unshaded, blend_add;
uniform vec2 radii = vec2(1.0);
uniform float glow;
uniform float heat;
uniform float seed;
varying vec2 local;
float hash(vec3 p) {
    p = fract(p * 0.3183099 + 0.1);
    p *= 17.0;
    return fract(p.x * p.y * p.z * (p.x + p.y + p.z));
}
float noise(vec3 x) {
    vec3 i = floor(x);
    vec3 f = fract(x);
    f = f * f * (3.0 - 2.0 * f);
    return mix(mix(mix(hash(i), hash(i + vec3(1, 0, 0)), f.x), mix(hash(i + vec3(0, 1, 0)), hash(i + vec3(1, 1, 0)), f.x), f.y),
               mix(mix(hash(i + vec3(0, 0, 1)), hash(i + vec3(1, 0, 1)), f.x), mix(hash(i + vec3(0, 1, 1)), hash(i + vec3(1, 1, 1)), f.x), f.y), f.z);
}
// Two octaves of it moving with time, from about -0.5 to 0.5: what pushes a surface in and out.
float churn(vec3 where, float offset) {
    return noise(where + vec3(offset, offset * 0.7, TIME * 3.0)) * 0.65 + noise(where * 2.3 - vec3(TIME * 4.0, offset, 0.0)) * 0.35 - 0.5;
}
void vertex() {
    local = VERTEX;
}
void fragment() {
    vec2 q = local / radii;
    float angle = atan(q.y, q.x);
    float edge = 1.0 + churn(vec3(cos(angle) * 2.2, sin(angle) * 2.2, 0.0), seed) * 0.14;
    float r = length(q) / edge;
    if (r >= 1.0) {
        discard;
    }
    float facing = sqrt(1.0 - r * r);
    vec3 p = vec3(q / edge, facing);
    float n = noise(p * 3.0 + vec3(seed, 0.0, TIME * 1.4)) * 0.5
        + noise(p * 6.5 - vec3(0.0, TIME * 2.1, seed)) * 0.3
        + noise(p * 13.0 + vec3(TIME * 3.2, seed, 0.0)) * 0.2;
    float t = clamp(heat * (0.3 + 0.85 * facing) + (n - 0.5) * 0.95, 0.0, 1.0);
    vec3 fire = t > 0.75 ? mix(vec3(1.0, 0.85, 0.3), vec3(1.0, 1.0, 0.92), (t - 0.75) / 0.25)
        : t > 0.45 ? mix(vec3(1.0, 0.45, 0.05), vec3(1.0, 0.85, 0.3), (t - 0.45) / 0.3)
        : t > 0.2 ? mix(vec3(0.55, 0.08, 0.04), vec3(1.0, 0.45, 0.05), (t - 0.2) / 0.25)
        : mix(vec3(0.0), vec3(0.55, 0.08, 0.04), t / 0.2);
    vec3 rim = vec3(0.6, 0.2, 0.85) * pow(1.0 - facing, 2.0) * (0.6 + 0.8 * n);
    COLOR = vec4((fire + rim) * glow, 1.0);
}
