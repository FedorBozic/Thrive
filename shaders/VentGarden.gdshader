shader_type spatial;
render_mode unshaded, skip_vertex_transform, depth_draw_never;

#include "res://shaders/WaterLight.gdshaderinc"
#include "res://shaders/WaterHaze.gdshaderinc"
#include "res://shaders/VentMinerals.gdshaderinc"
#include "res://shaders/VentPlume.gdshaderinc"
#include "res://shaders/VentRelief.gdshaderinc"

uniform sampler2D bedMap : filter_linear, repeat_enable;

varying vec3 gardenPoint;
varying vec3 gardenNormal;
varying vec4 strand;
varying vec3 section;
varying float coverage;

// The rim is pinned at the swimming plane. Trail down the face until the bed falls
// away beneath the growth. Nearby folds share a slow eddy, with freer motion at the tips.
vec3 curtain(float t, float span, vec2 outward, float phase, float seed) {
    vec2 side = vec2(-outward.y, outward.x);
    float arc = t * (0.96 - 0.31 * t);
    float wave = 0.24 * sin(phase - 4.2 * t) + 0.095 * sin(phase * 1.25 + seed * 6.28 - 7.2 * t);
    float spread = 0.47 * (seed - 0.5) + 0.13 * sin(7.0 * t + 12.0 * seed);
    vec2 drift = outward * arc + side * (t * spread + t * t * wave);
    drift += vec2(0.15, -0.09) * t * t;
    return vec3(drift.x, -t * (0.43 + 0.35 * t), drift.y) * span;
}

void vertex() {
    // Rock instances are in the stage. The wall batch lives in the background viewport
    // and encodes absolute world XZ in the two horizontal axes of the plane.
    bool rock = INSTANCE_CUSTOM.w < 0.0;
    vec3 root = rock ? MODEL_MATRIX[3].xyz : vec3(MODELVIEW_MATRIX[3].x, 0.0, -MODELVIEW_MATRIX[3].y);
    vec3 axis = rock ? normalize(MODEL_MATRIX[0].xyz) :
        vec3(MODELVIEW_MATRIX[0].x, 0.0, -MODELVIEW_MATRIX[0].y);
    vec2 outward = axis.xz / max(0.001, length(axis.xz));
    vec2 offset = root.xz - worldPos;
    coverage = ventMatDetail(offset);
    if (rock) {
        coverage *= (1.0 - smoothstep(0.38, 0.84, axis.y)) * smoothstep(0.2, 0.6, length(axis.xz));
        coverage *= smoothstep(-9.0, -4.0, root.y) * (1.0 - smoothstep(1.0, 4.2, root.y));
    }

    if (coverage < 0.003) {
        POSITION = vec4(0.0, 0.0, 0.0, 1.0);
    } else {
        float t = 0.5 + 0.5 * VERTEX.y;
        float span = INSTANCE_CUSTOM.x;
        float seed = INSTANCE_CUSTOM.z;
        float kind = abs(INSTANCE_CUSTOM.w);
        float phase = TIME * layerAnimateSpeed * 2.17 + dot(root.xz, vec2(0.12, -0.095));
        vec3 path = curtain(t, span, outward, phase, seed);
        vec3 tangent = normalize(curtain(t + 0.01, span, outward, phase, seed) - path);
        vec3 side = normalize(vec3(-tangent.z, 0.0, tangent.x));
        vec3 face = cross(side, tangent);
        float width = INSTANCE_CUSTOM.y;
        float taperFactor = (1.0 - 0.34 * t) * (1.0 - smoothstep(0.945, 1.0, t));
        float bud = sqrt(max(0.0, 1.0 - pow(abs(t - 0.83) / 0.118, 2.0)));
        float swell = 1.0 + 0.23 * sin( 19.0 * t + 21.0 * seed);
        if (kind > 2.5)
            swell += 6.8 * bud;
        float flattening = kind == 2.0 ? 0.29 : 1.0;
        vec3 ring = side * VERTEX.x + face * (VERTEX.z * flattening);
        gardenNormal = side * (VERTEX.x * flattening) + face * VERTEX.z;
        gardenPoint = root + path + ring * width * taperFactor * swell;
        strand = vec4(t, span, seed, INSTANCE_CUSTOM.w);
        section = vec3(VERTEX.xz, bud);
        if (rock) {
            POSITION = PROJECTION_MATRIX * VIEW_MATRIX * vec4(gardenPoint, 1.0);
        } else {
            vec2 p = root.xz + path.xz;
            vec2 uv = p / 256.0 + 0.5 / vec2(textureSize(bedMap, 0));
            float bed = textureLod(bedMap, uv, 0.0).r;
            float floorY = bedLevel(bed - bedDistance, faultHeight(p)) + bedDistance - 15.0;
            float lift = floorY + 0.22 - path.y;
            gardenPoint.y += 0.5 * (lift + sqrt(lift * lift + 0.32));
            vec2 delta = gardenPoint.xz - worldPos;
            vec3 point = vec3(delta.x, -delta.y, gardenPoint.y + 15.0 - bedDistance);
            POSITION = projectBed(point, PROJECTION_MATRIX);
        }
    }
}

