shader_type spatial;
render_mode unshaded;

#include "res://shaders/WaterLight.gdshaderinc"
#include "res://shaders/WaterHaze.gdshaderinc"
#include "res://shaders/VentMinerals.gdshaderinc"
#include "res://shaders/VentFlow.gdshaderinc"

uniform sampler2D rockOcclusion : hint_default_white, filter_linear_mipmap_anisotropic, repeat_disable;

instance uniform int mineral = 0;

varying vec3 localPoint;
varying vec3 localNormal;
varying vec3 localView;
varying vec3 worldPoint;
varying vec4 crust;

void vertex() {
    vec3 size = vec3(length(MODEL_MATRIX[0].xyz), length(MODEL_MATRIX[1].xyz),
        length(MODEL_MATRIX[2].xyz));
    localPoint = VERTEX * size;
    localNormal = NORMAL;
    worldPoint = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
    crust = ventCrust(worldPoint.xz);
    localView = (transpose(mat3(MODEL_MATRIX)) * (CAMERA_POSITION_WORLD - worldPoint)) / size;
}

vec3 shadedRock(vec3 facet, vec3 eye, vec2 mapUV, vec4 paint) {
    vec3 p = localPoint;
    vec3 weights = rockWeights(normalize(localNormal));
    float broad = rockNoise(p * 0.0015, weights);
    float rough = rockNoise(p * 0.0065 + broad * 0.011, weights);
    float grain = rockNoise(p * 0.024 + rough * 0.004, weights);
    float flecks = rockNoise(p * 0.31, weights);
    float pits = rockNoise(p * 0.083, weights);
    float fissure = abs(rough + grain * 0.14 + 0.05 * pits - 0.64);
    float seam = 1.0 - smoothstep(0.0, 0.025 + 0.32 * fwidth(fissure), fissure);
    // The etched host keeps its UV map. The younger crystals use their own baked contact
    // shading, including the shadows they cast across neighbouring facets of the host.
    float ao = mix(1.0, texture(rockOcclusion, mapUV).r, paint.g);
    float occlusion = (0.08 + 0.92 * ao * ao) * paint.r;
    float skin = smoothstep(0.29, 0.55, 0.38 * broad + 0.27 * rough + 0.18 * grain + 0.17 * pits);
    float glancing = 1.0 - clamp(dot(eye, facet), 0.0, 1.0);
    float relief = 0.20 * broad + 0.095 * rough + 0.044 * grain + 0.019 * pits + 0.005 * flecks;
    vec3 host = mix(vec3(0.009, 0.021, 0.038), vec3(0.089, 0.136, 0.146), rough);
    vec3 deposit;
    vec3 lustre;
    float polish;
    float translucency = 0.0;

    // Only the pyrite and barite have pronounced parallel growth markings.
    float stria = 0.5;
    if (mineral == 0 || mineral == 3) {
        vec3 band = p * 0.0067;
        stria = dot(weights, vec3(texture(detailNoise, band.yz * vec2(41.0, 1.0)).r,
            texture(detailNoise, band.zx * vec2(41.0, 1.0)).r,
            texture(detailNoise, band.xy * vec2(41.0, 1.0)).r));
    }

    if (mineral < 2) {
        // Brassy, striated pyrite with dark weathering in the recesses.
        float fresh = smoothstep(0.39, 0.79, 0.36 * grain + 0.29 * pits + 0.35 * ao);
        deposit = mix(vec3(0.093, 0.036, 0.009), vec3(0.41, 0.219, 0.056), fresh);
        lustre = vec3(1.16, 0.54, 0.24) * (0.08 + 0.78 * fresh);
        polish = 0.83;
        if (mineral == 1) {
            // Thin patches of tarnish shift between copper, violet and teal with the viewing angle.
            float film = smoothstep(0.465, 0.71, 0.64 * rough + 0.28 * grain + 0.08 * pits);
            float phase = 11.0 * broad + 4.2 * rough + 2.9 * glancing;
            vec3 patina = 0.5 + 0.5 * cos(phase + vec3(0.0, 2.1, 4.2));
            deposit = mix(deposit * vec3(0.94, 0.59, 0.53), 0.024 + patina * vec3(0.071, 0.116, 0.12), film);
            lustre = mix(lustre * vec3(1.0, 0.79, 0.91), 0.091 + patina * 0.12, film);
            polish = 0.66 - 0.33 * film;
        }
        deposit *= 0.40 + 1.20 * stria;
        lustre *= 0.08 + stria + 0.62 * flecks;
        relief = mix(relief, 0.008 * stria + 0.016 * grain + 0.007 * pits, skin);
    } else if (mineral == 2) {
        // The soft sheen of serpentinite crosses both the green host and the pale vein network.
        float vein = abs(rough + 0.11 * grain + 0.03 * pits - 0.56);
        float fibres = rockNoise(p * vec3(0.013, 0.043, 0.12) + rough * 0.11, weights);
        float jade = smoothstep(0.31, 0.68, 0.58 * broad + 0.28 * grain + 0.14 * fibres);
        deposit = mix(vec3(0.006, 0.04, 0.041), vec3(0.14, 0.36, 0.22), jade);
        deposit += vec3(0.36, 0.49, 0.34) * (1.0 - smoothstep(0.002, 0.041, vein)) * fibres;
        deposit *= 0.48 + 0.48 * grain + 0.58 * fibres;
        lustre = vec3(0.115, 0.172, 0.148);
        polish = 0.13;
        skin = 0.58 + 0.42 * skin;
        relief *= 0.64;
    } else {
        // Look a short way into the crystal in its own frame. Inclusions move behind the
        // surface, but the opaque silhouette still marks the boundary of the solid rock.
        vec3 ray = refract(-normalize(localView), normalize(localNormal), 0.69);
        vec3 inner = p + ray * (1.2 + 1.9 * broad);
        float cloud = rockNoise(inner * 0.012 + 0.008 * rough, weights);
        float veil = 1.0 - smoothstep(0.008, 0.077, abs(cloud + 0.05 * grain - 0.51));
        float frost = smoothstep(0.30, 0.76, 0.76 * cloud + 0.24 * pits);
        skin = 0.63 + 0.37 * skin;
        relief *= 0.33;
        if (mineral == 3) {
            // Pearly barite blades with thin, parallel terraces.
            float layers = rockNoise(p * vec3(0.013, 0.093, 0.009), weights);
            deposit = mix(vec3(0.059, 0.11, 0.186), vec3(0.43, 0.51, 0.55), layers);
            deposit *= 0.23 + 0.77 * stria + 0.53 * frost;
            lustre = vec3(0.42, 0.48, 0.49) * (0.38 + stria);
            polish = 0.34;
            translucency = 0.16;
        } else if (mineral == 4) {
            // Intersecting planes of cleavage inside warm, cloudy calcite.
            vec2 plane = vec2(dot(inner, vec3(0.72, 0.12, -0.56)), dot(inner, vec3(0.37, -0.67, 0.51)));
            vec2 spacing = abs(fract(plane * vec2(0.27, 0.41) + 0.045 * grain) - 0.5);
            float cleavage = 1.0 - smoothstep(0.004, 0.058, min(spacing.x, spacing.y));
            cleavage *= smoothstep(0.26, 0.63, cloud + 0.16 * (grain - 0.5));
            deposit = mix(vec3(0.124, 0.074, 0.034), vec3(0.52, 0.41, 0.26), frost);
            deposit += vec3(0.32, 0.31, 0.24) * (0.28 * veil + 1.21 * cleavage * grain);
            lustre = vec3(0.34, 0.295, 0.22) * (0.69 + 0.42 * cleavage);
            polish = 0.53;
            translucency = 0.23;
        } else {
            // Frosted inclusions behind a cooler, more glassy quartz surface.
            deposit = mix(vec3(0.018, 0.051, 0.095), vec3(0.26, 0.39, 0.46), frost * frost);
            deposit += vec3(0.17, 0.28, 0.32) * (0.77 * veil * grain + seam * cloud);
            lustre = vec3(0.32, 0.44, 0.52) * (0.68 + glancing - 0.38 * frost);
            polish = 0.95;
            translucency = 0.32;
        }
    }

    // Let the darker matrix climb up battered surfaces and inside cracks.
    // Use real elevation even when a terrain chunk has been turned on its side.
    float pocket = 1.0 - occlusion;
    float elevation = worldPoint.y + (broad - 0.5) * 5.6 + (rough - 0.5) * 3.2;
    float foot = 1.0 - smoothstep(-4.5, 6.5, elevation);
    float shelter = clamp(0.69 * pocket + 0.21 * seam + 0.29 * paint.b, 0.0, 1.0);
    float weather = 0.62 * foot + 0.36 * shelter + 0.10 * crust.a;
    float coverageNoise = 0.47 * rough + 0.29 * grain + 0.16 * pits + 0.08 * flecks;
    float matrix = smoothstep(0.52, 0.88, weather + 0.49 * (1.0 - coverageNoise));

    // Fresh growth breaks into bands around the weathering front. Fine sediment
    // settles on the upper sides of sheltered ledges, leaving clean tips exposed.
    float edge = 1.0 - smoothstep(0.0, 0.26, abs(weather + 0.42 * (1.0 - coverageNoise) - 0.64));
    float grains = 0.43 * grain + 0.29 * pits + 0.28 * flecks;
    float depositMask = smoothstep(0.68, 0.93, grains + 0.20 * edge + 0.20 * shelter + 0.095 * crust.a);
    float salt = depositMask * clamp(foot + 0.51 * shelter + 0.31 * edge, 0.0, 1.0);
    float shelf = smoothstep(0.24, 0.84, facet.y) * (1.0 - 0.6 * crust.a);
    float sediment = shelf * smoothstep(0.63, 0.91, coverageNoise + 0.41 * shelter + 0.24 * foot);
    relief += 0.035 * salt + 0.013 * sediment;

    // Small pits break up diffuse light without turning each grain into a mirror.
    vec3 n = rockNormal(worldPoint, facet, relief - 0.021 * seam);
    float face = max(0.0, dot(n, VENT_KEY));
    float rim = max(0.0, dot(n, VENT_RIM));
    vec3 light = vec3(0.092, 0.124, 0.16) + face * face * vec3(0.78, 0.86, 0.94);
    light += vec3(0.12, 0.29, 0.39) * rim * rim;
    float inclusion = smoothstep(0.66, 0.89, flecks + 0.29 * (pits - 0.5));
    float grainShade = 0.48 + 0.26 * grain + 0.43 * pits + 0.35 * flecks;
    vec3 rock = mix(host, deposit, skin) * grainShade;
    vec3 lit = rock * (light + translucency * (0.45 + rim));
    vec3 reflection = ventReflection(normalize(mix(facet, n, 0.24)), eye, polish);
    if (mineral < 2)
        reflection = mix(reflection, vec3(dot(reflection, vec3(0.32, 0.48, 0.20))), 0.35 * skin);

    lit += reflection * mix(vec3(0.043), lustre, skin) * (0.85 + 1.24 * inclusion);
    // Weathered pits stay dull beside freshly exposed faces.
    lit *= occlusion * (1.0 - 0.31 * seam) * (1.0 - 0.25 * paint.b);

    vec3 dark = mix(vec3(0.006, 0.016, 0.032), vec3(0.061, 0.123, 0.144), grain);
    vec3 basalt = dark * light * (0.39 + pits + 0.42 * flecks) + 0.048 * reflection;
    lit = mix(lit, basalt * occlusion, matrix * 0.78);

    vec3 silt = mix(vec3(0.056, 0.065, 0.059), vec3(0.29, 0.265, 0.19), grains);
    vec3 coating = mix(silt, crust.rgb * (0.22 + 0.81 * pits), salt);
    vec3 bounce = vec3(0.068, 0.105, 0.135) + crust.rgb * crust.a * 0.24;
    vec3 diffuse = coating * (light * 0.81 + bounce) * (0.4 + 1.16 * flecks);
    diffuse += crust.rgb * (0.12 + 0.31 * crust.a) * salt * (0.14 + 1.84 * inclusion + 0.37 * edge);
    lit = mix(lit, diffuse * (0.19 + 0.81 * occlusion), max(salt, 0.82 * sediment));
    lit += foot * crust.a * crust.rgb * (0.009 + 0.035 * rim) * occlusion;

    float depth = 1.0 - smoothstep(-7.0, 10.0, worldPoint.y);
    lit *= mix(vec3(0.9, 0.975, 1.0), vec3(0.38, 0.56, 0.71), depth);

    vec2 uv = worldPoint.xz;
    float waterPath = mix(0.51, 0.08, smoothstep(-11.0, 11.0, worldPoint.y));
    WaterLight water = sampleWaterLight(uv, waterPath, TIME);
    vec3 submerged = lit * water.transmission + vec3(0.004, 0.021, 0.049) * waterPath;
    vec2 flow = uv * 0.0007 + vec2(0.004, -0.003) * TIME * layerAnimateSpeed;
    vec2 noise = vec2(texture(noiseTex1, flow).r, texture(noiseTex2, flow).r);
    return applyWaterHaze(submerged, 1.0, flow, flow.yx, noise);
}

void fragment() {
    vec3 facet = normalize((INV_VIEW_MATRIX * vec4(NORMAL, 0.0)).xyz);
    vec3 eye = normalize(CAMERA_POSITION_WORLD - worldPoint);
    if (wireframeMode) {
        float rim = 1.0 - clamp(dot(eye, facet), 0.0, 1.0);
        float strength = (0.21 + 0.75 * rim * rim) * smoothstep(-10.0, 1.0, worldPoint.y);
        ALBEDO = terrainWireframe(localPoint, strength);
    } else {
        ALBEDO = shadedRock(facet, eye, UV, COLOR);
    }
}
