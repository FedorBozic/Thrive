shader_type spatial;
render_mode unshaded, skip_vertex_transform, depth_draw_always;

#include "res://shaders/WaterLight.gdshaderinc"
#include "res://shaders/WaterHaze.gdshaderinc"

uniform sampler2D detailNoise : filter_linear_mipmap, repeat_enable;
#include "res://shaders/IceShelf.gdshaderinc"

uniform vec2 worldPos;
uniform float bedDistance;

varying vec3 point;
varying float height;

void vertex() {
    vec3 view = (MODELVIEW_MATRIX * vec4(VERTEX, 1.0)).xyz;
    point = vec3(worldPos.x + view.x, VERTEX.y, worldPos.y - view.y);

    // Broad changes in elevation carry whole crystal gardens with their parent
    // slab. Leave headroom at the closest zoom, even at the highest crest.
    vec2 p = point.xz;
    vec2 along = vec2(0.021, -0.013);
    vec2 across = vec2(0.014, 0.037);
    float a = dot(p, along);
    float b = dot(p, across);
    float relief = sin(a) + 0.58 * cos(b);
    float t = clamp((relief + 1.23) / 1.44, 0.0, 1.0);
    float u = clamp((relief - 0.21) / 1.24, 0.0, 1.0);
    float basin = 1.0 - smoothstep(0.0, 1.0, t);
    float rise = 4.9 * smoothstep(0.0, 1.0, u);
    float elevation = point.y * 0.79 + rise - 15.0 * basin;
    height = min(elevation, 7.0) + 4.6 * (1.0 - exp(-max(0.0, elevation - 7.0) / 4.6));
    view.z = -bedDistance + height;
    VERTEX = view;
    // Tilt the normals with the long slopes. Derivative of smoothstep is 6t(1-t).
    vec2 slope = along * cos(a) - across * (0.58 * sin(b));
    slope *= 6.0 * (15.0 / 1.44 * t * (1.0 - t) + 4.9 / 1.24 * u * (1.0 - u));
    vec3 normal = NORMAL;
    normal.xz -= slope * (normal.y / 0.79);
    NORMAL = normalize(MODELVIEW_NORMAL_MATRIX * normal);
    POSITION = PROJECTION_MATRIX * vec4(view, 1.0);
    // Preserve geometric depth ordering behind the cell, including the direct render path.
    float depth = clamp((height + 42.0) / 54.0, 0.0, 1.0);
    vec4 proxy = PROJECTION_MATRIX * vec4(0.0, 0.0, -bedDistance + 0.5 + 11.0 * depth, 1.0);
    POSITION.z = POSITION.w * proxy.z / proxy.w;
}

