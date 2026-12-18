uniform sampler2D detailNoise : filter_linear_mipmap_anisotropic, repeat_enable;

// Use the dominant faces of each surface, including cliff walls. The same
// noise texture serves as fine grit and as the broader weathering pattern.
float rockNoise(vec3 p, vec3 weights) {
    return dot(weights, vec3(texture(detailNoise, p.zy).r, texture(detailNoise, p.xz).r,
        texture(detailNoise, p.xy).r));
}

vec3 rockWeights(vec3 n) {
    vec3 w = n * n;
    w *= w;
    return w / max(dot(w, vec3(1.0)), 0.0001);
}

// Project the relief gradient onto the surface, in the same coordinate
// system as the position and normal. This also handles overhanging faces.
vec3 rockNormal(vec3 p, vec3 n, float relief) {
    vec3 dx = dFdx(p);
    vec3 dy = dFdy(p);
    vec3 a = cross(dy, n);
    vec3 b = cross(n, dx);
    float det = dot(dx, a);
    vec3 gradient = a * dFdx(relief) + b * dFdy(relief);
    return normalize(n - sign(det) * gradient / max(abs(det), 0.00000001));
}

// Oblique, cold illumination gives the outcrops and the interactive
// minerals a common light direction even in the separate blur viewport.
const vec3 VENT_KEY = vec3(-0.58, 0.49, -0.65);
const vec3 VENT_RIM = vec3(0.79, 0.11, 0.60);
