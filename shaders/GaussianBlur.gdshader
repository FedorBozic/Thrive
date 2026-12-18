shader_type canvas_item;
render_mode unshaded;

uniform sampler2D textureAlbedo : source_color, filter_linear_mipmap, repeat_enable;

uniform vec2 blurStep = vec2(1.0f, 0.0f);

uniform float blurAmount = 1.0f;

#include "res://shaders/BackgroundBlur.gdshaderinc"

void fragment() {
    COLOR.rgb = blurBackground(UV);

#if CURRENT_RENDERER == RENDERER_COMPATIBILITY
    COLOR.rgb = COLOR.rgb + 0.05f;
#endif

    COLOR.a = 1.0f;
}
