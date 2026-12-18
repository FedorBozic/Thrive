shader_type spatial;
render_mode unshaded, skip_vertex_transform, depth_draw_never;

#include "res://shaders/WaterLight.gdshaderinc"
#include "res://shaders/WaterHaze.gdshaderinc"
#include "res://shaders/VentMinerals.gdshaderinc"
#include "res://shaders/VentPlume.gdshaderinc"
#include "res://shaders/VentRelief.gdshaderinc"

uniform sampler2D bedMap : filter_linear, repeat_enable;
uniform sampler2D dissolveTexture : source_color;
global uniform float microbeFluorescence;
#include "res://shaders/Cytoplasm.gdshaderinc"

varying vec3 shell;
varying vec2 traits;
varying float coverage;
varying float distanceFade;

const float LOCAL_PERSPECTIVE = 0.34;

void vertex() {
    // A single batch follows the camera. Wrap whole cells in mat coordinates, never
    // individual vertices, so crossing a repeat cannot stretch a capsule across the bed.
    vec2 origin = MODELVIEW_MATRIX[3].xy * vec2(1.0, -1.0);
    vec2 delta = origin - MAT_ROTATION * worldPos;
    vec2 centre = transpose(MAT_ROTATION) * (delta - MAT_SIZE * round(delta / MAT_SIZE));
    float detail = ventMatDetail(centre);
    vec2 axis = MODELVIEW_MATRIX[0].xy * vec2(1.0, -1.0);
    float radius = length(MODELVIEW_MATRIX[1].xyz);
    float aspect = length(axis) / radius;
    axis = transpose(MAT_ROTATION) * normalize(axis);
    vec2 side = vec2(-axis.y, axis.x);

    // Extend the poles of a low-resolution sphere, then bend and taper it
    // with the same coefficients as the cells painted onto the rock.
    vec3 unit = vec3(VERTEX.y, -VERTEX.x, VERTEX.z);
    float along = unit.x + (aspect - 1.0) * clamp(4.0 * unit.x, -1.0, 1.0);
    float pole = (along / aspect) * (along / aspect);
    float across = unit.z * (1.0 - INSTANCE_CUSTOM.y * pole) - INSTANCE_CUSTOM.x * (pole - 0.35);
    // A cell sits on the shelf as a unit. Let the ends follow a gentle incline
    // without draping the membrane down every step in the rock beneath it.
    vec2 local = (axis * along + side * across) * radius;
    vec2 p = worldPos + centre;
    vec2 uv = p / 256.0 + 0.5 / vec2(textureSize(bedMap, 0));
    vec2 ground = textureLod(bedMap, uv, 0.0).rg;
    float fault = faultHeight(p);
    float anchor = bedLevel(ground.x - bedDistance, fault) + radius * 0.35;
    float under = textureLod(bedMap, uv + local / 256.0, 0.0).r;
    float limit = 0.34 * length(local);
    float tilt = clamp((under - ground.x) * 0.5, -limit, limit);
    float height = anchor + tilt + radius * 0.74 * unit.y;
    vec2 offset = centre + local;
    vec3 point = vec3(offset.x, -offset.y, height);
    VERTEX = point;
    POSITION = projectBed(point, PROJECTION_MATRIX);

    // Retain depth testing and full parallax between cells. Use weak perspective
    // within each small shell to avoid radial stretching at the edge of the view.
    POSITION.xy *= mix(height / anchor, 1.0, LOCAL_PERSPECTIVE);
    distanceFade = ventMatDistance(bedDistance + anchor, centre / -anchor);
    if (detail <= 0.0)
        POSITION = vec4(0.0, 0.0, 0.0, 1.0);

    vec2 facing = axis * unit.x + side * unit.z;
    NORMAL = vec3(facing.x, -facing.y, unit.y);
    cellPosition = vec2(along, unit.z);
    shell = vec3(along / aspect, unit.z, unit.y);
    traits = INSTANCE_CUSTOM.zw;
    coverage = detail * smoothstep(0.31, 0.79, ground.y) * (1.0 - smoothstep(0.12, 0.49, abs(fault)));
}

