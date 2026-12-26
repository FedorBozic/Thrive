shader_type spatial;
render_mode unshaded, skip_vertex_transform, cull_back, depth_draw_always;

#include "res://shaders/WaterLight.gdshaderinc"
#include "res://shaders/WaterHaze.gdshaderinc"

uniform sampler2D detailNoise : filter_linear_mipmap, repeat_enable;
uniform sampler2D stoneNormal : hint_normal, filter_linear_mipmap, repeat_enable;
uniform vec2 cameraXZ;
uniform float cameraHeight;

varying vec3 stone;
varying vec3 slope;
varying vec2 occlusion;
varying vec2 exposure;
varying flat float overhead;
varying flat float slab;

// Steep flakes need grain along their walls as well as their tops. Blend the three
// projections using the continuous mesh normals to avoid a seam along each bevel.
float mineralNoise(vec3 point, vec3 weights) {
    return dot(weights, vec3(texture(detailNoise, point.zy).r, texture(detailNoise, point.xz).r,
        texture(detailNoise, point.xy).r));
}

// Orient the tangent-space slopes from each face of the rock in world space.
// The green component points against the texture's increasing V direction.
vec3 stoneGrain(vec3 point, vec3 weights) {
    vec2 wallX = texture(stoneNormal, point.zy).rg * 2.0 - 1.0;
    vec2 top = texture(stoneNormal, point.xz).rg * 2.0 - 1.0;
    vec2 wallZ = texture(stoneNormal, point.xy).rg * 2.0 - 1.0;
    return vec3(0.0, -wallX.y, wallX.x) * weights.x + vec3(top.x, 0.0, -top.y) * weights.y +
        vec3(wallZ.x, -wallZ.y, 0.0) * weights.z;
}

// Approximate the bright opening in the sky above the pools and the dark horizon
// between them. Reflections follow the compressed view of the above-water relief.
vec3 filmReflection(vec3 normal, vec3 eye, vec3 sun, float wet, float polish, float shade) {
    vec3 ray = reflect(-eye, normal);
    float horizon = smoothstep(0.01, 0.32, ray.y);
    float fresnel = 0.025 + 0.65 * pow(1.0 - clamp(dot(eye, normal), 0.0, 1.0), 5.0);
    float opening = smoothstep(0.52, 0.94, dot(ray, normalize(vec3(-0.47, 0.64, -0.76))));
    vec3 sky = vec3(0.23, 0.49, 0.73) + opening * vec3(4.6, 5.6, 6.4);
    vec3 pool = vec3(0.06, 0.20, 0.24) * (1.0 - smoothstep(0.0, 0.70, abs(ray.y + 0.28)));
    float gloss = pow(max(0.0, dot(ray, sun)), mix(10.0, 56.0, polish));
    vec3 reflection = fresnel * mix(pool, sky, horizon) * (0.27 + 0.8 * polish);
    reflection += vec3(1.0, 0.97, 0.92) * gloss * (0.06 + 1.1 * polish * polish);
    return reflection * wet * (1.0 - 0.86 * shade);
}

void vertex() {
    vec3 view = (MODELVIEW_MATRIX * vec4(VERTEX, 1.0)).xyz;
    vec2 p = cameraXZ + vec2(view.x, -view.y);
    overhead = step(32.0, UV.y);
    slab = step(UV.y, -32.0);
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
    if (height > 0.0 && overhead < 0.5) {
        // Look across the raised beds from the south. Constrain their projected displacement
        // by the bank width so the rim stays fixed and a tall stack cannot cover a small cell.
        vec2 shift = height * (vec2(-0.09, 0.64) + 0.24 * view.xy / cameraHeight);
        float room = max(0.0, exposure.x - 1.2) * 0.68;
        view.xy += shift * room * inversesqrt(dot(shift, shift) + room * room + 0.001);
        view.z = -cameraHeight;
    }
    VERTEX = view;
    vec4 clip = PROJECTION_MATRIX * vec4(view, 1.0);
    // Preserve depth ordering within the bed, behind the cells and in front of the backdrop.
    vec4 proxy = PROJECTION_MATRIX * vec4(0.0, 0.0, -cameraHeight - 8.0 + height * 0.39, 1.0);
    clip.z = clip.w * proxy.z / proxy.w;
    POSITION = clip;
}

