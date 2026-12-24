shader_type spatial;
render_mode unshaded, cull_back, depth_draw_never, shadows_disabled;

// Keep the settled cell legible through the centre. The rim marks its target on the swimming plane.
void fragment() {
    float rim = pow(1.0 - clamp(dot(normalize(NORMAL), normalize(VIEW)), 0.0, 1.0), 1.4);
    float pulse = 0.5 + 0.5 * sin(TIME * 2.6);
    ALBEDO = mix(vec3(0.08, 0.57, 0.68), vec3(0.62, 1.0, 0.96), rim);
    ALPHA = 0.075 + rim * (0.63 + 0.18 * pulse);
}
