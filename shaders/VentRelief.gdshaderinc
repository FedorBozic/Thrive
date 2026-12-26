uniform vec2 worldPos;
uniform float bedDistance;

const mat2 MAT_ROTATION = mat2(vec2(0.8, -0.6), vec2(0.6, 0.8));
const float MAT_SIZE = 128.0;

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

// The cell models cover one repeat centred on the viewer. Transition to the
// painted mat before any instance wraps, or when the shelf is very far away.
float ventMatDetail(vec2 offset) {
    return (1.0 - smoothstep(42.0, 59.0, length(offset))) * (1.0 - smoothstep(48.0, 75.0, bedDistance));
}

// The same attenuation follows a mat as it recedes into the painted layer.
// Account for the water below the swimming plane and the longer oblique path.
float ventMatDistance(float level, vec2 slope) {
    float water = max(0.0, 15.0 - level) * mix(1.0, length(vec3(slope, 1.0)), 0.34);
    return smoothstep(8.5, 20.0, water + max(0.0, bedDistance - 19.0) * 0.13);
}

vec3 matTransmission(float distanceFade) {
    return mix(vec3(1.0), vec3(0.52, 0.59, 0.66), distanceFade);
}

float bedLevel(float level, float fault) {
    float relief = mix(0.47, 0.69, smoothstep(17.0, 60.0, bedDistance));
    level = mix(PLUME_BASE - bedDistance, level, relief);
    // Pin the rock-water intersection to the play plane at every zoom. Keep parallax below
    // the contact line and above the shadowed rim, without projecting rock over open water.
    float base = level + min(0.0, fault) * 15.0;
    float plane = 15.0 - bedDistance;
    float foot = smoothstep(0.0, faultLevel - 0.08, fault);
    float rise = min(10.0, 0.22 * max(0.0, -plane - 3.0));
    level = mix(base, plane, foot) + rise * smoothstep(faultLevel + 0.05, 1.0, fault);
    return min(level, -3.0);
}

vec4 projectBed(vec3 point, mat4 projection) {
    // Retain perspective and depth ordering within the landscape. Reserve
    // a depth interval behind the player and in front of the flat backdrop
    // even when rendering directly without the blur viewport.
    vec4 clip = projection * vec4(point, 1.0);
    float level = point.z + bedDistance;
    float depth = clamp((level + 17.0) / 54.0, 0.0, 1.0);
    // Never push a submerged shelf through a live cell standing on it. Keep a narrow
    // depth range ahead of the backdrop for the bottoms of deep fissures.
    float proxyLevel = clamp(level - 0.08, 0.5 + 2.0 * depth, 0.5 + 11.0 * depth);
    vec4 proxy = projection * vec4(0.0, 0.0, -bedDistance + proxyLevel, 1.0);
    clip.z = clip.w * proxy.z / proxy.w;
    return clip;
}
