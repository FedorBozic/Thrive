// Baked from IceShelf.res in the same 512-unit XZ tile. RGB encode the top of
// the slab, top including crystals, and upper limit of the cast shadow, all in
// [-28, 12]. Alpha is slab coverage. Coarse mips measure nearby shelter.
uniform sampler2D iceMap : filter_linear_mipmap, repeat_enable;

vec4 sampleIce(vec2 p, float lod) {
    vec4 ice = textureLod(iceMap, p / 512.0, lod);
    return vec4(ice.rgb * 40.0 - 28.0, ice.a);
}

// Use the same displaced surface for the visible mesh and the focus estimate.
float iceElevation(vec2 p, float y, out vec2 slope) {
    // Broad changes in elevation carry whole crystal gardens with their parent
    // slab. Leave headroom at the closest zoom, even at the highest crest.
    vec2 along = vec2(0.021, -0.013);
    vec2 across = vec2(0.014, 0.037);
    float a = dot(p, along);
    float b = dot(p, across);
    float relief = sin(a) + 0.58 * cos(b);
    float t = clamp((relief + 1.23) / 1.44, 0.0, 1.0);
    float u = clamp((relief - 0.21) / 1.24, 0.0, 1.0);
    float basin = 1.0 - smoothstep(0.0, 1.0, t);
    float rise = 4.9 * smoothstep(0.0, 1.0, u);
    float elevation = y * 0.79 + rise - 15.0 * basin;

    // Tilt the normals with the long slopes. Derivative of smoothstep is 6t(1-t).
    slope = along * cos(a) - across * (0.58 * sin(b));
    slope *= 6.0 * (15.0 / 1.44 * t * (1.0 - t) + 4.9 / 1.24 * u * (1.0 - u));
    return min(elevation, 7.0) + 4.6 * (1.0 - exp(-max(0.0, elevation - 7.0) / 4.6));
}
