// Rest-space axis, midpoint projection and inverse half-length. Zero disables bending.
uniform vec4 filamentFrame = vec4(0.0);
uniform vec4 filamentBend = vec4(0.0);
// XY is the measured position offset, Z reciprocal spacing and W the central link index.
uniform vec4 filamentLinks[17];

// Apply the centreline displacement used by FilamentMotion.Deform. Return its slope for lighting.
float bendFilament(inout vec3 position) {
    if (filamentFrame.w == 0.0)
        return 0.0;

    vec2 axis = filamentFrame.xy;
    if (filamentLinks[0].w > 0.0) {
        float scale = filamentLinks[0].z;
        float middle = filamentLinks[0].w;
        float link = dot(position.xz, axis) * scale + middle;
        int i = int(clamp(floor(link), 0.0, 2.0 * middle - 1.0));
        vec2 a = filamentLinks[i].xy;
        vec2 stepOffset = filamentLinks[i + 1].xy - a;
        // Average neighbouring directions at each joint to avoid a seam through the membrane.
        vec2 before = i == 0 ? stepOffset : a - filamentLinks[max(0, i - 1)].xy;
        vec2 after = float(i + 2) > 2.0 * middle ? stepOffset :
            filamentLinks[min(i + 2, 16)].xy - filamentLinks[i + 1].xy;
        vec2 average = (stepOffset + mix(before, after, clamp(link - float(i), 0.0, 1.0))) * 0.5;
        vec2 tangent = normalize(axis + average * scale);
        vec2 side = vec2(-axis.y, axis.x);
        vec2 normal = vec2(-tangent.y, tangent.x);
        position.xz += a + stepOffset * (link - float(i)) + (normal - side) * dot(position.xz, side);
        return dot(tangent, side) / max(0.1, dot(tangent, axis));
    }

    float u = clamp((dot(position.xz, axis) - filamentFrame.z) * filamentFrame.w, -1.0, 1.0);
    float s = sin(PI * u);
    float c = cos(PI * u);
    float offset = dot(filamentBend, vec4(u * u - 1.0 / 3.0, u * u * u, s, c));
    position.xz += vec2(-axis.y, axis.x) * offset;
    return filamentFrame.w * dot(filamentBend, vec4(2.0 * u, 3.0 * u * u, PI * c, -PI * s));
}
