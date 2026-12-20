shader_type canvas_item;

uniform vec2 viewOffset = vec2(0.0);

uniform vec4 hudPane = vec4(0.0, 0.0, 1.0, 1.0);

#include "res://shaders/HudHex.gdshaderinc"

void fragment() {
    vec2 screen = hudPane.xy + SCREEN_UV * hudPane.zw;
    vec2 position = screen / (SCREEN_PIXEL_SIZE * hudPane.zw);
    float slope = 0.34 + viewOffset.y * 0.22;
    float across = screen.x + slope * (screen.y - 0.5) - 0.36 * viewOffset.x;
    float distanceToBand = abs(fract(across * 1.55 + 0.26) - 0.5);
    float band = 1.0 - smoothstep(0.0, 0.26, distanceToBand);
    float glint = band * hudHex(position, viewOffset);
    vec3 highlight = vec3(0.19, 0.39, 0.52);
    COLOR.rgb += highlight * (0.07 + 0.13 * band + 0.42 * glint);
}
