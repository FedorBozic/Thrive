shader_type spatial;
render_mode blend_mix;
render_mode unshaded;

#include "res://shaders/WaterLight.gdshaderinc"
#include "res://shaders/IceLight.gdshaderinc"

// B-Spline uses linear filtering and UVOffset wraps around the plane
uniform sampler2D densities : filter_linear, repeat_enable;
uniform sampler2D noise : repeat_enable;

uniform vec4 colour1 : source_color = vec4(0, 0, 0, 0);
uniform vec4 colour2 : source_color = vec4(0, 0, 0, 0);
uniform vec4 colour3 : source_color = vec4(0, 0, 0, 0);
uniform vec4 colour4 : source_color = vec4(0, 0, 0, 0);

uniform vec2 UVOffset = vec2(0, 0);

uniform int mucilageChannel = -1;
uniform int sulfideChannel = -1;
uniform int organicChannel = -1;
uniform bool chemicalView = false;
uniform float NoiseScale = 14;

uniform float BrightnessMultiplier = 1.0;
uniform float CLOUD_SPEED = 0.013;
uniform float turbulence : hint_range(0.0, 1.0) = 0.65f;

// Cubic B-Spline is used for 4 bilinear tap lookups, which reduces the blocky edges of clouds
// TODO: Consider LUT version from Fast Third-Order Texture Filtering, GPU Gems 2 ch. 20
vec4 sampleDensitiesBSpline(vec2 uv) {
    vec2 texSize = vec2(textureSize(densities, 0));
    vec2 invTexSize = 1.0 / texSize;

    vec2 st = uv * texSize - 0.5;
    vec2 baseTexel = floor(st);
    vec2 f = st - baseTexel;

    vec2 f2 = f * f;
    vec2 f3 = f2 * f;

    // Weights for the 4 nearest Cubic B-Spline texels
    vec2 w0 = (-f3 + 3.0 * f2 - 3.0 * f + 1.0) * (1.0 / 6.0);
    vec2 w1 = (3.0 * f3 - 6.0 * f2 + 4.0) * (1.0 / 6.0);
    vec2 w2 = (-3.0 * f3 + 3.0 * f2 + 3.0 * f + 1.0) * (1.0 / 6.0);
    vec2 w3 = f3 * (1.0 / 6.0);

    // Pairs of texels combined into bilinear tap
    vec2 g0 = w0 + w1;
    vec2 g1 = w2 + w3;
    vec2 p0 = (baseTexel - 0.5 + w1/g0) * invTexSize;
    vec2 p1 = (baseTexel + 1.5 + w3/g1) * invTexSize;

    return g0.y * (g0.x * textureLod(densities, p0, 0.0) +
                   g1.x * textureLod(densities, vec2(p1.x, p0.y), 0.0)) +
           g1.y * (g0.x * textureLod(densities, vec2(p0.x, p1.y), 0.0) +
                   g1.x * textureLod(densities, p1, 0.0));
}

// Move the visible strands within the density envelope. World coordinates keep
// the folds and the projected light continuous when the cloud grid wraps.
varying vec2 waterPosition;

void vertex() {
    waterPosition = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xz;
}

vec2 cloudFlow(vec2 p, float time) {
    vec2 flow = vec2(textureLod(noise, p + vec2(time, 0.0), 0.0).r,
        textureLod(noise, p + vec2(0.5, time), 0.0).r);
    return (flow - 0.79) * 2.0;
}

// A sparse layer of suspended grains catches the light inside the folds.
// Broaden the highlights as they approach a pixel and fade them at long range.
float suspendedGrains(vec2 point, float pixel) {
    vec2 cell = floor(point);
    vec3 seed = fract(cell.xyx * vec3(0.1031, 0.1030, 0.0973));
    seed += dot(seed, seed.yzx + 33.33);
    vec3 grain = fract((seed.xxy + seed.yzz) * seed.zyx);
    vec2 offset = fract(point) - (0.18 + 0.64 * grain.xy);
    float radius = 0.034 + 0.082 * grain.z * grain.z;
    float width = radius * radius + pixel * pixel;
    return exp(-dot(offset, offset) * 2.3 / width) * radius * radius / width;
}

