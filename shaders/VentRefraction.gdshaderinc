uniform sampler2D detailNoise : filter_linear_mipmap, repeat_enable;
uniform float layerAnimateSpeed;
uniform float distortionFactor;

// World XZ and distance to the bed, independent of the sliding collision map.
uniform vec3 ventCamera = vec3(0.0);

#include "res://shaders/VentFlow.gdshaderinc"

// Approximate a slice of the temperature anomaly along a ray. Clear mixing
// water extends further than the mineral cloud. Turbulence carries narrow
// sheets of warm water into the cooler surroundings.
float ventHeat(vec2 q, float phase, float h) {
    vec4 layer = ventSection(q, phase, h, 1.35);
    float envelope = 1.0 - smoothstep(0.12, 2.65, dot(layer.xy, layer.xy));
    float sheet = smoothstep(0.37, 0.63, dot(layer.zw, vec2(0.59, 0.41)));
    return envelope * (0.24 + 0.76 * sheet);
}

vec2 ventGradient(vec2 ray, float distanceToBase, float drift) {
    VentSite site = nearestVent(ventCamera.xy + ray * distanceToBase);
    float radius = length(site.offset);
    if (radius >= 29.0)
        return vec2(0.0);

    vec3 current = ventCurrent(site.seed, drift);
    bool diffuse = site.type == DIFFUSE_VENT;
    vec2 gradient = vec2(0.0);
    for (int i = 0; i < 3; ++i) {
        float z = 1.6 + float(i) * 3.4;
        float h = z / 12.0;
        float width = ventWidth(h, diffuse);
        vec2 q = (site.offset - ray * z - ventCentre(current, h)) / width;

        // Skip all eight noise reads beyond the envelope plus the largest
        // possible eddy displacement and the finite difference step.
        if (dot(q, q) > 2.7 * 2.7)
            continue;

        // Difference across a finite width of water, independent of pixel
        // size. This smooths the bends even when a cell fills the screen.
        float span = 0.30 + 0.19 * h;
        vec2 stepX = vec2(span / width, 0.0);
        vec2 stepY = stepX.yx;
        float dx = ventHeat(q + stepX, current.z, h) - ventHeat(q - stepX, current.z, h);
        float dy = ventHeat(q + stepY, current.z, h) - ventHeat(q - stepY, current.z, h);
        float weight = (1.0 - 0.043 * z) * (1.0 - z / distanceToBase);
        gradient += vec2(dx, dy) * weight / (2.0 * span);
    }

    float strength = site.type == ALKALINE_VENT ? 0.46 : 1.0;
    return gradient * strength * (1.0 - smoothstep(21.0, 29.0, radius));
}

vec3 refractVent(vec2 uv, float drift) {
    vec2 size = vec2(textureSize(textureAlbedo, 0));
    vec2 aspect = vec2(size.x / size.y, 1.0);
    vec2 ray = (uv * 2.0 - 1.0) * aspect;
    float height;
    float sigma = ventBlurSigma(ray, height);

    // Uniformly hot water stays clear. Only gradients across the ray bend it.
    float distanceToBase = max(1.0, ventCamera.z - PLUME_BASE);
    float openWater = 1.0 - smoothstep(ventView.w - 0.15, ventView.w - 0.045, height);
    openWater *= smoothstep(0.045, 0.23, height);
    vec2 edge = min(uv, 1.0 - uv) * aspect;
    float strength = distortionFactor * openWater * smoothstep(0.0, 0.035, min(edge.x, edge.y));
    vec2 bend = vec2(0.0);
    if (strength > 0.0) {
        vec2 gradient = ventGradient(ray, distanceToBase, drift);
        bend = strength * gradient / (0.65 + length(gradient));
    }

    // Sample the assembled bed, mats and smoke together. The existing blur
    // kernel also softens the sharpest folds as they move through focus.
    vec2 sampleUV = uv - 0.41 * bend / (distanceToBase * aspect);
    vec2 border = 0.5 / size;
    vec3 colour = blurWithSigma(clamp(sampleUV, border, 1.0 - border), size, sigma * (1.0 + length(bend)));

    // A weak directional Schlieren cue gives opposite edges of a fold
    // opposite contrast. Scale the transmitted light to keep voids dark.
    return colour * (1.0 + dot(bend, vec2(-0.64, -0.43)));
}
