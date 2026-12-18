shader_type spatial;
render_mode unshaded, depth_draw_never, shadows_disabled, cull_disabled;

// A soft patch of occluded light beneath the rock. The terrain can rotate
// about all three axes, so project its bounds onto the horizontal plane.
void vertex() {
    vec3 centre = MODEL_MATRIX[3].xyz;
    vec3 x = vec3(MODEL_MATRIX[0].x, MODEL_MATRIX[1].x, MODEL_MATRIX[2].x);
    vec3 z = vec3(MODEL_MATRIX[0].z, MODEL_MATRIX[1].z, MODEL_MATRIX[2].z);
    vec2 radius = vec2(length(x), length(z));
    vec2 point = centre.xz + (VERTEX.xy + vec2(0.09, 0.1)) * radius;
    POSITION = PROJECTION_MATRIX * VIEW_MATRIX * vec4(point.x, -3.0, point.y, 1.0);
}

void fragment() {
    vec2 q = UV * 2.0 - 1.0;
    ALBEDO = vec3(0.0003, 0.001, 0.004);
    ALPHA = 0.76 * (1.0 - smoothstep(0.08, 1.0, dot(q, q)));
}
