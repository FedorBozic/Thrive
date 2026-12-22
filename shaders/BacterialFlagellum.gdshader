shader_type spatial;
render_mode depth_prepass_alpha, diffuse_lambert_wrap;

#include "res://shaders/WireframeModeOrganelles.gdshaderinc"

uniform sampler2D dissolveTexture : source_color;
uniform float dissolveValue = 0.0;
uniform vec4 tint : source_color = vec4(1.0);

// Initial and final coil radii, axial distance per turn and tube radius.
uniform vec4 coil = vec4(0.39, 0.39, 2.68, 0.058);
uniform float filamentLength = 4.8;
uniform float turn = 0.0;

// The inspector has a static body. Live cells supply the membrane motion and motor frame.
uniform float wigglyNess = 0.0;
uniform float movementWigglyNess = 0.0;
instance uniform vec4 cellX;
instance uniform vec4 cellY;
instance uniform vec4 cellZ;

#include "res://shaders/MembraneMotion.gdshaderinc"

varying vec3 pigment;
varying float depth;
varying float along;

// Each point gives a distance along the shaft and a radius. The first rings sit inside
// the membrane, then two collars surround the exposed drive shaft.
const vec2 motor[] = {
    vec2(-0.18, 0.0), vec2(-0.18, 0.11), vec2(-0.15, 0.16), vec2(-0.10, 0.16),
    vec2(-0.08, 0.11), vec2(-0.02, 0.11), vec2(0.00, 0.19), vec2(0.04, 0.20),
    vec2(0.08, 0.19), vec2(0.10, 0.113), vec2(0.15, 0.113), vec2(0.16, 0.15),
    vec2(0.20, 0.15), vec2(0.22, 0.10), vec2(0.23, 0.08), vec2(0.25, 0.08)
};

void vertex() {
    // The shared open cylinder has 176 intervals. Map its axis to local -Z (outward).
    int ring = int(round((1.0 - VERTEX.y) * 88.0));
    vec2 radial = vec2(VERTEX.x, -VERTEX.z);
    float angle = -TAU * turn;
    depth = 0.0;
    if (ring < 16) {
        vec2 profile = motor[ring];
        vec2 slope = motor[min(ring + 1, 15)] - motor[max(ring - 1, 0)];
        VERTEX = vec3(radial * profile.y, -profile.x);
        NORMAL = normalize(vec3(radial * slope.x, slope.y));
        float rim = smoothstep(0.115, 0.18, profile.y);
        pigment = mix(vec3(0.09, 0.25, 0.23), vec3(0.56, 0.87, 0.64), rim);
    } else {
        vec2 centre;
        vec2 slope;
        float radius;
        float distanceOut;
        if (ring < 28) {
            // A bent hook returns to the motor axis with an axial tangent at both ends.
            float t = float(ring - 15) / 13.0;
            vec2 bend = vec2(cos(angle), sin(angle));
            centre = bend * (0.059 * (1.0 - cos(TAU * t)));
            slope = bend * (0.059 * TAU / 0.45 * sin(TAU * t));
            radius = mix(0.08, coil.w, t);
            distanceOut = 0.25 + 0.45 * t;
            pigment = mix(vec3(0.83, 0.54, 0.17), vec3(0.80, 0.87, 0.46), t);
        } else {
            // Use distance, not a fixed number of waves. Increasing reach adds complete
            // and partial turns without stretching the spacing or the motor assembly.
            float t = min(1.0, float(ring - 28) / 146.0);
            float s = t * filamentLength;
            float a = angle + TAU * s / coil.z;
            vec2 direction = vec2(cos(a), sin(a));
            float r = mix(coil.x, coil.y, t);
            float u = min(s / 0.60, 1.0);
            float ramp = u * u * (3.0 - 2.0 * u);
            float dr = (coil.y - coil.x) / filamentLength * ramp + r * 10.0 * u * (1.0 - u);
            centre = direction * (r * ramp);
            slope = direction * dr + vec2(-direction.y, direction.x) * (TAU / coil.z * r * ramp);
            radius = coil.w;
            distanceOut = 0.70 + s;
            pigment = mix(vec3(0.20, 0.64, 0.54), vec3(0.50, 0.93, 0.72), t);
            depth = direction.y * ramp;
        }

        // Rotate each cross section into the plane perpendicular to its exact tangent.
        // The tangent always points outwards, so this frame stays continuous at the axis.
        vec3 tangent = normalize(vec3(slope, -1.0));
        float projection = dot(tangent.xy, radial);
        vec3 normal = vec3(radial - tangent.xy * (projection / (1.0 - tangent.z)), projection);
        float cap = max(0.0, float(ring - 174)) * (PI * 0.25);
        NORMAL = cos(cap) * normal + sin(cap) * tangent;
        VERTEX = vec3(centre, -distanceOut) + radius * NORMAL;
    }

    along = -VERTEX.z;

    if (wigglyNess > 0.0) {
        // Move the whole assembly by the displacement of its root, independent of shaft length.
        mat3 toMotor = mat3(cellX.xyz, cellY.xyz, cellZ.xyz);
        vec3 root = vec3(cellX.w, cellY.w, cellZ.w);
        vec3 centre = NODE_POSITION_WORLD - mat3(MODEL_MATRIX) * (toMotor * root);
        vec2 angles;
        VERTEX += toMotor * membraneDisplacement(root, NODE_POSITION_WORLD, centre, angles);
    }
}

void fragment() {
    float facing = clamp(dot(NORMAL, VIEW), 0.0, 1.0);
    float grain = texture(dissolveTexture, vec2(along * 0.45, UV.x)).r;
    vec3 colour = pigment * tint.rgb * (0.88 + 0.22 * grain);
    ALBEDO = colour * (0.76 + 0.23 * depth);
    EMISSION = colour * (0.10 + 0.14 * facing + 0.06 * depth);
    ROUGHNESS = 0.35;
    ALPHA = smoothstep(dissolveValue - 0.03, dissolveValue + 0.03, 0.04 + 0.92 * grain);

    if (wireframeMode) {
        applyOrganelleWireframe(NORMAL, VIEW, ALBEDO, EMISSION, ALPHA);
        SPECULAR = 0.0;
    }
}
