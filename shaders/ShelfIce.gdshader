shader_type spatial;
render_mode depth_prepass_alpha;

// A specimen has one surface. COLOR stores optical thickness, rim, growth and
// exposure in the crevices. UV2 identifies the habit and individual grain.
uniform sampler2D frostNoise : filter_linear_mipmap, repeat_enable;
varying vec3 position;
varying vec3 localNormal;
varying vec3 toEye;

void vertex() {
    position = VERTEX;
    localNormal = NORMAL;
    vec3 ray = CAMERA_POSITION_WORLD - (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
    toEye = transpose(MODEL_NORMAL_MATRIX) * ray;
}

float iceNoise(vec3 p, vec3 w) {
    return dot(w, vec3(texture(frostNoise, p.yz).r, texture(frostNoise, p.zx).r,
        texture(frostNoise, p.xy).r));
}

// An irregular pocket of trapped gas below the face. Fade before the rim
// becomes subpixel, especially on the nearly edge-on plates.
float bubbles(vec2 p) {
    vec2 cell = floor(p);
    vec3 h = fract(cell.xyx * vec3(0.1031, 0.11369, 0.13787));
    h += dot(h, h.yzx + 19.19);
    vec3 seed = fract((h.xxy + h.yzz) * h.zyx);
    vec2 centre = fract(p) - 0.5 + 0.48 * (seed.xy - 0.5);
    float radius = 0.029 + 0.143 * seed.z * seed.z * seed.z;
    centre.y *= 0.86 + 0.39 * seed.x;
    float d = length(centre) / radius;
    float pixel = length(fwidth(p)) / radius;
    float rim = 1.0 - smoothstep(0.04, 0.28 + pixel, abs(d - 0.86));
    return (rim - 0.46 * (1.0 - smoothstep(0.38, 0.78, d))) * (1.0 - smoothstep(0.45, 1.8, pixel));
}

void fragment() {
    vec3 n = normalize(localNormal);
    vec3 w = n * n;
    w *= w;
    w /= max(dot(w, vec3(1.0)), 0.001);
    vec3 eye = normalize(toEye);
    float facing = clamp(dot(eye, n), 0.0, 1.0);
    float grazing = pow(1.0 - facing, 3.0);
    float seed = UV2.y;
    float edge = COLOR.g;
    float thickness = COLOR.r;
    float exposure = COLOR.a;
    bool slab = UV2.x > 1.5;
    bool plate = UV2.x < 0.5;

    // Offset the inclusions along the refracted sightline. The texture is
    // fixed in the crystal so individual features persist as the view turns.
    vec3 p = position + vec3(seed * 0.35);
    vec3 inside = p + refract(-eye, n, 0.78) * (slab ? 0.070 : 0.026) * thickness;
    float cloud = iceNoise(inside * vec3(0.17, 0.27, 0.16), w);
    float grain = iceNoise(p * 2.6, w);
    float frost = iceNoise(p * 11.7, w);
    float milk = smoothstep(0.29, 0.89, cloud + 0.19 * (grain - 0.5));
    float detail = 0.0;
    float relief = grain * 0.0012 + frost * 0.00032;
    float air = 0.0;
    if (slab) {
        // Folded internal strata and thin seams cross the freshly opened walls.
        float strata = inside.y + 0.023 * cloud + 0.026 * sin(inside.x * 5.0 + inside.z * 2.3);
        float layers = texture(frostNoise, vec2(strata * 1.6, inside.z * 0.14 + inside.x * 0.19)).r;
        float fault = iceNoise(inside * vec3(0.18, 0.057, 0.13) + vec3(0.11), w);
        float crack = 1.0 - smoothstep(0.002, 0.014, abs(fault + 0.024 * grain - 0.55));
        air = bubbles(inside.xz * 33.0) * w.y + bubbles(inside.xy * 33.0) * w.z +
            bubbles(inside.zy * 33.0) * w.x;
        float flutes = texture(frostNoise, vec2(inside.x + 0.73 * inside.z, strata * 0.073)).r;
        detail = (layers - 0.5) * 0.064 + crack * (0.05 + 0.14 * grain);
        detail += (flutes - 0.41) * 0.093 * COLOR.b;
        exposure *= exposure;
        air *= 0.38;
        relief += 0.0032 * iceNoise(p * 0.51, w) + grain * 0.0009;
        milk = 0.20 + 0.47 * milk + 0.21 * layers - 0.16 * COLOR.b;
    } else if (plate) {
        // Follow the hexagonal growth terraces across the irregular outline.
        float radius = COLOR.b;
        float bands = radius * (17.0 + 6.0 * radius) + 0.052 * grain + 0.23 * cloud;
        float lines = 1.0 - smoothstep(0.01, 0.067 + fwidth(bands), abs(fract(bands) - 0.5));
        lines *= 1.0 - smoothstep(0.14, 0.53, fwidth(bands));
        vec2 q = abs(UV);
        float spine = min(q.y, abs(0.866 * q.x - 0.5 * q.y));
        float rib = 1.0 - smoothstep(0.002, 0.019, spine);
        float terrace = texture(frostNoise, vec2(radius * 0.86, seed * 0.35)).r;
        float growth = smoothstep(0.17, 0.72, 0.46 * terrace + 0.54 * cloud);
        lines *= growth;
        detail = lines * (0.023 + 0.17 * terrace) + rib * 0.072;
        milk = milk * 0.55 + terrace * 0.29;
        air = bubbles(inside.xz * 27.0) * smoothstep(0.30, 0.71, grain) * 0.79;
        relief = relief * 0.18 + lines * 0.00028;
    } else {
        detail = (1.0 - smoothstep(0.0, 0.23, abs(UV.y))) * 0.17;
        float striae = texture(frostNoise, vec2(UV.x * 0.25 + seed, UV.y * 0.76)).r;
        detail += (striae - 0.5) * 0.15;
        milk *= 0.67 + 0.19 * seed;
        relief *= 0.19;
    }

    vec3 dx = dFdx(VERTEX);
    vec3 dy = dFdy(VERTEX);
    vec3 a = cross(dy, NORMAL);
    vec3 b = cross(NORMAL, dx);
    float det = dot(dx, a);
    vec3 slope = a * dFdx(relief) + b * dFdy(relief);
    float scale = length(MODEL_MATRIX[0].xyz);
    NORMAL = normalize(NORMAL - slope * scale * sign(det) / max(abs(det), 0.00000001));

    vec3 core = slab ? vec3(0.003, 0.036, 0.085) : vec3(0.013, 0.092, 0.169);
    vec3 diffuse = mix(core, vec3(0.32, 0.62, 0.76), milk * milk);
    diffuse += vec3(0.67, 0.90, 0.99) * (detail + edge * 0.47 + 0.39 * air);
    float scatter = 0.10 + 0.59 * milk + 0.11 * grain + edge * 0.39;
    vec3 transmission = exp(-vec3(4.2, 1.8, 1.27) * thickness);
    ALBEDO = max(diffuse, vec3(0.0)) * exposure;
    // Approximate transmission through thick overlapping pieces with backlighting.
    // Alpha blending is reserved for the thin platelets to keep fractures depth sorted.
    float backlight = slab ? mix(0.84, 0.18, thickness) : 0.29;
    BACKLIGHT = transmission * scatter * backlight * exposure;
    EMISSION = (transmission * scatter * 0.12 + vec3(0.048, 0.14, 0.23) * grazing) * exposure;
    ROUGHNESS = clamp(0.13 + 0.24 * milk + 0.13 * frost, 0.12, 0.62);
    SPECULAR = 0.28 * exposure;
    float opacity = 0.29 + 0.35 * milk + edge + 0.61 * grazing + detail + 0.5 * air;
    ALPHA = plate ? clamp(opacity, 0.3, 1.0) : 1.0;
}
