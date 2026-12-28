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
