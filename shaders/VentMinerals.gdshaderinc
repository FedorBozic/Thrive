uniform sampler2D detailNoise : filter_linear_mipmap_anisotropic, repeat_enable;
uniform bool wireframeMode = false;

#include "res://shaders/WireframeModeTerrain.gdshaderinc"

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

// Two broad sources broken up by a darker horizon. Evaluating these in
// world space lets a facet pick up a moving highlight without a cubemap.
vec3 ventReflection(vec3 n, vec3 eye, float polish) {
    vec3 reflected = reflect(-eye, n);
    float key = max(0.0, dot(n, normalize(eye + VENT_KEY)));
    float rim = max(0.0, dot(n, normalize(eye + VENT_RIM)));
    float horizon = smoothstep(-0.18, 0.39, reflected.y);
    float sky = 0.027 + horizon * (0.135 + 0.37 * max(0.0, dot(reflected, VENT_KEY)));
    float edge = 1.0 - clamp(dot(n, eye), 0.0, 1.0);
    float power = mix(12.0, 94.0, polish);
    vec3 light = vec3(0.39, 0.69, 0.95) * (sky + 0.47 * edge * edge);
    light += vec3(1.0, 0.97, 0.87) * (1.30 * pow(key, power) + 0.24 * pow(key, 7.0));
    light += vec3(0.32, 0.73, 1.0) * pow(rim, power * 0.54);

    // A narrow strip of open water reflected between the darker walls of the vent.
    float strip = abs(reflected.y + 0.24 * reflected.x - 0.73);
    float width = mix(0.38, 0.078, polish);
    float gleam = (1.0 - smoothstep(0.0, width, strip)) * polish;
    return light + vec3(0.58, 0.79, 0.97) * gleam * (0.70 + 0.29 * reflected.z);
}
