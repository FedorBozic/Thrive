shader_type spatial;
render_mode unshaded, skip_vertex_transform, cull_disabled, depth_draw_always;

#include "res://shaders/WaterLight.gdshaderinc"
#include "res://shaders/WaterHaze.gdshaderinc"

uniform sampler2D detailNoise : filter_linear_mipmap, repeat_enable;
uniform vec2 cameraXZ;
uniform float cameraHeight;

varying vec3 stone;
varying vec3 slope;
varying vec2 occlusion;
varying vec2 exposure;
varying flat float overhead;

void vertex() {
    vec3 view = (MODELVIEW_MATRIX * vec4(VERTEX, 1.0)).xyz;
    vec2 p = cameraXZ + vec2(view.x, -view.y);
    overhead = step(32.0, UV.y);
    exposure = UV - vec2(0.0, 64.0 * overhead);
    float height = VERTEX.y;
    stone = vec3(p.x, height, p.y);
    slope = NORMAL;
    occlusion = UV2;

    // Keep the swimming cut exactly in the camera's play plane, even on an oblique ray.
    // Compress steep relief near the screen edge so it cannot hide a narrow waterway.
    float relief = max(0.0, abs(exposure.x) - 1.7) * 0.37;
    float limit = min(0.42 * cameraHeight, relief * cameraHeight / max(1.0, length(view.xy)));
    view.z = -cameraHeight + height * limit * inversesqrt(height * height + limit * limit + 0.01);
    VERTEX = view;
    vec4 clip = PROJECTION_MATRIX * vec4(view, 1.0);
    // Preserve depth ordering within the bed, behind the cells and in front of the backdrop.
    vec4 proxy = PROJECTION_MATRIX * vec4(0.0, 0.0, -cameraHeight - 8.0 + height * 0.55, 1.0);
    clip.z = clip.w * proxy.z / proxy.w;
    POSITION = clip;
}

