shader_type canvas_item;

uniform vec2 viewOffset = vec2(0.0);

varying vec2 panelPosition;

void vertex() {
    panelPosition = VERTEX;
}

// Each hexagon belongs to the nearer of two offset grids of cell centres.
float hexagonOutline(vec2 position) {
    const vec2 spacing = vec2(1.0, 1.73205);
    vec2 first = mod(position, spacing) - spacing * 0.5;
    vec2 second = mod(position + spacing * 0.5, spacing) - spacing * 0.5;
    vec2 cell = abs(dot(first, first) < dot(second, second) ? first : second);
    float edge = max(cell.x, dot(cell, vec2(0.5, 0.866025)));
    return smoothstep(0.443, 0.495, edge);
}

void fragment() {
    // A broad highlight on the upper left gives the skewed plane a shallow facing angle.
    vec2 surface = UV - 0.08 * viewOffset;
    float facing = clamp(1.0 - 0.70 * surface.x - 0.48 * surface.y, 0.0, 1.0);
    COLOR.rgb += vec3(0.034, 0.055, 0.067) * facing;

    // The reflection slides over the hexagons as the viewing angle changes.
    float slope = 0.24 + 0.12 * viewOffset.y;
    float centre = 0.46 + dot(viewOffset, vec2(0.30, 0.12));
    float distanceToBand = abs(UV.x + (UV.y - 0.5) * slope - centre);
    float band = 1.0 - smoothstep(0.0, 0.21, distanceToBand);
    float glint = band * hexagonOutline((panelPosition - 1.5 * viewOffset) / 15.0);
    COLOR.rgb += vec3(0.10, 0.18, 0.20) * glint;
}
