// Negative restores the normal view. A non-negative value is the visual density in Wireframe Mode.
uniform float virusDensity = -1.0;

// A brief signal break offsets a faint copy of the point. Independent phases keep the field
// from strobing in unison. Both emitters and husk swarms use the same amber signature.
vec4 virusDot(vec2 p, float phase, float time) {
    float beat = sin(time * 3.7 + phase) + 0.47 * sin(time * 6.1 - 2.3 * phase);
    float interference = smoothstep(0.87, 1.42, beat);
    float jitter = sin(29.0 * time + 13.0 * phase);
    p.x += 0.19 * interference * jitter;
    float r2 = dot(p, p);
    float spark = exp(-19.0 * r2);
    float halo = exp(-4.8 * r2);
    vec2 echo = p + vec2(0.44 * jitter, 0.13);
    float ghost = interference * exp(-dot(echo, echo) * 28.0);
    vec3 amber = mix(vec3(1.65, 0.42, 0.012), vec3(3.7, 1.83, 0.24), spark);
    float alpha = (0.89 * spark + 0.22 * halo) * (0.86 + 0.11 * beat - 0.68 * interference);
    return vec4(amber, alpha + 0.58 * ghost);
}
