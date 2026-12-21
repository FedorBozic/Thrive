shader_type spatial;
render_mode depth_prepass_alpha, diffuse_lambert_wrap;

#include "res://shaders/WireframeModeOrganelles.gdshaderinc"

#include "res://shaders/MitochondrialMotion.gdshaderinc"

global uniform float microbeFluorescence;
uniform vec4 tint : source_color = vec4(1.0);
uniform sampler2D dissolveTexture : source_color;
uniform float dissolveValue : hint_range(0, 1) = 0.0;
uniform float dissolveScale = 1.5;
uniform float outlineWidth = 0.05;
uniform vec4 growColor : source_color = vec4(0.1863, 0.192127, 0.23, 1.0);

void vertex() {
    // The mesh stores the layer in red, fold depth in green and fold index in blue.
    // Anchor each crista at its root while the tip shifts inside the matrix.
    if (COLOR.r > 0.75) {
        float tip = COLOR.g * COLOR.g;
        float phase = COLOR.b * 23.0 + variation.x;
        VERTEX.x += tip * (0.060 * sin(phase) + 0.020 * sin(TIME * 1.14 + phase + variation.y));
        VERTEX.z *= 1.0 + tip * 0.22 * cos(phase);
    }

    float x = VERTEX.x;
    vec2 waves = vec2(variation.x * 1.9 + x * 2.6, variation.y + x * 3.0 - TIME);
    float width = 1.0 + dot(sin(waves), vec2(0.085, 0.024));
    float slope = dot(cos(waves), vec2(0.085 * 2.6, 0.024 * 3.0));
    vec2 curve = bend(x, TIME);
    // Inverse transpose of the taper and bend keeps highlights on the moving surface.
    NORMAL.yz /= width;
    NORMAL.x -= slope * dot(NORMAL.yz, VERTEX.yz) + NORMAL.z * curve.y;
    VERTEX.yz *= width;
    VERTEX.z += curve.x;

    float angle = flexAngle(TIME);
    mat2 turn = mat2(vec2(cos(angle), -sin(angle)), vec2(sin(angle), cos(angle)));
    VERTEX.xz = turn * VERTEX.xz;
    NORMAL.xz = turn * NORMAL.xz;
    NORMAL = normalize(NORMAL);
}

void fragment() {
    float facing = clamp(dot(NORMAL, VIEW), 0.0, 1.0);
    float rim = (1.0 - facing) * (1.0 - facing);
    float grain = texture(dissolveTexture, UV * vec2(4.8, 2.4)).r;
    float noise = dot(texture(dissolveTexture, UV * dissolveScale).rgb, vec3(0.3));
    float cutoff = noise + 0.5 - dissolveValue;
    vec3 pigment = tint.rgb * (0.86 + 0.38 * grain);

    if (COLOR.r > 0.75) {
        // Opaque crests participate in the depth prepass, hiding the far sides.
        float crest = smoothstep(0.24, 0.98, facing);
        float depth = smoothstep(0.0, 0.48, COLOR.g);
        float pulse = sin(COLOR.b * 13.0 + variation.y - TIME * 0.88);
        vec3 rose = mix(vec3(0.18, 0.02, 0.07), vec3(1.0, 0.44, 0.58), crest);
        float glint = smoothstep(0.85, 1.0, dot(NORMAL, vec3(-0.36, 0.48, 0.8)));
        ALBEDO = rose * pigment;
        EMISSION = rose * pigment * (0.10 + depth * (0.32 + 0.05 * pulse + 0.26 * glint));
        ROUGHNESS = 0.46;
        ALPHA = 1.0;
    } else {
        bool inner = COLOR.r > 0.25;
        vec3 shell = inner ? vec3(0.32, 0.032, 0.14) : vec3(0.68, 0.32, 0.57);
        ALBEDO = shell * pigment;
        EMISSION = shell * pigment * (0.06 + 0.59 * rim + 0.1 * grain)
            + vec3(0.018, 0.29, 0.70) * rim * microbeFluorescence;
        ROUGHNESS = inner ? 0.44 : 0.32;
        ALPHA = (inner ? 0.21 : 0.11) + 0.59 * rim + 0.09 * grain;
    }

    ALPHA *= step(0.5, cutoff);
    EMISSION += growColor.rgb * (1.0 - step(0.5 + outlineWidth, cutoff)) * dissolveValue;

    if (wireframeMode) {
        applyOrganelleWireframe(NORMAL, VIEW, ALBEDO, EMISSION, ALPHA);
        SPECULAR = 0.0;
    }
}
