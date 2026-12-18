// Light projected onto the 512-unit XZ tile. IceRays stores concentrated
// flux from the refracting faces in R and transmission through openings in G.
// The bake projects IceShelf along the incident slope below onto height zero.
uniform sampler2D iceRays : filter_linear_mipmap, repeat_enable;
const vec2 ICE_SLOPE = vec2(0.50, 0.55);

struct IceLight {
    float beam;
    float focus;
    float scatter;
};

// All receivers use the same ray coordinates. Deform the incident light
// slowly in world space so a highlight stays attached to its parent ridge.
IceLight sampleIceLight(vec2 p, float height, vec2 viewSlope, float path, float lod, float drift) {
    IceLight result;
    result.beam = 0.0;
    result.focus = 0.0;
    result.scatter = 0.0;
    float daylight = smoothstep(0.14, 0.90, lightLevel) * waterLightStrength;
    if (daylight <= 0.0)
        return result;

    vec2 q = p + ICE_SLOPE * height;
    float broad = textureLod(noiseTex1, q * 0.008 + drift * vec2(0.021, -0.013), 2.0).r;
    float ripple = textureLod(noiseTex2, q * 0.032 + 0.26 * broad - drift * vec2(0.043, 0.065), 1.0).r;
    vec2 bend = (vec2(broad, ripple) - 0.5) * vec2(2.3, 1.7);
    vec2 uv = (q + bend) / 512.0;
    vec2 field = textureLod(iceRays, uv, lod).rg;
    float opening = textureLod(iceRays, uv, 4.3).g;

    // Split the light admitted by a gap into finer parallel rays.
    vec2 crossRay = vec2(ICE_SLOPE.y, -ICE_SLOPE.x);
    vec2 fan = vec2(dot(q, crossRay), dot(q, ICE_SLOPE));
    fan.x += 5.3 * (broad - 0.5) + 0.79 * (ripple - 0.5);
    float streak = textureLod(noiseTex2, fan * vec2(0.056, 0.0082) + drift * 0.026, 1.5).r;
    float fringe = textureLod(noiseTex1, fan * vec2(0.23, 0.015) - drift * 0.058, 2.1).r;
    float shaftMask = smoothstep(0.32, 0.87, 0.53 * streak + 0.19 * fringe + 0.28 * broad);
    float modulation = smoothstep(0.24, 0.78, broad * 0.61 + ripple * 0.39);
    float direct = daylight * (0.26 + 0.94 * modulation);
    float suspension = clamp(turbidity + mineralHaze * 0.45 + ironPrecipitate + plankton.a, 0.0, 1.0);
    result.beam = direct * (0.43 + (0.39 + 1.12 * shaftMask) * (0.74 * field.g + 0.58 * opening));

    // A moving fold of light sharpens the ridges of concentrated flux.
    // Fade the fine structure before it falls below the receiver footprint.
    float fold = textureLod(noiseTex1, (q + bend) * 0.13 + ripple * 0.44 + drift * 0.107, 1.0).r;
    float crest = 1.0 - smoothstep(0.0, 0.060, abs(fold - 0.51));
    float peak = field.r * (0.65 + field.r + 1.84 * crest * (1.0 - smoothstep(0.0, 1.0, lod)));
    result.focus = direct * peak * exp(-3.0 * suspension);

    // Sample the water between the receiver and the eye. Broaden the
    // footprint with sample spacing to merge rays without visible steps.
    // Particles sample their own position and need no integration.
    if (path > 0.0) {
        vec2 span = (viewSlope + ICE_SLOPE) * path;
        float blur = clamp(log2(max(1.0, length(span) * 0.79)), 1.9, 4.6);
        float column = 0.0;
        for (int i = 0; i < 5; ++i) {
            vec2 sampleUV = uv + (span / 512.0) * ((float(i) + 0.5) / 5.0);
            vec2 shaft = textureLod(iceRays, sampleUV, blur).rg;
            column += shaft.g * shaft.g + 0.33 * shaft.r;
        }
        result.scatter = column * 0.2 * min(path / 12.0, 1.0) * daylight;
        result.scatter *= (0.35 + 2.08 * shaftMask) * (0.31 + broad);
    }

    return result;
}
