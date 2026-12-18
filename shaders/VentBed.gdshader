shader_type spatial;
render_mode unshaded, skip_vertex_transform;

#include "res://shaders/WaterLight.gdshaderinc"
#include "res://shaders/WaterHaze.gdshaderinc"
#include "res://shaders/VentMinerals.gdshaderinc"

uniform float distortionFactor;
uniform vec2 worldPos;
uniform float bedDistance;
uniform bool hasMats = false;
uniform sampler2D microbialMats : filter_linear_mipmap, repeat_enable;

#include "res://shaders/HydrothermalVents.gdshaderinc"

const float PLUME_BASE = 5.0;

varying vec3 bedPoint;
varying float fault;

uniform sampler2D faultMap : filter_nearest, repeat_disable;
uniform vec2 faultOrigin;
uniform float faultSpacing;
uniform float faultLevel;

// Same two triangles as VentWalls. Heights are quantized once, before building either representation.
float faultHeight(vec2 p) {
    vec2 grid = p / faultSpacing - faultOrigin;
    ivec2 cell = clamp(ivec2(floor(grid)), ivec2(0), textureSize(faultMap, 0) - 2);
    vec2 f = fract(grid);
    float a = texelFetch(faultMap, cell, 0).r;
    float d = texelFetch(faultMap, cell + ivec2(1), 0).r;
    ivec2 side = f.x > f.y ? ivec2(1, 0) : ivec2(0, 1);
    float b = texelFetch(faultMap, cell + side, 0).r;
    float height = a * (1.0 - max(f.x, f.y)) + b * abs(f.x - f.y) + d * min(f.x, f.y);
    return height * (255.0 / 127.0) - 1.0;
}

void vertex() {
    // Keep the uncompressed coordinates for deposits and shading. Compress
    // only the projected relief, to limit foreshortening near the edge of
    // the 90-degree camera. Both viewport paths look straight down.
    vec3 point = (MODELVIEW_MATRIX * vec4(VERTEX, 1.0)).xyz;
    bedPoint = vec3(worldPos.x + point.x, bedDistance + point.z, worldPos.y - point.y);
    float relief = mix(0.47, 0.69, smoothstep(17.0, 60.0, bedDistance));
    point.z = mix(PLUME_BASE - bedDistance, point.z, relief);
    fault = faultHeight(bedPoint.xz);
    // Pin the rock-water intersection to the play plane at every zoom. Keep parallax below
    // the contact line and above the shadowed rim, without projecting rock over open water.
    float base = point.z + min(0.0, fault) * 15.0;
    float plane = 15.0 - bedDistance;
    float foot = smoothstep(0.0, faultLevel - 0.08, fault);
    float rise = min(10.0, 0.22 * max(0.0, -plane - 3.0));
    point.z = mix(base, plane, foot) + rise * smoothstep(faultLevel + 0.05, 1.0, fault);
    point.z = min(point.z, -3.0);
    VERTEX = point;

    // Retain perspective and depth ordering within the landscape. Reserve
    // a depth interval behind the player and in front of the flat backdrop
    // even when rendering directly without the blur viewport.
    POSITION = PROJECTION_MATRIX * vec4(point, 1.0);
    float depth = clamp((point.z + bedDistance + 17.0) / 54.0, 0.0, 1.0);
    vec4 proxy = PROJECTION_MATRIX * vec4(0.0, 0.0, -bedDistance + 0.5 + 11.0 * depth, 1.0);
    POSITION.z = POSITION.w * proxy.z / proxy.w;
    NORMAL = normalize(MODELVIEW_NORMAL_MATRIX * NORMAL);
}

// Local precipitation follows roughness, fissures and the mineral content
// of the bed. Only a small area of fresh crust catches the warmest light.
vec3 precipitate(int kind, float grain, float fine) {
    vec3 colour = mix(vec3(0.23, 0.053, 0.009), vec3(0.94, 0.48, 0.09), grain);
    if (kind == WHITE_SMOKER)
        colour = mix(vec3(0.19, 0.215, 0.22), vec3(0.62, 0.71, 0.73), grain);
    else if (kind == ALKALINE_VENT)
        colour = mix(vec3(0.018, 0.119, 0.139), vec3(0.21, 0.68, 0.56), grain);

    return colour * (0.34 + 1.05 * fine);
}

