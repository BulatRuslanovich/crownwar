shader_type canvas_item;

#include "res://Scripts/World/Noise.gdshaderinc"

varying vec2 world;

void vertex() {
    world = (MODEL_MATRIX * vec4(VERTEX, 0.0, 1.0)).xy;
}

void fragment() {
    // Anchor the mottling to the ground across tile, atlas and biome boundaries.
    vec2 p = floor(world);
    float light = mist(p / 145.0) * 0.65 + mist(p / 39.0) * 0.35;
    light = floor(light * 12.0 + grain(p) * 0.85) / 12.0;
    vec3 base = COLOR.rgb;
    float luma = dot(base, vec3(0.25, 0.65, 0.10));
    vec3 stone = mix(vec3(luma), base, 0.72);
    vec3 tint = mix(vec3(0.62, 0.72, 0.83), vec3(1.10, 1.04, 0.90), light);
    COLOR.rgb = stone * tint + vec3(0.008, 0.016, 0.027) * (1.0 - luma);
}
