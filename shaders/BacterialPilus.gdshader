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
// World position of the pad and blend from the inherited free shaft.
instance uniform vec4 pilusGrip = vec4(0.0);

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
    vec3 motion = vec3(0.0);
    if (wigglyNess > 0.0) {
        motion = attachmentDisplacement(NODE_POSITION_WORLD, mat3(MODEL_MATRIX));
    }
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
        VERTEX = vec3(centre.x, 0.0, -centre.y);
        float padLength = 0.30;
        float lengthAlong = shaftLength;
        if (pilusGrip.w > 0.0) {
            // Cancel membrane wobble at the tip only. Even a bending filament can change the
            // socket transform between simulation ticks while its contact stays on the rock.
            vec3 tip = inverse(mat3(MODEL_MATRIX)) * (pilusGrip.xyz - NODE_POSITION_WORLD) - motion;
            vec3 start = vec3(0.0, 0.0, -0.30);
            vec3 span = tip - start;
            float reach = max(0.001, length(span));
            vec3 down = -normalize(cellY.xyz);
            vec3 endAxis = normalize(span / reach + 0.55 * down);
            float cap = min(0.30, reach * 0.35);
            vec3 end = tip - cap * endAxis;

            // Cubic through the collar and pad with an outward initial tangent. The shaft
            // straightens under load and keeps a little of its inherited bend when slack.
            vec3 a = start + vec3(0.0, 0.0, -min(0.85, 0.36 * reach));
            vec3 b = end - endAxis * (0.28 * reach);
            float slack = 1.0 - smoothstep(shaftLength, shaftLength * 1.8, reach);
            float s = 1.0 - t;
            vec3 curve = s * s * (s * start + 3.0 * t * a) + t * t * (3.0 * s * b + t * end);
            vec3 derivative = s * s * (a - start) + 2.0 * s * t * (b - a) + t * t * (end - b);
            // Both the bend and its derivative vanish at the pad so the cap ends exactly at tip.
            curve.x += slack * bend * 3.0 * t * t * s * s;
            derivative.x += slack * bend * 2.0 * t * s * (s - t);
            VERTEX = mix(VERTEX, curve, pilusGrip.w);
            axis = normalize(mix(axis, normalize(derivative), pilusGrip.w));
            padLength = mix(padLength, cap, pilusGrip.w);
            lengthAlong = mix(shaftLength, reach - cap, pilusGrip.w);
        }

        // Rotate the radial frame from -Z onto the tangent without twisting the tube.
        vec3 normal = vec3(radial, 0.0);
        vec3 bisector = axis + vec3(0.0, 0.0, -1.0);
        normal -= bisector * (2.0 * dot(normal, bisector) / max(0.000001, dot(bisector, bisector)));
        along = 0.30 + lengthAlong * t;
        pigment = mix(0.77 * tint.rgb, mix(tint.rgb, vec3(1.0), 0.26), t);
        if (ring <= 68) {
            VERTEX += normal * radius;
            NORMAL = normal;
            ribs = smoothstep(0.0, 0.06, t) * (1.0 - smoothstep(0.95, 1.0, t));
        } else {
            float neck = acos(1.0 / pad);
            float angle = mix(-neck, PI * 0.5, float(ring - 68) / 8.0);
            float height = padLength / (1.0 + sin(neck));
            float offset = height * (sin(angle) + sin(neck));
            VERTEX += axis * offset + normal * (radius * pad * cos(angle));
            NORMAL = normalize(normal * (height * cos(angle)) + axis * (radius * pad * sin(angle)));
            pigment = mix(0.84 * tint.rgb, mix(tint.rgb, vec3(1.0), 0.56), smoothstep(0.0, 0.21, offset));
            along += offset;
        }
    }

    VERTEX += motion;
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