void fragment() {
    vec3 n = normalize(vec3(NORMAL.x, NORMAL.z, -NORMAL.y));
    vec3 eye = normalize(vec3(-VERTEX.x, -VERTEX.z, VERTEX.y));
    vec3 key = normalize(vec3(-0.55, 0.69, -0.61));
    float face = max(0.0, dot(n, key));
    float grazing = pow(1.0 - clamp(dot(n, eye), 0.0, 1.0), 2.5);
    float seed = UV2.y;
    float rim = COLOR.g;
    float exposure = COLOR.a;
    vec3 ray = refract(-eye, n, 0.83);
    vec3 inside = point + ray * COLOR.r * 2.2;
    vec2 p = point.xz + vec2(0.21, -0.28) * point.y;
    float frost = texture(detailNoise, p * 0.093).r;
    float grain = texture(detailNoise, p * 0.018).r;
    float fog = texture(detailNoise, (inside.xz + inside.y * vec2(0.4, -0.33)) * 0.0031).r;
    float depth = smoothstep(5.0, 43.0, 15.0 - height);
    float drift = TIME * layerAnimateSpeed;
    vec4 relief = sampleIce(point.xz, 0.0);
    float visibility = smoothstep(-1.4, 1.2, point.y - relief.b);
    float shelter = sampleIce(point.xz, 3.7).a;
    float beam = shelfLight(point.xz + vec2(0.42, 0.46) * height, drift);
    float skylight = 0.29 + 0.71 * visibility;
    float openness = 1.0 - shelter;
    float edge;
    float opacity = 1.0;
    vec3 ice;
    if (UV2.x > 1.5) {
        // Strata continue down the sides of the cut. The red channel encodes
        // thickness and blue separates the eroded faces from the upper crust.
        float wall = COLOR.b;
        float strata = inside.y + 0.71 * fog + sin(inside.x * 0.14 + inside.z * 0.18);
        float layers = texture(detailNoise, vec2(strata * 0.018, dot(inside.xz, vec2(0.002, 0.003)))).r;
        float vein = texture(detailNoise, (inside.xz + inside.y * 0.28) * 0.0025 + seed).r;
        float crack = 1.0 - smoothstep(0.003, 0.021, abs(vein + 0.064 * grain - 0.53));
        float milk = 0.22 + 0.22 * fog + 0.19 * layers + 0.09 * grain;
        vec2 axis = vec2(cos(6.28 * seed), sin(6.28 * seed));
        vec2 q = mat2(axis, vec2(-axis.y, axis.x)) * p;
        float lamina = texture(detailNoise, q * vec2(0.034, 0.00083) + fog * 0.008).r;
        float hair = abs(texture(detailNoise, q * vec2(0.0029, 0.00036) + grain * 0.0008).r - 0.5);
        float split = 1.0 - smoothstep(0.002, 0.014, hair);
        float pixel = max(fwidth(p.x), fwidth(p.y));
        vec2 frostFan = frostLayer((p + 0.24 * grain) * 0.095, pixel * 0.095);
        float deposit = smoothstep(0.43, 0.72, fog + grain * 0.12);
        milk += 0.12 * (lamina - 0.45) + 0.095 * (seed - 0.5);
        // Looking obliquely through a dense vein increases the optical path.
        // Thinner shelves admit the blue-green light coming from the channel.
        float edgeLight = 1.0 - sampleIce(point.xz + ray.xz * 1.8, 2.5).a;
        edge = clamp(0.84 * rim + 0.58 * edgeLight + 0.33 * openness, 0.0, 1.0);
        opacity = 1.0 - 0.25 * edge * (1.0 - wall) * (1.0 - grazing);
        float column = max(0.08, COLOR.r + 0.41 * wall - 0.46 * edge);
        float path = column * (1.0 + 0.57 * grazing + 0.54 * milk);
        vec3 transmitted = exp(-vec3(4.6, 1.73, 0.96) * path);
        vec3 core = mix(vec3(0.002, 0.020, 0.066), vec3(0.011, 0.149, 0.27), openness);
        ice = core * (0.40 + 0.65 * fog) + transmitted * vec3(0.12, 0.39, 0.47) * (0.29 + 0.83 * edge);
        ice += vec3(0.29, 0.57, 0.76) * milk * milk * (0.14 + 0.47 * face) * (0.48 + layers);
        ice *= 0.57 + 0.28 * grain + 0.21 * frost + 0.32 * lamina;
        ice += vec3(0.42, 0.82, 0.96) * (crack * 0.17 * grain + 0.23 * rim + 0.11 * grazing);
        ice += vec3(0.21, 0.44, 0.55) * (0.15 * split + 0.21 * frostFan.x * deposit) * (1.0 - wall);
        ice *= 1.0 - wall * (0.54 - 0.21 * layers);
    } else {
        // The projected relief approximates light passing through overlapping
        // plates. The outer faces also transmit the colour drawn beneath them.
        float gap = clamp(point.y - relief.r, 0.0, 6.0);
        vec2 under = point.xz + ray.xz * (0.65 + 0.72 * gap);
        vec4 lower = sampleIce(under, 0.45);
        float contact = smoothstep(-7.0, 1.5, lower.r - point.y) * lower.a;
        float backing = 0.26 + 0.74 * smoothstep(-2.0, 0.5, lower.r - lower.b);
        vec3 substrate = mix(vec3(0.004, 0.039, 0.088), vec3(0.056, 0.21, 0.32), contact * backing);
        float detail;
        if (UV2.x < 0.5) {
            float radius = COLOR.b;
            float bands = radius * (11.0 + radius * 4.0) + 0.18 * grain;
            float lines = 1.0 - smoothstep(0.01, 0.12 + fwidth(bands), abs(fract(bands) - 0.5));
            detail = lines * (1.0 - smoothstep(0.11, 0.51, fwidth(bands))) * 0.24;
        } else {
            detail = 0.19 * (1.0 - abs(UV.y));
        }

        float frostiness = clamp(0.51 * fog + 0.54 * seed + 0.24 * grazing, 0.0, 1.0);
        ice = mix(vec3(0.013, 0.13, 0.21), vec3(0.33, 0.68, 0.82), frostiness);
        ice *= (0.16 + 0.92 * face) * (0.35 + grain * 0.65 + frost * 0.38);
        float clarity = (1.0 - rim) * (1.0 - 0.75 * frostiness) * (UV2.x < 0.5 ? 0.86 : 0.55);
        opacity = 1.0 - clarity * (1.0 - 0.53 * grazing);
        ice = mix(ice, substrate, 0.68 * clarity);
        edge = clamp(0.66 * rim + 0.23 * grazing + 0.11, 0.0, 1.0);
        ice += vec3(0.49, 0.87, 0.98) * (0.43 * rim + detail * (0.22 + fog) + 0.20 * grazing) * (0.25 + grain);
    }

    // Leave light in shallow fractures, then lose red and green rapidly below
    // the shelf. Bright rims are limited to exposed facets facing the light.
    float glint = pow(max(0.0, dot(n, normalize(eye + key))), 61.0);
    float sun = (0.30 + 1.52 * beam) * skylight;
    WaterLight light = sampleWaterLight(point.xz, 0.18 + 0.72 * depth, TIME);
    ice *= (0.15 + 0.23 * light.shafts + sun) * exposure;
    ice += vec3(0.042, 0.57, 0.53) * edge * beam * (face + 0.54) * visibility * exposure;
    ice += vec3(0.51, 0.85, 0.99) * glint * (0.19 + frost) * sun * exposure;
    // Small pockets of trapped gas catch glancing light, mainly in hazy bands.
    float pocket = smoothstep(0.755, 0.94, frost + 0.24 * (grain - 0.5));
    ice += vec3(0.33, 0.7, 0.78) * pocket * sun * fog * exposure;
    ice *= exp(-vec3(2.39, 1.76, 1.16) * depth) * light.transmission;
    vec3 deep = vec3(0.0007, 0.008, 0.026) + vec3(0.003, 0.042, 0.11) * beam * openness;
    ice = mix(ice, deep, depth * depth);
    vec2 uv = point.xz * 0.001 + TIME * layerAnimateSpeed * vec2(0.001, -0.002);
    ALPHA = opacity;
    ALBEDO = applyWaterHaze(ice, exposure, uv, uv.yx, vec2(grain, frost));
}
