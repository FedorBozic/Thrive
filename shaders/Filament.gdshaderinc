// Rest-space axis, midpoint projection and inverse half-length. Zero disables bending.
uniform vec4 filamentFrame = vec4(0.0);
uniform vec4 filamentBend = vec4(0.0);

// Apply the centreline displacement used by FilamentMotion.Deform. Return its slope for lighting.
float bendFilament(inout vec3 position) {
    if (filamentFrame.w == 0.0)
        return 0.0;

    vec2 axis = filamentFrame.xy;
    float u = clamp((dot(position.xz, axis) - filamentFrame.z) * filamentFrame.w, -1.0, 1.0);
    float s = sin(PI * u);
    float c = cos(PI * u);
    float offset = dot(filamentBend, vec4(u * u - 1.0 / 3.0, u * u * u, s, c));
    position.xz += vec2(-axis.y, axis.x) * offset;
    return filamentFrame.w * dot(filamentBend, vec4(2.0 * u, 3.0 * u * u, PI * c, -PI * s));
}
