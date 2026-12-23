// Positions on the bed are in the same world units as the suspended particles.
// Each field has one dominant chimney and smaller outlets along the same fracture.
global uniform float ventChimneySpacing;
const float PLUME_BASE = 5.0f;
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
    vec2 grid = rotation * (position - vec2(17.0f, -10.0f)) / ventChimneySpacing - 0.19f;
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
                site.offset = transpose(rotation) * delta * ventChimneySpacing;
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

// Match the precipitates on the bed. Fade to a common weathered rind well
// before the boundary between sites, including on the large foreground rocks.
vec4 ventCrust(vec2 position) {
    VentSite site = nearestVent(position);
    float radius = length(site.offset);
    float reach = 1.0 - smoothstep(3.0, 29.0, radius);
    float strength = reach * (1.0 - smoothstep(4.0, 35.0, radius / site.scale));
    vec3 salt = vec3(0.88, 0.34, 0.047);
    if (site.type == WHITE_SMOKER)
        salt = vec3(0.67, 0.78, 0.81);
    else if (site.type == ALKALINE_VENT)
        salt = vec3(0.16, 0.66, 0.52);

    return vec4(mix(vec3(0.24, 0.18, 0.096), salt, reach), strength);
}

// The mineral cloud and the clear mixing water follow the same jet.
// XY is the cross-current and Z is the phase of the rising eddies.
vec3 ventCurrent(float seed, float drift) {
    vec2 flow = vec2(0.53f, -0.37f) + vec2(0.12f, 0.15f) * sin(seed * 61.0f);
    return vec3(flow, drift * 4.4f + 93.0f * seed);
}

float ventWidth(float h, bool diffuse) {
    return (diffuse ? 6.4f : 1.55f) + 9.3f * h;
}

vec2 ventCentre(vec3 current, float h) {
    vec2 eddy = vec2(sin(current.z - 4.0f * h), cos(current.z * 0.68f - 3.0f * h));
    return 12.0f * h * (current.xy + 0.17f * eddy);
}

// A given phase of the plume travels up through the successive slices.
float ventElevation(float phase, float h) {
    return h * 1.4f - phase * 0.23f;
}

// XY is the warped position in units of plume width. ZW carries the two
// eddies so each material can respond differently to the same turbulence.
vec4 ventSection(vec2 q, float phase, float h, float lodBias) {
    float elevation = ventElevation(phase, h);
    float roll = textureLod(detailNoise, (q + elevation * vec2(0.77f, 0.53f)) * 0.036f, 1.0f + h + lodBias).r;
    float fold = textureLod(detailNoise, (q.yx - vec2(elevation, roll)) * 0.072f, 1.0f + 2.5f * h + lodBias).r;
    q += (vec2(roll, fold) - 0.5f) * 1.26f;
    return vec4(q, roll, fold);
}

// Approximate a slice of the temperature anomaly along a ray. Clear mixing
// water extends further than the mineral cloud. Turbulence carries narrow
// sheets of warm water into the cooler surroundings.
float ventHeat(vec2 q, float phase, float h) {
    vec4 layer = ventSection(q, phase, h, 1.35);
    float envelope = 1.0 - smoothstep(0.12, 2.65, dot(layer.xy, layer.xy));
    float sheet = smoothstep(0.37, 0.63, dot(layer.zw, vec2(0.59, 0.41)));
    return envelope * (0.24 + 0.76 * sheet);
}
