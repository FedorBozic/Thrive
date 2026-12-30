shader_type spatial;
render_mode unshaded, depth_prepass_alpha;

uniform float wigglyNess = 1.0;
uniform float movementWigglyNess = 1.0;
uniform float dissolveValue = 0.0;
uniform bool wireframeMode = false;
global uniform float microbeFluorescence;

// DOM and POM protein shares in percentage points, followed by the site radius.
uniform vec3 expression = vec3(0.0);
uniform vec4 digestionPulse = vec4(0.0);
uniform float uptakeGlow : hint_range(0.0, 1.0) = 0.0;

#include "res://shaders/MembraneMotion.gdshaderinc"
#include "res://shaders/Filament.gdshaderinc"

varying float visibility;
varying float activity;
varying float detail;

void vertex() {
    // Collapse whole unused complexes before rasterization. At field scale leave just the
    // membrane pigment. Projection accounts for the editor's larger cell scale.
    float level = UV2.x > 0.0 ? expression.x : expression.y;
    vec4 projected = PROJECTION_MATRIX * MODELVIEW_MATRIX * vec4(VERTEX, 1.0);
    float pixels = expression.z * length(MODEL_MATRIX[1].xyz) * VIEWPORT_SIZE.y
        * abs(PROJECTION_MATRIX[1][1]) / max(0.001, projected.w);
    // Below a few pixels draw a soft dot. Resolve the pore or cleft only on close inspection.
    detail = smoothstep(4.0, 10.0, pixels);
    bool halo = UV2.y < 0.0;
    visibility = smoothstep(0.45, 1.65, pixels * (halo ? 2.0 : 1.0)) * (1.0 - smoothstep(0.0, 0.16, dissolveValue));
    activity = 0.0;
    if (level < abs(UV2.x) || dissolveValue >= 0.16 || (halo && uptakeGlow <= 0.0)) {
        VERTEX = vec3(0.0);
    } else {
        vec3 axis = 2.0 * COLOR.rgb - 1.0;
        vec3 offset = VERTEX - digestionPulse.xyz;
        activity = digestionPulse.w * exp(-7.5 * dot(offset, offset));
        float slope = bendFilament(VERTEX);
        vec2 side = vec2(-filamentFrame.y, filamentFrame.x);
        NORMAL.xz -= filamentFrame.xy * (slope * dot(NORMAL.xz, side));
        axis.xz -= filamentFrame.xy * (slope * dot(axis.xz, side));
        vec2 angles;
        vec3 world = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
        VERTEX += membraneDisplacement(VERTEX, world, NODE_POSITION_WORLD, angles);
        vec3 eye = PROJECTION_MATRIX[3][3] == 0.0 ? normalize(-(MODELVIEW_MATRIX * vec4(VERTEX, 1.0)).xyz)
            : vec3(0.0, 0.0, 1.0);
        // Avoid seeing the far-side assemblies through a translucent cell.
        visibility *= smoothstep(-0.32, 0.14, dot(normalize(MODELVIEW_NORMAL_MATRIX * axis), eye));
    }
}

void fragment() {
    bool pore = UV2.x > 0.0;
    vec3 pigment = pore ? vec3(0.17, 0.46, 0.42) : vec3(0.62, 0.39, 0.18);
    float pulse = activity * (pore ? 0.35 : 1.0);
    // Leave the local amber reaction legible when both food sources are available.
    float uptake = pore ? uptakeGlow * (1.0 - activity) : 0.0;
    vec3 teal = vec3(0.035, 0.76, 0.64);
    float facing = clamp(dot(NORMAL, VIEW), 0.0, 1.0);
    float rim = pow(1.0 - facing, 2.0);
    float r = length(UV);
    float aa = clamp(fwidth(r), 0.01, 0.33);
    float rimLine = 1.0 - smoothstep(0.0, 0.12 + aa, abs(r - 0.74));
    float lit = pore ? smoothstep(0.27, 0.61, r) : smoothstep(0.12, 0.42, UV2.y);
    float edge = 1.0 - smoothstep(0.56, 1.08, r);
    float opacity = visibility * mix(edge, pore ? 1.0 - smoothstep(0.79, 1.24, r) : 1.0, detail);
    // Let the membrane show through resting sites. Restore contrast locally during digestion.
    opacity *= mix(0.62, 1.0, smoothstep(0.0, 0.55, pulse));
    if (UV2.y < 0.0) {
        ALBEDO = teal;
        float glow = exp(-0.36 * r * r) * (1.0 - smoothstep(2.5, 3.5, r));
        ALPHA = visibility * uptake * glow * (wireframeMode ? 0.12 : 0.17);
    } else if (wireframeMode) {
        // Rings identify channels. A fork follows the two lobes around each catalytic cleft.
        vec2 fork = vec2(abs(UV.x), UV.y);
        vec2 tip = vec2(0.53, 0.48);
        float branch = length(fork - tip * clamp(dot(fork, tip) / dot(tip, tip), 0.0, 1.0));
        float stem = length(fork - vec2(0.0, clamp(fork.y, -0.63, 0.0)));
        float wire = 1.0 - smoothstep(0.045, 0.125 + aa, min(branch, stem));
        float ends = 1.0 - smoothstep(0.11, 0.21 + aa, min(distance(fork, tip), distance(fork, vec2(0.0, -0.63))));
        float signal = pore ? rimLine : (wire + 0.68 * ends) * smoothstep(0.4, 0.9, UV2.y);
        signal += rim * (pore ? 0.24 : 0.56);
        signal = mix(0.72, signal, detail);
        ALBEDO = (pigment + teal * uptake * 0.52) * (0.12 + 0.96 * signal) + vec3(0.88, 0.67, 0.36) * pulse;
        ALPHA = opacity * clamp(0.22 + signal + pulse, 0.0, 1.0);
    } else {
        float light = clamp(dot(NORMAL, normalize(vec3(-0.48, 0.64, 0.59))), 0.0, 1.0);
        float shine = pow(light, 12.0);
        float cavity = pore ? lit : smoothstep(0.18, 1.10, UV2.y)
            * (0.44 + 0.56 * smoothstep(0.0, 0.32, abs(UV.x)));
        vec3 colour = pigment * (0.16 + 0.56 * light + 0.24 * rim) + vec3(0.16, 0.21, 0.22) * shine;
        colour = mix(pigment * 0.065, colour, 0.16 + 0.84 * cavity);
        colour = mix(pigment * (0.58 + 0.16 * facing), colour, detail);
        colour *= 1.0 - 0.45 * microbeFluorescence;
        ALBEDO = colour + teal * uptake * mix(0.42, 0.58 * rimLine, detail)
            + vec3(0.86, 0.59, 0.26) * pulse * (0.55 + 0.40 * cavity);
        ALPHA = opacity * (0.73 + 0.26 * lit);
    }
}
