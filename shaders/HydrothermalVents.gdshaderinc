// Positions on the bed are in the same world units as the suspended particles.
// Each field has one dominant chimney and smaller outlets along the same fracture.
const int BLACK_SMOKER = 0;
const int WHITE_SMOKER = 1;
const int DIFFUSE_VENT = 2;
const int ALKALINE_VENT = 3;

struct VentSite {
    vec2 offset;
    float seed;
    int type;
    float scale;
};

VentSite nearestVent(vec2 position) {
    // Stagger adjacent rows, then jitter each site. The jitter is small enough
    // that only the two sites bracketing the point in each row can contribute.
    mat2 rotation = mat2(vec2(0.8f, -0.6f), vec2(0.6f, 0.8f));
    vec2 grid = rotation * (position - vec2(17.0f, -10.0f)) / 95.0f - 0.19f;
    float best = 4.0f;
    VentSite site;
    for (int row = 0; row < 2; ++row) {
        float y = floor(grid.y) + float(row);
        float shift = fract(y * 0.413f);
        for (int col = 0; col < 2; ++col) {
            float x = floor(grid.x - shift) + float(col);
            vec3 seed = fract(vec3(x, y, x + y) * vec3(0.1031f, 0.11369f, 0.13787f));
            seed += dot(seed, seed.yzx + 19.19f);
            vec3 random = fract((seed.xxy + seed.yzz) * seed.zyx);
            vec2 delta = grid - vec2(x + shift, y) - (random.xy - 0.5f) * 0.38f;
            float d = dot(delta, delta);
            if (d < best) {
                best = d;
                site.offset = transpose(rotation) * delta * 95.0f;
                site.seed = random.z;
                site.scale = 1.16f - 0.48f * random.y;
            }
        }
    }
    if (site.seed < 0.35f)
        site.type = BLACK_SMOKER;
    else if (site.seed < 0.58f)
        site.type = WHITE_SMOKER;
    else if (site.seed < 0.81f)
        site.type = DIFFUSE_VENT;
    else
        site.type = ALKALINE_VENT;
    return site;
}

// Composite successive cross sections from the mouth towards the camera.
// Turbulence is advected along the jet. It spreads out and loses fine detail
// as the effluent mixes with the surrounding water.
vec3 ventSmoke(vec3 bed, VentSite site, vec2 slope, float drift, float surfaceHeight) {
    vec2 offset = site.offset;
    if (dot(offset, offset) > 841.0f)
        return bed;

    bool black = site.type == BLACK_SMOKER;
    bool diffuse = site.type == DIFFUSE_VENT;
    float density = black ? 0.70f : 0.31f;
    if (diffuse || site.type == ALKALINE_VENT)
        density = 0.075f;

    vec3 minerals = black ? vec3(0.003f, 0.006f, 0.012f) : vec3(0.41f, 0.60f, 0.71f);
    vec2 flow = vec2(0.53f, -0.37f) + vec2(0.12f, 0.15f) * sin(site.seed * 61.0f);
    float phase = drift * 4.4f + 93.0f * site.seed;
    // Fade before halfway to the closest possible neighbouring field.
    float fade = 1.0f - smoothstep(21.0f, 29.0f, length(offset));
    for (int i = 0; i < 9; ++i) {
        float h = (float(i) + 0.5f) / 9.0f;
        float z = 12.0f * h;
        // A ridge in front of the plume blocks the lower slices.
        float exposed = smoothstep(surfaceHeight - 0.6, surfaceHeight + 0.6, z);
        float width = (diffuse ? 6.4f : 1.55f) + 9.3f * h;
        vec2 centre = z * (flow + 0.17f * vec2(sin(phase - 4.0f * h), cos(phase * 0.68f - 3.0f * h)));
        vec2 q = (offset + slope * z - centre) / width;
        float elevation = h * 1.4f - phase * 0.23f;
        float roll = textureLod(detailNoise, (q + elevation * vec2(0.77f, 0.53f)) * 0.036f, 1.0f + h).r;
        float fold = textureLod(detailNoise, (q.yx - vec2(elevation, roll)) * 0.072f, 1.0f + 2.5f * h).r;
        q += (vec2(roll, fold) - 0.5f) * 1.26f;
        float body = 1.0f - smoothstep(0.08f, 1.42f, dot(q, q));
        float billow = smoothstep(0.22f, 0.76f, 0.62f * roll + 0.38f * fold);
        float opacity = exposed * body * density * (0.29f + billow) * (1.0f - h * h) * fade;
        float edge = (1.0f - body) * billow * billow;
        if (black)
            edge += smoothstep(0.56f, 0.93f, roll) * 0.22f;
        vec3 light = minerals * (0.23f + billow * billow) + vec3(0.18f, 0.28f, 0.39f) * edge;
        bed = mix(bed, light, opacity);
    }
    return bed;
}