void fragment() {
    float edge = exposure.x;
    float arch = exposure.y + 2.8 * (texture(detailNoise, stone.xz * 0.007).r - 0.5);
    if (overhead > 0.5 && arch < 0.0)
        discard;

    // Follow the waterline of the physical bank. A thin wet band reaches just above the water.
    float water = (1.0 - overhead) * (1.0 - smoothstep(-0.45, 0.05, edge));
    float depth = max(0.0, -stone.y);
    float deep = smoothstep(0.5, 10.0, depth);
    float shadow = smoothstep(-3.5, 1.5, arch) * (1.0 - overhead) * (1.0 - smoothstep(0.0, 2.0, edge));
    vec2 p = stone.xz;
    float drift = TIME * layerAnimateSpeed;
    vec2 swell = vec2(texture(noiseTex1, p * 0.018 + drift * 0.024).r,
        texture(noiseTex2, p.yx * 0.023 - drift * 0.019).r) - 0.5;
    vec2 rockPoint = p + swell * water * (0.15 + 0.4 * deep);

    // Carry the same folded and fractured rock from the dry crown down into the lagoon.
    // Warp the finer scales by the larger ones to break up repetitions over broad floors.
    float block = texture(detailNoise, rockPoint * vec2(0.0016, 0.0031)).r;
    float slate = texture(detailNoise, rockPoint * 0.00089 + vec2(0.36, 0.75)).r;
    vec2 face = rockPoint + stone.y * vec2(0.19, 0.16) + 2.1 * vec2(slate, block);
    float weather = texture(detailNoise, face * 0.0067).r;
    vec2 grainUV = mat2(vec2(0.024, 0.014), vec2(-0.014, 0.024)) * face + 0.063 * weather;
    float grain = texture(detailNoise, grainUV).r;
    float grit = texture(detailNoise, face * 0.15 + 0.09 * vec2(grain, weather)).r;
    float fold = dot(rockPoint, vec2(0.31, -0.53)) + stone.y * 2.4 + 7.0 * block + 2.0 * weather + 0.49 * grain;
    float layers = 0.5 + 0.5 * sin(fold + 0.55 * sin(2.7 * fold));
    float seam = abs(texture(detailNoise, face * 0.0037 + vec2(0.4, 0.18)).r + 0.09 * grain - 0.55);
    float fracture = 1.0 - smoothstep(0.003, 0.018 + 0.35 * fwidth(seam), seam);
    float vein = smoothstep(0.78, 0.97, layers) * smoothstep(0.36, 0.63, weather);
    float stain = smoothstep(0.29, 0.71, 0.53 * block + 0.28 * weather + 0.19 * grain);
    vec3 rock = mix(vec3(0.091, 0.071, 0.052), vec3(0.49, 0.285, 0.143), stain);
    rock = mix(rock, vec3(0.078, 0.098, 0.114), 0.81 * smoothstep(0.33, 0.64, slate - 0.08 * weather));
    rock *= (0.46 + grain * 0.56 + grit * 0.36 + layers * 0.19) * (1.0 - 0.71 * fracture);
    rock += vec3(0.20, 0.17, 0.108) * vein;

    // Interpolate the mesh normal across facets. Only the mineral grain contributes a fine
    // perturbation, in world units so the surface doesn't acquire a lighting grid at close zoom.
    float rough = 0.49 * weather + 0.105 * grain + 0.019 * grit + 0.033 * layers - 0.058 * fracture;
    vec2 dx = dFdx(p);
    vec2 dy = dFdy(p);
    float area = dx.x * dy.y - dy.x * dx.y;
    vec2 bump = (dy.yx * dFdx(rough) - dx.yx * dFdy(rough)) * vec2(1.0, -1.0);
    bump *= sign(area) / max(0.000001, abs(area));
    vec3 n = normalize(slope - vec3(bump.x, 0.0, bump.y) / (1.0 + length(bump)));
    vec3 sun = normalize(vec3(-0.64, 0.76, -0.48));
    float shade = smoothstep(-0.92, 0.8, occlusion.x);
    float ambient = 1.0 - 0.43 * smoothstep(0.0, 0.54, occlusion.y);
    float lit = max(0.0, dot(n, sun)) * (1.0 - 0.87 * shade);
    float sky = 0.34 + 0.66 * n.y;

    // The crown receives direct sun and cool skylight. Darken the wet ledge and pick out
    // the meniscus without projecting underwater light or pigment onto the dry rock.
    float level = edge + 0.56 * (grain - 0.5) + 0.35 * swell.x;
    float damp = (1.0 - overhead) * (1.0 - smoothstep(0.52, 1.85, level));
    float rim = (1.0 - overhead) * (1.0 - smoothstep(0.025, 0.22, abs(level)));
    float foam = (1.0 - smoothstep(0.21, 0.96, abs(level + 0.25))) * smoothstep(0.54, 0.72, grit + 0.23 * swell.y);
    vec3 dry = rock * (vec3(0.27, 0.32, 0.40) * sky + vec3(1.32, 1.19, 0.96) * lit);
    dry *= ambient * (1.0 - 0.70 * damp);
    float gloss = pow(max(0.0, dot(n, normalize(sun + vec3(0, 1, 0)))), 32.0);
    dry += vec3(0.58, 0.76, 0.83) * gloss * damp * (1.0 - shade) * 0.35;

    WaterLight light = sampleWaterLight(p, 0.26 + depth * 0.10, TIME);
    float focus = light.caustics * (1.0 - 0.58 * smoothstep(0.06, 0.22, fwidth(p.y)));
    vec3 submerged = rock * mix(vec3(0.52, 0.84, 0.75), vec3(0.16, 0.48, 0.54), deep);
    submerged *= ambient * (0.21 + 0.32 * sky + 0.91 * lit + 0.32 * light.shafts);
    submerged += (vec3(0.14, 0.24, 0.23) + rock) * focus * (0.42 + 1.64 * lit);
    submerged *= light.transmission;
    submerged += mix(vec3(0.003, 0.072, 0.066), vec3(0.004, 0.060, 0.093), deep);
    submerged *= 1.0 - 0.51 * shade;
    submerged = mix(submerged, submerged * (vec3(0.30) + plankton.rgb), 0.83 * plankton.a);
    vec3 colour = mix(dry, submerged, water);
    colour += vec3(0.56, 0.72, 0.64) * (rim * (0.31 + grain) + 0.57 * foam * water) * (1.0 - 0.53 * shade);
    colour = mix(colour, vec3(0.005, 0.023, 0.035), 0.67 * shadow);

    // Retain part of the moving water column above the bed, including its suspended pigment.
    float alpha = 1.0 - water * (0.24 + 0.17 * deep + 0.32 * plankton.a) * (1.0 - 0.75 * shadow);
    if (overhead > 0.5) {
        // Peel back the centre over swimmers. Both buttresses and the shaded throat remain visible.
        float opening = smoothstep(-3.6, 0.8, edge);
        float reveal = smoothstep(5.0, 29.0, length(p - cameraXZ));
        float lip = 1.0 - smoothstep(0.2, 1.4, arch);
        alpha = mix(0.025 + 0.23 * reveal + 0.22 * lip, 1.0, opening);
        alpha *= 1.0 - smoothstep(0.15, 2.4, edge);
        colour *= 1.0 - 0.46 * lip;
    }
    ALBEDO = colour * LightInfluence(lightLevel);
    ALPHA = alpha;
}
