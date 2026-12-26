shader_type spatial;
render_mode unshaded, skip_vertex_transform, cull_back, depth_draw_always;

#include "res://shaders/WaterLight.gdshaderinc"
#include "res://shaders/WaterHaze.gdshaderinc"

uniform sampler2D detailNoise : filter_linear_mipmap, repeat_enable;
uniform sampler2D stoneNormal : hint_normal, filter_linear_mipmap, repeat_enable;
uniform sampler2D poolBanks : filter_linear, repeat_disable;
uniform vec3 poolOrigin;
uniform vec2 cameraXZ;
uniform float cameraHeight;
uniform bool raisedBreaker = false;

#include "res://shaders/TidePoolSurf.gdshaderinc"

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
    vec3 sky = POOL_SKY + opening * vec3(2.3, 2.5, 2.9);
    vec3 pool = POOL_WASH * (1.0 - smoothstep(0.0, 0.70, abs(ray.y + 0.28)));
    float gloss = pow(max(0.0, dot(ray, sun)), mix(10.0, 56.0, polish));
    vec3 reflection = fresnel * mix(pool, sky, horizon) * (0.27 + 0.8 * polish);
    reflection += vec3(1.0, 0.97, 0.92) * gloss * (0.06 + 0.65 * polish * polish);
    return reflection * wet * (1.0 - 0.86 * shade);
}

// Ripple slopes on the free surface. Shear the shorter wave trains over the swell and
// filter their peaks with distance. The long fronts travel faster than the small ripples.
vec2 rippleSlope(vec2 point, float drift, float pixel) {
    vec2 swell = vec2(textureLod(noiseTex1, point * 0.016 + drift * vec2(0.013, -0.019), 1.0).r,
        textureLod(noiseTex2, point.yx * 0.026 - drift * 0.017, 1.0).r) - 0.5;
    vec2 p = point + 2.6 * swell;
    vec2 wind = vec2(0.35, 0.94);
    vec2 crosswind = vec2(wind.y, -wind.x);
    vec2 flow = vec2(dot(p, crosswind), dot(p, wind));
    vec2 warp = sin(flow.yx * vec2(0.64, 0.83) + drift * vec2(0.62, -0.91));
    float broad = textureLod(detailNoise, flow * vec2(0.003, 0.010) - drift * vec2(0.005, 0.027), 3.0).r;
    vec2 crest = flow + 0.37 * warp + 0.78 * (broad - 0.5);
    float waves = textureLod(detailNoise, crest * vec2(0.008, 0.032) - drift * vec2(0.007, 0.062), 2.7).r;
    float crossing = textureLod(detailNoise, (p.yx - 0.32 * warp) * vec2(0.011, 0.025) + drift * 0.031, 2.5).r;
    float fine = textureLod(detailNoise, crest * vec2(0.023, 0.081) - drift * vec2(0.021, 0.093), 2.2).r;
    float chop = textureLod(detailNoise, (p - 0.4 * crest.yx) * 0.053 + drift * vec2(0.034, -0.052), 2.4).r;
    float distant = smoothstep(0.055, 0.21, pixel);
    return 0.23 * swell + wind * (0.65 * (broad - 0.5) + (0.60 - 0.27 * distant) * (waves - 0.5)) +
        vec2(0.59, -0.16) * (crossing - 0.5) + (1.0 - distant) *
        (wind * 0.40 * (fine - 0.5) + crosswind * 0.34 * (chop - 0.5));
}

// Sample the bank silhouette a short distance along the reflected ray at two heights.
// The filtered cut softens the reflected edge without shifting the actual waterline.
float bankReflection(vec2 uv, vec2 scale, vec3 ray) {
    vec2 along = ray.xz * scale / max(0.46, ray.y);
    float lip = textureLod(poolBanks, uv + 2.8 * along, 0.0).r;
    float ridge = textureLod(poolBanks, uv + 7.2 * along, 0.0).r;
    return max(smoothstep(0.47, 0.62, lip), smoothstep(0.54, 0.78, ridge));
}

