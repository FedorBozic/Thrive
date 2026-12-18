// Horizontal and vertical passes use the same focus at each point of the vent bed.
// The view contains the centre in height-map texels, the half-height in texels, and
// the height of the swimming plane. Other biomes leave it at zero.
uniform sampler2D ventHeights : filter_linear, repeat_disable;
uniform vec4 ventView = vec4(0.0);

vec3 blurVentBed(vec2 uv, vec2 size) {
    vec2 offset = (uv * 2.0 - 1.0) * vec2(size.x / size.y, 1.0) * ventView.z;
    vec2 mapUV = (ventView.xy + offset) / vec2(textureSize(ventHeights, 0));
    float height = texture(ventHeights, mapUV).r;

    // Keep a narrow band of sharp rock around the collision contour. The bed falls
    // further out of focus under magnification, leaving the cell and debris clear.
    float defocus = smoothstep(0.025, 0.27, abs(height - ventView.w));
    float farBlur = mix(0.62, 0.42, smoothstep(2.5, 18.0, ventView.z));
    float sigma = max(0.01, 2.0 * blurAmount * mix(0.22, farBlur, defocus));

    // Each bilinear lookup combines two adjacent Gaussian weights. Spreading individual
    // samples further apart would leave a grid on the brightest mineral flecks.
    vec2 pixel = blurStep / size;
    vec2 border = 0.5 / size;
    vec3 colour = textureLod(textureAlbedo, uv, 0.0).rgb;
    float total = 1.0;
    float exponent = -0.5 / (sigma * sigma);
    for (int i = 1; i <= 7; i += 2) {
        vec2 radius = vec2(float(i), float(i + 1));
        vec2 weights = exp(exponent * radius * radius);
        float weight = weights.x + weights.y;
        vec2 delta = pixel * (radius.x + weights.y / max(weight, 1e-12));
        vec3 pair = textureLod(textureAlbedo, max(uv - delta, border), 0.0).rgb;
        pair += textureLod(textureAlbedo, min(uv + delta, 1.0 - border), 0.0).rgb;
        colour += weight * pair;
        total += 2.0 * weight;
    }
    return colour / total;
}

vec3 blurBackground(vec2 uv) {
    vec2 size = vec2(textureSize(textureAlbedo, 0));
    if (ventView.w > 0.0)
        return blurVentBed(uv, size);

    vec2 s = blurAmount * blurStep / size;
    return
        0.0021587821843544993 * texture(textureAlbedo, uv - 6.4f * s).rgb +
        0.017919574546480063 * texture(textureAlbedo, uv - 4.8f * s).rgb +
        0.08875623000679331 * texture(textureAlbedo, uv - 3.2f * s).rgb +
        0.23180435116461087 * texture(textureAlbedo, uv - 1.6f * s).rgb +
        0.3192242279243133 * texture(textureAlbedo, uv).rgb +
        0.23180439642942974 * texture(textureAlbedo, uv + 1.6f * s).rgb +
        0.08875625263920274 * texture(textureAlbedo, uv + 3.2f * s).rgb +
        0.017919583599443834 * texture(textureAlbedo, uv + 4.8f * s).rgb +
        0.0019076926935783702 * texture(textureAlbedo, uv + 6.4f * s).rgb;
}
