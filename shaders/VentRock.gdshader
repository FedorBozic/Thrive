shader_type spatial;
render_mode unshaded;

#include "res://shaders/WaterLight.gdshaderinc"
#include "res://shaders/WaterHaze.gdshaderinc"
#include "res://shaders/VentMinerals.gdshaderinc"

instance uniform int mineral = 0;

varying vec3 localPoint;
varying vec3 localNormal;
varying vec3 worldPoint;

void vertex() {
    localPoint = VERTEX * vec3(length(MODEL_MATRIX[0].xyz), length(MODEL_MATRIX[1].xyz),
        length(MODEL_MATRIX[2].xyz));
    localNormal = NORMAL;
    worldPoint = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
}

void fragment() {
    vec3 p = localPoint;
    vec3 weights = rockWeights(normalize(localNormal));
    float broad = rockNoise(p * 0.0015, weights);
    float rough = rockNoise(p * 0.0065 + broad * 0.011, weights);
    float grain = rockNoise(p * 0.024 + rough * 0.004, weights);
    float flecks = rockNoise(p * 0.31, weights);
    float pits = rockNoise(p * 0.083, weights);
    float seam = 1.0 - smoothstep(0.001, 0.027, abs(rough + grain * 0.14 + 0.05 * pits - 0.64));
    float skin = smoothstep(0.38, 0.58, 0.47 * broad + 0.22 * rough + 0.18 * grain + 0.14 * pits +
        0.12 * flecks);
    vec3 band = p * 0.0067;
    float stria = dot(weights, vec3(texture(detailNoise, band.yz * vec2(41.0, 1.0)).r,
        texture(detailNoise, band.zx * vec2(41.0, 1.0)).r,
        texture(detailNoise, band.xy * vec2(41.0, 1.0)).r));

    vec3 host = mix(vec3(0.013, 0.027, 0.048), vec3(0.110, 0.164, 0.195), rough);
    vec3 deposit;
    bool metal = mineral < 2;
    if (mineral == 0) {
        // Brassy, striated pyrite with dark weathering in the recesses.
        deposit = mix(vec3(0.175, 0.061, 0.018), vec3(0.76, 0.5, 0.21), grain);
    } else if (mineral == 1) {
        vec3 tarnish = mix(vec3(0.12, 0.054, 0.12), vec3(0.035, 0.22, 0.24), broad);
        deposit = mix(vec3(0.34, 0.122, 0.036), tarnish, smoothstep(0.49, 0.77, rough));
    } else if (mineral == 2) {
        deposit = mix(vec3(0.015, 0.084, 0.083), vec3(0.128, 0.31, 0.245), rough);
        deposit += vec3(0.109, 0.155, 0.121) * seam;
    } else if (mineral == 3) {
        deposit = mix(vec3(0.107, 0.164, 0.228), vec3(0.5, 0.57, 0.61), stria);
    } else if (mineral == 4) {
        deposit = mix(vec3(0.21, 0.17, 0.123), vec3(0.56, 0.51, 0.41), grain);
    } else {
        deposit = mix(vec3(0.089, 0.148, 0.188), vec3(0.397, 0.575, 0.657), rough);
        deposit += vec3(0.17, 0.21, 0.23) * seam;
    }

    float polish = skin * (metal ? 0.75 : 0.29);
    float relief = 0.22 * broad + 0.14 * rough + 0.071 * grain + 0.04 * pits + 0.012 * flecks - 0.091 * seam;
    relief = mix(relief, 0.024 * stria + 0.028 * grain + 0.011 * pits, polish);
    vec3 n = normalize((INV_VIEW_MATRIX * vec4(NORMAL, 0.0)).xyz);
    n = rockNormal(worldPoint, n, relief);
    vec3 eye = normalize(CAMERA_POSITION_WORLD - worldPoint);
    float glancing = 1.0 - clamp(dot(eye, n), 0.0, 1.0);
    float face = max(0.0, dot(n, VENT_KEY));
    float rim = max(0.0, dot(n, VENT_RIM));
    float gleam = pow(max(0.0, dot(n, normalize(eye + VENT_KEY))), 18.0 + 45.0 * polish);
    float occlusion = (0.60 + 0.65 * broad) * (1.0 - 0.41 * seam);
    vec3 rock = mix(host, deposit, skin);
    float fracture = 1.0 - smoothstep(0.0, 0.021, abs(grain + 0.092 * pits - 0.54));
    rock *= 0.16 + grain * 0.36 + pits * 0.46 + flecks * 0.72 + (stria - 0.5) * (0.31 + polish);
    rock *= 1.0 - 0.42 * fracture;
    vec3 light = vec3(0.118, 0.143, 0.205) + face * face * vec3(0.84, 0.94, 1.0);
    light += vec3(0.15, 0.32, 0.49) * rim * rim;
    float inclusion = smoothstep(0.70, 0.91, flecks + 0.29 * (pits - 0.5));
    vec3 lit = rock * light * occlusion;
    float depth = 1.0 - smoothstep(-7.0, 10.0, worldPoint.y);
    lit *= mix(vec3(0.9, 0.975, 1.0), vec3(0.38, 0.56, 0.71), depth);
    lit += (0.045 + 0.36 * face) * inclusion * (metal ? vec3(1.0, 0.76, 0.36) : deposit);
    lit += deposit * skin * (0.092 * stria + 0.018);
    lit += gleam * (vec3(0.12) + polish * deposit) * skin;
    lit += vec3(0.067, 0.126, 0.179) * glancing * glancing * (0.2 + grain);

    vec2 uv = worldPoint.xz;
    float waterPath = mix(0.51, 0.08, smoothstep(-11.0, 11.0, worldPoint.y));
    WaterLight water = sampleWaterLight(uv, waterPath, TIME);
    vec3 submerged = lit * water.transmission + vec3(0.004, 0.021, 0.049) * waterPath;
    vec2 flow = uv * 0.0007 + vec2(0.004, -0.003) * TIME * layerAnimateSpeed;
    vec2 noise = vec2(texture(noiseTex1, flow).r, texture(noiseTex2, flow).r);
    ALBEDO = applyWaterHaze(submerged, 1.0, flow, flow.yx, noise);
}
