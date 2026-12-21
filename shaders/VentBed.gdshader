shader_type spatial;
render_mode unshaded, skip_vertex_transform;

#include "res://shaders/WaterLight.gdshaderinc"
#include "res://shaders/WaterHaze.gdshaderinc"
#include "res://shaders/VentMinerals.gdshaderinc"

uniform float distortionFactor;
uniform bool raisedMats = false;
uniform bool hasMats = false;
uniform sampler2D microbialMats : filter_linear_mipmap, repeat_enable;

#include "res://shaders/VentPlume.gdshaderinc"

#include "res://shaders/VentRelief.gdshaderinc"

varying vec3 bedPoint;
varying float fault;

void vertex() {
    // Keep the uncompressed coordinates for deposits and shading. Compress
    // only the projected relief, to limit foreshortening near the edge of
    // the 90-degree camera. Both viewport paths look straight down.
    vec3 point = (MODELVIEW_MATRIX * vec4(VERTEX, 1.0)).xyz;
    bedPoint = vec3(worldPos.x + point.x, bedDistance + point.z, worldPos.y - point.y);
    fault = faultHeight(bedPoint.xz);
    point.z = bedLevel(point.z, fault);
    VERTEX = point;
    POSITION = projectBed(point, PROJECTION_MATRIX);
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

float ventFracture(VentSite site) {
    vec2 axis = vec2(cos(site.seed * 35.0), sin(site.seed * 35.0));
    vec2 local = vec2(dot(site.offset, axis), dot(site.offset, vec2(-axis.y, axis.x)));
    return abs(local.y + 1.1 * sin(local.x * 0.81) + 0.23 * local.x);
}

vec3 shadedBed(vec3 point, vec3 normal, vec4 paint, float specimen, float surface) {
    vec3 p = bedPoint;
    float uplift = max(0.0, fault);
    float depth = max(0.0, -fault);
    float cliff = smoothstep(0.03, 0.44, uplift);
    float crown = smoothstep(-0.035, 0.055, surface);
    float abyss = smoothstep(0.07, 0.84, depth);
    float localHeight = p.y;
    p.y += fault * 18.0;
    vec3 eye = normalize(vec3(-point.x, -point.z, point.y));
    vec2 slope = eye.xz / max(0.1, eye.y);
    vec3 n = normalize(vec3(normal.x, normal.z, -normal.y));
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
    float vein = ventFracture(site);
    float hot = (1.0 - smoothstep(0.0, 18.0, reach)) * (1.0 - abyss) * (1.0 - crown);
    float spring = (1.0 - smoothstep(0.0, 3.6, vein)) * hot;
    float outcrop = step(specimen, 6.5);
    float crest = mix(paint.b, 1.0, outcrop);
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
    vec3 facet = n;
    n = rockNormal(p, n, relief * mix(1.0, 0.31, outcrop));

    float face = max(dot(n, VENT_KEY), 0.0);
    float rim = max(dot(n, VENT_RIM), 0.0);
    float light = (0.094 + face * face * 1.43 + rim * rim * 0.32) * paint.a * paint.a;
    float shade = (0.24 + 1.34 * grit * grit + 0.86 * fine * fine) * (1.0 - 0.31 * seam);
    vec3 rock = mix(vec3(0.008, 0.019, 0.038), vec3(0.128, 0.226, 0.278),
        pow(0.53 * grain + 0.47 * paint.g, 2.0));
    float ore = mix(paint.r, 0.29, outcrop);
    float growth = 0.24 * ore + 0.27 * mass + 0.19 * grain + 0.21 * grit + 0.10 * fine;
    // A weathered rind follows the edges of the deposits. Inside, broken terraces
    // surround fresh mineral faces along the fracture and catch light in groups.
    float crust = growth + (0.13 + seam * 0.13) * hot + 0.13 * spring;
    float deposit = smoothstep(0.54, 0.69, crust);
    float coverage = deposit * max(hot, 0.58 * smoothstep(0.57, 0.93, ore));
    float terraces = abs(fract((grain + 0.19 * grit + 0.05 * fine) * 4.3) - 0.5);
    float strata = 1.0 - smoothstep(0.015, 0.18, terraces);
    float fresh = smoothstep(0.59, 0.85, crust + 0.095 * strata);
    vec3 mineral = precipitate(site.type, smoothstep(0.24, 0.86, grain + 0.15 * strata), grit);
    mineral *= mix(vec3(0.29, 0.22, 0.21), vec3(1.0), fresh);
    float flakes = smoothstep(0.52, 0.82, fine + 0.47 * (grit - 0.5));
    vec3 stone = mix(rock, paint.rgb * vec3(0.54, 0.63, 0.78), outcrop);
    stone = mix(stone, mineral, coverage * (1.0 - 0.72 * outcrop));
    vec3 lustre = mix(vec3(0.006, 0.013, 0.019), vec3(0.055, 0.094, 0.104), raised * grit);
    float polish = 0.28;
    float scatter = 0.0;

    // UV2.x identifies the embedded specimens. Keep their vertex paint and
    // baked contact shade, with a separate finish for each family of crystals.
    if (specimen > 0.5 && specimen < 6.5) {
        int kind = int(specimen + 0.5);
        if (kind == 1 || kind == 2 || kind == 5) {
            // Pyrite, chalcopyrite and the finer branching sulphides.
            vec3 metal = kind == 2 ? vec3(0.76, 0.33, 0.12) : vec3(0.85, 0.56, 0.23);
            float tarnish = smoothstep(0.47, 0.79, grain + 0.22 * (grit - 0.5));
            lustre = mix(metal, vec3(0.07, 0.115, 0.17), tarnish) * (0.29 + 0.72 * fine);
            stone *= 0.65 + 0.32 * grit;
            polish = kind == 5 ? 0.34 : 0.79;
        } else if (kind == 6) {
            // Rounded silica has a continuous glaze across each lobe.
            lustre = vec3(0.21, 0.28, 0.33);
            polish = 0.86;
            scatter = 0.14;
        } else {
            // Barite blades and aragonite needles have softer, pearly reflections.
            lustre = kind == 3 ? vec3(0.25, 0.32, 0.39) : vec3(0.24, 0.32, 0.26);
            polish = 0.39;
            scatter = 0.19 + 0.15 * grit;
        }
    }
    vec3 reflection = ventReflection(normalize(mix(facet, n, 0.28)), eye, polish);
    vec3 lit = stone * (light * shade + scatter * paint.a);
    lit += reflection * lustre * paint.a * paint.a * (0.61 + 0.65 * flakes);

    // Scattered blue light fills the channels. The optical path is measured
    // from the play plane rather than the camera, keeping zoom colour-stable.
    float path = clamp((15.0 - p.y) / 15.0, 0.12, 1.0) * mix(1.0, length(vec3(slope, 1.0)), 0.27);
    WaterLight water = sampleWaterLight(p.xz, path, TIME);
    float clarity = 0.104 + 0.54 * crest + 0.53 * raised + 0.23 * hot;
    vec3 deep = mix(vec3(0.0006, 0.003, 0.012), vec3(0.003, 0.019, 0.051), mass);
    vec3 bed = deep * (1.0 - 0.71 * raised) + lit * clarity * mix(vec3(1.0), water.transmission, 0.47);
    // Keep the warm core visible through the mineral plume. Only exposed
    // flakes catch the directional reflection as the camera passes over them.
    float exposed = coverage * (0.26 + 0.74 * hot) * (1.0 - 0.76 * outcrop);
    bed += mineral * exposed * (0.021 + 0.17 * grit * grit + 0.13 * strata + 0.14 * spring);
    bed += mineral * exposed * (vec3(0.18) + 1.42 * reflection) * (flakes + 0.31 * seam) * paint.a;
    bed += waterColour * (1.0 - water.transmission) * 0.018 * path;

    // Surface-bound copies follow the bed through parallax, haze and defocus. Fade them off the
    // hot outlets, steep faces, chasm lips and the walls that intersect the swimming plane.
    if (hasMats) {
        vec2 matPos = MAT_ROTATION * p.xz;
        vec4 mat = texture(microbialMats, matPos / MAT_SIZE);
        float incline = abs(normalize(cross(dFdx(p), dFdy(p))).y);
        float shelf = smoothstep(0.31, 0.79, incline) * (1.0 - smoothstep(0.12, 0.49, abs(fault)));
        float cover = shelf * (1.0 - crown) * (1.0 - smoothstep(0.48, 0.87, hot));
        vec3 cells = mat.rgb * vec3(0.49, 0.59, 0.66) * (0.18 + 0.54 * light + 0.24 * grit);
        float distanceFade = ventMatDistance(bedDistance + point.z, slope);
        cells *= matTransmission(distanceFade);
        // Keep a thin connecting film and contact shade beneath the translucent models.
        if (raisedMats && outcrop < 0.5) {
            float detail = ventMatDetail(p.xz - worldPos);
            cells = mix(cells, bed * 0.40 + cells * 0.13, detail);
        }
        bed = mix(bed, cells, mat.a * cover * 0.78);
    }

    float level = bedDistance + point.z;
    VentSite plume = nearestVent(p.xz + slope * (PLUME_BASE - level));
    bed = ventPlume(bed, plume, slope, drift, max(0.0, level - PLUME_BASE));

    vec2 flow = p.xz * 0.0007 + vec2(0.004, -0.003) * drift;
    vec2 noise = vec2(texture(noiseTex1, flow).r, texture(noiseTex2, flow).r);
    // High faces catch an oblique rim before entering the shadow above
    // the focal plane. Deep water loses contrast and colour together.
    float band = cliff * (1.0 - crown);
    vec3 edge = vec3(0.11, 0.245, 0.287) * (0.12 + face * face + 0.28 * rim) * grit;
    bed += band * (edge * paint.a + lit * 0.64);
    // Narrow strata catch the light on descending faces before the water
    // absorbs it. Keep the dark upper silhouette distinct from open water.
    float lip = smoothstep(0.01, 0.22, depth) * (1.0 - smoothstep(0.23, 0.76, depth));
    bed += lip * (edge * 0.23 + rock * 0.18) * paint.a;
    bed = applyWaterHaze(bed, raised, flow, flow.yx, noise);
    vec3 shadow = vec3(0.0012, 0.0028, 0.0058) + rock * (0.028 + 0.082 * light) * shade;
    bed = mix(bed, shadow * LightInfluence(lightLevel), crown);
    float rimLight = 1.0 - smoothstep(0.0, 0.028, abs(surface + 0.015));
    bed += vec3(0.038, 0.09, 0.106) * rimLight * (0.15 + grit * grit + face);
    vec3 voidColour = vec3(0.0008, 0.0039, 0.013) * (1.0 - smoothstep(0.34, 0.98, depth));
    return mix(bed, voidColour, abyss);
}

void fragment() {
    // Evaluate the cut at the cell plane, even where a high face projects across another triangle.
    vec2 onPlane = worldPos + vec2(VERTEX.x, -VERTEX.y) * ((bedDistance - 15.0) / -VERTEX.z);
    float surface = faultHeight(onPlane) - faultLevel;
    if (wireframeMode) {
        vec3 p = bedPoint;
        p.y += fault * 18.0;
        float ridge = smoothstep(4.0, 11.0, bedPoint.y);
        float wall = smoothstep(0.02, 0.56, fault);
        float abyss = smoothstep(0.06, 0.63, -fault);
        float raised = max(ridge, wall);
        float detail = UV2.x < 6.5 ? 1.0 : COLOR.b;
        float slope = 1.0 - abs(normalize(cross(dFdx(p), dFdy(p))).y);
        float strength = 0.0002 + 0.115 * raised * raised + 0.09 * detail * detail;
        strength *= (0.16 + 1.65 * slope) * COLOR.a * (1.0 - abyss);
        // Pick out the lips of the channel without filling its floor.
        float lip = 1.0 - smoothstep(0.0, 0.18, abs(fault + 0.13));
        strength += (0.045 + 0.20 * slope) * lip;
        strength *= 1.0 - 0.98 * smoothstep(0.0, 0.16, surface);
        vec3 mesh = terrainWireframe(p, strength);
        VentSite site = nearestVent(p.xz);
        float reach = length(site.offset / site.scale);
        // Broken hot seams follow the mineral fracture through the wire lattice.
        float grain = texture(detailNoise, p.xz * 0.047).r;
        float vein = ventFracture(site);
        float split = abs(vein - 1.75 * abs(grain - 0.48));
        float crack = 1.0 - smoothstep(0.0, 0.085 + 0.81 * fwidth(split), split);
        crack *= smoothstep(0.34, 0.59, grain) * (1.0 - smoothstep(2.0, 10.0, reach));
        float openWater = 1.0 - smoothstep(-0.035, 0.055, surface);
        float hot = outletStrength(site.type) * openWater * (1.0 - abyss);
        hot *= (1.0 - smoothstep(1.0, 14.0, reach)) * (0.35 + 0.65 * exp(-vein * 0.56));
        vec3 tint = mix(vec3(1.0, 0.035, 0.13), vec3(1.0, 0.72, 0.17), hot * hot);
        mesh = mix(mesh, tint * (0.03 + mesh.g * 5.0 + crack * 1.24), hot);

        vec2 ray = vec2(-VERTEX.x, VERTEX.y) / max(0.1, -VERTEX.z);
        float level = bedDistance + VERTEX.z - PLUME_BASE;
        VentSite plume = nearestVent(p.xz - ray * level);
        mesh += thermalPlume(plume, ray, TIME * layerAnimateSpeed, max(0.0, level)) * openWater;
        if (hasMats) {
            // Retain the baked resident silhouettes beyond the model fade and on lower presets.
            vec4 mat = texture(microbialMats, MAT_ROTATION * p.xz / MAT_SIZE);
            float cover = smoothstep(0.31, 0.79, 1.0 - slope) * (1.0 - smoothstep(0.12, 0.49, abs(fault)));
            cover *= openWater * smoothstep(4.0, 9.0, reach);
            if (raisedMats && UV2.x > 6.5)
                cover *= 1.0 - ventMatDetail(p.xz - worldPos);
            mesh += vec3(0.14, 0.46, 0.50) * (0.03 + 0.11 * mat.rgb) * mat.a * cover;
        }
        // The bright edge marks the actual collision boundary at every zoom.
        float edge = abs(surface) / max(fwidth(surface), 0.00001);
        ALBEDO = mesh + vec3(0.004, 0.45, 0.56) * (1.0 - smoothstep(0.0, 1.11, edge));
    } else {
        ALBEDO = shadedBed(VERTEX, NORMAL, COLOR, UV2.x, surface);
    }
}
