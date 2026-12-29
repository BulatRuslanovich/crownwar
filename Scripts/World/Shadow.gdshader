shader_type canvas_item;

uniform vec2 grid;

void vertex() {
    UV = (UV + INSTANCE_CUSTOM.xy) / grid;
    COLOR = vec4(0.0, 0.0, 0.0, INSTANCE_CUSTOM.z);
}
