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
    vec2 p = position + vec2(26.0f, 5.0f);
    // Large sheets cast a soft, offset shadow into the water below. Only the
    // transmitted light moves. Perspective comes from the nearer debris.
    float depth = texture(detailNoise, p * 0.00042f).r;
    float shadow = texture(detailNoise, (p - vec2(4.0f, 9.0f)) * 0.00042f).r;
    float cleft = texture(detailNoise, p.yx * 0.00122f + depth * 0.014f).r;
    float grit = texture(detailNoise, p * 0.0092f).r;
    float field = depth * 0.72f + cleft * 0.28f;
    float cover = smoothstep(0.496f, 0.55f, field);
    float granules = texture(detailNoise, p * 0.028f).r;
    float diffuse = texture(noiseTex2, p * 0.006f + drift * vec2(0.009f, 0.017f)).r;
    vec3 sea = water * vec3(0.29f, 0.56f, 0.95f);
    sea += vec3(0.004f, 0.059f, 0.092f) * (0.25f * diffuse + light.shafts * 1.6f);
    sea *= 1.0f - 0.57f * smoothstep(0.39f, 0.63f, shadow);
    float pixel = max(fwidth(position.x), fwidth(position.y));
    if (field < 0.415f)
        return sea;

    p += (vec2(grit, cleft) - 0.5f) * 0.48f;
    // Smaller overlapping fans fill the gaps between the larger plates.
    // The second component carries coverage and the first carries brightness.
    vec2 plates = frostLayer(p * 0.034f, pixel * 0.034f);
    vec2 needles = frostLayer(p.yx * 0.068f + 0.37f, pixel * 0.068f);
    float density = field + 0.026f * plates.y + 0.019f * needles.y + 0.038f * (grit - 0.5f);
    float surface = smoothstep(0.522f, 0.552f, density);
    float lip = 1.0f - smoothstep(0.0f, 0.012f, abs(density - 0.539f));
    float ridges = 0.51f * plates.x + 0.38f * needles.x + 0.24f * grit;
    ridges += 0.36f * (granules - 0.5f) + 0.13f * cover;
    float transmission = 0.38f + 0.51f * diffuse + 0.63f * light.shafts;
    vec3 ice = mix(vec3(0.018f, 0.081f, 0.123f), vec3(0.33f, 0.52f, 0.66f), ridges * ridges);
    ice += vec3(0.025f, 0.11f, 0.15f) * (1.0f - cover);
    float glints = smoothstep(0.61f, 0.83f, granules) * smoothstep(0.57f, 0.86f, ridges);
    ice += vec3(0.54f, 0.73f, 0.86f) * glints * (0.32f + light.shafts);
    sea += vec3(0.008f, 0.067f, 0.081f) * smoothstep(0.49f, 0.54f, density);
    return mix(sea, ice * transmission, surface * 0.87f) + vec3(0.11f, 0.20f, 0.24f) * lip * grit;
}
