shader_type canvas_item;
render_mode blend_premul_alpha;

// The pane rectangle is measured in fractions of the HUD, including any parent scaling.
uniform vec4 pane = vec4(0.0, 0.0, 1.0, 1.0);
uniform float curvature = 0.16;
uniform float logical_height = 1.0;
varying vec4 tint;
varying vec2 projected;

void vertex() {
    tint = COLOR;
    // A pane wholly above or below the horizon can move outside its original bounds.
    float y = pane.y + UV.y * pane.w;
    float shift = (0.5 - y) * curvature;
    float padding = UV.y < 0.5 ? min(0.0, shift) : max(0.0, shift);
    projected = UV + vec2(0.0, padding / pane.w);
    VERTEX.y += padding / pane.w * logical_height;
}

void fragment() {
    float x = 2.0 * (pane.x + projected.x * pane.z) - 1.0;
    float height = 1.0 - curvature * max(0.0, 1.0 - x * x);
    float horizon = (0.5 - pane.y) / pane.w;
    vec2 source = vec2(projected.x, horizon + (projected.y - horizon) / height);
    vec4 sample_color = texture(TEXTURE, source);
    float distance_to_edge = min(source.y, 1.0 - source.y);
    float coverage = clamp(distance_to_edge / max(fwidth(source.y), 0.00001) + 0.5, 0.0, 1.0);
    COLOR = sample_color * vec4(tint.rgb * tint.a, tint.a) * coverage;
}