void fragment() {
    float pixel = length(fwidth(waterPosition));
    vec4 density = sampleDensitiesBSpline(UV + UVOffset);

    // Dissolved substrates are nearly transparent. Reveal their gradient in chemical
    // view without letting them mask iron, slime or other compounds in ordinary light.
    if (organicChannel >= 0) {
        float dom = density[organicChannel];
        density[organicChannel] = chemicalView ? dom * (0.48 + 0.78 * smoothstep(0.06, 0.20, dom)) : dom * 0.27;
    }

    // Trace each compound separately so weaker deposits remain legible inside
    // stronger ones. Measure screen-space slopes before discarding empty pixels.
    vec4 contours = vec4(0.0);
    if (chemicalView) {
        vec4 width = max(fwidth(density), vec4(0.0001));
        vec4 distanceToBand = min(abs(density - 0.14), abs(density - 0.32));
        distanceToBand = min(distanceToBand, abs(density - 0.55));
        if (sulfideChannel >= 0) {
            // Seep gradients are much shallower than the old five-point pickups. Keep the
            // receptor threshold and resolve the dilute fringe and the feeding core on either side.
            float s = density[sulfideChannel];
            distanceToBand[sulfideChannel] = min(distanceToBand[sulfideChannel],
                min(abs(s - 0.098), abs(s - 0.208)));
        }
        contours = exp(-distanceToBand / width) * smoothstep(vec4(0.0001), vec4(0.002), width);
    }

    // Fourth-root encoding keeps dilute trails visible. Fade the lowest texels to
    // zero so interpolation across empty water doesn't expand their apparent reach.
    float peak = max(max(density.r, density.g), max(density.b, density.a));
    if (peak < 0.045) {
        discard;
    }

    float time = TIME * CLOUD_SPEED;

    // NoiseScale measures repeats across the 600-unit plane.
    vec2 p = waterPosition * (NoiseScale / 600.0);
    vec2 drift = cloudFlow(p * 0.68, time);
    vec2 fold = cloudFlow(p * 1.65 + drift * 0.16, time * 0.72);

    // The moving concentration front bends the veils without displacing the
    // sample used for colour or coverage.
    vec2 q = p + (0.21 * drift + 0.054 * fold + peak * vec2(0.063, -0.085)) * turbulence;
    float detail = 1.0 - smoothstep(0.05, 0.22, pixel);
    float veil = textureLod(noise, q + vec2(time, -0.31 * time), 0.0).r;
    float curl = textureLod(noise, q * 2.4 + 0.52 + time * 0.38, 0.0).r;
    float grain = textureLod(noise, q * 8.7 + time * 1.65, 0.0).r;
    grain = mix(0.79, grain, detail);
    float wisps = smoothstep(0.71, 0.985, 0.41 * veil + 0.33 * curl + 0.26 * grain);
    float threads = exp(-26.0 * abs(veil + 0.62 * curl - 1.32));
    threads += 0.68 * exp(-25.0 * abs(curl + 0.27 * grain - 0.97));

    float grains = suspendedGrains(waterPosition * 2.3 + drift * 0.8 + time * vec2(6.1, -9.0), pixel * 1.15);
    grains *= detail * (0.22 + wisps + 0.38 * threads);

    // Give the stronger signal more weight without blowing out mixed colours.
    vec4 weights = density * density;
    float sum = dot(weights, vec4(1.0));
    vec3 tint = (colour1.rgb * weights.r + colour2.rgb * weights.g +
        colour3.rgb * weights.b + colour4.rgb * weights.a) / sum;
    float gel = 0.0;
    if (mucilageChannel >= 0) {
        gel = weights[mucilageChannel] / sum;
    }

    // Preserve the compound colours against the water, with clear gaps between
    // folds. Mucilage gathers into more pronounced translucent strands.
    float concentration = smoothstep(0.045, 0.15, peak) * (1.0 - exp(-2.5 * sqrt(sum)));
    if (chemicalView) {
        // False colour is independent of depth and sunlight. Use the undistorted
        // field for the bands, with a little suspended texture between them.
        vec3 bands = colour1.rgb * contours.r + colour2.rgb * contours.g +
            colour3.rgb * contours.b + colour4.rgb * contours.a;
        float line = min(1.0, dot(contours, vec4(1.0)));
        vec3 signal = tint / max(0.25, max(tint.r, max(tint.g, tint.b)));
        // A dark shoulder keeps the fine bright centre visible even over white ice.
        float shoulder = smoothstep(0.012, 0.21, line);
        vec3 field = signal * (0.45 + 0.56 * peak + 0.32 * wisps) +
            vec3(0.018 + 0.10 * threads * detail + grains);
        if (sulfideChannel >= 0) {
            float core = smoothstep(0.14, 0.29, density[sulfideChannel]);
            field += vec3(0.32, 0.24, 0.085) * core * (weights[sulfideChannel] / sum);
        }
        ALBEDO = field * (1.0 - 0.84 * shoulder) + bands * (2.6 * line) + 0.17 * line;
        ALPHA = min(0.88, concentration * (0.54 + 0.24 * wisps + 0.16 * peak) + 0.48 * shoulder);
    } else {
        float structure = 0.08 + 1.04 * wisps * wisps + threads * (0.73 + 1.22 * gel) * detail;
        float opacity = concentration * (mix(0.55, structure, turbulence) + grains * 2.4 + gel * 0.48);
        float brightness = sqrt(BrightnessMultiplier);

        WaterLight water = sampleWaterLight(waterPosition, 0.19, TIME);
        float lighting = 0.84 + 0.86 * water.shafts + 1.36 * water.caustics;
        if (visualBiome == ICE_SHELF) {
            IceLight ice = sampleIceLight(waterPosition, 15.0, vec2(0.0), 0.0, 1.0, TIME * layerAnimateSpeed);
            lighting += 0.33 + 0.42 * ice.beam + 0.87 * ice.focus;
        }

        // A trace of scattered light preserves dark mineral colours in deep water.
        float edge = threads * detail * (0.18 + gel * 0.28);
        vec3 scatter = mix(tint, vec3(0.54), min(0.74, 0.066 + edge + grains * 0.38));
        scatter += 0.24 * tint * (1.0 - max(tint.r, max(tint.g, tint.b)));
        scatter += grains * (0.42 + tint * 0.52);
        ALBEDO = scatter * water.transmission * lighting * brightness;
        // Keep the original warning contrast for sulfide and sticky trails.
        float warning = gel;
        if (sulfideChannel >= 0) {
            warning += weights[sulfideChannel] / sum;
        }
        ALPHA = min(0.60, mix(0.135, 0.255, warning) * opacity * brightness);
    }
}
