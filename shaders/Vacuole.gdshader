shader_type spatial;
render_mode diffuse_lambert_wrap, depth_draw_never;

#include "res://shaders/WireframeModeOrganelles.gdshaderinc"

#include "res://shaders/MitochondrialMotion.gdshaderinc"

uniform sampler2D dissolveTexture : source_color;
uniform float dissolveValue = 0.0;
uniform float dissolveScale = 1.0;
uniform float outlineWidth = 0.05;
uniform vec4 growColor : source_color;
uniform vec4 tint : source_color = vec4(1.0);
uniform vec3 cytoplasmMotion = vec3(0.0);
global uniform float microbeFluorescence;

varying vec3 sac;
varying vec2 lag;

void vertex() {
    sac = NORMAL;
    float phase = TIME * 0.82 + variation.y;
    float stretch = 1.0 + 0.075 * cos(variation.x) + 0.021 * sin(phase);
    vec3 scale = vec3(stretch, 0.84, 0.94 / stretch);
    float angle = flexAngle(TIME);
    mat2 turn = mat2(vec2(cos(angle), -sin(angle)), vec2(sin(angle), cos(angle)));
    lag = cytoplasmMotion.xy * turn;
    lag /= 1.0 + length(lag);

    // Taper the sac, then bend it with the same curve as the contact shadow.
    float taper = 0.14 * sin(variation.x * 2.0) + 0.026 * sin(phase * 1.4);
    VERTEX *= scale;
    NORMAL /= scale;
    float width = 1.0 + taper * VERTEX.x;
    NORMAL.yz /= width;
    NORMAL.x -= taper * dot(VERTEX.yz, NORMAL.yz);
    VERTEX.yz *= width;
    vec2 curve = bend(VERTEX.x, TIME);
    VERTEX.z += curve.x;
    NORMAL.x -= curve.y * NORMAL.z;

    // A little shear at the poles lets the membrane yield to the moving contents.
    VERTEX.xz -= 0.19 * lag * VERTEX.y;
    NORMAL.y += 0.19 * dot(lag, NORMAL.xz);
    VERTEX.xz = turn * VERTEX.xz;
    NORMAL.xz = turn * NORMAL.xz;
    NORMAL = normalize(NORMAL);
}

// Sparse suspended particles, fading out before they reach the wall.
float suspension(vec2 p, float phase) {
    vec2 cell = floor(p);
    vec2 seed = fract(sin(vec2(dot(cell, vec2(13.1, 41.7)), dot(cell, vec2(37.2, 17.3)))) * 4375.7);
    vec2 delta = fract(p) - 0.5 - 0.28 * sin(seed * 6.28 + phase);
    float radius = mix(0.036, 0.15, seed.x * seed.y);
    float pixel = max(fwidth(p.x), fwidth(p.y));
    return (1.0 - smoothstep(radius * 0.45, radius + pixel, length(delta))) *
        smoothstep(0.31, 0.85, seed.y) * (1.0 - smoothstep(0.14, 0.45, pixel));
}

void fragment() {
    float phase = TIME * 0.68 + variation.y;
    float facing = clamp(dot(NORMAL, VIEW), 0.0, 1.0);
    float rim = 1.0 - smoothstep(0.0, 0.38, facing);
    float lip = exp(-95.0 * (facing - 0.42) * (facing - 0.42));

    // The liquid fills the whole sac. Density bands and particles move farther
    // near its centre, with a counterflow at the wall and a twist during turns.
    vec2 p = sac.xz;
    float depth = max(0.0, 1.0 - dot(p, p));
    vec2 flow = lag * (1.13 * depth - 0.17) + vec2(-p.y, p.x) * cytoplasmMotion.z;
    vec2 drift = 0.054 * sin(phase * vec2(0.78, -0.63) + p.yx * 3.2);
    vec2 liquid = p + flow + drift;
    vec2 uv = liquid * 0.39 + variation.x * 0.13;
    float mist = texture(dissolveTexture, uv).r;
    float grain = texture(dissolveTexture, (p + flow * 0.58 - drift) * 1.55).r;
    float dust = suspension(liquid * 4.6 + variation.x, phase) * smoothstep(0.0, 0.36, depth);
    float lens = length(p + lag * 0.54 + drift + 0.065 * (mist - 0.4));
    float caustic = exp(-80.0 * (lens - 0.73) * (lens - 0.73)) * facing;
    float glint = max(dot(NORMAL, vec3(-0.48, 0.55, 0.68)), 0.0);
    float reflection = 0.36 * pow(glint, 16.0) + 0.72 * pow(glint, 124.0);
    vec3 water = mix(vec3(0.012, 0.16, 0.22), vec3(0.14, 0.74, 0.61),
        clamp(0.24 + mist * 0.56 + 0.18 * grain + 0.43 * caustic - 0.19 * lip, 0.0, 1.0));
    vec3 pearl = vec3(0.64, 0.98, 0.88);
    float shine = 0.68 * rim + 0.28 * caustic + reflection + 0.47 * dust;
    ALBEDO = mix(water, pearl, rim * 0.82) * tint.rgb;
    EMISSION = pearl * shine + microbeFluorescence * vec3(0.04, 0.36, 0.86) * (rim + 0.24 * caustic);
    ROUGHNESS = 0.28;
    float cutoff = dot(texture(dissolveTexture, UV * dissolveScale).rgb, vec3(0.3)) - dissolveValue;
    ALPHA = min(0.94, 0.32 + 0.18 * mist + 0.22 * lip + 0.63 * shine) * step(0.0, cutoff);
    EMISSION += growColor.rgb * (1.0 - step(outlineWidth, cutoff)) * dissolveValue;

    if (wireframeMode) {
        applyOrganelleWireframe(NORMAL, VIEW, ALBEDO, EMISSION, ALPHA);
        SPECULAR = 0.0;
    }
}
