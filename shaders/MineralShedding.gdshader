shader_type spatial;
render_mode unshaded, cull_back, depth_draw_never, shadows_disabled;

varying flat vec4 detail;

void vertex()
{
    detail = INSTANCE_CUSTOM;
}

void fragment()
{
    vec3 n = normalize(NORMAL);
    float opacity = detail.x;
    float tone = detail.y;
    float brightness = 1.0 + 0.14 * detail.w;

    if (detail.z > 0.5) {
        // The same amber lens, bright rim and off-centre glint as the sulfur inclusions.
        float d = length(n.xy);
        float glint = 1.0 - smoothstep(0.06, 0.36, length(n.xy - vec2(-0.33, 0.43)));
        float focus = 1.0 - smoothstep(0.04, 0.56, length(n.xy - vec2(0.24, -0.42)));
        float rim = 1.0 - smoothstep(0.0, 0.24, abs(d - 0.82));
        vec3 amber = mix(vec3(0.43, 0.26, 0.032), vec3(0.95, 0.71, 0.10), tone);
        vec3 pearl = vec3(1.0, 0.975, 0.63);
        vec3 base = amber * (0.71 - 0.30 * d);
        ALBEDO = (base + pearl * (glint * 1.26 + 0.5 * focus + 0.41 * rim)) * brightness;
        ALPHA = opacity * min(1.0, 0.72 + 0.24 * (glint + rim + focus));
    } else {
        float lit = max(0.0, dot(n, normalize(vec3(-0.64, 0.69, 0.48))));
        float flash = pow(max(0.0, dot(n, normalize(vec3(-0.42, 0.51, 0.75)))), 12.0);
        vec3 oxide = mix(vec3(0.29, 0.027, 0.008), vec3(0.98, 0.16, 0.025), tone);
        ALBEDO = (oxide * (0.40 + 0.89 * lit) + vec3(0.52, 0.30, 0.14) * flash) * brightness;
        ALPHA = opacity;
    }
}
