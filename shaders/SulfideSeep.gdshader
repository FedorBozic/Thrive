shader_type spatial;
render_mode unshaded, depth_draw_never;

#include "res://shaders/WaterLight.gdshaderinc"

uniform sampler2D detailNoise : repeat_enable;
uniform bool wireframeMode = false;

varying vec3 world;
varying vec2 local;
varying vec3 seep;

void vertex() {
    world = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
    local = VERTEX.xz;
    seep = INSTANCE_CUSTOM.xyz;
}

void fragment() {
    // A broken mineral rind on either side of a dark hairline fissure.
    vec2 uv = world.xz * 0.087;
    vec3 stone = texture(detailNoise, uv).rgb;
    vec3 grains = texture(detailNoise, uv * 5.8).rgb;
    float dust = texture(detailNoise, uv * 22.0).r;
    float bend = (stone.g - 0.5) * 1.48 + 0.49 * (grains.r - 0.5);
    float vein = local.x + bend + 0.22 * sin(1.91 * local.y + 4.0 * stone.r);
    float branch = abs(vein - 0.54 * local.y + 0.28 * (grains.g - 0.5));
    float d = min(abs(vein), branch * 1.91 + smoothstep(-0.24, 0.51, local.y));
    float edge = length(vec2(d * 0.74, local.y * 0.23));
    float crust = 1.0 - smoothstep(0.38, 1.07, edge + (stone.r - 0.46) * 1.2 + 0.59 * (grains.g - 0.5));
    float lip = smoothstep(0.055, 0.21, d) * (1.0 - smoothstep(0.27, 0.94, d));
    float chips = smoothstep(0.49, 0.73, 0.62 * grains.b + 0.38 * dust + 0.16 * lip);
    vec3 tint = mix(vec3(0.028, 0.029, 0.031), vec3(0.33, 0.22, 0.086), grains.g * lip);
    tint += vec3(0.87, 0.72, 0.31) * chips * (0.09 + 0.94 * lip);
    tint += vec3(0.68, 0.74, 0.69) * smoothstep(0.65, 0.86, dust) * chips;
    float rim = smoothstep(0.024, 0.129, d);
    tint *= (0.27 + 1.25 * dust) * rim;

    // Pale suspended flecks drift out of the seam in the local current.
    float time = TIME * layerAnimateSpeed;
    vec2 drift = local - time * (seep.xy * 0.37 + vec2(0.11, 0.0));
    float suspended = texture(detailNoise, drift * 0.76 + stone.rb * 0.065).g;
    float scatter = smoothstep(0.61, 0.85, suspended) * (1.0 - smoothstep(0.0, 3.7, length(local)));
    float activeFlow = smoothstep(0.0, 0.27, seep.z);
    WaterLight water = sampleWaterLight(world.xz, 0.39, TIME);
    float light = 0.79 + water.shafts + 1.19 * water.caustics;
    ALBEDO = (tint + vec3(0.77, 0.79, 0.62) * scatter * activeFlow) * light * water.transmission;
    ALPHA = clamp(crust * 0.86 + scatter * 0.78, 0.0, 0.94) * smoothstep(0.0, 0.13, seep.z) *
        (1.0 - smoothstep(4.3, 6.5, length(local)));
    if (wireframeMode) {
        // Satellite mineral deposits are not additional sources of heat.
        float seam = 1.0 - smoothstep(0.0, max(0.04, fwidth(d)), abs(d - 0.18));
        ALBEDO = vec3(0.86, 0.57, 0.17);
        ALPHA *= seam * 0.47 + scatter * activeFlow;
    }
}
