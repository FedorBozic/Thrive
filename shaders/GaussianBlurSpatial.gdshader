shader_type spatial;
render_mode unshaded, depth_draw_never;

uniform sampler2D textureAlbedo : source_color, filter_linear_mipmap, repeat_enable;

uniform vec2 blurStep = vec2(1.0f, 0.0f);

uniform float blurAmount = 1.0f;

#include "res://shaders/BackgroundBlur.gdshaderinc"

#include "res://shaders/VentRefraction.gdshaderinc"

void fragment() {
    // Use SCREEN_UV instead of UV, because otherwise the textureAlbedo is stretched
    // across the plane and only a small part of it is visible on the screen
    if (ventBlurParameters.w > 0.0 && distortionFactor > 0.0)
        ALBEDO = refractVent(SCREEN_UV, TIME * layerAnimateSpeed);
    else
        ALBEDO = blurBackground(SCREEN_UV);
}