void fragment() {
    float t = strand.x;
    float seed = strand.z;
    float kind = abs(strand.w);
    float width = section.x;
    float along = t * strand.y;
    vec2 uv = vec2(width, along) + seed * vec2(5.6, 11.4);
    float grain = texture(detailNoise, uv * vec2(0.066, 0.13)).r;
    float fold = texture(detailNoise, uv * vec2(0.022, 0.038)).r;
    vec3 n = normalize(gardenNormal);
    vec3 eye = normalize(vec3(worldPos.x, bedDistance - 15.0, worldPos.y) - gardenPoint);
    float rim = pow(1.0 - clamp(dot(n, eye), 0.0, 1.0), 2.0);
    float light = max(0.0, dot(n, VENT_KEY));
    float gleam = pow(max(0.0, dot(n, normalize(eye + VENT_KEY))), 14.0);
    vec3 pigment = max(COLOR.rgb, vec3(0.035));
    vec3 shell = mix(vec3(0.20, 0.76, 0.88), sqrt(pigment), 0.37);
    float chamber = along / (0.39 * max(1.0, COLOR.a * 4.0)) + 0.24 * fold;
    float walls = smoothstep(0.32, 0.49, abs(fract(chamber) - 0.5));
    walls *= 1.0 - smoothstep(0.14, 0.62, fwidth(chamber));
    float opacity = 0.45 + 0.18 * rim + 0.20 * grain;
    float spot = smoothstep(0.39, 0.81, grain);
    float trace = walls;
    vec3 body = pigment * (0.037 + 0.25 * spot) + shell * (0.086 + 0.19 * walls);
    if (kind > 1.5) {
        // Stagger small colonies within the wider sheets and the swollen distal pockets.
        vec2 q = vec2(width * (kind > 2.5 ? 2.75 : 1.9), chamber) + 0.44 * vec2(fold, grain);
        q.x += 0.5 * floor(q.y);
        float d = length(fract(q) - 0.5);
        float film = 1.0 - smoothstep(0.29, 0.44, d);
        float edge = 1.0 - smoothstep(0.0, 0.14, abs(d - 0.32));
        float cluster = kind > 2.5 ? section.z : smoothstep(0.31, 0.67, fold);
        trace = mix(walls, edge, cluster);
        body = mix(body * 0.34, pigment * (0.11 + 0.32 * spot) * film + shell * (0.075 + 0.34 * edge), cluster);
        opacity = 0.13 + 0.17 * grain + 0.22 * rim + cluster * (0.21 + 0.26 * film);
    }

    if (wireframeMode) {
        ALBEDO = shell * (0.012 + 0.18 * rim + 0.088 * trace) * (0.55 + 0.45 * spot);
        opacity *= 0.62;
    } else {
        vec3 colour = body * (0.43 + 0.74 * light) + shell * (0.32 * rim + 0.40 * gleam);
        colour *= 0.65 + 0.46 * smoothstep(0.02, 0.37, t);
        float depth = clamp(-gardenPoint.y / 15.0, 0.0, 1.0);
        WaterLight water = sampleWaterLight(gardenPoint.xz, depth, TIME);
        colour *= water.transmission * matTransmission(depth);
        float drift = TIME * layerAnimateSpeed;
        vec2 slope = (1.0 - 2.0 * SCREEN_UV) * vec2(VIEWPORT_SIZE.x / VIEWPORT_SIZE.y, 1.0);
        VentSite plume = nearestVent(worldPos - slope * (bedDistance - PLUME_BASE));
        colour = ventPlume(colour, plume, slope, drift, 15.0 + gardenPoint.y - PLUME_BASE);
        vec2 flow = gardenPoint.xz * 0.0007 + drift * vec2(0.004, -0.003);
        ALBEDO = applyWaterHaze(colour, 0.0, flow, flow.yx, vec2(seed));
    }
    ALPHA = opacity * coverage;
}