vec3 ventField(vec3 water, vec2 position, vec2 slope, WaterLight optics, float drift) {
    VentSite site = nearestVent(position);
    vec2 local = site.offset;

    // Refract only the nearby bed through the hottest mixing zone.
    vec2 shimmer = vec2(texture(detailNoise, position * 0.008f + drift * 0.029f).r,
        texture(detailNoise, position.yx * 0.011f - drift * 0.037f).r) - 0.5f;
    vec2 ripple = shimmer * distortionFactor * (1.0f - smoothstep(1.0f, 12.0f, length(local))) * 1.7f;
    vec2 p = position + ripple;
    float ridge = texture(detailNoise, p * 0.00073f).r;
    float mass = texture(detailNoise, p.yx * 0.0022f + ridge * 0.032f).r;
    float crack = texture(detailNoise, p * 0.0061f + mass * 0.016f).r;
    float rock = 1.0f - abs(2.0f * crack - 1.0f);
    float grit = texture(detailNoise, p.yx * 0.018f + rock * 0.008f).r;
    float coarse = 0.55f * ridge + 0.45f * mass;
    float grain = 0.56f * rock + 0.44f * grit;

    // Deposits extend along fractures, with occasional secondary chimneys.
    float angle = site.seed * 35.0f + 0.34f;
    vec2 axis = vec2(cos(angle), sin(angle));
    vec2 uv = mat2(axis, vec2(-axis.y, axis.x)) * (local + ripple) / site.scale;
    vec2 warped = uv + (vec2(crack, grit) - 0.5f) * 1.55f;
    float throat = length(warped * vec2(0.67f, 0.84f));
    float branch = fract(site.seed * 17.17f + 0.36f);
    vec2 side = warped + vec2(9.4f, 7.3f - 14.0f * branch);
    float mouth = throat;
    if (branch < 0.73f)
        mouth = min(mouth, length(side * vec2(1.33f, 1.66f)) + 0.46f * branch);
    if (branch > 0.51f)
        mouth = min(mouth, length(warped - vec2(4.7f + 3.0f * site.seed, 7.3f)) * 1.76f);
    float fieldMask = 1.0f - smoothstep(12.0f, 29.0f, length(local));
    float mound = 1.0f - smoothstep(1.0f, 29.0f, length(uv * vec2(0.69f, 1.09f)));
    mound *= fieldMask;
    float spire = 1.0f - smoothstep(1.7f, 7.5f, mouth);
    float opening = 1.0f - smoothstep(1.3f, 2.1f, mouth);
    float rim = (1.0f - smoothstep(2.2f, 3.9f, mouth)) * (1.0f - opening);
    if (site.type == DIFFUSE_VENT) {
        spire *= 0.18f;
        opening *= 0.3f;
        rim *= 0.24f;
    }

    float crust = coarse * 0.82f + 0.18f * grain;
    float bank = smoothstep(0.51f, 0.76f, crust + 0.34f * mound + 0.39f * spire);
    float channel = texture(detailNoise, p * 0.00044f + 0.23f).r;
    float height = 7.0f * crust + 4.1f * mound + 6.0f * spire + rim - 4.4f * opening;
    vec2 gradient = vec2(dFdx(height), dFdy(height)) / max(fwidth(position), vec2(0.001f));
    vec3 normal = normalize(vec3(-gradient, 1.0f));
    float face = max(0.0f, dot(normal, vec3(-0.51f, -0.67f, 0.54f)));
    float light = (0.083f + face * face * 1.14f) * (0.37f + 0.94f * grit);
    vec3 basalt = mix(vec3(0.005f, 0.013f, 0.025f), vec3(0.076f, 0.168f, 0.23f), grain * grain);
    float deposit = smoothstep(0.54f, 0.80f, 0.44f * mass + 0.56f * grit + 0.17f * mound);
    vec3 mineral = mix(vec3(0.29f, 0.041f, 0.006f), vec3(0.94f, 0.42f, 0.029f),
        smoothstep(0.35f, 0.81f, grain));
    if (site.type == WHITE_SMOKER)
        mineral = mix(vec3(0.39f, 0.31f, 0.21f), vec3(0.62f, 0.68f, 0.73f), grain);
    if (site.type == ALKALINE_VENT)
        mineral = mix(vec3(0.036f, 0.36f, 0.35f), vec3(0.51f, 0.85f, 0.72f), grain * grain);
    float encrusted = smoothstep(0.22f, 0.73f, 0.71f * grit + 0.29f * rock);
    float colour = max(deposit * mound * (1.0f - 0.85f * spire), rim * encrusted);
    vec3 stone = mix(basalt * (0.52f + bank * 0.42f + spire * 1.6f), mineral, colour) * light;
    stone *= 1.0f - opening * 0.98f;
    if (site.type == BLACK_SMOKER || site.type == DIFFUSE_VENT)
        stone += vec3(0.72f, 0.11f, 0.006f) * (rim * encrusted * grit + colour * colour * 0.17f);

    // Preserve the low-frequency variation in the old water layers, without
    // lighting the whole basin with the warm colour of the active sites.
    float haze = dot(water, vec3(0.24f, 0.66f, 0.1f));
    vec3 sea = vec3(0.0008f, 0.003f, 0.014f) + waterColour * (haze + 0.22f * channel * channel * optics.transmission.b);
    sea *= 0.40f + 0.77f * smoothstep(0.27f, 0.61f, channel);
    vec3 bed = mix(sea, stone + sea * 0.13f, bank * (0.42f + 0.58f * max(spire, mound)));
    return ventSmoke(bed, site, slope, drift, 0.0);
}
