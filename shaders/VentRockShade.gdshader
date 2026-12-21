shader_type spatial;
render_mode unshaded, depth_draw_never, shadows_disabled, cull_back;

#include "res://shaders/WaterLight.gdshaderinc"
#include "res://shaders/WaterHaze.gdshaderinc"
#include "res://shaders/VentMinerals.gdshaderinc"
#include "res://shaders/VentFlow.gdshaderinc"
#include "res://shaders/VentRelief.gdshaderinc"

uniform sampler2D bedMap : filter_linear, repeat_enable;
uniform sampler3D contactMap : filter_linear, repeat_disable;
instance uniform int contactIndex = 0;

varying vec3 groundPoint;
varying vec4 contact;
varying vec4 crust;

// Each cubic block stores proximity to one sculpt at 48 samples per axis.
// The cube spans 1.75 times the longest side of its bounds. Keep samples
// inside the block, including when a blade is pointing down into a trench.
float rockDistance(vec3 local, float extent) {
    vec3 p = local / (1.75 * extent);
    vec3 uvw = clamp(p + 0.5, vec3(0.011), vec3(0.989));
    ivec3 size = textureSize(contactMap, 0);
    uvw.z = (uvw.z + float(contactIndex)) * float(size.x) / float(size.z);
    return (1.0 - textureLod(contactMap, uvw, 0.0).r) * (10.0 / 48.0) * 1.75 * extent;
}

void vertex() {
    // The terrain can rotate about all three axes. Lay the grid horizontally,
    // then probe the mesh in its own frame for contact and overhanging ledges.
    vec3 centre = MODEL_MATRIX[3].xyz;
    float extent = length(MODEL_MATRIX[0].xyz);
    mat3 toLocal = transpose(mat3(MODEL_MATRIX)) / extent;
    // UV is the anchor in the grid for both the bed and every vertex of a
    // loose fragment. Keep each fragment rigid on steep parts of the slope.
    vec2 offset = UV * extent * 0.84;
    vec2 point = centre.xz + offset;
    vec2 uv = point / 256.0 + 0.5 / vec2(textureSize(bedMap, 0));
    vec2 ground = textureLod(bedMap, uv, 0.0).rg;
    float fault = faultHeight(point);
    float floorY = bedLevel(ground.x - bedDistance, fault) + bedDistance - 15.0;
    float depth = clamp(floorY, -13.0, -1.2);
    vec3 base = vec3(offset.x, depth - centre.y, offset.y);
    float foot = rockDistance(toLocal * base, extent);
    vec3 middle = vec3(offset.x, depth * 0.45 - centre.y, offset.y);
    float side = rockDistance(toLocal * middle, extent);
    float distance = min(foot, side + 0.66);
    vec3 overhang = vec3(offset.x, -centre.y, offset.y) + 3.3 * VENT_KEY;
    float shade = min(side, rockDistance(toLocal * overhang, extent) + 0.82);
    float lip = 1.0 - smoothstep(0.44, 5.8, distance);
    float shelf = (1.0 - smoothstep(0.13, 0.64, -fault)) *
        (1.0 - smoothstep(faultLevel - 0.20, faultLevel, fault));
    float margin = max(abs(UV.x), abs(UV.y));
    shelf *= 1.0 - smoothstep(0.86, 1.0, margin);
    contact = vec4(distance, shade, ground.y, shelf);
    crust = ventCrust(point);

    // Let the rubble rise out of the defocused bed. Keep the entire
    // transparent layer below the cell even at the lip of a deep fault.
    float relief = textureLod(detailNoise, point * 0.0095, 1.25).r;
    float level = mix(-4.9, depth, 0.19) + lip * (1.73 + 1.29 * relief);
    vec3 shift = vec3(VERTEX.x - UV.x, VERTEX.z, VERTEX.y - UV.y) * extent * 0.84;
    groundPoint = vec3(point.x, min(level, -1.45), point.y) + shift;
    POSITION = PROJECTION_MATRIX * VIEW_MATRIX * vec4(groundPoint, 1.0);
    if (wireframeMode || ((shelf <= 0.001 || distance > 5.0) && UV2.x > 0.0))
        POSITION = vec4(0.0, 0.0, 0.0, 1.0);
}

