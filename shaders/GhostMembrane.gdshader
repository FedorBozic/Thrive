shader_type spatial;
render_mode unshaded, depth_draw_never, cull_disabled;

#include "res://shaders/WireframeModeCell.gdshaderinc"

global uniform float microbeFluorescence;
uniform float donorRadius = 0.0;
uniform vec4 tint : source_color = vec4(0.68, 0.86, 1.0, 1.0);
uniform vec4 membranePigment : source_color = vec4(0.0);
uniform vec4 ruptureSite = vec4(0.0);
uniform float dissolveValue : hint_range(0.0, 1.0) = 0.0;
instance uniform bool lysed = false;
instance uniform bool wireframeMode = false;

varying vec3 rest;
varying vec3 wound;
varying flat float seed;

// A ragged split through the near and far sides. Offset the two lips so the
// inside of the membrane shows through the torn edge as the shell tumbles.
float splitDistance(vec3 p, float phase) {
    float seam = p.z + 0.14 * p.y + 0.065 * sin(7.0 * p.x + phase);
    float width = 0.43 * (p.x - 0.04) + 0.088 * sin(13.0 * p.z + phase + p.y);
    float gap = abs(seam) - width + 0.03 * sin(26.0 * p.x + 11.0 * p.y);
    // Stop the cut before it crosses open water to another arm of a concave shell.
    return max(gap, p.x - 1.17);
}

void vertex() {
    // A shell uses the donor's rest mesh, or the original sphere for unassigned debris.
    bool donor = donorRadius > 0.0;
    float radius = donor ? donorRadius : 1.0;
    rest = VERTEX / radius;
    wound = rest;
    float width = length(ruptureSite.zw);
    if (donor && width > 0.0) {
        vec2 outward = ruptureSite.zw / width;
        vec2 local = (VERTEX.xz - ruptureSite.xy) / width;
        wound = vec3(1.0 + dot(local, outward), VERTEX.y / width, dot(local, vec2(-outward.y, outward.x)));
    }

    seed = fract(radius * length(MODEL_MATRIX[0].xyz) * 9.31);
    float phase = seed * TAU;
    vec3 p = rest;
    float fold = sin(p.x * 5.3 + phase + 1.7 * p.z) * cos(4.1 * p.z - phase);
    float crease = sin(9.0 * p.z + 3.0 * p.y + phase) * cos(7.0 * p.x);
    if (!donor) {
        p *= 1.0 + 0.058 * fold + 0.024 * crease;
        p.x *= 1.03 + 0.11 * seed;
        p.z = p.z * (0.93 - 0.12 * seed) + 0.11 * (p.x * p.x - 0.5);
    }
    p.y *= lysed ? 0.31 : 0.72;
    if (lysed) {
        float gap = splitDistance(wound, phase);
        float curl = exp(-36.0 * gap * gap);
        float scale = donor ? min(1.0, width / radius) : 1.0;
        p.y += scale * (0.13 * fold + 0.23 * curl * sin(6.0 * wound.z + 2.0 * wound.y));
        p.xz *= 1.0 + scale * (0.055 * crease + 0.11 * curl);
    }
    VERTEX = p * radius;
}

void fragment() {
    vec3 p = donorRadius > 0.0 ? rest : normalize(rest);
    float gap = lysed ? splitDistance(wound, seed * TAU) : 1.0;
    float aa = clamp(fwidth(gap), 0.005, 0.095);
    float lip = 1.0 - smoothstep(0.0, 0.045 + aa, abs(gap));
    vec3 n = normalize(NORMAL);
    float facing = abs(dot(n, VIEW));
    float rim = 1.0 - smoothstep(0.05, 0.46, facing);
    float intact = 1.0 - smoothstep(0.0, 1.0, dissolveValue);
    if (wireframeMode) {
        float radius = donorRadius > 0.0 ? length(UV - vec2(0.5)) / 0.49 : length(p.xz);
        float halo;
        float grain = 0.88 + 0.10 * sin(23.0 * p.x + 15.0 * p.z + seed * TAU);
        float signal = wireframeMembraneSignal(radius, 1.0 - facing, grain, halo);
        float coverage = membranePigment.a;
        float film = smoothstep(0.65 - 0.13 * coverage, 0.92 - 0.10 * coverage, radius);
        vec3 colour = mix(wireframeTint(tint.rgb), wireframeMembraneTint(membranePigment.rgb),
            coverage > 0.0 ? film : 0.0);
        signal += 0.29 * coverage * film + 1.24 * lip;
        ALBEDO = colour * signal;
        float alpha = min(0.64, 0.024 + 0.10 * halo + 0.50 * signal);
        ALPHA = alpha * smoothstep(-aa, aa, gap) * intact * (FRONT_FACING ? 1.0 : 0.27);
    } else {
        // Almost clear face, a darker inner line and a fine pearly outer reflection.
        float angle = dot(n, normalize(vec3(-0.65, 0.7, 0.18)));
        float wave = sin(12.0 * p.x + 4.0 * sin(6.0 * p.z + 2.0 * p.y) + seed * TAU);
        float thread = smoothstep(0.74, 1.0, wave) * (lysed ? 1.0 : 0.36);
        float glint = pow(max(0.0, angle), 10.0);
        float band = exp(-28.0 * abs(facing - 0.39 - 0.024 * wave));
        vec3 pearl = mix(vec3(0.55, 0.89, 0.79), vec3(1.0, 0.83, 0.59), 0.5 + 0.5 * wave);
        pearl = mix(pearl, vec3(0.37, 0.69, 0.87), smoothstep(0.16, 0.95, microbeFluorescence));
        vec3 film = pearl * (0.44 + 0.36 * angle + 0.16 * thread + 0.43 * rim);
        ALBEDO = mix(film, vec3(0.023, 0.065, 0.081), band) + pearl * (0.95 * glint + 0.56 * lip);
        float opacity = 0.034 + 0.036 * thread + 0.53 * rim + 0.33 * band + 0.34 * glint + 0.74 * lip;
        ALPHA = min(0.84, opacity) * smoothstep(-aa, aa, gap) * intact * (FRONT_FACING ? 1.0 : 0.49);
    }
}
