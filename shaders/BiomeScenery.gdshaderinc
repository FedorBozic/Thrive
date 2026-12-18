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
    if (visualBiome == VENTS)
        bed = position * vec2(0.62f, 0.33f) + vec2(17.0f, 29.0f);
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

    if (visualBiome == CAVE) {
        // Broken mineral veins trace the walls. Leave the deeper clefts dark.
        float fracture = texture(detailNoise, bed * 0.0017f + vec2(0.29f, 0.83f)).r;
        float fault = texture(noiseTex2, bed * 0.015f + vec2(fracture, stone) * 0.27f).r;
        float seam = 1.0f - smoothstep(0.0f, 0.025f, abs(fault + 0.18f * stone - 0.61f));
        edge = smoothstep(0.42f, 0.58f, stone * 0.6f + fault * 0.4f);
        vec3 wall = vec3(0.023f, 0.019f, 0.052f) * (0.12f + face * grain);
        wall += vec3(0.049f, 0.104f, 0.129f) * (1.4f * seam + glints) * face;
        return mix(water * 0.42f, wall, edge);
    }

    vec3 sulphides = vec3(0.064f, 0.046f, 0.029f) * (0.1f + grain * face);
    sulphides += vec3(0.25f, 0.16f, 0.05f) * glints;
    return mix(water * vec3(0.58f, 0.85f, 1.1f), sulphides, edge * 0.83f);
}

vec3 ventPlume(vec3 water, vec2 position, float drift) {
    // Narrow columns entrain the surrounding water and break up into wisps.
    vec2 rise = position + vec2(0.0f, drift * 4.2f);
    float curl = texture(noiseTex1, rise * 0.018f).r;
    float column = texture(noiseTex2, position * vec2(0.012f, 0.002f) + curl * 0.17f).r;
    float eddy = texture(detailNoise, rise * vec2(0.0035f, 0.0019f) + column * 0.063f).r;
    float smoke = smoothstep(0.37f, 0.69f, 0.58f * column + 0.42f * eddy);
    vec3 plume = mix(vec3(0.113f, 0.064f, 0.034f), vec3(0.001f, 0.0016f, 0.002f), smoke);
    float wisps = texture(detailNoise, rise * 0.006f + vec2(curl, eddy) * 0.03f).r;
    float fringe = smoke * (1.0f - smoke);
    return mix(water, plume, smoke * (0.53f + 0.44f * curl)) + vec3(0.11f, 0.092f, 0.07f) * fringe * wisps;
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

// The gap between the two nearest crystal centres gives a network of fine
// boundaries through the ice. Keep the crystal geometry static as light shifts.
vec3 iceShelf(vec3 water, vec2 position, float drift) {
    vec2 ice = position * vec2(0.019f, 0.039f);
    float frost = texture(noiseTex1, ice * 0.8f).r;
    ice.x += 0.32f * ice.y;
    ice += 0.09f * frost + texture(detailNoise, position * 0.002f).r * 0.045f;
    vec2 cell = floor(ice);
    vec2 local = fract(ice);
    vec2 nearest = vec2(8.0f);
    for (int y = -1; y <= 1; ++y) {
        for (int x = -1; x <= 1; ++x) {
            vec2 neighbour = vec2(float(x), float(y));
            vec2 point = cell + neighbour;
            vec2 random = fract(sin(vec2(dot(point, vec2(127.1f, 311.7f)),
                dot(point, vec2(269.5f, 183.3f)))) * 43758.5453f);
            vec2 delta = neighbour + 0.16f + 0.68f * random - local;
            float d = dot(delta, delta);
            nearest = vec2(min(nearest.x, d), min(nearest.y, max(nearest.x, d)));
        }
    }
    float crack = 1.0f - smoothstep(0.0f, 0.047f, nearest.y - nearest.x);
    float light = texture(noiseTex2, ice * 0.24f + drift * 0.013f).r;
    vec3 diffuse = vec3(0.21f, 0.54f, 0.66f) * light * (0.12f + frost * frost);
    return water * vec3(0.62f, 0.92f, 1.18f) + diffuse * (0.71f + crack * smoothstep(0.25f, 0.72f, frost));
}

vec3 biomeScenery(vec3 water, vec2 position, float depth, WaterLight light, float time) {
    float drift = time * layerAnimateSpeed;
    if (visualBiome == TIDEPOOL || visualBiome == CAVE || visualBiome == VENTS) {
        vec3 shelf = rockShelf(water, position, light.caustics);
        if (visualBiome == VENTS)
            return ventPlume(shelf, position, drift);
        return shelf;
    }

    if (visualBiome == SEAFLOOR)
        return sedimentBed(water, position, drift);
    if (visualBiome == ICE_SHELF)
        return iceShelf(water, position, drift);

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
