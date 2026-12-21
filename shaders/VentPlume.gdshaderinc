#include "res://shaders/VentFlow.gdshaderinc"

// Relative discharge temperatures match VentHeatField at swimming depth.
float outletStrength(int kind) {
    if (kind == BLACK_SMOKER)
        return 1.0;
    if (kind == WHITE_SMOKER)
        return 0.85;
    return kind == DIFFUSE_VENT ? 0.52 : 0.38;
}

// Trace the same folds that refract light in the ordinary view. The hotter
// base shows through cooler sheets, clipped against the projected rock.
vec3 thermalPlume(VentSite site, vec2 slope, float drift, float surfaceHeight) {
    float radius = length(site.offset);
    if (radius >= 29.0 || surfaceHeight >= 10.0)
        return vec3(0.0);

    vec3 current = ventCurrent(site.seed, drift);
    vec3 glow = vec3(0.0);
    for (int i = 0; i < 7; ++i) {
        float z = (float(i) + 0.5) * (10.0 / 7.0);
        float h = z / 12.0;
        vec2 q = (site.offset + slope * z - ventCentre(current, h)) / ventWidth(h, site.type == DIFFUSE_VENT);
        if (dot(q, q) > 6.76)
            continue;

        // Shear the upper sheets sideways as the jet fans out. Successive
        // slices see the same travelling curl at increasing elevation.
        float phase = ventElevation(current.z, h);
        vec2 curl = vec2(sin(q.y * 3.7 + 4.8 * phase), cos(q.x * 2.8 - 3.9 * phase));
        q += curl * (0.08 + 0.19 * h);
        float hot = ventHeat(q, current.z, h);
        float fold = 1.0 - smoothstep(0.0, 0.055, abs(hot - 0.37));
        float exposure = smoothstep(surfaceHeight - 0.7, surfaceHeight + 0.7, z);
        vec3 tint = mix(vec3(0.65, 0.024, 0.31), vec3(1.0, 0.32, 0.034), hot * (1.0 - h));
        glow += tint * (hot * 0.072 + fold * 0.22) * exposure * (1.0 - h);
    }
    return glow * outletStrength(site.type) * (1.0 - smoothstep(21.0, 29.0, radius));
}

// Cooler seeps carry few suspended minerals. Leave the refraction visible
// through broken filaments rising along the same fracture as the deposits.
vec3 ventSeep(vec3 bed, VentSite site, vec2 slope, vec3 current, float surfaceHeight, float fade) {
    bool diffuse = site.type == DIFFUSE_VENT;
    vec2 axis = vec2(cos(site.seed * 35.0), sin(site.seed * 35.0));
    vec3 scatter = diffuse ? vec3(0.22, 0.29, 0.32) : vec3(0.31, 0.52, 0.51);
    for (int i = 0; i < 4; ++i) {
        float z = 1.0 + 2.0 * float(i);
        float h = z / 12.0;
        vec2 delta = site.offset + slope * z - ventCentre(current, h);
        vec2 q = vec2(dot(delta, axis), dot(delta, vec2(-axis.y, axis.x)));
        q /= vec2(diffuse ? 8.5 : 3.5, 1.6) * site.scale + 5.0 * h;
        if (dot(q, q) > 4.5)
            continue;

        vec4 section = ventSection(q, current.z, h, 0.4);
        float body = 1.0 - smoothstep(0.06, 1.18, dot(section.xy, section.xy));
        float wisp = smoothstep(0.46, 0.73, dot(section.zw, vec2(0.41, 0.59)));
        float exposed = smoothstep(surfaceHeight - 1.0, surfaceHeight + 1.0, z);
        float opacity = body * exposed * fade * (1.0 - h) * (0.08 + wisp);
        bed = mix(bed, scatter, opacity * (diffuse ? 0.046 : 0.088));
    }
    return bed;
}

