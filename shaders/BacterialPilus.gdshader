shader_type spatial;
render_mode depth_prepass_alpha, diffuse_lambert_wrap;

#include "res://shaders/WireframeModeOrganelles.gdshaderinc"
#include "res://shaders/AppendageMotion.gdshaderinc"

uniform sampler2D dissolveTexture : source_color;
uniform float dissolveValue = 0.0;
uniform vec4 tint : source_color = vec4(1.0, 0.675, 0.35, 1.0);

uniform float shaftLength = 1.6;
// Family, signed bend, fibre radius and rib pitch in model units.
uniform vec4 pilusProfile = vec4(0.0, 0.9, 0.046, 0.23);

varying vec3 pigment;
varying float along;
varying float ribs;

// Distance out of the membrane and radius. The recessed base flares into a low collar.
const vec2 socket[] = {
    vec2(-0.17, 0.0), vec2(-0.17, 0.13), vec2(-0.13, 0.18), vec2(-0.04, 0.18),
    vec2(-0.02, 0.23), vec2(0.04, 0.25), vec2(0.09, 0.24), vec2(0.13, 0.18),
    vec2(0.15, 0.14), vec2(0.18, 0.16), vec2(0.22, 0.16), vec2(0.26, 0.11)
};

void vertex() {
    // Remap the 76 intervals of the shared cylinder along local -Z.
    int ring = int(round((1.0 - VERTEX.y) * 38.0));
    vec2 radial = vec2(VERTEX.x, -VERTEX.z);
    ribs = 0.0;
    if (ring < 12) {
        vec2 p = socket[ring];
        vec2 slope = socket[min(ring + 1, 11)] - socket[max(ring - 1, 0)];
        // Keep the lip wider than the fibre while narrowing the socket at the membrane.
        VERTEX = vec3(radial * (0.66 * p.y), -p.x);
        NORMAL = normalize(vec3(radial * slope.x, 0.66 * slope.y));
        float rim = smoothstep(0.14, 0.24, p.y);
        pigment = mix(0.23 * tint.rgb, mix(tint.rgb, vec3(1.0), 0.15), rim);
        along = p.x;
    } else {
        float t = min(float(ring - 12) / 56.0, 1.0);
        float bend = pilusProfile.y * 0.55;
        float radius = pilusProfile.z;
        float pad;
        // Centre and derivative in the lateral / outward plane. All four shafts leave
        // the collar axially. The crook turns past 90 degrees without folding the tube.
        vec2 centre = vec2(0.0, 0.30 + shaftLength * t);
        vec2 tangent = vec2(0.0, shaftLength);
        int family = int(pilusProfile.x);
        if (family == 0 || family == 1) {
            float bow = bend * (family == 0 ? 0.075 : 0.55);
            centre.x = bow * 0.5 * (1.0 - cos(TAU * t));
            tangent.x = bow * PI * sin(TAU * t);
            pad = family == 0 ? 1.48 : 2.12;
        } else if (family == 2) {
            float a = PI * t;
            centre.x = 0.55 * bend * sin(2.0 * a) * sin(a);
            tangent.x = 0.55 * bend * PI * (2.0 * cos(2.0 * a) * sin(a) + sin(2.0 * a) * cos(a));
            pad = 1.86;
        } else {
            float angle = 2.04 * max(0.0, (t - 0.75) * 4.0);
            // Keep the crook wider than the tube, even on the shorter shaft.
            float straight = (shaftLength - 0.18) * min(t / 0.75, 1.0);
            centre = vec2(0.21 * pilusProfile.y * (1.0 - cos(angle)), 0.30 + straight + 0.21 * sin(angle));
            tangent = vec2(pilusProfile.y * sin(angle), cos(angle));
            pad = 1.65;
        }

        // Transport each cross section around the bend. An ellipsoidal end closes the
        // fibre with a blunt contact surface along its final tangent.
        tangent = normalize(tangent);
        vec3 axis = vec3(tangent.x, 0.0, -tangent.y);
        vec3 normal = vec3(radial.x * tangent.y, radial.y, radial.x * tangent.x);
        VERTEX = vec3(centre.x, 0.0, -centre.y);
        along = 0.30 + shaftLength * t;
        pigment = mix(0.77 * tint.rgb, mix(tint.rgb, vec3(1.0), 0.26), t);
        if (ring <= 68) {
            VERTEX += normal * radius;
            NORMAL = normal;
            ribs = smoothstep(0.0, 0.06, t) * (1.0 - smoothstep(0.95, 1.0, t));
        } else {
            float neck = acos(1.0 / pad);
            float angle = mix(-neck, PI * 0.5, float(ring - 68) / 8.0);
            float height = 0.30 / (1.0 + sin(neck));
            float offset = height * (sin(angle) + sin(neck));
            VERTEX += axis * offset + normal * (radius * pad * cos(angle));
            NORMAL = normalize(normal * (height * cos(angle)) + axis * (radius * pad * sin(angle)));
            pigment = mix(0.84 * tint.rgb, mix(tint.rgb, vec3(1.0), 0.56), smoothstep(0.0, 0.21, offset));
            along += offset;
        }
    }

    if (wigglyNess > 0.0) {
        VERTEX += attachmentDisplacement(NODE_POSITION_WORLD, mat3(MODEL_MATRIX));
    }
}

void fragment() {
    float grain = texture(dissolveTexture, vec2(along * 0.45, UV.x)).r;
    // Suppress the helical relief once individual ribs become smaller than a pixel.
    float turn = along / pilusProfile.w;
    float relief = ribs * (1.0 - smoothstep(0.15, 0.50, fwidth(turn)));
    float ridge = cos(TAU * (turn - UV.x));
    float facing = clamp(dot(NORMAL, VIEW), 0.0, 1.0);
    vec3 colour = pigment * (0.9 + 0.20 * grain + 0.19 * ridge * relief);
    ALBEDO = colour * 0.86;
    EMISSION = colour * (0.12 + 0.12 * facing);
    ROUGHNESS = 0.36;
    ALPHA = smoothstep(dissolveValue - 0.03, dissolveValue + 0.03, 0.04 + 0.92 * grain);

    if (wireframeMode) {
        applyAppendageWireframe(NORMAL, VIEW, ALBEDO, EMISSION, ALPHA, tint.rgb);
        SPECULAR = 0.0;
    }
}
