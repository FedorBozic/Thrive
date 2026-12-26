shader_type spatial;
render_mode unshaded, skip_vertex_transform, cull_disabled, depth_draw_always;

#include "res://shaders/WaterLight.gdshaderinc"
#include "res://shaders/WaterHaze.gdshaderinc"

uniform sampler2D detailNoise : filter_linear_mipmap, repeat_enable;
uniform sampler2D poolBanks : filter_linear, repeat_disable;
uniform vec3 poolOrigin;
uniform vec2 cameraXZ;
uniform float cameraHeight;

#include "res://shaders/TidePoolSurf.gdshaderinc"

varying vec3 surface;
varying vec2 flow;
varying float breaking;
varying float lipDistance;

// Sweep the profile along the front. Its top rolls forward, turns back under
// itself and joins the trough. A height field cannot show the inside of the curl.
vec2 section(float t, vec2 a, vec2 b, vec2 c, vec2 d) {
    float s = 1.0 - t;
    return s * s * (s * a + 3.0 * t * b) + t * t * (3.0 * s * c + t * d);
}

vec2 profile(float row, vec2 tip) {
    vec2 top = vec2(-2.6, 1.0);
    vec2 foot = vec2(3.7, 0.06);
    if (row < 1.0)
        return section(row, vec2(-24.0, 0.0), vec2(-15.0, 0.0), vec2(-8.0, 1.0), top);
    if (row < 2.0)
        return section(row - 1.0, top, vec2(-0.3, 1.0), tip + vec2(1.2, 0.19), tip);
    if (row < 3.0)
        return section(row - 2.0, tip, vec2(-2.4, 0.77), vec2(-1.4, 0.19), foot);
    return section(row - 3.0, foot, vec2(6.0, 0.0), vec2(9.0, 0.0), vec2(12.0, 0.0));
}

vec2 bankAndRoof(vec2 p) {
    vec2 uv = ((p - poolOrigin.xy) / poolOrigin.z + 0.5) / vec2(textureSize(poolBanks, 0));
    return textureLod(poolBanks, uv, 0.0).rg;
}

void vertex() {
    float wave;
    float seconds = TIME * layerAnimateSpeed * 2.5;
    float distance = SURF_SPEED * surfAge(cameraXZ, seconds, wave);
    float aspect = VIEWPORT_SIZE.x / VIEWPORT_SIZE.y;
    float reach = cameraHeight * (aspect * SURF_DIRECTION.x + SURF_DIRECTION.y);
    POSITION = vec4(2.0, 2.0, 2.0, 1.0);
    // Allow for the offset between neighbouring peaks and the long back of a high wave.
    if (layerAnimateSpeed > 0.0 && poolOrigin.z > 0.0 && abs(distance) < reach + 104.0) {
        // Snap columns to world coordinates so a pan never resamples the curl.
        vec2 across = vec2(SURF_DIRECTION.y, -SURF_DIRECTION.x);
        vec2 centre = surfCoordinates(cameraXZ);
        float extent = cameraHeight * (aspect * across.x - across.y) + 16.0;
        float spacing = max(0.5, extent / 384.0);
        float column = (floor(centre.x / spacing) + (UV.x - 0.5) * 768.0) * spacing;
        vec2 front = vec2(column, centre.y + distance);
        // Filter the impact times over a few units of crest. Small variations
        // break up the foam without pulling the whole sheet into spikes.
        float surge;
        front.y -= SURF_SPEED * surfDelay(front, wave, 0.0, 11.0, surge);
        vec2 crest = (across * front.x + SURF_DIRECTION * front.y) / dot(SURF_DIRECTION, SURF_DIRECTION);
        float shelter = 0.5 * (surfShelter(crest) + surfShelter(crest - SURF_DIRECTION * 5.0));
        crest -= SURF_DIRECTION * (SURF_SPEED * SURF_SHELTER_DELAY * shelter);

        // The lip pitches forward as it shoals, then collapses into the existing
        // run-up. Neighbouring sections of the same wave can break at different times.
        float shore = smoothstep(0.22, 0.62, bankAndRoof(crest + 4.0 * SURF_DIRECTION).r);
        float swell = surfNoise(front * vec2(0.0021, 0.0011), 0.013);
        float chop = surfNoise(front * vec2(0.012, 0.0036), 0.035) - 0.5;
        float pitch = 0.18 * sin(front.y * 0.12 + 0.18 * column + 3.6 * swell);
        breaking = smoothstep(0.37, 0.93, swell + 0.49 * shore + 0.23 * chop + pitch + 0.21 * surge);
        float height = (5.8 + 5.8 * surge + 1.9 * shore) *
            (0.69 + 0.62 * swell + 0.24 * chop) * (1.0 - 0.63 * shelter);
        float toss = surfNoise(front * vec2(0.057, 0.008), 0.032) - 0.5;
        vec2 tip = vec2(-0.82 + 2.9 * breaking + 1.75 * toss, 0.91 - 0.73 * breaking);
        vec2 curve = profile(UV.y * 4.0, tip);
        float width = 1.12 + 0.62 * surge + 0.21 * swell;
        curve.x *= width;
        tip.x *= width;
        lipDistance = dot(curve - tip, vec2(1.0, -0.61 * height));
        vec2 p = crest + SURF_DIRECTION * curve.x;
        float rise = height * curve.y;
        surface = vec3(p.x, rise, p.y);
        flow = vec2(column + wave * SURF_WAVE_OFFSET,
            dot(p, SURF_DIRECTION) - (centre.y + distance) * 0.69 - 0.38 * rise);

        // Look across the crest from the same angle as the banks. Compress the
        // perspective at close zoom so a tall crest cannot reach the camera.
        vec2 pos = p - cameraXZ - rise * vec2(0.09, 0.64);
        float relief = min(0.18 * rise, 0.21 * cameraHeight);
        vec4 clip = PROJECTION_MATRIX * vec4(pos.x, -pos.y, -cameraHeight + relief, 1.0);
        // Use the bed's depth scale so the lip occludes the hollow, with spray above both.
        vec4 proxy = PROJECTION_MATRIX * vec4(0.0, 0.0, -cameraHeight - 8.0 + 0.39 * rise, 1.0);
        clip.z = clip.w * proxy.z / proxy.w;
        POSITION = clip;
    }
}