void fragment() {
    // UV2.x rises from the buried edge of each stone to its crest.
    bool pebble = UV2.x > 0.0;
    vec2 p = groundPoint.xz;
    float broad = texture(detailNoise, p * 0.0052).r;
    float grain = texture(detailNoise, p * 0.019 + 0.0063 * broad).r;
    float grit = texture(detailNoise, p * 0.068 + 0.004 * grain).r;
    float sand = texture(detailNoise, p * 0.21).r;
    float tooth = 0.42 * grain + 0.34 * grit + 0.24 * sand;
    float radius = contact.x + 2.74 * (broad - 0.5) + 1.87 * (grain - 0.5) + 0.81 * (grit - 0.5);
    float apron = 1.0 - smoothstep(0.75, 4.0, radius);
    float cavity = 1.0 - smoothstep(0.60, 2.5, contact.x);
    float shadow = 1.0 - smoothstep(0.15, 7.6, contact.y);
    float shallow = smoothstep(0.22, 0.89, contact.z);
    float gritBank = smoothstep(0.29, 0.67, tooth + 0.24 * apron) * shallow;
    float dust = gritBank * (1.0 - smoothstep(1.5, 5.8, radius));
    float fill = max(apron, 0.56 * dust);

    float relief = 0.71 * broad + 0.27 * grain + 0.12 * grit + 0.034 * sand + 0.27 * fill;
    vec3 slope = normalize(cross(dFdy(groundPoint), dFdx(groundPoint)));
    if (slope.y < 0.0)
        slope = -slope;
    vec3 normal = rockNormal(groundPoint, slope, relief * (pebble ? 0.24 : 0.85));
    float face = max(dot(normal, VENT_KEY), 0.0);
    float rim = max(dot(normal, VENT_RIM), 0.0);
    vec3 light = vec3(0.13, 0.21, 0.32) + face * face * vec3(0.56, 0.78, 0.95);
    light += vec3(0.08, 0.17, 0.21) * rim * rim;
    vec3 rock = mix(vec3(0.004, 0.011, 0.025), vec3(0.095, 0.162, 0.19), grain);
    vec3 soil = mix(rock, vec3(0.155, 0.144, 0.091), dust * grit);
    float fleck = smoothstep(0.61, 0.87, tooth + 0.08 * apron + 0.08 * crust.a);
    float flakes = smoothstep(0.66, 0.9, sand + 0.24 * (grit - 0.5));
    vec3 bed = mix(soil, crust.rgb * (0.34 + 0.72 * grit), fleck);
    bed *= light * (0.26 + 0.67 * sand + 0.87 * grit * grit);
    bed += crust.rgb * fleck * (0.05 + 0.14 * crust.a + 0.4 * flakes);
    bed *= (1.0 - 0.78 * cavity) * (1.0 - 0.39 * shadow);
    vec3 dark = vec3(0.0007, 0.002, 0.006);
    vec3 lit = mix(dark, bed, fill);
    float opacity = max(0.61 * shadow, 0.92 * fill);
    if (pebble) {
        float fresh = smoothstep(0.71, 0.99, UV2.y + 0.18 * crust.a);
        vec3 stone = mix(0.018 + 1.07 * rock, 0.42 * crust.rgb, fresh);
        lit = stone * light * (0.046 + UV2.x * (0.42 + 0.76 * grit));
        lit += crust.rgb * fresh * flakes * 0.29;
        opacity = (1.0 - smoothstep(2.2, 5.0, contact.x)) * (0.21 + 0.71 * shallow);
    }
    float path = clamp(-groundPoint.y / 12.0, 0.0, 1.0);
    WaterLight water = sampleWaterLight(p, path, TIME);
    vec2 flow = p * 0.0007 + vec2(0.004, -0.003) * TIME * layerAnimateSpeed;
    vec2 noise = vec2(texture(noiseTex1, flow).r, texture(noiseTex2, flow).r);
    ALBEDO = applyWaterHaze(lit * water.transmission, 0.63, flow, flow.yx, noise);
    ALPHA = contact.w * opacity;
}
