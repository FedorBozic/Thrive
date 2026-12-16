shader_type spatial;
render_mode unshaded, cull_disabled, depth_draw_never;

global uniform float microbeFluorescence;
varying flat vec4 parcel;

float hash(vec2 p) {
    vec3 q = fract(p.xyx * vec3(0.1031, 0.1030, 0.0973));
    q += dot(q, q.yzx + 33.33);
    return fract((q.x + q.y) * q.z);
}

float noise2d(vec2 p) {
    vec2 cell = floor(p);
    vec2 f = fract(p);
    f *= f * (3.0 - 2.0 * f);
    return mix(mix(hash(cell), hash(cell + vec2(1, 0)), f.x),
        mix(hash(cell + vec2(0, 1)), hash(cell + vec2(1)), f.x), f.y);
}

void vertex() {
    parcel = INSTANCE_CUSTOM;
}

void fragment() {
    vec2 p = UV * 2.0 - 1.0;
    float radius = length(p);
    float aa = max(fwidth(radius), 0.035);
    float age = parcel.y;
    float seed = parcel.z;
    vec3 colour = vec3(0.12, 0.52, 0.56);
    float opacity;

    if (parcel.x < 0.5) {
        // Stretch filaments of fluid as the outer envelope mixes into the water.
        vec2 q = p * 2.4 + seed;
        float billow = noise2d(q + vec2(age * 0.46, 0.0));
        float grain = noise2d(q * 2.7 + billow * 2.4 - age * 0.38);
        float density = billow * 0.65 + grain * 0.35;
        float veil = 1.0 - smoothstep(0.04, 0.98, radius + (density - 0.5) * 0.42);
        colour = mix(vec3(0.18, 0.57, 0.59), vec3(0.69, 0.94, 0.80), density);
        opacity = veil * (0.05 + 0.27 * density) * exp(-1.25 * age);
    } else {
        float disk = 1.0 - smoothstep(0.83 - aa, 0.83 + aa, radius);
        float rim = 1.0 - smoothstep(0.02, 0.105 + aa, abs(radius - 0.71));
        vec2 light = p + vec2(0.29, 0.34);
        float glint = exp(-dot(light, light) * 21.0);
        if (parcel.x < 1.5) {
            colour += vec3(0.17, 0.21, 0.23) * rim + vec3(0.74) * glint;
            opacity = disk * 0.14 + rim * 0.44 + glint * 0.68;
        } else if (parcel.x < 2.5) {
            colour = mix(vec3(0.63, 0.29, 0.08), vec3(1.0, 0.79, 0.34), disk - 0.55 * rim);
            colour += vec3(0.49, 0.52, 0.83) * glint;
            opacity = disk * 0.57;
        } else {
            colour = mix(vec3(0.48, 0.83, 0.74), vec3(0.95, 1.0, 0.85), 0.5 + 0.5 * sin(seed));
            opacity = disk * (0.31 + 0.17 * sin(seed));
        }
    }

    ALBEDO = mix(colour, colour * vec3(0.48, 0.84, 1.32), microbeFluorescence);
    ALPHA = clamp(opacity, 0.0, 1.0) * parcel.w;
}
