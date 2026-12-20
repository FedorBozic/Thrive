// Each hexagon belongs to the nearer of two offset grids of cell centres.
float hudHex(vec2 pixels, vec2 parallax) {
    vec2 position = (pixels - 6.0 * parallax) / 19.0;
    const vec2 spacing = vec2(1.0, 1.73205);
    vec2 first = mod(position, spacing) - spacing * 0.5;
    vec2 second = mod(position + spacing * 0.5, spacing) - spacing * 0.5;
    vec2 cell = abs(dot(first, first) < dot(second, second) ? first : second);
    float edge = max(cell.x, dot(cell, vec2(0.5, 0.866025)));
    return smoothstep(0.443, 0.495, edge);
}
