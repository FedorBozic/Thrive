shader_type spatial;
render_mode unshaded, cull_disabled, depth_draw_never, skip_vertex_transform;

uniform sampler2D detailNoise : repeat_enable, filter_linear_mipmap;
uniform float dissolveValue : hint_range(0.0, 1.0) = 0.0;

#include "res://shaders/SnowMatrix.gdshaderinc"

varying flat vec4 traits;
varying flat float night;

void vertex() {
    traits = INSTANCE_CUSTOM;
    night = snowNight();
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
    vec4 layer;
    float erode = seed;

    if (traits.x < 0.5) {
        layer = snowMatrix(p, seed, pigment, traits.w, night, 1.0, erode);
    } else if (traits.x < 1.5) {
        float fibre = abs(p.y + 0.21 * sin(p.x * 2.4 + seed * 6.28));
        float strength = (1.0 - smoothstep(0.03, 0.55, fibre)) * (1.0 - p.x * p.x);
        layer.rgb = mix(vec3(0.92, 0.87, 0.63), vec3(0.36, 0.55, 0.63), night);
        layer.a = strength * mix(0.32, 0.087, night);
    } else {
        layer = snowGrain(p, seed, pigment, night);
    }

    // Thin the less dense patches first, leaving a few isolated scraps at the end.
    float intact = smoothstep(0.0, 0.24, 1.24 * (1.0 - dissolveValue) - erode);
    ALBEDO = layer.rgb;
    ALPHA = layer.a * intact;
}