void fragment() {
    vec3 normal = normalize(cross(dFdy(surface), dFdx(surface)));
    vec2 view = (surface.xz - cameraXZ) / cameraHeight;
    vec3 eye = normalize(vec3(0.09 - 0.18 * view.x, 1.0, 0.64 - 0.18 * view.y));
    normal *= dot(normal, eye) < 0.0 ? -1.0 : 1.0;
    vec2 bank = bankAndRoof(surface.xz);
    float open = (1.0 - smoothstep(0.48, 0.64, bank.r)) * (1.0 - smoothstep(0.36, 0.50, bank.g));
    if (open < 0.002)
        discard;

    float pixel = 2.0 * cameraHeight / VIEWPORT_SIZE.y;
    float foam = breakerFoam(flow, pixel);
    float ripple = surfNoise(flow * vec2(0.046, 0.086), pixel * 0.086) - 0.5;
    vec2 spray = flow + vec2(0.31 * ripple, surface.y * 0.16 + 0.56 * foam);
    float froth = surfNoise(spray * 0.17, max(0.011, pixel * 0.17));
    float specks = surfNoise(spray * 0.43 + 0.1 * froth, max(0.025, pixel * 0.43));
    vec3 n = normalize(normal + vec3(ripple, froth - 0.5, foam - 0.5) * 0.66);
    vec3 sun = normalize(vec3(-0.76, 0.64, -0.46));
    vec3 ray = reflect(-eye, n);
    float glint = pow(max(0.0, dot(ray, sun)), 62.0);
    float fresnel = 0.045 + 0.64 * pow(1.0 - clamp(dot(n, eye), 0.0, 1.0), 4.0);
    float row = UV.y * 4.0;
    float hollow = smoothstep(1.55, 2.14, row) * (1.0 - smoothstep(2.64, 3.27, row));
    float light = smoothstep(0.0, 6.6, surface.y) * (0.34 + 0.62 * ripple + 0.7 * max(0.0, dot(sun, n)));
    vec3 water = mix(POOL_TROUGH, POOL_WASH, light);
    water *= mix(vec3(1.0), 0.30 + plankton.rgb, 0.64 * plankton.a);
    water += POOL_SKY * fresnel + vec3(0.94, 0.93, 0.89) * glint;
    // Sunlight through the thin crest. The thicker hollow below receives much less.
    water += vec3(0.084, 0.116, 0.073) * smoothstep(0.34, 0.89, row) * (1.0 - smoothstep(0.90, 1.58, row)) *
        (0.67 + ripple) * (1.0 - 0.54 * max(plankton.a, ironPrecipitate));
    water *= 1.0 - 0.72 * hollow;

    // Tear holes in the falling sheet and throw flecks of foam out across its shadow.
    float lace = smoothstep(0.19, 0.84, foam + 0.63 * (froth - 0.5) + 0.42 * (specks - 0.5));
    float fringe = lipDistance + 2.6 * (0.5 - lace) + 1.4 * ripple;
    float cap = smoothstep(-9.0, -1.4, fringe + 3.4 * foam) * (1.0 - smoothstep(1.84, 2.35, row));
    float white = cap * (0.36 + 1.07 * lace) * (0.77 + 0.68 * breaking);
    white += (1.0 - cap) * (1.0 - hollow) * pow(lace, 2.0) * (0.58 + 0.34 * breaking);
    float burst = 1.0 - smoothstep(0.0, 2.1 + 5.6 * breaking, abs(fringe));
    white += burst * (0.32 + 0.96 * lace) * (0.58 + 0.67 * breaking);
    vec3 bubbles = POOL_FOAM * (0.28 + 0.56 * max(0.0, dot(sun, n)) + 0.55 * froth + 0.4 * specks);
    vec3 colour = mix(water, bubbles, min(1.0, white));
    float fade = smoothstep(0.0, 0.84, row) * (1.0 - smoothstep(2.84, 3.92, row));
    float holes = smoothstep(-2.8, -0.12, lipDistance + 1.46 * (0.52 - lace));
    fade *= 1.0 - holes * (1.0 - smoothstep(2.05, 2.45, row));
    if (fade < 0.01)
        discard;
    float glare = smoothstep(0.05, 0.52, length(view));
    ALBEDO = colour * LightInfluence(lightLevel);
    ALPHA = open * fade * (0.54 + 0.46 * glare) * min(1.0, 0.67 + 0.48 * white + 0.18 * hollow);
}
