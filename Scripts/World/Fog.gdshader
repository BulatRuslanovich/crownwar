shader_type canvas_item;

#include "res://Scripts/World/Noise.gdshaderinc"

void fragment() {
    // Sample in tile coordinates. The centre tap keeps narrow corridors legible.
    vec2 p = UV / TEXTURE_PIXEL_SIZE;
    float bank = mist(p * 0.29);
    // Keep the broad banks fixed to the terrain while thinner wisps drift along their edges.
    float wisp = mist(p * 1.13 + vec2(0.065, -0.035) * TIME);
    vec2 uv = UV + (vec2(bank, wisp) - 0.5) * 0.52 * TEXTURE_PIXEL_SIZE;
    vec2 d = TEXTURE_PIXEL_SIZE * 0.72;
    float density = 0.32 * texture(TEXTURE, UV).a + 0.17 * (
        texture(TEXTURE, uv + d).a + texture(TEXTURE, uv - d).a +
        texture(TEXTURE, uv + vec2(d.x, -d.y)).a +
        texture(TEXTURE, uv - vec2(d.x, -d.y)).a);
    float edge = 4.0 * density * (1.0 - density);
    vec3 ink = mix(vec3(0.018, 0.035, 0.070), vec3(0.096, 0.15, 0.205), bank * 0.72 + wisp * 0.28);
    COLOR = vec4(ink + vec3(0.11, 0.15, 0.17) * edge, density);
}
