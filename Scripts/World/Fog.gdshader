shader_type canvas_item;

#include "res://Scripts/World/Noise.gdshaderinc"

void fragment() {
    // Sample in tile coordinates. The centre tap keeps narrow corridors legible.
    vec2 p = UV / TEXTURE_PIXEL_SIZE;
    float bank = mist(p * 0.29);
    float wisp = mist(p * 1.13);
    vec2 uv = UV + (vec2(bank, wisp) - 0.5) * 0.52 * TEXTURE_PIXEL_SIZE;
    vec2 d = TEXTURE_PIXEL_SIZE * 0.72;
    float density = 0.32 * texture(TEXTURE, UV).a + 0.17 * (
        texture(TEXTURE, uv + d).a + texture(TEXTURE, uv - d).a +
        texture(TEXTURE, uv + vec2(d.x, -d.y)).a +
        texture(TEXTURE, uv - vec2(d.x, -d.y)).a);
    float edge = 4.0 * density * (1.0 - density);
    vec3 ink = mix(vec3(0.025, 0.035, 0.059), vec3(0.095, 0.13, 0.165), bank * 0.72 + wisp * 0.28);
    COLOR = vec4(ink + vec3(0.09, 0.11, 0.13) * edge, density);
}
