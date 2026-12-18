shader_type spatial;
render_mode unshaded;

#include "res://shaders/WaterLight.gdshaderinc"
#include "res://shaders/WaterHaze.gdshaderinc"

uniform sampler2D detailNoise : filter_linear_mipmap, repeat_enable;
uniform float distortionFactor;
uniform vec2 worldPos;
uniform float bedDistance;

#include "res://shaders/HydrothermalVents.gdshaderinc"

// Each section carries the same channels across shared edges. The continuous
// bed stores mineralization, albedo variation, ridge strength and occlusion.
// Individual outcrops carry their own crystal colours and cavity occlusion.
vec3 ventGeology(vec2 p, vec2 slope, vec3 n, vec4 tint, float family, float height,
        WaterLight water, float drift) {
    VentSite site = nearestVent(p);
    float reach = length(site.offset / site.scale);
    float hot = 1.0 - smoothstep(0.5, 16.0, reach);
    vec2 flow = vec2(texture(detailNoise, p * 0.008 + drift * 0.029).r,
        texture(detailNoise, p.yx * 0.011 - drift * 0.037).r) - 0.5;
    vec2 q = p + flow * distortionFactor * hot;
    float outcrop = step(family, 6.5);
    float crest = mix(tint.b, 1.0, outcrop);
    float raised = mix(smoothstep(1.0, 10.0, height), 0.82, outcrop);
    // Sample along intersecting oblique planes so the texture doesn't smear
    // down vertical walls. Mineral bands continue across intersecting meshes.
    float y = height;
    vec2 u = q + vec2(0.91, -0.52) * y;
    vec2 v = q.yx + vec2(0.75, -0.84) * y;
    float mass = texture(detailNoise, u * 0.003).r;
    float grain = texture(detailNoise, v * 0.009 + 0.017 * mass).r;
    float grit = texture(detailNoise, u * 0.023 + 0.004 * grain).r;
    float sharp = texture(detailNoise, v * 0.065).r;
    float strata = abs(fract(y * 0.48 + dot(q, vec2(0.087, -0.063)) + 0.24 * grain) - 0.5);
    float seams = 1.0 - smoothstep(0.0, 0.095 + fwidth(strata), strata);
    float joint = 1.0 - abs(2.0 * grain - 1.0);
    float relief = 0.42 * mass + 0.198 * joint + 0.112 * grit + 0.046 * sharp - 0.049 * seams;
    vec2 rough = vec2(dFdx(relief), dFdy(relief)) / max(fwidth(p), vec2(0.002));
    n = normalize(n - vec3(rough.x, 0.0, rough.y) * mix(1.15, 0.56, outcrop));

    vec3 key = normalize(vec3(-0.63, 0.53, -0.71));
    float face = max(dot(n, key), 0.0);
    float rim = max(dot(n, normalize(vec3(0.8, 0.10, 0.6))), 0.0);
    float light = (0.075 + face * face * 1.32 + rim * rim * 0.35) * tint.a * tint.a;
    float textureLight = 0.08 + 1.67 * grit * grit + 1.15 * sharp * sharp + 0.24 * joint;
    vec3 rock = mix(vec3(0.008, 0.016, 0.036), vec3(0.147, 0.255, 0.335),
        pow(0.58 * grain + 0.42 * tint.g, 2.0));
    float coat = 0.33 * tint.r + 0.24 * mass + 0.22 * grit + 0.14 * joint + 0.11 * sharp + 0.07 * seams;
    float active = smoothstep(0.565, 0.774, coat + hot * 0.178);
    vec3 mineral = mix(vec3(0.43, 0.068, 0.012), vec3(0.97, 0.52, 0.078), smoothstep(0.4, 0.78, grain));
    if (site.type == WHITE_SMOKER)
        mineral = vec3(0.58, 0.68, 0.71);
    if (site.type == ALKALINE_VENT)
        mineral = vec3(0.13, 0.54, 0.48);
    float crust = active * max(hot, 0.57 * smoothstep(0.60, 0.89, tint.r));
    vec3 stone = mix(rock, mineral, crust);
    if (outcrop > 0.5) {
        stone = tint.rgb * vec3(0.53, 0.68, 0.83);
        if (family < 0.5)
            stone = mix(stone, mineral, hot * smoothstep(0.45, 0.77, grit));
    }
    vec3 lit = stone * light * textureLight;
    if (family > 0.5 && family < 6.5) {
        vec3 eye = normalize(vec3(slope.x, 1.0, slope.y));
        lit += stone * (0.085 + pow(max(dot(n, normalize(key + eye)), 0.0), 26.0) * 0.91) * tint.a;
    }
    float pocket = smoothstep(0.19, 0.65, hot);
    lit += mineral * hot * active * (0.053 + grit * grit * 0.43);
    lit += vec3(0.96, 0.33, 0.038) * crust * seams * grit * 0.32;
    vec3 deep = mix(vec3(0.0005, 0.002, 0.009), vec3(0.002, 0.014, 0.045), mass);
    float visibility = 0.076 + 0.57 * crest + 0.31 * raised + 0.29 * pocket;
    vec3 bed = deep * (1.0 - 0.74 * raised) + lit * visibility * mix(vec3(1.0), water.transmission, 0.27);
    // Intersect all view rays with the same horizontal reference before
    // integrating the plume, so it doesn't stretch over individual spires.
    VentSite plume = nearestVent(p + slope * (5.0 - height));
    return ventSmoke(bed, plume, slope, drift);
}

void fragment() {
    // Both render paths look straight down. The camera-relative position is
    // continuous even when a tile wraps or the viewport changes.
    vec2 offset = vec2(VERTEX.x, -VERTEX.y);
    vec2 p = worldPos + offset;
    vec2 slope = -offset / max(1.0, -VERTEX.z);
    vec3 normal = normalize(vec3(NORMAL.x, NORMAL.z, -NORMAL.y));
    float height = bedDistance + VERTEX.z;
    float drift = TIME * layerAnimateSpeed;
    WaterLight water = sampleWaterLight(p, 1.0, TIME);
    vec3 bed = ventGeology(p, slope, normal, COLOR, UV2.x, height, water, drift);

    vec2 flow = p * 0.0007 + vec2(0.004, -0.003) * drift;
    vec2 noise = vec2(texture(noiseTex1, flow).r, texture(noiseTex2, flow).r);
    ALBEDO = applyWaterHaze(bed, smoothstep(1.0, 10.0, height), flow, flow.yx, noise);
}
