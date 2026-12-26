// Shared by the backdrop and both debris layers. Distances and extinction are in
// scene units. Water colour describes the bands that travel furthest in this biome.
uniform sampler2D noiseTex1;
uniform sampler2D noiseTex2;
uniform vec3 waterColour : source_color = vec3(1.0f);
uniform float waterLightStrength : hint_range(0.0, 1.0) = 0.55f;
uniform float turbidity : hint_range(0.0, 1.0) = 0.12f;
uniform float causticStrength : hint_range(0.0, 1.0) = 0.0f;
uniform float lightLevel = 1.0f;
uniform float layerAnimateSpeed : hint_range(0.0, 2.0, 0.1) = 1.0f;
uniform vec4 plankton = vec4(0.0);
uniform float ironPrecipitate : hint_range(0.0, 1.0) = 0.0f;
uniform float mineralHaze : hint_range(0.0, 1.0) = 0.0f;

// Matches the stable values in BiomeType.cs. Unspecified backgrounds use -1.
uniform int visualBiome = -1;
uniform bool wireframeModeLocked = false;
const int COASTAL = 0;
const int ESTUARY = 1;
const int TIDEPOOL = 2;
const int EPIPELAGIC = 3;
const int MESOPELAGIC = 4;
const int BATHYPELAGIC = 5;
const int ABYSSOPELAGIC = 6;
const int SEAFLOOR = 7;
const int CAVE = 8;
const int ICE_SHELF = 9;
const int VENTS = 10;

struct WaterLight {
    vec3 transmission;
    float shafts;
    float caustics;
};

// Follow a ray back through three crossing ripples to estimate its origin at the surface.
// Their directions are 60 degrees apart, so each pair contributes 0.75 to the
// projected area. Narrow beams leave bright folds where the ripples converge.
float poolCaustics(vec2 position, vec2 swell, float drift) {
    vec2 p = position * vec2(0.32f, 0.46f) + swell * vec2(3.7f, 1.6f);
    p += 0.64f * sin(p.yx * 0.85f + drift * vec2(0.67f, -0.93f));
    vec3 phase = vec3(p.x, dot(p, vec2(0.5f, 0.866f)), dot(p, vec2(-0.5f, 0.866f)));
    phase *= vec3(0.83f, 1.0f, 1.22f);
    phase += 1.17f * sin(phase.zxy * 0.7f + drift * vec3(1.23f, -0.54f, 0.86f));
    phase += drift * vec3(0.91f, -1.13f, 1.34f);
    vec3 ray = phase;
    for (int i = 0; i < 3; ++i) {
        vec3 slope = sin(ray);
        ray = phase + 0.82f * (slope + 0.5f * vec3(slope.y - slope.z, slope.x + slope.z, slope.y - slope.x));
    }
    vec3 wave = (0.73f + 0.45f * swell.x) * cos(ray);
    float area = 1.0f - dot(wave, vec3(1.0f)) + 0.75f * dot(wave, wave.yzx);
    return 1.0f / (1.0f + 19.0f * area * area);
}

WaterLight sampleWaterLight(vec2 position, float distanceThroughWater, float time) {
    float drift = time * layerAnimateSpeed;
    // Successive bands of silt move past one another. Keep them anchored in the
    // water as the player moves, with the most contrast in sediment-rich patches.
    vec2 flow = position * vec2(0.008f, 0.014f);
    float broad = textureLod(noiseTex1, flow + drift * vec2(0.019f, -0.01f), 0.0f).r;
    float fine = textureLod(noiseTex2, flow * 2.8f + broad * 0.42f - drift * 0.021f, 0.0f).r;
    float density = smoothstep(0.22f, 0.78f, 0.63f * broad + 0.37f * fine);
    float suspension = clamp(turbidity + mineralHaze * 0.45f + ironPrecipitate + plankton.a, 0.0f, 1.0f);
    float path = distanceThroughWater * (0.33f + 1.34f * density);
    if (visualBiome == TIDEPOOL)
        path *= 0.28f;
    vec3 extinction = (1.0f - waterColour) * 0.86f + 0.14f + 0.96f * suspension;

    WaterLight result;
    result.transmission = exp(-path * extinction);
    result.shafts = 0.0f;
    result.caustics = 0.0f;

    // Deep patches can have a full day/night multiplier even without sunlight.
    float daylight = smoothstep(0.12f, 0.93f, lightLevel);
    // Ice uses its own projected light field on the shelf, in water and on debris.
    if (visualBiome != ICE_SHELF && waterLightStrength > 0.0f && daylight > 0.0f) {
        vec2 rays = vec2(position.x + 0.34f * position.y, position.y);
        float beam = textureLod(noiseTex1, rays * vec2(0.012f, 0.003f) + drift * 0.015f, 3.0f).r;
        float streak = textureLod(noiseTex2, rays * vec2(0.052f, 0.006f) + beam * 0.21f - drift * 0.024f, 2.0f).r;
        float shafts = smoothstep(0.29f, 0.75f, 0.63f * beam + 0.24f * streak + 0.13f * broad);
        result.shafts = waterLightStrength * daylight * shafts * exp(-path * suspension);

        // Scattering removes fine structure before the broad shafts fade. More of the
        // direct light reaches the bottom of a pool, even during a bloom.
        if (causticStrength > 0.0f && visualBiome == TIDEPOOL) {
            float focus = poolCaustics(position, vec2(broad, fine), drift);
            result.caustics = causticStrength * daylight * focus * (0.42f + shafts) * exp(-1.8f * suspension);
        } else if (causticStrength > 0.0f) {
            vec2 wave = position * 0.255f + vec2(broad, fine) * 1.4f;
            wave += 0.76f * sin(wave.yx * 0.82f + drift * vec2(0.52f, -0.7f));
            vec2 crest = sin(wave + drift * vec2(0.43f, -0.32f));
            float crossing = sin(dot(wave, vec2(0.71f, 1.13f)) - drift * 0.63f);
            float fold = abs(crest.x * crest.y - 0.45f * crossing);
            float focus = 1.0f - smoothstep(0.0f, 0.17f, fold);
            result.caustics = causticStrength * daylight * focus * (0.32f + shafts) * exp(-3.0f * suspension);
        }
    }

    return result;
}
