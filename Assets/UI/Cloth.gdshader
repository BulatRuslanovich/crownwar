shader_type canvas_item;

#include "res://Scripts/World/Noise.gdshaderinc"

varying vec2 local;

void vertex() {
    local = VERTEX;
}

void fragment() {
    // A woven lozenge pattern on the blue cloth only, leaving the brass and shadow untouched.
    if (COLOR.b > COLOR.r && COLOR.a > 0.9) {
        vec2 p = floor(local);
        vec2 weave = mod(vec2(p.x + p.y, p.x - p.y), 24.0);
        float thread = 1.0 - step(1.0, min(weave.x, weave.y));
        float nap = (grain(p) - 0.5) * 0.025 + thread * 0.014;
        float light = 1.0 - smoothstep(0.0, 270.0, p.y);
        COLOR.rgb += vec3(nap) + vec3(0.026, 0.047, 0.067) * light;
    }
}
