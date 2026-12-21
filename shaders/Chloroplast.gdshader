shader_type spatial;
render_mode depth_prepass_alpha, diffuse_lambert_wrap;

#include "res://shaders/WireframeModeOrganelles.gdshaderinc"

// Use the same longitudinal bend as the contact shadow.
#include "res://shaders/MitochondrialMotion.gdshaderinc"

global uniform float microbeFluorescence;
uniform vec3 pigmentReflection = vec3(0.0);
uniform vec4 tint : source_color = vec4(1.0);
uniform sampler2D dissolveTexture : source_color;
uniform float dissolveValue : hint_range(0, 1) = 0.0;
uniform float dissolveScale = 2.0;
uniform float outlineWidth = 0.05;
uniform vec4 growColor : source_color = vec4(0.262745, 0.309804, 0.235294, 1.0);

// ChloroplastGrana stores the material in red, edge profile in green,
// disc height in blue and the stack index in alpha.
void vertex() {
    float x = VERTEX.x;
    float phase = TIME * 0.72 + variation.y;
    if (COLOR.r > 0.4) {
        // A common roll field keeps each lamella attached to the moving stacks.
        float wave = phase + x * 2.6;
        float roll = 0.082 * sin(wave) + 0.16 * sin(variation.x + x);
        float rollSlope = 0.082 * 2.6 * cos(wave) + 0.16 * cos(variation.x + x);
        NORMAL.x -= rollSlope * dot(NORMAL.yz, vec2(-VERTEX.z, VERTEX.y));
        mat2 tilt = mat2(vec2(cos(roll), sin(roll)), vec2(-sin(roll), cos(roll)));
        VERTEX.yz = tilt * VERTEX.yz;
        NORMAL.yz = tilt * NORMAL.yz;
    }

    float widthPhase = x * 2.9 + variation.x;
    float width = 1.0 + 0.078 * sin(widthPhase) + 0.016 * sin(phase - 2.0 * x);
    float slope = 0.078 * 2.9 * cos(widthPhase) - 0.032 * cos(phase - 2.0 * x);
    vec2 curve = bend(x, TIME);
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

vec3 reflectPigment(vec3 green) {
    if (pigmentReflection.r == 0.0) {
        return green;
    }
    return pigmentReflection * green.g + vec3(0.26 * min(green.r, green.b));
}

void fragment() {
    float facing = clamp(dot(NORMAL, VIEW), 0.0, 1.0);
    float rim = (1.0 - facing) * (1.0 - facing);
    float grain = texture(dissolveTexture, UV * vec2(5.2, 3.5)).r;
    float cutoff = dot(texture(dissolveTexture, UV * dissolveScale).rgb, vec3(0.3)) + 0.5 - dissolveValue;
    vec3 pigment = tint.rgb * (0.85 + 0.36 * grain);
    vec3 blue = microbeFluorescence * vec3(0.015, 0.29, 0.63);

    if (COLOR.r > 0.75) {
        // Solid, individually rounded discs occlude each other in the depth prepass.
        float gleam = sin(variation.y + COLOR.a * 16.0 + COLOR.b * 2.4 - TIME * 0.87);
        float lip = smoothstep(0.17, 0.84, COLOR.g);
        float light = 0.12 + 0.43 * COLOR.b + 0.20 * facing + 0.22 * lip;
        vec3 green = mix(vec3(0.004, 0.049, 0.025), vec3(0.40, 0.98, 0.071), light * light);
        float glint = smoothstep(0.84, 1.0, dot(NORMAL, vec3(-0.36, 0.48, 0.8)));
        ALBEDO = reflectPigment(green) * pigment;
        EMISSION = ALBEDO * (0.32 + 0.08 * gleam + 0.28 * lip + 0.35 * glint) + blue * lip * 0.13;
        ROUGHNESS = 0.46;
        ALPHA = 1.0;
    } else if (COLOR.r > 0.4) {
        // Narrow, folded sheets bridge neighbouring grana at different heights.
        ALBEDO = reflectPigment(vec3(0.25, 0.67, 0.14)) * pigment;
        EMISSION = ALBEDO * (0.20 + 0.39 * COLOR.g) + blue * 0.13;
        ROUGHNESS = 0.37;
        ALPHA = 0.69 + 0.23 * COLOR.g;
    } else {
        bool inner = COLOR.r > 0.1;
        vec3 shell = inner ? vec3(0.012, 0.23, 0.105) : vec3(0.15, 0.71, 0.39);
        ALBEDO = reflectPigment(shell) * pigment;
        EMISSION = ALBEDO * (0.10 + 0.50 * rim + 0.13 * grain) + blue * rim;
        ROUGHNESS = inner ? 0.46 : 0.31;
        ALPHA = (inner ? 0.18 : 0.09) + 0.08 * grain + 0.55 * rim;
    }

    ALPHA *= step(0.5, cutoff);
    EMISSION += growColor.rgb * (1.0 - step(0.5 + outlineWidth, cutoff)) * dissolveValue;

    if (wireframeMode) {
        applyOrganelleWireframe(NORMAL, VIEW, ALBEDO, EMISSION, ALPHA);
        SPECULAR = 0.0;
    }
}
