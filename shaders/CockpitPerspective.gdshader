shader_type canvas_item;
render_mode blend_premul_alpha;

#include "res://shaders/HudHex.gdshaderinc"

// The pane rectangle is measured in fractions of the HUD, including any parent scaling.
uniform sampler2D water : hint_screen_texture, repeat_disable, filter_linear;
uniform vec4 pane = vec4(0.0, 0.0, 1.0, 1.0);
uniform float curvature = 0.16;
uniform float logical_height = 1.0;
uniform bool lighting = false;
uniform vec3 pointer = vec3(0.0);
uniform vec4 accent : source_color = vec4(0.447, 0.804, 1.0, 1.0);
// Optional scroll mask in unprojected texture coordinates. Defaults leave the gameplay HUD untouched.
uniform vec4 stack_bounds = vec4(0.0);
uniform vec2 stack_fade = vec2(0.0);
varying vec4 tint;
varying vec2 projected;

void vertex() {
    tint = COLOR;
    // A pane wholly above or below the horizon can move outside its original bounds.
    float y = pane.y + UV.y * pane.w;
    float shift = (0.5 - y) * curvature;
    float padding = UV.y < 0.5 ? min(0.0, shift) : max(0.0, shift);
    projected = UV + vec2(0.0, padding / pane.w);
    VERTEX.y += padding / pane.w * logical_height;
}

// Extract bright ink before adding the water, so highlights in the scene cannot bloom through the text.
vec3 luminous_ink(vec4 ink) {
    float value = dot(ink.rgb, vec3(0.24, 0.60, 0.16));
    return ink.rgb * smoothstep(0.50, 0.81, value);
}

void fragment() {
    float x = 2.0 * (pane.x + projected.x * pane.z) - 1.0;
    float height = 1.0 - curvature * max(0.0, 1.0 - x * x);
    float horizon = (0.5 - pane.y) / pane.w;
    vec2 source = vec2(projected.x, horizon + (projected.y - horizon) / height);
    vec4 sample_color = texture(TEXTURE, source);
    float distance_to_edge = min(source.y, 1.0 - source.y);
    float coverage = clamp(distance_to_edge / max(fwidth(source.y), 0.00001) + 0.5, 0.0, 1.0);
    if (lighting && sample_color.a > 0.06 && coverage > 0.0) {
        vec2 offset = (SCREEN_UV - pointer.xy) / SCREEN_PIXEL_SIZE / vec2(82.0, 44.0);
        float local_light = pointer.z * exp2(-dot(offset, offset) * 1.6);
        vec3 core = luminous_ink(sample_color);
        vec3 halo = vec3(0.0);
        for (int i = 0; i < 4; ++i) {
            vec2 axis = vec2(float(i == 0) - float(i == 1), float(i == 2) - float(i == 3));
            vec2 diagonal = axis + vec2(-axis.y, axis.x);
            halo += luminous_ink(texture(TEXTURE, source + axis * TEXTURE_PIXEL_SIZE * 1.45));
            halo += luminous_ink(texture(TEXTURE, source + diagonal * TEXTURE_PIXEL_SIZE * 2.3)) * 0.55;
        }
        float paper = 1.0 - smoothstep(0.28, 0.78, max(sample_color.r, max(sample_color.g, sample_color.b)));
        sample_color.rgb += core * 0.095 + halo * (0.045 * paper);
        if (local_light > 0.005) {
            // Match the glass before projection, while measuring cursor proximity on the curved surface.
            vec2 pixels = (pane.xy / pane.zw + source) / TEXTURE_PIXEL_SIZE;
            float hex = hudHex(pixels, pointer.xy - 0.5);
            sample_color.rgb += accent.rgb * local_light * hex * paper * 0.40 * min(1.0, sample_color.a * 3.0);
        }
    }
    // Composite the refracted water behind the premultiplied ink. Opaque glyphs stay sharp.
    float glass = smoothstep(0.02, 0.33, sample_color.a) * (1.0 - sample_color.a);
    if (glass > 0.001 && coverage > 0.0) {
        vec2 radial = SCREEN_UV - vec2(0.5);
        vec2 tap = 2.25 * SCREEN_PIXEL_SIZE;
        vec2 uv = SCREEN_UV + radial * (0.005 + 0.012 * dot(radial, radial));
        vec3 background = texture(water, uv).rgb * 0.36;
        background += (texture(water, uv + tap).rgb + texture(water, uv - tap).rgb
            + texture(water, uv + vec2(tap.x, -tap.y)).rgb
            + texture(water, uv + vec2(-tap.x, tap.y)).rgb) * 0.16;
        float brightness = dot(background, vec3(0.2126, 0.7152, 0.0722));
        float glare = smoothstep(0.16, 0.78, brightness);
        float transmission = glass * 0.84;
        sample_color.rgb += background * transmission * (0.98 - 0.48 * glare);
        sample_color.a += transmission;
    }

    if (source.x >= stack_bounds.x && source.x < stack_bounds.z
            && source.y >= stack_bounds.y && source.y < stack_bounds.w) {
        if (stack_fade.x > 0.0) {
            coverage *= smoothstep(0.0, stack_fade.x, source.y - stack_bounds.y);
        }
        if (stack_fade.y > 0.0) {
            coverage *= smoothstep(0.0, stack_fade.y, stack_bounds.w - source.y);
        }
    }

    COLOR = sample_color * vec4(tint.rgb * tint.a, tint.a) * coverage;
}
