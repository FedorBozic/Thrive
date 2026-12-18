shader_type spatial;
render_mode unshaded, depth_draw_never;

uniform sampler2D textureAlbedo : source_color, filter_linear_mipmap, repeat_enable;

uniform vec2 blurStep = vec2(1.0f, 0.0f);

uniform float blurAmount = 1.0f;

#include "res://shaders/BackgroundBlur.gdshaderinc"

void fragment() {
    // Use SCREEN_UV instead of UV, because otherwise the textureAlbedo is stretched
    // across the plane and only a small part of it is visible on the screen
    ALBEDO = blurBackground(SCREEN_UV);
}