// Mineral precipitation is concentrated where fresh fluid mixes with cold
// water. The envelope expands with the jet. Larger eddies carry progressively
// finer folds around its edge, all advected with the refracting water.
float ventDensity(vec2 q, float phase, float h, float pulse) {
    vec4 section = ventSection(q, phase, h, 0.0);
    vec2 p = mix(q, section.xy, 0.42 + 0.52 * h);
    float elevation = ventElevation(phase, h);
    vec2 curl = mix(q, p, 0.65) + vec2(0.51, -0.39) * elevation;
    float detail = textureLod(detailNoise, 0.155 * curl + 0.030 * section.wz, 0.65 + 1.1 * h).r;
    vec2 eddy = 0.36 * curl + 0.061 * vec2(detail, section.z);
    float grains = textureLod(detailNoise, eddy, 0.92 + 1.08 * h).r;
    float billow = dot(section.zw, vec2(0.56, 0.44));
    float radius = length(p) + 0.64 * (0.5 - billow) + 0.43 * (0.5 - detail) + 0.24 * (0.5 - grains);
    float cloud = 1.0 - smoothstep(0.25, 0.78, radius / pulse);
    float fringe = 1.0 - smoothstep(0.47, 1.14, radius / pulse);
    float flakes = smoothstep(0.34, 0.67, 0.37 * grains + 0.42 * detail + 0.21 * section.w);
    return cloud * (0.31 + 0.54 * billow) + fringe * flakes * 0.83;
}

// Composite successive cross sections from the mouth towards the camera.
// Turbulence is advected along the jet. It spreads out and loses fine detail
// as the effluent mixes with the surrounding water.
vec3 ventPlume(vec3 bed, VentSite site, vec2 slope, float drift, float surfaceHeight) {
    float radius = length(site.offset);
    if (radius >= 29.0 || surfaceHeight >= 10.0)
        return bed;

    vec3 current = ventCurrent(site.seed, drift);
    // Fade before halfway to the closest possible neighbouring field.
    float fade = 1.0 - smoothstep(21.0, 29.0, radius);
    if (site.type == DIFFUSE_VENT || site.type == ALKALINE_VENT)
        return ventSeep(bed, site, slope, current, surfaceHeight, fade);

    bool black = site.type == BLACK_SMOKER;
    vec3 shadow = black ? vec3(0.0013, 0.0024, 0.0044) : vec3(0.095, 0.148, 0.212);
    vec3 scatter = black ? vec3(0.064, 0.092, 0.124) : vec3(0.59, 0.66, 0.70);
    float extinction = fade * (black ? 1.51 : 0.58) * length(vec3(slope, 1.0));

    // Stop below the swimming plane. For each unit of ascent, follow the
    // viewing ray across the column and let intervening rock mask the jet.
    for (int i = 0; i < 10; ++i) {
        float z = float(i) + 0.5;
        // A ridge in front of the plume blocks the lower slices.
        float exposed = clamp(z + 0.5 - surfaceHeight, 0.0, 1.0);
        float h = z / 12.0;
        float width = ventWidth(h, false) * (black ? 1.09 : 0.94);
        vec2 q = (site.offset + slope * z - ventCentre(current, h)) / width;
        if (exposed <= 0.0 || dot(q, q) > 2.8 * 2.8)
            continue;

        float elevation = ventElevation(current.z, h);
        float pulse = 0.90 + 0.14 * sin(8.0 * elevation) + 0.09 * sin(13.0 * elevation + site.seed * 51.0);
        float density = ventDensity(q, current.z, h, pulse);
        if (density <= 0.0)
            continue;

        // Sample towards the cold key light to shade the interiors of the
        // billows. Dark sulphides absorb most of it, pale minerals scatter it.
        float cover = ventDensity(q - vec2(0.158, 0.177), current.z, h, pulse);
        float light = exp(-2.6 * cover) * (0.29 + 0.79 * smoothstep(0.04, 0.67, density));
        if (black)
            light *= mix(0.28, 1.0, smoothstep(0.04, 0.74, dot(q, q)));
        float dilution = (1.0 - 0.62 * h) * (1.0 - smoothstep(5.5, 10.0, z));
        float opacity = 1.0 - exp(-extinction * exposed * dilution * density);
        bed = mix(bed, shadow + scatter * light, opacity);
    }
    return bed;
}
