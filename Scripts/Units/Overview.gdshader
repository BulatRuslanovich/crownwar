shader_type canvas_item;

uniform sampler2D soldiers : source_color, filter_linear_mipmap;
uniform sampler2D masks : source_color, filter_linear_mipmap;
uniform sampler2D beasts : source_color, filter_linear_mipmap;
uniform sampler2D beast_masks : source_color, filter_linear_mipmap;
uniform vec3 layout_size;

varying flat vec3 team;
varying flat float big;

void vertex() {
    team = INSTANCE_CUSTOM.rgb;
    float cell = abs(INSTANCE_CUSTOM.a) - 1.0;
    big = float(INSTANCE_CUSTOM.a < 0.0);
    vec2 grid = vec2(layout_size.x, mix(layout_size.y, layout_size.z, big));
    UV = (UV + vec2(mod(cell, grid.x), floor(cell / grid.x))) / grid;
}

void fragment() {
    vec4 body = big > 0.5 ? texture(beasts, UV) : texture(soldiers, UV);
    vec4 mask = big > 0.5 ? texture(beast_masks, UV) : texture(masks, UV);
    float base = body.a * (1.0 - mask.a);
    float alpha = mask.a + base;
    COLOR *= vec4((mask.rgb * team * mask.a + body.rgb * base) / max(alpha, 0.00001), alpha);
}
