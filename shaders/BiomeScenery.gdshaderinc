// Distant structures are fixed in world space. Only suspended sediment, light
// and plumes drift. Apply the patch's chemistry and day/night cycle afterwards.
uniform sampler2D detailNoise : filter_linear_mipmap, repeat_enable;

float mineralNoise(vec2 position) {
    float coarse = texture(noiseTex1, position * 0.013f).r;
    float detail = texture(detailNoise, position * 0.0029f + coarse * 0.018f).r;
    float grains = texture(detailNoise, position.yx * 0.0107f + detail * 0.011f).r;
    return dot(vec3(coarse, detail, grains), vec3(0.55f, 0.29f, 0.16f));
}

// Use the local slope to give broken rock a lit face and a sheltered face.
// Divide by the screen footprint so zooming does not change the relief.
float relief(float height, vec2 position) {
    vec2 slope = vec2(dFdx(height), dFdy(height)) / max(fwidth(position), vec2(0.001f));
    return clamp(0.5f - dot(slope, vec2(1.7f, 2.3f)), 0.0f, 1.0f);
}

vec3 rockShelf(vec3 water, vec2 position, float caustics) {
    vec2 bed = position;
    if (visualBiome == CAVE)
        bed = vec2(position.x * 0.57f + position.y * 0.24f, position.y * 0.29f);
    float stone = mineralNoise(bed);
    float face = relief(stone, position);
    float edge = smoothstep(0.45f, 0.63f, stone);
    float grain = texture(detailNoise, position * 0.026f).r;
    float glints = smoothstep(0.61f, 0.84f, grain) * face;

    if (visualBiome == TIDEPOOL) {
        // Pale mineral grains collect in the shallow hollows between ledges.
        vec3 ochre = mix(vec3(0.064f, 0.067f, 0.025f), vec3(0.32f, 0.24f, 0.085f), grain);
        vec3 rock = ochre * (0.23f + 1.15f * face + caustics) + 0.22f * glints;
        return mix(water * vec3(0.96f, 1.08f, 0.89f), rock, 0.45f * edge);
    }

    // Broken mineral veins trace the walls. Leave the deeper clefts dark.
    float fracture = texture(detailNoise, bed * 0.0017f + vec2(0.29f, 0.83f)).r;
    float fault = texture(noiseTex2, bed * 0.015f + vec2(fracture, stone) * 0.27f).r;
    float seam = 1.0f - smoothstep(0.0f, 0.025f, abs(fault + 0.18f * stone - 0.61f));
    edge = smoothstep(0.42f, 0.58f, stone * 0.6f + fault * 0.4f);
    vec3 wall = vec3(0.023f, 0.019f, 0.052f) * (0.12f + face * grain);
    wall += vec3(0.049f, 0.104f, 0.129f) * (1.4f * seam + glints) * face;
    return mix(water * 0.42f, wall, edge);
}

vec3 sedimentBed(vec3 water, vec2 position, float drift) {
    float silt = mineralNoise(position);
    float grain = texture(detailNoise, position * 0.027f).r;
    float bank = texture(noiseTex2, position * 0.009f).r;
    float ripples = sin(position.y * 0.58f + position.x * 0.15f + 13.0f * bank + 3.5f * silt);
    float sand = silt + 0.11f * ripples + 0.09f * grain;
    float face = relief(sand, position);
    vec3 bed = mix(vec3(0.006f, 0.012f, 0.012f), vec3(0.11f, 0.096f, 0.069f), sand);
    float veil = texture(noiseTex2, position * vec2(0.007f, 0.035f) - vec2(drift * 0.03f, bank)).r;
    return mix(water, bed * (0.12f + face) * grain, 0.93f - 0.65f * veil);
}

#include "res://shaders/IceShelf.gdshaderinc"

vec3 biomeScenery(vec3 water, vec2 position, vec2 viewSlope, float depth, WaterLight light, float time) {
    float drift = time * layerAnimateSpeed;
    if (visualBiome == TIDEPOOL || visualBiome == CAVE)
        return rockShelf(water, position, light.caustics);

    if (visualBiome == SEAFLOOR)
        return sedimentBed(water, position, drift);
    if (visualBiome == ICE_SHELF)
        return iceShelf(water, position, viewSlope, light, drift);

    // Wind and tide pull shallow suspended material into streaks along the coast.
    if (visualBiome == COASTAL || visualBiome == ESTUARY) {
        vec2 flow = vec2(position.x, position.y + position.x * 0.23f) * vec2(0.006f, 0.014f) - vec2(0.034f, 0.013f) * drift;
        if (visualBiome == COASTAL)
            flow = vec2(position.x - position.y * 0.42f, position.y) * 0.009f + drift * vec2(0.017f, -0.021f);
        float current = texture(noiseTex1, flow).r;
        float wisps = texture(detailNoise, flow * vec2(0.15f, 0.27f) + current * 0.082f + drift * 0.003f).r;
        float bank = smoothstep(0.2f, 0.83f, current * 0.64f + wisps * 0.36f);
        if (visualBiome == ESTUARY) {
            vec3 sediment = vec3(0.235f, 0.139f, 0.052f) * (0.44f + wisps);
            return mix(water * vec3(0.65f, 0.87f, 0.61f), sediment, 0.46f * bank);
        }
        return water * mix(vec3(0.38f, 0.85f, 0.94f), vec3(0.75f, 1.08f, 0.66f), bank)
            + vec3(0.054f, 0.09f, 0.086f) * wisps * bank;
    }

    // Successive open-water zones lose direct light, then diffuse skylight.
    float overhead = (1.0f - depth) * (1.0f - depth);
    if (visualBiome == EPIPELAGIC)
        return water * vec3(0.61f, 0.98f, 1.26f) + vec3(0.016f, 0.105f, 0.16f) * overhead * (0.26f + light.shafts);
    if (visualBiome == MESOPELAGIC)
        return water * vec3(0.67f, 0.78f, 1.15f) + vec3(0.001f, 0.027f, 0.071f) * overhead;
    if (visualBiome == BATHYPELAGIC)
        return water * vec3(0.62f, 0.55f, 1.36f) * (0.59f + 0.74f * overhead);
    if (visualBiome == ABYSSOPELAGIC)
        return water * vec3(0.32f, 0.51f, 0.64f);
    return water;
}