void fragment() {
    float edge = exposure.x;
    float arch = exposure.y + 2.8 * (texture(detailNoise, stone.xz * 0.007).r - 0.5);
    if (overhead > 0.5 && arch < 0.0)
        discard;

    // Follow the waterline of the physical bank. Spray wets the rock above it.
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
    vec3 weights = slope * slope;
    weights *= weights;
    weights /= max(0.0001, dot(weights, vec3(1.0)));
    vec3 face = vec3(rockPoint.x, stone.y, rockPoint.y) + 2.1 * vec3(slate, block - slate, block);
    float weather = mineralNoise(face * 0.0067, weights);
    float grain = mineralNoise(face * 0.028 + 0.063 * weather, weights);
    float grit = mineralNoise(face * 0.15 + 0.09 * vec3(grain, weather - grain, weather), weights);
    float fold = dot(rockPoint, vec2(0.31, -0.53)) + stone.y * 2.4 + 7.0 * block + 2.0 * weather + 0.49 * grain;
    fold += (1.0 - water) * (stone.y * 4.8 + 9.0 * slate + 3.0 * weather + 1.2 * grain);
    float layers = 0.5 + 0.5 * sin(fold + 0.55 * sin(2.7 * fold));
    vec2 fault = face.xz + stone.y * vec2(0.19, 0.16);
    float seam = abs(texture(detailNoise, fault * 0.0037 + vec2(0.4, 0.18)).r + 0.09 * grain - 0.55);
    float fracture = (1.0 - smoothstep(0.002, 0.011 + 0.3 * fwidth(seam), seam)) *
        smoothstep(0.17, 0.50, grain + 0.19 * (weather - 0.5));
    float vein = smoothstep(0.80, 0.98, layers) * smoothstep(0.37, 0.70, 0.55 * weather + 0.45 * grit) *
        (1.0 - smoothstep(0.8, 3.2, fwidth(fold)));
    float stain = smoothstep(0.29, 0.71, 0.53 * block + 0.28 * weather + 0.19 * grain);
    vec3 rock = mix(vec3(0.042, 0.044, 0.043), vec3(0.33, 0.267, 0.18), stain);
    rock = mix(rock, vec3(0.048, 0.059, 0.067), 0.87 * smoothstep(0.35, 0.71, slate - 0.08 * weather));
    rock *= (0.09 + grain * 0.67 + grit * 0.76 + layers * 0.14) * (1.0 - 0.73 * fracture);
    rock += vec3(0.10, 0.088, 0.066) * vein;

    // Measure the grain along the actual surface. An XZ gradient becomes singular on
    // vertical faces. Round the shoulders but keep the chipped edges below the lip.
    float rough = 0.37 * weather + 0.074 * grain + 0.014 * grit + 0.011 * layers +
        0.029 * smoothstep(0.0, 0.02, seam);
    vec3 dx = dFdx(stone);
    vec3 dy = dFdy(stone);
    vec3 faceNormal = normalize(cross(dy, dx));
    faceNormal *= dot(faceNormal, slope) < 0.0 ? -1.0 : 1.0;
    float chip = 1.0 - smoothstep(0.48, 0.86, occlusion.x);
    vec3 surface = normalize(mix(slope, faceNormal, (0.09 + 0.40 * chip) * slab));
    vec3 r1 = cross(dy, surface);
    vec3 r2 = cross(surface, dx);
    float area = dot(dx, r1);
    vec3 bump = (r1 * dFdx(rough) + r2 * dFdy(rough)) * (sign(area) / max(0.000001, abs(area)));
    float slopeDetail = mix(0.36, 1.0, smoothstep(0.0, 0.62, surface.y));

    // Where the smoothed normal turns across a steep facet, give the actual plane
    // enough weight to keep pits from stretching into lines down the side of a slab.
    vec3 orientation = mix(weights, faceNormal * faceNormal, 0.42 * slab);
    vec3 coarse = stoneGrain(face * vec3(0.032, 0.051, 0.054) + 0.012 * weather, orientation);
    vec3 fine = stoneGrain(face * 0.16 + 0.045 * vec3(grain, weather, grain - weather), orientation);
    vec3 relief = slopeDetail * bump / (1.0 + length(bump));
    vec3 n = normalize(surface - relief + (coarse + 0.72 * fine) * mix(0.83, 0.22, water));
    vec3 sun = normalize(vec3(-0.76, 0.64, -0.46));
    float shade = smoothstep(-0.92, 0.8, occlusion.x);
    float ambient = 1.0 - 0.43 * smoothstep(0.0, 0.54, occlusion.y);
    if (slab > 0.5) {
        ambient = smoothstep(0.0, 0.95, occlusion.x) * 0.84 + 0.16;
        shade = 1.0 - ambient;
        rock *= 0.84 + 0.57 * (exposure.y + 64.0);
    }
    float lit = max(0.0, dot(n, sun)) * (1.0 - 0.87 * shade);
    float sky = 0.44 + 0.56 * max(0.0, n.y);

    // Spray darkens the ledge. Water lingers in pits and on upward-facing surfaces,
    // with a thinner film on high, steep faces. The meniscus follows the swimming cut.
    float level = edge + 0.56 * (grain - 0.5) + 0.35 * swell.x;
    float spray = 1.0 - smoothstep(0.5, 6.2, stone.y + 2.1 * (grain - 0.5));
    float retained = smoothstep(0.24, 0.74, 0.48 * weather + 0.32 * grain + 0.2 * grit);
    float wet = clamp(0.38 + 0.31 * spray + 0.41 * retained + 0.19 * surface.y, 0.0, 1.0);
    float polish = smoothstep(0.23, 0.82, 0.30 * wet + 0.37 * grit + 0.33 * weather);
    float rim = (1.0 - overhead) * (1.0 - smoothstep(0.025, 0.22, abs(level)));
    float foam = (1.0 - smoothstep(0.21, 0.96, abs(level + 0.25))) * smoothstep(0.54, 0.72, grit + 0.23 * swell.y);
    float filterWidth = fwidth(p.y);
    vec3 colour = vec3(0.0);
    if (water < 1.0) {
        vec2 view = (cameraXZ - p) / max(1.0, cameraHeight);
        vec3 eye = normalize(vec3(0.09 + 0.31 * view.x, 1.0, 0.46 + 0.31 * view.y));
        vec3 diffuse = rock * (vec3(0.21, 0.26, 0.32) * sky + vec3(1.10, 1.02, 0.95) * lit);
        diffuse *= mix(0.70, 1.0, max(slab, overhead)) * (1.0 - 0.79 * wet);

        // A film of water fills the finest pores. Broaden the reflection as the pits
        // become smaller than a pixel and suppress it in the cutaway above a swimmer.
        float distant = smoothstep(0.045, 0.20, filterWidth);
        vec3 filmNormal = normalize(surface - 0.36 * relief +
            (0.56 * coarse + 0.64 * fine) * (1.0 - 0.39 * polish));
        vec3 film = filmReflection(filmNormal, eye, sun, wet, polish * (1.0 - 0.34 * distant), shade);
        float exposed = 1.0 - overhead * (1.0 - smoothstep(0.0, 1.4, edge));
        exposed *= 1.0 - 0.74 * smoothstep(0.03, 0.88, occlusion.y);
        float flecks = max(0.1, 0.56 + 0.87 * grit + 0.84 * dot(fine, sun));
        diffuse += vec3(0.25, 0.13, 0.05) * smoothstep(0.69, 0.85, grit + 0.08 * grain) * lit;
        film *= 0.86 + 0.42 * smoothstep(0.27, 0.68, grain + dot(fine, sun));
        colour = ambient * (diffuse * flecks + film * exposed * (1.0 - 0.77 * fracture));
    }
    if (water > 0.0) {
        WaterLight light = sampleWaterLight(p, 0.26 + depth * 0.10, TIME);
        float focus = light.caustics * (1.0 - 0.58 * smoothstep(0.06, 0.22, filterWidth));
        vec3 submerged = rock * mix(vec3(0.52, 0.84, 0.75), vec3(0.16, 0.48, 0.54), deep);
        submerged *= ambient * (0.21 + 0.32 * sky + 0.91 * lit + 0.32 * light.shafts);
        submerged += (vec3(0.14, 0.24, 0.23) + rock) * focus * (0.42 + 1.64 * lit);
        submerged *= light.transmission;
        submerged += mix(vec3(0.003, 0.072, 0.066), vec3(0.004, 0.060, 0.093), deep);
        submerged *= 1.0 - 0.51 * shade;
        submerged = mix(submerged, submerged * (vec3(0.30) + plankton.rgb), 0.83 * plankton.a);
        colour = mix(colour, submerged, water);
    }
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
