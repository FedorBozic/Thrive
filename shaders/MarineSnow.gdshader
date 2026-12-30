shader_type spatial;
render_mode unshaded, cull_disabled, depth_draw_never, skip_vertex_transform;

// Includes day/night exposure and the permanent darkness of deep water.
global uniform float microbeFluorescence;
uniform sampler2D detailNoise : repeat_enable, filter_linear_mipmap;
uniform float dissolveValue : hint_range(0.0, 1.0) = 0.0;

varying flat vec4 traits;
varying flat float night;

void vertex() {
    traits = INSTANCE_CUSTOM;
    night = smoothstep(0.22, 0.97, microbeFluorescence);
    vec3 centre = MODELVIEW_MATRIX[3].xyz;
    vec3 axis = MODELVIEW_MATRIX[0].xyz;
    float size = length(axis);
    vec2 along = normalize(axis.xy + vec2(0.000001));
    vec2 across = vec2(-along.y, along.x);

    // Fibres rotate with the aggregate in 3D. The transparent tufts have a soft,
    // nearly spherical scattering profile that stays legible when viewed edge-on.
    if (traits.x == 1.0) {
        VERTEX = centre + axis * VERTEX.x + vec3(across * size * 0.045 * VERTEX.y, 0.0);
    } else {
        float stretch = 0.74 + 0.26 * traits.y;
        VERTEX = centre + vec3((along * VERTEX.x + across * VERTEX.y * stretch) * size, 0.0);
    }
}

void fragment() {
    vec2 p = UV * 2.0 - 1.0;
    float seed = traits.y;
    float pigment = traits.z;
    float radius = length(p);
    float strength;
    vec3 colour;
    float erode = seed;

    if (traits.x < 0.5) {
        // Interleaved pale gel, fine silt and brown pockets. The finest frayed edges
        // blend into the surrounding water at night.
        vec2 q = p * 0.105 + vec2(seed, seed * 7.17);
        float coarse = texture(detailNoise, q).r;
        float clots = texture(detailNoise, q * 3.6 + coarse * 0.065).r;
        float grit = texture(detailNoise, q * 12.3 + clots * 0.06).r;
        float density = 0.47 * coarse + 0.32 * clots + 0.21 * grit;
        float edge = radius + (density - 0.5) * 1.75;
        float veil = 1.0 - smoothstep(0.23, 1.01, edge);
        float body = smoothstep(0.12, 0.61, pigment + 1.12 * (0.5 - density) - 0.35 * radius);
        float speckle = smoothstep(0.61, 0.82, grit);
        vec3 amber = mix(vec3(0.37, 0.21, 0.044), vec3(0.25, 0.21, 0.045), traits.w);
        vec3 sediment = mix(amber, vec3(0.043, 0.022, 0.008), smoothstep(0.31, 0.64, clots));
        vec3 day = mix(vec3(0.61, 0.63, 0.51), sediment, body) + 0.26 * speckle;
        vec3 dusk = mix(vec3(0.19, 0.30, 0.37), vec3(0.056, 0.099, 0.15), body) + 0.13 * speckle;
        colour = mix(day, dusk, night);
        strength = veil * (0.13 + 0.60 * body + 0.27 * speckle) * (1.0 - 0.51 * night);
        erode = 0.52 * seed + 0.48 * density;
    } else if (traits.x < 1.5) {
        float fibre = abs(p.y + 0.21 * sin(p.x * 2.4 + seed * 6.28));
        strength = (1.0 - smoothstep(0.03, 0.55, fibre)) * (1.0 - p.x * p.x);
        colour = mix(vec3(0.92, 0.87, 0.63), vec3(0.36, 0.55, 0.63), night);
        strength *= mix(0.32, 0.087, night);
    } else {
        float disk = 1.0 - smoothstep(0.11, 0.96, length(p * vec2(1.0, 1.0 + 1.1 * seed)));
        float fleck = smoothstep(0.47, 0.79, pigment);
        colour = mix(vec3(0.027, 0.012, 0.003), vec3(0.92, 0.96, 0.85), fleck);
        colour = mix(colour, vec3(0.31, 0.49, 0.64) * (0.6 + fleck), night);
        strength = disk * mix(0.84 - 0.32 * fleck, 0.09, night);
    }

    // Thin the less dense patches first, leaving a few isolated scraps at the end.
    float intact = smoothstep(0.0, 0.24, 1.24 * (1.0 - dissolveValue) - erode);
    ALBEDO = colour;
    ALPHA = strength * intact;
}