// A ledge facing open water catches more wash than a sheltered crack. Look for
// deep water on any side of the ledge so opposite fronts cannot fill the passage.
float waveExposure(vec2 uv, vec2 scale) {
    vec2 span = scale * 4.5;
    float west = textureLod(poolBanks, uv - vec2(span.x, 0.0), 0.0).r;
    float east = textureLod(poolBanks, uv + vec2(span.x, 0.0), 0.0).r;
    float north = textureLod(poolBanks, uv - vec2(0.0, span.y), 0.0).r;
    float south = textureLod(poolBanks, uv + vec2(0.0, span.y), 0.0).r;
    return 1.0 - smoothstep(0.29, 0.47, min(min(west, east), min(north, south)));
}

// A moving wash trapped at the foot of the ledge. A broken front rolls back into
// the water, leaving small islands of froth where the rest of the film has drained.
float shoreFoam(vec2 point, vec2 ripple, float edge, float drift, float pixel, float exposed) {
    vec2 p = point + ripple * 0.42;
    float surge = textureLod(detailNoise, p * 0.004 + drift * vec2(0.004, -0.006), 2.0).r;
    vec2 shift = vec2(0.013, -0.009) * drift;
    float eddy = textureLod(detailNoise, p * 0.019 + shift, 1.8).r;
    vec2 q = p + 0.32 * (eddy - 0.5);
    float froth = textureLod(detailNoise, q * 0.077 - shift, max(1.0, log2(80.0 * pixel))).r;
    float bubbles = textureLod(detailNoise, q * 0.23 + shift * 1.8, max(0.0, log2(230.0 * pixel))).r;
    float splash = smoothstep(0.23, 0.77, surge + 0.19 * sin(2.7 * drift + 6.0 * eddy));
    float wash = (0.3 + 1.51 * splash) * (0.47 + eddy) * (0.23 + 0.77 * exposed);
    float reach = -edge + 0.68 * (froth - 0.5) + 0.35 * (bubbles - 0.5);
    float front = 1.0 - smoothstep(0.03, 0.21 + pixel, abs(reach - wash));
    float cover = 1.0 - smoothstep(0.04, wash + 0.33, reach);
    float lace = smoothstep(0.33, 0.62, 0.67 * froth + 0.58 * bubbles - 0.18 * eddy);
    return (cover + 0.45 * front) * (0.06 + 0.94 * lace) * (0.26 + 0.84 * splash) * (0.32 + 0.68 * exposed);
}

