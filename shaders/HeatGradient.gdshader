shader_type spatial;
render_mode blend_mix, depth_draw_never, depth_test_disabled;
render_mode unshaded;

uniform sampler2D heat;
uniform sampler2D noise;
uniform sampler2D detailNoise : filter_linear_mipmap, repeat_enable;
uniform float layerAnimateSpeed;

#include "res://shaders/VentFlow.gdshaderinc"

uniform sampler2D ventHeatMap : filter_linear, repeat_disable;
uniform bool hasVentHeat = false;
uniform bool wireframeMode = false;
uniform bool showGradient = false;
uniform vec3 ventGrid = vec3(0.0, 0.0, 1.0);

varying vec2 worldXZ;

uniform vec4 warmColour : source_color = vec4(1, 0, 0, 1);
uniform vec4 coldColour : source_color = vec4(0, 0, 1, 1);

uniform vec2 uvOffset = vec2(0, 0);

uniform float heatThreshold : hint_range(0, 1) = 0.5;
uniform float alphaMultiplier : hint_range(0, 1) = 1.0;
uniform float noiseMultiplier : hint_range(0, 1) = 1.0;

void vertex() {
    worldXZ = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xz;
}

// Advect rolling folds down the discharge. Keep the heat tint and the outer
// fade tied to the sampled field even as the tracers cross temperature bands.
vec2 plumeContours(float plume) {
    VentSite site = nearestVent(worldXZ);
    vec3 jet = ventCurrent(site.seed, TIME * layerAnimateSpeed);
    vec2 axis = normalize(jet.xy);
    vec2 p = vec2(dot(site.offset, axis), dot(site.offset, vec2(-axis.y, axis.x)));
    float travel = p.x - 1.85 * jet.z;
    float roll = textureLod(detailNoise, vec2(travel, p.y * 1.3) * 0.009, 2.0).r - 0.5;
    float curl = textureLod(detailNoise, vec2(p.y + 3.1 * roll, travel * 0.71) * 0.022, 2.4).r - 0.5;
    float eddy = 1.7 * roll + 0.84 * curl;
    float downstream = smoothstep(-3.0, 6.0, p.x);
    float crest = sin(1.12 * travel + 4.2 * eddy + 0.17 * p.y);
    float bend = eddy + 0.31 * crest;
    float bands = 5.0 * plume + 0.5 + (0.37 + 0.66 * downstream) * bend;
    return vec2(bands, 0.64 + 0.36 * crest);
}

void fragment() {
    // Align texel centres with the bilinear sample used by cells and the HUD.
    float plume = 0.0;
    if (hasVentHeat) {
        vec2 grid = (worldXZ - ventGrid.xy) / ventGrid.z;
        plume = textureLod(ventHeatMap, (grid + 0.5) / vec2(textureSize(ventHeatMap, 0)), 0.0).r;
    }

    if (wireframeMode && !showGradient) {
        vec2 trace = vec2(0.0);
        if (plume > 0.002)
            trace = plumeContours(plume);
        float width = max(0.001, fwidth(trace.x));
        float line = 1.0 - smoothstep(0.0, 1.35 * width, abs(fract(trace.x + 0.5) - 0.5));
        line *= 1.0 - smoothstep(0.31, 0.82, width);
        ALBEDO = mix(vec3(0.84, 0.024, 0.32), vec3(1.0, 0.53, 0.11), plume);
        ALPHA = 0.14 * plume + 0.64 * line * trace.y * smoothstep(0.012, 0.145, plume);
    } else {
        vec2 scaledUV = UV + uvOffset;
        float heatValue = mix(texture(heat, scaledUV).r, 1.0, plume);

        // Apply the heat threshold
        float warmth = heatValue - heatThreshold;
        float coldness = 1.0 - warmth - heatThreshold;
        vec4 colour = warmColour * warmth + coldColour * coldness;

        // Calculate extra noise to make the effect more interesting looking
        float noiseValue = texture(noise, scaledUV).r;
        noiseValue = 1.0 + (0.5 - noiseValue * noiseMultiplier);
        ALPHA = alphaMultiplier * (max(heatValue, 1.0 - heatValue) * noiseValue);
        ALBEDO = colour.rgb;
    }
}
