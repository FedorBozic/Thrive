// Trace a triangular lattice on the uncompressed relief. Offset it with the same
// rock coordinates on both sides of a tile seam, independent of camera motion.
vec3 terrainWireframe(vec3 p, float strength) {
    vec2 grid = vec2(dot(p, vec3(0.54, 0.09, 0.21)), dot(p, vec3(0.09, -0.13, 0.59)));
    grid += 0.21 * sin(grid.yx * 0.83 + grid * 0.35) + 0.09 * sin(grid * 1.76 - grid.yx * 1.21);
    vec3 lines = vec3(grid, grid.x - grid.y);
    // Keep the strokes about one pixel wide. Suppress individual families of
    // lines as they converge on a receding face instead of filling it with cyan.
    vec3 width = max(fwidth(lines), vec3(0.0001));
    vec3 spacing = abs(fract(lines + 0.5) - 0.5);
    vec3 strokes = (1.0 - smoothstep(vec3(0.0), vec3(0.87), spacing / width)) *
        (1.0 - smoothstep(vec3(0.11), vec3(0.31), width));
    // Resolve a second, fainter subdivision when zooming in, anchored to the same vertices.
    strokes += 0.22 * (1.0 - smoothstep(vec3(0.0), vec3(0.81), (0.5 - spacing) / width)) *
        (1.0 - smoothstep(vec3(0.025), vec3(0.073), width));
    float wire = dot(strokes, vec3(0.78, 1.0, 0.63));
    return vec3(0.001, 0.36, 0.50) * strength * (wire + 0.002);
}
