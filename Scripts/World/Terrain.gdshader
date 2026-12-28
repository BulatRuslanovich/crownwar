shader_type canvas_item;

#include "res://Scripts/World/Noise.gdshaderinc"

varying vec2 world;
// Wind distance, daylight, sunset and zoom detail. The match clock stops during pause.
uniform vec4 weather = vec4(0.0, 1.0, 0.0, 1.0);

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

    // The same deep turquoise is used for open water and the water pixels of every shore atlas.
    // Use world pixels so waves cross both the tile boundaries and the biome seams.
    if (base.b - base.r > 0.14 && base.b > base.g && base.g > base.r) {
        float travel = weather.x;
        float swell = sin(p.y * 0.21 + p.x * 0.032 - travel * 0.12);
        float wave = mist(vec2((p.x - travel) / 22.0, (p.y + 2.0 * swell) / 4.0));
        float crest = smoothstep(0.69, 0.96, wave) * (0.5 + 0.5 * swell);
        float shine = smoothstep(0.92, 0.99, wave) * smoothstep(0.28, 0.94, swell);
        vec3 reflection = mix(vec3(0.67, 0.93, 1.0), vec3(1.0, 0.83, 0.51), weather.z);
        COLOR.rgb += vec3(-0.02, 0.052, 0.068) * (0.65 + light);
        COLOR.rgb += reflection * (0.16 * crest + 0.63 * shine) * weather.w * (0.38 + 0.62 * weather.y);
    } else if (base.g > base.r && base.g > base.b && weather.w > 0.0) {
        // Broad bands of light travel across the meadow and canopy with the grass.
        float gust = sin(p.x * 0.026 + p.y * 0.041 - weather.x * 0.11 + 3.0 * light);
        COLOR.rgb *= 1.0 + vec3(0.095, 0.075, 0.025) * gust * weather.w * weather.y;
    }
}
