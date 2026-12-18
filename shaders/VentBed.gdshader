shader_type spatial;
render_mode unshaded, skip_vertex_transform;

#include "res://shaders/WaterLight.gdshaderinc"
#include "res://shaders/WaterHaze.gdshaderinc"
#include "res://shaders/VentMinerals.gdshaderinc"

uniform float distortionFactor;
uniform vec2 worldPos;
uniform float bedDistance;

#include "res://shaders/HydrothermalVents.gdshaderinc"

const float PLUME_BASE = 5.0;

varying vec3 bedPoint;
varying float fault;

// The local mesh repeats, but the rift and parallel fault blocks cross many
// tiles. Work in a frame along the fault (s) and across it (d). Changing
// throw along strike widens the trough into basins and splits off splays.
float faultHeight(vec2 p) {
    vec2 axis = vec2(dot(p, vec2(0.94, 0.34)), dot(p, vec2(-0.34, 0.94)));
    float s = axis.y;
    vec2 uv = axis * vec2(0.00038, 0.00018);
    float bend = textureLod(detailNoise, uv + 0.37, 2.0).r - 0.5;
    float ledge = textureLod(detailNoise, uv * 4.1, 1.5).r - 0.5;
    float chip = textureLod(detailNoise, uv * 15.7, 0.0).r - 0.5;
    float warp = 61.0 * bend + 22.0 * ledge + 7.0 * chip;
    float d = axis.x - 80.0 + 39.0 * sin(0.009 * s + 0.002 * axis.x) + warp;
    d += 8.5 * sin(0.049 * s + 0.018 * axis.x + 3.0 * bend);
    float block = mod(d + 300.0, 600.0) - 300.0;
    // Where the downthrown side retreats, the channel opens out into a
    // broad drop-off. Both ends taper to zero before the next fault.
    float retreat = 108.0 * smoothstep(0.53, 1.0, sin(0.010 * s + 0.001 * axis.x + 0.39 * bend));
    float gap = max(-block, block - retreat);
    float basin = smoothstep(-0.6, 0.86, sin(s * 0.013 - axis.x * 0.004) - 1.4 * bend);
    float width = 8.0 + 53.0 * basin;
    float trench = 1.0 - smoothstep(width * 0.22, width + 26.0, gap);
    float branch = gap - width - 29.0 + 39.0 * sin(0.021 * s + axis.x * 0.009) + 21.0 * ledge;
    float split = (1.0 - smoothstep(0.0, 17.0, abs(branch))) * (0.43 + 0.57 * basin);
    float drop = max(trench, split);

    // The uplifted side is wider where the fault has opened out. Secondary
    // breaks divide the high ground and run back down towards the main rift.
    float shoulder = 118.0 - 28.0 * basin + 31.0 * sin(0.022 * s) + 27.0 * bend;
    float rise = smoothstep(0.0, 49.0, -block - shoulder);
    rise *= 1.0 - smoothstep(214.0 + 35.0 * basin, 298.0, -block);
    rise *= smoothstep(-0.85, 0.22, cos(0.012 * s + 0.005 * axis.x) + 1.65 * bend);
    float notch = abs(sin(0.024 * s + 0.018 * d + 0.94 * ledge));
    rise *= 0.46 + 0.54 * smoothstep(0.01, 0.26, notch);
    return rise * (1.0 - drop) - drop;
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
    // Let high walls project above the swimming plane, but keep a little
    // water between the virtual crest and the lens even at maximum zoom.
    float rise = min(26.0, 6.8 + 0.42 * max(0.0, bedDistance - 15.0));
    point.z += fault * (fault > 0.0 ? rise : 15.0);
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
    float crown = smoothstep(0.44, 0.92, uplift);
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
    vec3 voidColour = vec3(0.0008, 0.0039, 0.013) * (1.0 - smoothstep(0.34, 0.98, depth));
    ALBEDO = mix(bed, voidColour, abyss);
}
