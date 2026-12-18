// Baked from IceShelf.res in the same 512-unit XZ tile. RGB encode the top of
// the slab, top including crystals, and upper limit of the cast shadow, all in
// [-28, 12]. Alpha is slab coverage. Coarse mips measure nearby shelter.
uniform sampler2D iceMap : filter_linear_mipmap, repeat_enable;

vec4 sampleIce(vec2 p, float lod) {
    vec4 ice = textureLod(iceMap, p / 512.0, lod);
    return vec4(ice.rgb * 40.0 - 28.0, ice.a);
}

// Shafts broaden and lose contrast under thick cover. Offset the footprint
// towards the light source so the transmitted bands cross the cut walls.
float shelfLight(vec2 p, float drift) {
    vec2 q = vec2(p.x + 0.34 * p.y, p.y);
    float cloud = textureLod(detailNoise, p * 0.00058 + drift * vec2(0.0007, -0.0005), 1.0).r;
    q.x += (cloud - 0.5) * 6.0;
    float sweep = textureLod(noiseTex1, q * vec2(0.010, 0.002) + drift * 0.010, 2.0).r;
    float ray = textureLod(noiseTex2, q * vec2(0.036, 0.003) + sweep * 0.31 - drift * 0.018, 1.0).r;
    float light = smoothstep(0.28, 0.73, sweep * 0.39 + ray * 0.24 + cloud * 0.37);
    return light * smoothstep(0.14, 0.90, lightLevel) * waterLightStrength;
}

// Interlocking crystals, with side growth at sixty degrees from each spine.
// All geometry stays anchored to the shelf as the light moves through it.
vec2 frostPlate(vec2 point, float seed, float footprint) {
    float angle = TAU * seed;
    vec2 axis = vec2(cos(angle), sin(angle));
    vec2 local = mat2(axis, vec2(-axis.y, axis.x)) * point;

    // Competing plates truncate each other. Fan out along a preferred
    // direction, leaving one short, shaded side against the older ice.
    local.y *= 0.96f + 0.72f * seed;
    float side = abs(local.y);
    float base = local.x - 0.57735f * side;
    float period = 12.0f + 9.0f * seed;
    float rib = base * period;
    float lengthVariation = fract(floor(rib) * (0.618f + seed * 0.12f));
    float tooth = 1.0f - abs(2.0f * fract(rib) - 1.0f);
    float tip = local.x + side * (0.71f + 0.25f * lengthVariation - 0.13f * tooth);
    float edge = min(base + 0.59f, 0.87f - tip);
    edge = min(edge, 0.51f + 0.21f * local.y - side + 0.045f * tooth);
    edge = min(edge, 0.52f + local.x * (0.12f + 0.29f * seed) - side);
    float plate = smoothstep(-footprint, footprint, edge);

    // Thin bright facets separate successive growth bands. Average away
    // narrow ribs when the camera is too far out to resolve them.
    float band = fract(rib);
    float contrast = 1.0f - smoothstep(0.23f, 0.61f, period * footprint);
    float bevel = 1.0f - smoothstep(0.0f, 0.21f, abs(band - 0.54f));
    float spine = 1.0f - smoothstep(0.0f, 0.014f + footprint, side);
    float rim = 1.0f - smoothstep(0.0f, 0.017f + footprint, abs(edge));
    float face = 0.37f + 0.24f * seed + 0.31f * local.y + 0.15f * local.x;
    float stripe = fract(side * 39.0f + 1.2f * base);
    face += (stripe - 0.5f) * 0.25f * (1.0f - smoothstep(0.004f, 0.013f, footprint));
    face += contrast * (0.41f * bevel - 0.33f * band + 0.28f * lengthVariation);
    face += 0.35f * spine + 0.70f * rim;
    return vec2(face * plate, plate);
}

// Every point can be reached by a crystal growing from one of four nearby
// nuclei. Jitter and vary their proportions to break up regular rows.
vec2 frostLayer(vec2 p, float pixel) {
    vec2 result = vec2(0.0f);
    vec2 cell = floor(p);
    for (int y = 0; y < 2; ++y) {
        for (int x = 0; x < 2; ++x) {
            vec2 centre = cell + vec2(float(x), float(y));
            vec3 s = fract(centre.xyx * vec3(0.1031f, 0.11369f, 0.13787f));
            s += dot(s, s.yzx + 19.19f);
            vec3 seed = fract((s.xxy + s.yzz) * s.zyx);
            vec2 delta = p - centre - 0.44f * (seed.xy - 0.5f);
            float scale = 1.20f + 0.37f * seed.x;
            vec2 crystal = frostPlate(delta * scale, seed.z, pixel * scale);
            result = max(result, crystal);
        }
    }
    return result;
}

vec3 iceShelf(vec3 water, vec2 position, WaterLight light, float drift) {
    float cover = sampleIce(position - vec2(6.0, 7.0), 4.6).a;
    float shelter = sampleIce(position, 5.8).a;
    float beam = shelfLight(position, drift);
    float diffuse = texture(noiseTex2, position * 0.006 + drift * vec2(0.009, 0.017)).r;
    vec3 sea = water * vec3(0.17, 0.43, 0.85) + vec3(0.001, 0.006, 0.021) * diffuse;
    sea += vec3(0.009, 0.086, 0.13) * (beam * 0.32 + light.shafts * 0.48);
    float veil = textureLod(detailNoise, position * 0.00064 + drift * 0.0005, 1.0).r;
    sea *= (0.57 + 0.79 * veil) * (1.0 - 0.68 * cover) * (1.0 - 0.55 * shelter);
    return sea;
}
