// Physical snow, suspended POM and legacy aggregates share the same gel and silt.
// Includes day/night exposure and the permanent darkness of deep water.
global uniform float microbeFluorescence;

float snowNight() {
    return smoothstep(0.22, 0.97, microbeFluorescence);
}

vec4 snowGel(vec2 q, float radius, float pigment, float algae, float night, float warp, out float density) {
    // Interleaved pale gel, fine silt and brown pockets. The finest frayed edges
    // blend into the surrounding water at night.
    float coarse = texture(detailNoise, q).r;
    float clots = texture(detailNoise, q * 3.6 + coarse * 0.065 * warp).r;
    float grit = texture(detailNoise, q * 12.3 + clots * 0.06 * warp).r;
    density = 0.47 * coarse + 0.32 * clots + 0.21 * grit;
    float edge = radius + (density - 0.5) * 1.75;
    float veil = 1.0 - smoothstep(0.23, 1.01, edge);
    float body = smoothstep(0.12, 0.61, pigment + 1.12 * (0.5 - density) - 0.35 * radius);
    float speckle = smoothstep(0.61, 0.82, grit);
    vec3 amber = mix(vec3(0.37, 0.21, 0.044), vec3(0.25, 0.21, 0.045), algae);
    vec3 sediment = mix(amber, vec3(0.043, 0.022, 0.008), smoothstep(0.31, 0.64, clots));
    vec3 day = mix(vec3(0.61, 0.63, 0.51), sediment, body) + 0.26 * speckle;
    vec3 dusk = mix(vec3(0.19, 0.30, 0.37), vec3(0.056, 0.099, 0.15), body) + 0.13 * speckle;
    vec3 colour = mix(day, dusk, night);
    float strength = veil * (0.13 + 0.60 * body + 0.27 * speckle) * (1.0 - 0.51 * night);
    return vec4(colour, strength);
}

vec4 snowMatrix(vec2 p, float seed, float pigment, float algae, float night, float warp, out float erode) {
    vec2 q = p * 0.105 + vec2(seed, seed * 7.17);
    float density;
    vec4 gel = snowGel(q, length(p), pigment, algae, night, warp, density);
    erode = 0.52 * seed + 0.48 * density;
    return gel;
}

vec4 snowGrain(vec2 p, float seed, float pigment, float night) {
    float disk = 1.0 - smoothstep(0.11, 0.96, length(p * vec2(1.0, 1.0 + 1.1 * seed)));
    float fleck = smoothstep(0.47, 0.79, pigment);
    vec3 colour = mix(vec3(0.027, 0.012, 0.003), vec3(0.92, 0.96, 0.85), fleck);
    colour = mix(colour, vec3(0.31, 0.49, 0.64) * (0.6 + fleck), night);
    float strength = disk * mix(0.84 - 0.32 * fleck, 0.09, night);
    return vec4(colour, strength);
}
