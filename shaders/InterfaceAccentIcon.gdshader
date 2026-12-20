shader_type canvas_item;

#include "res://shaders/HudHex.gdshaderinc"

instance uniform bool hex_hover = false;

uniform vec4 accent : source_color = vec4(0.447, 0.804, 1.0, 1.0);
uniform float halo = 1.0;
varying vec4 tint;

void vertex() {
    tint = COLOR;
}

float intensity(vec4 glyph) {
    return max(max(glyph.r, glyph.g), glyph.b) * glyph.a;
}

void fragment() {
    vec4 glyph = texture(TEXTURE, UV);
    vec2 step_uv = fwidth(UV) * 1.8;
    float glow = intensity(texture(TEXTURE, UV + vec2(step_uv.x, 0.0)))
        + intensity(texture(TEXTURE, UV - vec2(step_uv.x, 0.0)))
        + intensity(texture(TEXTURE, UV + vec2(0.0, step_uv.y)))
        + intensity(texture(TEXTURE, UV - vec2(0.0, step_uv.y)));
    float detail = max(max(glyph.r, glyph.g), glyph.b);
    float light = glow * 0.12 * halo;
    vec3 core = mix(glyph.rgb, accent.rgb * detail, smoothstep(0.08, 0.38, detail));
    float alpha = glyph.a + (1.0 - glyph.a) * light;
    vec3 rgb = (core * glyph.a + accent.rgb * light * (1.0 - intensity(glyph))) / max(alpha, 0.001);
    COLOR = vec4(rgb * max(max(tint.r, tint.g), tint.b), alpha * tint.a);
    if (hex_hover) {
        COLOR.a = glyph.a * tint.a * halo * hudHex(FRAGCOORD.xy, vec2(0.0));
    }
}