void fragment() {
    vec3 p = bedPoint;
    float uplift = max(0.0, fault);
    float depth = max(0.0, -fault);
    float cliff = smoothstep(0.03, 0.44, uplift);
    // Evaluate the cut at the cell plane, even where a high face projects across another triangle.
    vec2 onPlane = worldPos + vec2(VERTEX.x, -VERTEX.y) * ((bedDistance - 15.0) / -VERTEX.z);
    float surface = faultHeight(onPlane) - faultLevel;
    float crown = smoothstep(-0.035, 0.055, surface);
    float abyss = smoothstep(0.07, 0.84, depth);
    float localHeight = p.y;
    p.y += fault * 18.0;
    vec3 eye = normalize(vec3(-VERTEX.x, -VERTEX.z, VERTEX.y));
    vec2 slope = eye.xz / max(0.1, eye.y);
    vec3 n = normalize(vec3(NORMAL.x, NORMAL.z, -NORMAL.y));
    // The fault bends the surface, including the embedded outcrops.
    vec2 dx = dFdx(p.xz);
    vec2 dy = dFdy(p.xz);
    float det = dx.x * dy.y - dx.y * dy.x;
    vec2 gradient = dFdx(fault) * vec2(dy.y, -dy.x) + dFdy(fault) * vec2(-dx.y, dx.x);
    gradient *= 12.0 * sign(det) / max(0.00001, abs(det));
    n = normalize(n - n.y * vec3(gradient.x, 0.0, gradient.y));
    vec3 weights = rockWeights(n);
    float drift = TIME * layerAnimateSpeed;
    VentSite site = nearestVent(p.xz);
    float reach = length(site.offset / site.scale);
    // Sulphides form broken bands along the fracture, with finer deposits
    // and a diffuse veil of suspended minerals around the outlet.
    vec2 axis = vec2(cos(site.seed * 35.0), sin(site.seed * 35.0));
    vec2 local = vec2(dot(site.offset, axis), dot(site.offset, vec2(-axis.y, axis.x)));
    float vein = abs(local.y + 1.1 * sin(local.x * 0.81) + 0.23 * local.x);
    float hot = (1.0 - smoothstep(0.0, 18.0, reach)) * (1.0 - abyss) * (1.0 - crown);
    float spring = (1.0 - smoothstep(0.0, 3.6, vein)) * hot;
    float outcrop = step(UV2.x, 6.5);
    float crest = mix(COLOR.b, 1.0, outcrop);
    float raised = smoothstep(1.0, 10.0, localHeight);

    // Turbulence refracts the fine details near the rising fluid. The host
    // and its larger veins stay fixed, even across a tile boundary.
    vec2 mixZone = p.xz * 0.008 + vec2(-0.015, 0.01) * drift;
    vec2 bend = vec2(texture(detailNoise, mixZone).r, texture(detailNoise, mixZone.yx * 1.53).r) - 0.5;
    vec3 q = p + vec3(bend.x, 0.0, bend.y) * hot * distortionFactor * 0.64;
    float mass = rockNoise(p * 0.003, weights);
    float grain = rockNoise(q * 0.01 + 0.012 * mass, weights);
    float grit = rockNoise(q * 0.036 + 0.004 * grain, weights);
    float fine = rockNoise(q * 0.119, weights);
    float fracture = abs(grain + 0.19 * grit - 0.58);
    float seam = 1.0 - smoothstep(0.0, 0.073, fracture);
    float relief = 0.43 * mass + 0.21 * grain + 0.074 * grit + 0.029 * fine - 0.085 * seam;
    n = rockNormal(p, n, relief * mix(1.0, 0.43, outcrop));

    float face = max(dot(n, VENT_KEY), 0.0);
    float rim = max(dot(n, VENT_RIM), 0.0);
    float glint = max(dot(n, normalize(eye + VENT_KEY)), 0.0);
    float light = (0.094 + face * face * 1.43 + rim * rim * 0.32) * COLOR.a * COLOR.a;
    float shade = (0.24 + 1.34 * grit * grit + 0.86 * fine * fine) * (1.0 - 0.31 * seam);
    vec3 rock = mix(vec3(0.008, 0.019, 0.038), vec3(0.128, 0.226, 0.278),
        pow(0.53 * grain + 0.47 * COLOR.g, 2.0));
    float ore = mix(COLOR.r, 0.29, outcrop);
    float growth = 0.24 * ore + 0.27 * mass + 0.19 * grain + 0.21 * grit + 0.10 * fine;
    float deposit = smoothstep(0.571, 0.744, growth + (0.115 + seam * 0.11) * hot + 0.122 * spring);
    vec3 mineral = precipitate(site.type, smoothstep(0.24, 0.82, grain), grit);
    float coverage = deposit * max(hot, 0.58 * smoothstep(0.57, 0.93, ore));
    vec3 stone = mix(rock, COLOR.rgb * vec3(0.54, 0.63, 0.78), outcrop);
    stone = mix(stone, mineral, coverage * (1.0 - 0.72 * outcrop));
    vec3 lit = stone * light * shade;
    if (UV2.x > 0.5 && UV2.x < 6.5)
        lit += stone * (0.11 + pow(glint, 27.0) * 0.85) * COLOR.a;

    // Scattered blue light fills the channels. The optical path is measured
    // from the play plane rather than the camera, keeping zoom colour-stable.
    float path = clamp((15.0 - p.y) / 15.0, 0.12, 1.0) * mix(1.0, length(vec3(slope, 1.0)), 0.27);
    WaterLight water = sampleWaterLight(p.xz, path, TIME);
    float clarity = 0.104 + 0.54 * crest + 0.53 * raised + 0.23 * hot;
    vec3 deep = mix(vec3(0.0006, 0.003, 0.012), vec3(0.003, 0.019, 0.051), mass);
    vec3 bed = deep * (1.0 - 0.71 * raised) + lit * clarity * mix(vec3(1.0), water.transmission, 0.47);
    bed += mineral * coverage * (0.026 + 0.26 * grit * grit) * (0.28 + 0.72 * hot);
    // Fresh edges and isolated facets give glints rather than a uniform
    // light source. The surrounding rock remains visible through the haze.
    float flakes = smoothstep(0.67, 0.85, fine + (grit - 0.5) * 0.44);
    bed += mineral * (coverage + spring * 0.32) * (0.056 * seam + 0.95 * flakes + 0.09 * spring);
    bed += vec3(0.11, 0.17, 0.22) * pow(glint, 25.0) * raised * grit * COLOR.a;
    bed += waterColour * (1.0 - water.transmission) * 0.018 * path;

    // Surface-bound copies follow the bed through parallax, haze and defocus. Fade them off the
    // hot outlets, steep faces, chasm lips and the walls that intersect the swimming plane.
    if (hasMats) {
        vec2 matPos = mat2(vec2(0.8, -0.6), vec2(0.6, 0.8)) * p.xz;
        vec4 mat = texture(microbialMats, matPos / 128.0);
        float incline = abs(normalize(cross(dFdx(p), dFdy(p))).y);
        float shelf = smoothstep(0.31, 0.79, incline) * (1.0 - smoothstep(0.12, 0.49, abs(fault)));
        float cover = shelf * (1.0 - crown) * (1.0 - smoothstep(0.48, 0.87, hot));
        vec3 cells = mat.rgb * vec3(0.49, 0.59, 0.66) * (0.18 + 0.54 * light + 0.24 * grit);
        bed = mix(bed, cells, mat.a * cover * 0.78);
    }

    float level = bedDistance + VERTEX.z;
    VentSite plume = nearestVent(p.xz + slope * (PLUME_BASE - level));
    bed = ventSmoke(bed, plume, slope, drift, max(0.0, level - PLUME_BASE));

    vec2 flow = p.xz * 0.0007 + vec2(0.004, -0.003) * drift;
    vec2 noise = vec2(texture(noiseTex1, flow).r, texture(noiseTex2, flow).r);
    // High faces catch an oblique rim before entering the shadow above
    // the focal plane. Deep water loses contrast and colour together.
    float band = cliff * (1.0 - crown);
    vec3 edge = vec3(0.11, 0.245, 0.287) * (0.12 + face * face + 0.28 * rim) * grit;
    bed += band * (edge * COLOR.a + lit * 0.64);
    // Narrow strata catch the light on descending faces before the water
    // absorbs it. Keep the dark upper silhouette distinct from open water.
    float lip = smoothstep(0.01, 0.22, depth) * (1.0 - smoothstep(0.23, 0.76, depth));
    bed += lip * (edge * 0.23 + rock * 0.18) * COLOR.a;
    bed = applyWaterHaze(bed, raised, flow, flow.yx, noise);
    vec3 shadow = vec3(0.0012, 0.0028, 0.0058) + rock * (0.028 + 0.082 * light) * shade;
    bed = mix(bed, shadow * LightInfluence(lightLevel), crown);
    float rimLight = 1.0 - smoothstep(0.0, 0.028, abs(surface + 0.015));
    bed += vec3(0.038, 0.09, 0.106) * rimLight * (0.15 + grit * grit + face);
    vec3 voidColour = vec3(0.0008, 0.0039, 0.013) * (1.0 - smoothstep(0.34, 0.98, depth));
    ALBEDO = mix(bed, voidColour, abyss);
}
