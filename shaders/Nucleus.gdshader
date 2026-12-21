shader_type spatial;
render_mode depth_prepass_alpha, diffuse_lambert_wrap;

#include "res://shaders/WireframeModeOrganelles.gdshaderinc"

global uniform float microbeFluorescence;
uniform vec4 tint : source_color = vec4(1.0);
uniform sampler2D dissolveTexture : source_color;
uniform float dissolveValue : hint_range(0, 1) = 0.0;
uniform float dissolveScale = 1.8;
uniform float outlineWidth = 0.1;
uniform vec4 growColor : source_color = vec4(0.176419, 0.176419, 0.176419, 1.0);

// NuclearComplex encodes the structure in red, pore/ribbon profile in green
// and the individual strand or sheet in blue. UVs span the entire organelle.
const int innerEnvelope = 0;
const int outerEnvelope = 1;
const int pore = 2;
const int nucleolus = 3;
const int chromatin = 4;
const int sheet = 5;
varying flat int structure;
varying vec3 position;

void vertex() {
    structure = int(round(COLOR.r * 8.0));
    position = VERTEX;
    float wave = sin(TIME * 0.63 + VERTEX.z * 1.6 + VERTEX.x * 1.3);
    // Use the same displacement field for the sheet edges and their tubular junctions.
    if (structure >= sheet) {
        VERTEX.y += 0.085 * wave;
        VERTEX.xz *= 1.0 + 0.018 * wave;
    } else if (structure == chromatin) {
        VERTEX.xz += 0.055 * sin(TIME * vec2(0.47, 0.59) + COLOR.b * 19.0 + VERTEX.zx);
    } else if (structure == nucleolus) {
        VERTEX.xz += 0.04 * vec2(sin(TIME * 0.4), cos(TIME * 0.29));
    } else {
        VERTEX *= 1.0 + 0.012 * wave;
    }

    // Keep the whole assembly aligned with OrganelleContact.
    float angle = cos(TIME * 0.5) * PI * 15.0 / 360.0;
    mat2 turn = mat2(vec2(cos(angle), -sin(angle)), vec2(sin(angle), cos(angle)));
    VERTEX.xz = turn * VERTEX.xz;
    NORMAL.xz = turn * NORMAL.xz;
}

void fragment() {
    float facing = clamp(dot(NORMAL, VIEW), 0.0, 1.0);
    float rim = (1.0 - facing) * (1.0 - facing);
    float cutoff = dot(texture(dissolveTexture, UV * dissolveScale).rgb, vec3(0.3)) + 0.5 - dissolveValue;
    vec2 p = position.xz + position.y * vec2(0.21, -0.17);
    float grain = texture(dissolveTexture, p * 1.57).r;
    vec3 blue = microbeFluorescence * vec3(0.035, 0.32, 0.75);
    vec3 pigment = tint.rgb * (0.87 + 0.38 * grain);
    ROUGHNESS = 0.42;

    if (structure == innerEnvelope) {
        // Dense peripheral chromatin breaks into smaller islands nearer the centre.
        vec2 drift = sin(p.yx * 3.1 + TIME * vec2(0.27, -0.34)) * 0.05;
        float islands = texture(dissolveTexture, (p + drift) * 0.39).r;
        float density = smoothstep(0.18, 0.63, 0.67 * islands + 0.33 * grain + 0.14 * rim);
        ALBEDO = mix(vec3(0.66, 0.53, 0.43), vec3(0.18, 0.07, 0.13), density) * pigment;
        EMISSION = ALBEDO * 0.18 + blue * (0.05 + 0.15 * density);
        ALPHA = 0.12 + 0.39 * density + 0.28 * rim;
    } else if (structure == outerEnvelope) {
        ALBEDO = vec3(0.92, 0.80, 0.55) * pigment;
        EMISSION = ALBEDO * (0.11 + 0.66 * rim) + blue * (0.12 + 0.8 * rim);
        ALPHA = 0.095 + 0.08 * grain + 0.63 * rim;
        ROUGHNESS = 0.32;
    } else if (structure == pore) {
        // Raised lips catch the light above a darker recessed channel.
        float lip = smoothstep(0.16, 0.98, COLOR.g);
        ALBEDO = mix(vec3(0.14, 0.08, 0.09), vec3(1.0, 0.84, 0.56), lip) * pigment;
        EMISSION = (0.52 * ALBEDO + blue * 0.69) * lip;
        ALPHA = 0.29 + 0.37 * lip;
    } else if (structure == nucleolus) {
        float granules = smoothstep(0.24, 0.67, grain);
        ALBEDO = mix(vec3(0.085, 0.015, 0.052), vec3(0.52, 0.22, 0.12), granules) * tint.rgb;
        EMISSION = ALBEDO * 0.20 + vec3(0.54, 0.21, 0.08) * rim + blue * (0.10 + 0.26 * granules);
        ALPHA = 1.0;
    } else if (structure == chromatin) {
        ALBEDO = vec3(0.46, 0.16, 0.15) * pigment;
        EMISSION = ALBEDO * 0.27 + blue * 0.40;
        ALPHA = (0.45 + 0.39 * grain) * smoothstep(0.0, 0.12, min(COLOR.g, 1.0 - COLOR.g));
    } else {
        float edge = structure == sheet ? pow(abs(COLOR.g * 2.0 - 1.0), 3.0) : facing;
        float ribosomes = structure == sheet ? smoothstep(0.57, 0.74, grain) : 0.0;
        ALBEDO = mix(vec3(0.39, 0.20, 0.21), vec3(0.93, 0.62, 0.35), edge) * pigment;
        EMISSION = ALBEDO * (0.17 + 0.17 * edge + 0.51 * ribosomes) + blue * (0.19 + 0.42 * edge);
        ALPHA = 0.56 + 0.27 * edge + 0.12 * ribosomes;
    }

    ALPHA *= step(0.5, cutoff);
    EMISSION += growColor.rgb * (1.0 - step(0.5 + outlineWidth, cutoff)) * dissolveValue;

    if (wireframeMode) {
        applyOrganelleWireframe(NORMAL, VIEW, ALBEDO, EMISSION, ALPHA);
        SPECULAR = 0.0;
    }
}
