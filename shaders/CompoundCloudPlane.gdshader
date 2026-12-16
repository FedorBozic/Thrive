shader_type spatial;
render_mode blend_mix;
render_mode unshaded;

// B-Spline uses linear filtering and UVOffset wraps around the plane
uniform sampler2D densities : filter_linear, repeat_enable;
uniform sampler2D noise : repeat_enable;

uniform vec4 colour1 : source_color = vec4(0, 0, 0, 0);
uniform vec4 colour2 : source_color = vec4(0, 0, 0, 0);
uniform vec4 colour3 : source_color = vec4(0, 0, 0, 0);
uniform vec4 colour4 : source_color = vec4(0, 0, 0, 0);

uniform vec2 UVOffset = vec2(0, 0);

// This must evenly divide into 1 or tiling will break
uniform float NoiseScale = 14;

uniform float BrightnessMultiplier = 1.0;
uniform float CLOUD_SPEED = 0.013;
uniform float turbulence : hint_range(0.0, 1.0) = 0.65f;

// Setting this too low makes the clouds invisible
const float CLOUD_DISSIPATION = 0.7;
const float DENSITY_MULTIPLIER = 0.95;

// Should be the same as its counterpart in CompoundCloudPlane.cs
const float CLOUD_MAX_INTENSITY_SHOWN = 1000.f;

float getIntensity(float value)
{
    return min(DENSITY_MULTIPLIER * atan(0.006f * CLOUD_MAX_INTENSITY_SHOWN * value), 1.0f) * BrightnessMultiplier;
}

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

// Cloud channel is not sampled if below cutoff
// Visually tuned to 0.0035 is slightly too high, 0.002 is close to threshold, 0.001 gives extra headroom
const float EMPTY_CUTOFF = 0.001;

// Warp only the visible strands, keeping the simulation's density peaks and empty water in place.
// Integer frequencies keep the flow continuous when the cloud plane wraps.
vec2 cloudFlow(vec2 noiseUV, float time) {
    vec2 flow = vec2(textureLod(noise, noiseUV + vec2(time, 0.0), 0.0).r,
        textureLod(noise, noiseUV + vec2(0.5, time), 0.0).r);
    return (flow - 0.79f) * 2.0f;
}

float cloudIntensity(float concentration, vec2 noiseUV, float detailStrength, float offset) {
    float time = TIME * CLOUD_SPEED;
    float broad = textureLod(noise, noiseUV + vec2(time, 0.0) + offset, 0.0).r;
    float fine = textureLod(noise, noiseUV + vec2(0.5, time) + offset, 0.0).r;
    float strands = 1.0f - smoothstep(0.0f, 0.18f, abs(broad + fine - 1.57f));
    float fringe = 1.0f - smoothstep(0.015f, 0.20f, concentration);
    float detail = (strands - 0.42f) * (0.28f + 1.08f * fringe);
    float intensity = getIntensity(concentration) * broad * fine * CLOUD_DISSIPATION;
    return intensity * (1.0f + detailStrength * detail);
}

void fragment() {
    vec2 scaledUV = UV + UVOffset;
    vec2 noiseUV = scaledUV * NoiseScale;
    // Estimate the noise footprint before branching on the density channels.
    float detailStrength = turbulence * (1.0f - smoothstep(0.006f, 0.025f, length(fwidth(noiseUV))));

    // Old, Cheap Sampling
    //vec4 concentrations = texture(densities, scaledUV);

    // New Cubic B-Spline Sampling
    vec4 concentrations = sampleDensitiesBSpline(scaledUV);
    if (all(lessThanEqual(concentrations, vec4(EMPTY_CUTOFF)))) {
        discard;
    }

    vec2 flow = cloudFlow(noiseUV, TIME * CLOUD_SPEED);
    noiseUV += flow * (0.23f * detailStrength);

    // Calculates the intensities for each color channel containing the concentrations,
    // skipping channels with no compounds at a pixel.
    float cloud1 = 0.0;
    float cloud2 = 0.0;
    float cloud3 = 0.0;
    float cloud4 = 0.0;

    if (concentrations.r > EMPTY_CUTOFF) {
        cloud1 = cloudIntensity(concentrations.r, noiseUV, detailStrength, 0.0);
    }

    if (concentrations.g > EMPTY_CUTOFF) {
        cloud2 = cloudIntensity(concentrations.g, noiseUV, detailStrength, 0.2);
    }

    if (concentrations.b > EMPTY_CUTOFF) {
        cloud3 = cloudIntensity(concentrations.b, noiseUV, detailStrength, 0.4);
    }

    if (concentrations.a > EMPTY_CUTOFF) {
        cloud4 = cloudIntensity(concentrations.a, noiseUV, detailStrength, 0.6);
    }

    // Sum everything and we also ensure that even the clouds with the lowest amount of compounds get some colour too
    vec4 colour = colour1 * cloud1 +
                  colour2 * cloud2 +
                  colour3 * cloud3 +
                  colour4 * cloud4;

    // Ease the double falloff from modulating both colour and opacity in dilute water.
    float total = min(cloud1 + cloud2 + cloud3 + cloud4, 1.0);
    ALPHA = 0.5f * mix(total, sqrt(total), 0.55f * turbulence);
    ALBEDO = colour.rgb;
}
