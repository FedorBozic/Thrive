shader_type canvas_item;

#include "res://shaders/HudHex.gdshaderinc"

// Each dial fades independently. The upper sector is only present on a three-way ring.
instance uniform vec2 activity = vec2(0.0);
instance uniform float topActivity = 0.0;
varying vec4 tint;

void vertex() {
    tint = COLOR;
}

void fragment() {
    float mask = texture(TEXTURE, UV).a;
    float response = max(mix(activity.x, activity.y, UV.x), topActivity * (1.0 - UV.y));
    float scan = 0.5 + 0.5 * cos(FRAGCOORD.y * TAU / 4.0 - TIME * 2.0);
    float sweep_y = fract(TIME * 0.26) * 1.5 - 0.25;
    float sweep = 1.0 - smoothstep(0.0, 0.13, abs(UV.y - sweep_y));
    float hex = hudHex(FRAGCOORD.xy, vec2(0.0));

    // Keep the projection translucent between scan lines, with a brighter travelling band.
    float energy = 0.08 + 0.16 * scan + 0.33 * sweep + response * 0.4;
    vec3 ink = mix(tint.rgb, vec3(1.0), energy);
    float core = mask * min(1.0, 0.62 + 0.34 * scan + sweep * 0.22 + response * 0.14);

    // Prefiltered alpha radiates light in all directions without displacing the silhouette.
    float level = max(0.0, log2(1.0 / (TEXTURE_PIXEL_SIZE.x * 16.0)));
    float near_light = textureLod(TEXTURE, UV, level).a;
    float far_light = textureLod(TEXTURE, UV, level + 1.0).a;
    float fade = 1.0 - smoothstep(0.39, 0.5, max(abs(UV.x - 0.5), abs(UV.y - 0.5)));
    float glow = near_light * 0.56 + far_light * (0.50 + energy + hex * (0.28 + 1.5 * response));
    float light = min(glow, 0.8) * fade * (1.0 - core);
    float alpha = core + light;
    COLOR = vec4((ink * core + tint.rgb * light) / max(alpha, 0.001), alpha * tint.a);
}