void fragment() {
    vec2 p = worldPos + vec2(VERTEX.x, -VERTEX.y);
    VentSite site = nearestVent(p);
    float reach = length(site.offset / site.scale);
    float cool = smoothstep(4.0, 9.0, reach);
    float opacity = coverage * cool;
    vec2 footprint = fwidth(cellPosition);
    float pixel = max(footprint.x, footprint.y);
    if (opacity < 0.01)
        discard;

    vec3 n = normalize(vec3(NORMAL.x, NORMAL.z, -NORMAL.y));
    vec3 eye = normalize(vec3(-VERTEX.x * LOCAL_PERSPECTIVE, -VERTEX.z, VERTEX.y * LOCAL_PERSPECTIVE));
    float face = max(dot(n, VENT_KEY), 0.0);
    float grazing = 1.0 - clamp(dot(n, eye), 0.0, 1.0);
    float rim = smoothstep(0.43, 0.91, grazing);
    float seed = traits.x;
    vec3 pigment = max(COLOR.rgb, vec3(0.035));
    vec3 scatter = mix(vec3(0.44, 0.86, 0.98), sqrt(pigment), 0.46);
    vec3 body = pigment * (0.035 + 0.045 * seed);

    // Use the live-cell textures in local coordinates. At a distance the water
    // already filters out individual inclusions, so skip those samples entirely.
    vec2 inner = cellPosition + 0.09 * eye.xz * shell.z;
    float resolved = (1.0 - smoothstep(0.13, 0.42, pixel)) * (1.0 - 0.34 * distanceFade);
    if (resolved > 0.0) {
        vec2 q = inner + vec2(19.0, 37.0) * seed;
        vec3 content = packedInterior(q, pixel, length(shell.xy), pigment, 0.48);
        vec4 vesicle = inclusions(q * 1.04, pixel * 1.04, true);
        content = mix(content * 0.47, vesicle.rgb * 1.42, vesicle.a);
        if (traits.y > 0.5) {
            vec3 dna = nucleoid(vec2(shell.x, inner.y) * 1.36, pixel, seed * 13.0);
            content *= 1.0 - 0.48 * dna.y;
            content += scatter * (0.89 * dna.x + 0.028 * dna.z);
        } else {
            // Larger, nucleated cells retain a dim core inside a clear envelope.
            float r = length(inner + vec2(0.23 * seed, -0.08));
            content *= 0.47 + 0.53 * smoothstep(0.29, 0.37, r);
            content += scatter * 0.24 * (1.0 - smoothstep(0.0, 0.08, abs(r - 0.34)));
        }
        body += content * resolved;
    }

    float specular = pow(max(0.0, dot(n, normalize(eye + VENT_KEY))), 18.0);
    float border = max(rim, smoothstep(0.88, 1.0, length(shell.xy)) * 0.48);
    vec3 colour = body * (0.34 + 0.72 * face);
    // A narrow blue reflection catches the silhouette. Keep the inner membrane
    // tinted by the species and lose the fine line on distant or unresolved cells.
    vec3 membrane = mix(vec3(0.085, 0.31, 0.91), scatter, 0.18);
    colour += scatter * (border * (0.055 + 0.21 * face) + 0.23 * specular);
    colour += membrane * rim * (0.32 + 0.48 * face) * resolved;
    colour *= matTransmission(distanceFade);
    float path = clamp((15.0 - bedDistance - VERTEX.z) / 15.0, 0.12, 1.0);
    WaterLight water = sampleWaterLight(p, path, TIME);
    colour *= mix(vec3(1.0), water.transmission, 0.47);

    // Use the viewing ray through the finished silhouette. The reduced
    // perspective on a single cell should not shift the plume in front of it.
    vec2 slope = (1.0 - 2.0 * SCREEN_UV) * vec2(VIEWPORT_SIZE.x / VIEWPORT_SIZE.y, 1.0);
    VentSite plume = nearestVent(worldPos - slope * (bedDistance - PLUME_BASE));
    float drift = TIME * layerAnimateSpeed;
    colour = ventPlume(colour, plume, slope, drift, max(0.0, bedDistance + VERTEX.z - PLUME_BASE));

    vec2 flow = p * 0.0007 + drift * vec2(0.004, -0.003);
    ALBEDO = applyWaterHaze(colour, 0.0, flow, flow.yx, vec2(seed));
    ALPHA = opacity * (0.34 + 0.12 * seed + 0.35 * border) * (1.0 - 0.14 * distanceFade);
}