vec3 poolSurface(vec3 bed, vec2 point, vec2 view, float edge, float drift, float pixel) {
    vec2 ripple = rippleSlope(point, drift, pixel);
    vec3 normal = normalize(vec3(ripple.x, 1.0, ripple.y));
    vec3 eye = normalize(vec3(0.15 - 0.29 * view.x, 1.0, 0.46 - 0.29 * view.y));
    vec3 ray = reflect(-eye, normal);
    vec2 scale = 1.0 / (poolOrigin.z * vec2(textureSize(poolBanks, 0)));
    vec2 uv = (point - poolOrigin.xy + 0.5 * poolOrigin.z) * scale;
    float bank = bankReflection(uv, scale, ray);
    // Even looking straight down, tilted ripples catch strips of sky between the banks.
    // Leave the flatter patches clear so that the bed is visible through the reflection.
    float grazing = 1.0 - clamp(dot(normal, eye), 0.0, 1.0);
    float sheen = smoothstep(0.035, 0.16, dot(ripple, ripple) + 0.21 * grazing);
    float fresnel = 0.026 + 0.68 * pow(grazing, 4.0) + 0.13 * sheen;
    float opening = dot(ray, normalize(vec3(-0.47, 0.64, -0.76)));
    float cloud = textureLod(noiseTex1, ray.xz * 1.24 + 0.011 * drift, 3.0).r;
    vec3 sky = POOL_SKY + vec3(1.86, 2.22, 2.7) *
        smoothstep(0.82, 1.04, opening + 0.47 * (cloud - 0.5));
    float sun = max(0.0, dot(ray, normalize(vec3(-0.76, 0.64, -0.46))));
    float daylight = smoothstep(0.12, 0.93, lightLevel);
    float glint = (pow(sun, 420.0) + 0.13 * pow(sun, 44.0)) * daylight *
        (1.0 - 0.82 * smoothstep(0.05, 0.22, pixel));
    vec3 reflection = mix(sky, vec3(0.029, 0.022, 0.025), bank);

    // Keep glare low around the swimming target. The whole surface draws in the bed
    // pass so no distortion or foam is applied to the cells themselves.
    float strength = mix(0.34, 1.0, smoothstep(0.14, 0.92, length(view)));

    // Flat water transmits the bed. Steeper ripples pick up the cloud cover or the dark bank.
    vec3 colour = mix(bed, reflection, strength * fresnel);
    colour += vec3(1.0, 0.96, 0.87) * (strength * glint * (1.0 - bank));
    if (edge > -3.6) {
        float foam = shoreFoam(point, ripple, edge, drift, pixel, waveExposure(uv, scale));
        colour += POOL_FOAM * foam * 0.54;
    }
    return colour;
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

    // Dark, weathered crowns and a plum-black wet band above the waterline.
    // The same mineral seams continue into ochre and olive patches on the bed.
    float spray = 1.0 - smoothstep(0.5, 6.2, stone.y + 2.1 * (grain - 0.5));
    float mottling = 0.48 * weather + 0.32 * grain + 0.2 * grit;
    float stain = smoothstep(0.27, 0.73, 0.53 * block + 0.47 * mottling);
    vec3 bankRock = mix(vec3(0.029, 0.017, 0.024), vec3(0.31, 0.29, 0.25), stain * (1.0 - 0.74 * spray));
    float ochre = smoothstep(0.51, 0.69, block + 0.86 * (mottling - 0.5));
    float olive = smoothstep(0.56, 0.73, slate + 0.96 * (mottling - 0.5));
    vec3 bedRock = mix(vec3(0.092, 0.054, 0.055), vec3(0.30, 0.203, 0.056), ochre);
    bedRock = mix(bedRock, vec3(0.192, 0.187, 0.039), olive);
    bedRock = mix(bedRock, vec3(0.29, 0.246, 0.21), smoothstep(0.57, 0.71, mottling));
    // Let the warmer seams recede into quieter slate across the open lagoon.
    bedRock = mix(bedRock, vec3(0.086, 0.078, 0.073), (0.22 + 0.42 * deep) * smoothstep(5.0, 16.0, -edge));
    vec3 rock = mix(bankRock, bedRock, water);
    rock *= (grain * 0.72 + grit * 0.78 + layers * 0.14) * (1.0 - 0.73 * fracture);
    rock += vec3(0.14, 0.113, 0.105) * vein;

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
    float retained = smoothstep(0.24, 0.74, mottling);
    float wet = clamp(0.38 + 0.31 * spray + 0.41 * retained + 0.19 * surface.y, 0.0, 1.0);
    float polish = smoothstep(0.23, 0.82, 0.30 * wet + 0.37 * grit + 0.33 * weather);
    float rim = (1.0 - overhead) * (1.0 - smoothstep(0.025, 0.22, abs(level)));
    float filterWidth = fwidth(p.y);
    vec3 colour = vec3(0.0);
    if (water < 1.0) {
        vec2 view = (cameraXZ - p) / max(1.0, cameraHeight);
        vec3 eye = normalize(vec3(0.09 + 0.31 * view.x, 1.0, 0.46 + 0.31 * view.y));
        vec3 diffuse = rock * (vec3(0.25, 0.25, 0.27) * sky + vec3(1.02, 1.0, 0.96) * lit);
        diffuse *= mix(0.70, 1.0, max(slab, overhead)) * (1.0 - 0.71 * wet);

        // A film of water fills the finest pores. Broaden the reflection as the pits
        // become smaller than a pixel and suppress it in the cutaway above a swimmer.
        float distant = smoothstep(0.045, 0.20, filterWidth);
        vec3 filmNormal = normalize(surface - 0.36 * relief +
            (0.56 * coarse + 0.64 * fine) * (1.0 - 0.39 * polish));
        vec3 film = filmReflection(filmNormal, eye, sun, wet, polish * (1.0 - 0.34 * distant), shade);
        float exposed = 1.0 - overhead * (1.0 - smoothstep(0.0, 1.4, edge));
        exposed *= 1.0 - 0.74 * smoothstep(0.03, 0.88, occlusion.y);
        float flecks = max(0.1, 0.56 + 0.87 * grit + 0.84 * dot(fine, sun));
        diffuse += vec3(0.24, 0.18, 0.17) * smoothstep(0.69, 0.85, grit + 0.08 * grain) * lit;
        film *= 0.64 + 0.42 * smoothstep(0.27, 0.68, grain + dot(fine, sun));
        colour = ambient * (diffuse * flecks + film * exposed * (1.0 - 0.77 * fracture));
    }
    // Intersect the camera ray with the swimming plane. Ripples cross the
    // basin without bending around the underlying relief or sliding with zoom.
    vec2 ray = (SCREEN_UV * 2.0 - 1.0) * vec2(VIEWPORT_SIZE.x / VIEWPORT_SIZE.y, 1.0);
    vec2 point = cameraXZ + ray * cameraHeight;
    float pixel = 2.0 * cameraHeight / VIEWPORT_SIZE.y;
    if (water > 0.0) {
        WaterLight light = sampleWaterLight(p, 0.26 + depth * 0.10, TIME);
        float focus = light.caustics * (0.53 - 0.27 * smoothstep(0.06, 0.22, filterWidth));
        // The short path through a pool leaves the mineral colours visible. Let the
        // shared water transmission filter the light and deepen the cooler pockets.
        vec3 submerged = rock * mix(vec3(0.92, 0.87, 0.77), vec3(0.42, 0.54, 0.57), deep);
        submerged *= ambient * (0.14 + 0.22 * sky + 0.87 * lit + 0.32 * light.shafts);
        submerged += (vec3(0.14, 0.12, 0.085) + rock) * focus * (0.42 + 1.64 * lit);
        submerged *= light.transmission;
        submerged += vec3(0.025, 0.038, 0.046) * (1.0 - light.transmission);
        submerged *= 1.0 - 0.51 * shade;
        submerged = mix(submerged, submerged * (vec3(0.30) + plankton.rgb), 0.83 * plankton.a);

        vec3 waterTop = poolSurface(submerged, point, ray, edge, drift, pixel);
        submerged = mix(waterTop, submerged, shadow);
        colour = mix(colour, submerged, water);
    }
    // At night keep the rim and open water distinct from the black ledges.
    float daylight = smoothstep(0.0, 0.5, lightLevel);
    vec3 rimColour = mix(vec3(0.56, 0.72, 0.64), vec3(0.50, 0.38, 0.21), daylight);
    colour += rimColour * rim * (0.17 + 0.56 * grain) * (1.0 - 0.53 * shade);
    if (overhead < 0.5 && shadow < 1.0 && layerAnimateSpeed > 0.0) {
        // The background clock normally runs at 0.4. Keep surf in step with it.
        vec3 surf = breakingWave(colour, mix(p, point, water), max(0.0, stone.y), edge, surface, drift * 2.5,
            pixel, raisedBreaker);
        float glare = water * (1.0 - smoothstep(0.07, 0.63, length(ray)));
        colour = mix(colour, surf, (1.0 - shadow) * (1.0 - 0.42 * glare));
    }
    colour = mix(colour, vec3(0.012, 0.014, 0.019), 0.67 * shadow);

    // Alpha belongs to the bed. Clear daylight reveals the warm minerals. Bring
    // back the moving column at night or when sediment or a bloom obscures the rock.
    float suspension = max(ironPrecipitate, plankton.a);
    float clearColumn = mix(0.085 + 0.12 * deep, 0.025 + 0.07 * deep, daylight);
    float column = mix(clearColumn, 0.24 + 0.17 * deep, suspension) + 0.32 * plankton.a;
    float alpha = 1.0 - water * column * (1.0 - 0.75 * shadow);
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
