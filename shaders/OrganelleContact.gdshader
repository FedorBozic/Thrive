shader_type spatial;
render_mode unshaded, depth_draw_never, shadows_disabled, fog_disabled;

#include "res://shaders/MitochondrialMotion.gdshaderinc"

// Centre and half-extents in the parent mesh's XZ plane, before animated rotation.
instance uniform vec4 footprint = vec4(0.0, 0.0, 0.8, 0.8);
instance uniform float orientation = 0.0;
instance uniform float strength = 0.45;
uniform float dissolveValue : hint_range(0, 1) = 0.0;

varying vec2 offset;
varying vec2 lightOffset;

mat2 turn(float angle) {
    return mat2(vec2(cos(angle), -sin(angle)), vec2(sin(angle), cos(angle)));
}

void vertex() {
    // Match the rotation in OrganelleTransparent, including off-centre models.
    float jiggle = variation == vec2(0.0) ? cos(TIME * 0.5) * PI * 15.0 / 360.0 : flexAngle(TIME);
    mat2 axes = turn(jiggle + orientation);
    offset = VERTEX.xz * (footprint.zw + 1.15);
    VERTEX.xz = turn(jiggle) * footprint.xy + axes * offset;

    // Bias the diffuse shadow away from the upper-left highlights in view space.
    vec2 downRight = vec2(0.6, -0.8);
    lightOffset = vec2(dot(normalize(MODELVIEW_MATRIX[0].xyz).xy, downRight),
        dot(normalize(MODELVIEW_MATRIX[2].xyz).xy, downRight)) * axes;
}

void fragment() {
    // Rounded capsule distance keeps the penumbra equally wide along both axes.
    float radius = min(footprint.z, footprint.w);
    vec2 segment = footprint.zw - radius;
    vec2 local = offset;
    if (variation != vec2(0.0)) {
        local.y -= bend(clamp(local.x, -1.6, 1.6), TIME).x;
    }
    float distanceToEdge = length(max(abs(local) - segment, vec2(0.0))) - radius;
    float contact = 1.0 - smoothstep(-0.14, 0.42, distanceToEdge);
    vec2 softOffset = abs(local - lightOffset * 0.22);
    float ambient = 1.0 - smoothstep(-0.28, 0.91, length(max(softOffset - segment, vec2(0.0))) - radius);

    ALBEDO = vec3(0.001, 0.003, 0.006);
    ALPHA = strength * (0.34 * contact + 0.66 * ambient) * (1.0 - smoothstep(0.0, 0.8, dissolveValue));
}
