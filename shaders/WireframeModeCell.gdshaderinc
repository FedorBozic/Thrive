// Separate lineages in the cool part of the spectrum, leaving warm colours for chemistry.
vec3 wireframeTint(vec3 pigment) {
    vec3 hue = pigment / max(0.001, max(pigment.r, max(pigment.g, pigment.b)));
    float mint = smoothstep(-0.12, 0.58, hue.g - hue.r);
    vec3 cool = mix(vec3(0.48, 0.52, 1.0), vec3(0.055, 1.0, 0.79), mint);
    cool = mix(cool, vec3(0.08, 0.51, 1.0), smoothstep(0.0, 0.67, hue.b - hue.r));
    return mix(cool, hue, 0.42);
}

vec3 wireframeMembraneTint(vec3 pigment) {
    return mix(wireframeTint(pigment), pigment, 0.42);
}

// Both living cells and empty shells use the membrane's equatorial UV radius.
// Let the inner line fade first so the outer rim stays legible on a tiny swimmer.
float wireframeMembraneSignal(float radius, float grazing, float grain, out float halo) {
    float aa = max(0.004, fwidth(radius));
    float edge = smoothstep(0.946 - aa, 0.984, radius);
    edge = max(edge, smoothstep(0.55, 0.91, grazing));
    float inner = (1.0 - smoothstep(0.0, 0.019 + aa, abs(radius - 0.79)))
        * (1.0 - smoothstep(0.035, 0.13, aa));
    halo = smoothstep(0.47, 1.0, radius);
    return (0.012 + 0.19 * halo * halo + 0.45 * inner + 1.82 * edge) * grain;
}
