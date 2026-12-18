shader_type spatial;
render_mode unshaded, skip_vertex_transform;

#include "res://shaders/WaterLight.gdshaderinc"
#include "res://shaders/WaterHaze.gdshaderinc"

uniform sampler2D detailNoise : filter_linear_mipmap, repeat_enable;
#include "res://shaders/IceShelf.gdshaderinc"

uniform vec2 worldPos;
uniform float bedDistance;

varying vec3 point;

void vertex() {
    vec3 view = (MODELVIEW_MATRIX * vec4(VERTEX, 1.0)).xyz;
    point = vec3(worldPos.x + view.x, VERTEX.y, worldPos.y - view.y);

    // Compress vertical relief slightly at close focus. Use a separate depth interval
    // behind cells and in front of the water plane, including when blur is disabled.
    view.z = -bedDistance + point.y * mix(0.53, 0.83, smoothstep(19.0, 68.0, bedDistance));
    VERTEX = view;
    NORMAL = normalize(MODELVIEW_NORMAL_MATRIX * NORMAL);
    POSITION = PROJECTION_MATRIX * vec4(view, 1.0);
    float depth = clamp((point.y + 31.0) / 44.0, 0.0, 1.0);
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
    vec3 inside = point + refract(-eye, n, 0.8) * COLOR.r * 1.45;
    vec2 p = point.xz + vec2(0.21, -0.28) * point.y;
    float frost = texture(detailNoise, p * 0.093).r;
    float grain = texture(detailNoise, p * 0.018).r;
    float fog = texture(detailNoise, (inside.xz + inside.y * vec2(0.4, -0.33)) * 0.0031).r;
    float depth = smoothstep(9.0, 35.0, 15.0 - point.y);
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
        float thickness = COLOR.r * (1.0 - 0.46 * milk);
        vec3 blue = mix(vec3(0.013, 0.162, 0.29), vec3(0.002, 0.025, 0.090), thickness);
        ice = mix(blue, vec3(0.23, 0.53, 0.81), milk * milk * 0.64);
        ice *= (0.19 + 0.76 * face) * (0.61 + 0.28 * grain + 0.25 * frost + 0.31 * lamina);
        ice += vec3(0.38, 0.76, 0.88) * (crack * 0.115 * grain + 0.34 * rim + 0.085 * grazing);
        ice += vec3(0.21, 0.44, 0.55) * (0.10 * split + 0.19 * frostFan.x * deposit) * (1.0 - wall);
        ice *= 1.0 - wall * (0.57 - 0.27 * layers);
    } else {
        // Platelets and branches share a single opaque pass, avoiding transparency
        // sorting between hundreds of overlapping faces in the background.
        float detail;
        if (UV2.x < 0.5) {
            float radius = COLOR.b;
            float bands = radius * (11.0 + radius * 4.0) + 0.18 * grain;
            float lines = 1.0 - smoothstep(0.01, 0.12 + fwidth(bands), abs(fract(bands) - 0.5));
            detail = lines * (1.0 - smoothstep(0.11, 0.51, fwidth(bands))) * 0.24;
        } else {
            detail = 0.19 * (1.0 - abs(UV.y));
        }

        ice = mix(vec3(0.011, 0.091, 0.20), vec3(0.29, 0.62, 0.76), 0.31 * fog + 0.60 * seed);
        ice *= (0.16 + 0.92 * face) * (0.35 + grain * 0.65 + frost * 0.38);
        ice += vec3(0.42, 0.79, 0.95) * (0.53 * rim + detail * (0.09 + fog) + 0.34 * grazing) * (0.46 + 0.63 * grain);
    }

    // The broad face catches light from the open water. Recesses turn blue before
    // fading into the deep water between adjoining formations.
    float openness = smoothstep(-4.0, 10.0, point.y);
    ice *= mix(vec3(0.48, 0.60, 0.83), vec3(1.0), openness);
    float glint = pow(max(0.0, dot(n, normalize(eye + key))), 46.0);
    ice += vec3(0.44, 0.74, 0.91) * glint * (0.12 + 0.42 * frost);
    WaterLight light = sampleWaterLight(point.xz, 0.29 + 0.65 * depth, TIME);
    ice *= exposure * (0.38 + 1.49 * light.shafts) * light.transmission;
    vec3 deep = vec3(0.001, 0.016, 0.045) + vec3(0.006, 0.089, 0.14) * light.shafts;
    ice = mix(ice, deep, depth * depth);
    vec2 uv = point.xz * 0.001 + TIME * layerAnimateSpeed * vec2(0.001, -0.002);
    ALBEDO = applyWaterHaze(ice, exposure, uv, uv.yx, vec2(grain, frost));
}
