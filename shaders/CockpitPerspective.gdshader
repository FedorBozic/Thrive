shader_type canvas_item;
render_mode blend_premul_alpha;

// Inner edge height divided by outer edge height. The outside edge is nearest the observer.
uniform float edge_ratio = 0.82;
uniform bool right_side = false;
varying vec4 tint;

void vertex() {
    tint = COLOR;
}

void fragment() {
    float x = right_side ? 1.0 - UV.x : UV.x;
    float height = mix(1.0, edge_ratio, x);
    vec2 source = vec2(x * edge_ratio / height, (UV.y - 0.5) / height + 0.5);
    if (right_side) {
        source.x = 1.0 - source.x;
    }
    vec4 sample_color = texture(TEXTURE, source);
    float distance_to_edge = min(source.y, 1.0 - source.y);
    float coverage = clamp(distance_to_edge / max(fwidth(source.y), 0.00001) + 0.5, 0.0, 1.0);
    COLOR = sample_color * vec4(tint.rgb * tint.a, tint.a) * coverage;
}
