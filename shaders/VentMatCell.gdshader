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
varying float colony;
varying float exposure;
varying vec2 traits;
varying float coverage;
varying float distanceFade;

const float LOCAL_PERSPECTIVE = 0.34;

// Integrate unit tangents along the tube instead of displacing its vertices independently.
// Nearby tufts share the same drift. Smaller travelling bends lag further behind towards the tip.
vec3 streamerTangent(float t, float direction, float pulse, vec2 strand) {
    float phase = strand.y * 6.283185;
    float bend = 0.47 * sin(pulse - 4.1 * t + 0.34 * strand.x);
    bend += 0.27 * sin(pulse * 1.39 - 8.7 * t + phase);
    bend += 0.14 * t * sin(13.4 * t - pulse * 1.72 + 2.0 * phase);
    float angle = direction + bend + strand.x * (0.63 - 0.44 * t);
    float lift = 1.26 * exp(-5.7 * t) + 0.15 + 0.23 * cos(phase + pulse - 5.2 * t);
    return normalize(vec3(cos(angle), lift, sin(angle)));
}

vec3 streamerPath(float t, float lengthAlong, vec2 root, vec2 strand, VentSite site, out vec3 tangent) {
    vec3 flow = ventCurrent(site.seed, TIME * layerAnimateSpeed);
    float plume = 1.0 - smoothstep(8.0, 28.0, length(site.offset));
    vec2 current = mix(vec2(0.53, -0.37), flow.xy, plume);
    float turn = 0.74 * sin(dot(root, vec2(0.035, 0.057))) + 0.33 * sin(root.x * 0.19);
    float direction = atan(current.y, current.x) + turn;
    // Short turf bristles fan out near the rock. The longest bundles turn back on
    // themselves, with different phases along neighbouring strands.
    float tangled = smoothstep(15.0, 28.0, lengthAlong);
    direction += strand.x * (1.0 - smoothstep(2.0, 5.0, lengthAlong));
    float pulse = TIME * layerAnimateSpeed * (2.4 + 1.3 * plume) + dot(root, vec2(0.12, -0.075));
    float curl = tangled * (1.72 * strand.x + 0.48 * sin(pulse * 0.71));
    vec3 path = vec3(0.0);
    for (int i = 0; i < 6; ++i) {
        float u = t * (float(i) + 0.5) / 6.0;
        path += streamerTangent(u, direction + curl * u, pulse, strand);
    }
    tangent = streamerTangent(t, direction + curl * t, pulse, strand);
    return path * (t * lengthAlong / 6.0);
}

void vertex() {
    // Both batches follow the camera. Wrap whole cells in mat coordinates, never
    // individual vertices, so crossing a repeat cannot stretch a capsule across the bed.
    vec2 origin = MODELVIEW_MATRIX[3].xy * vec2(1.0, -1.0);
    vec2 delta = origin - MAT_ROTATION * worldPos;
    vec2 centre = transpose(MAT_ROTATION) * (delta - MAT_SIZE * round(delta / MAT_SIZE));
    float detail = ventMatDetail(centre);
    vec2 axis = MODELVIEW_MATRIX[0].xy * vec2(1.0, -1.0);
    float radius = MODELVIEW_MATRIX[1].z;
    float elevation = max(0.0, MODELVIEW_MATRIX[3].z + bedDistance);
    float towerHeight = length(MODELVIEW_MATRIX[2].xyz) - radius;
    colony = towerHeight > 0.001 ? elevation / towerHeight : 0.0;
    vec2 layer = transpose(MAT_ROTATION) * (MODELVIEW_MATRIX[1].xy * vec2(1.0, -1.0));
    // Outer cells on the lit side of the column receive more light than the sheltered core.
    exposure = clamp(0.62 + 0.36 * dot(layer, VENT_KEY.xz) / max(0.001, radius), 0.18, 1.0);
    bool gel = INSTANCE_CUSTOM.w < -0.5;
    bool streamer = INSTANCE_CUSTOM.w > 1.5;
    float span = length(axis);

    vec2 p = worldPos + centre;
    vec2 uv = p / 256.0 + 0.5 / vec2(textureSize(bedMap, 0));
    vec2 ground = textureLod(bedMap, uv, 0.0).rg;
    float fault = faultHeight(p);
    float bottom = bedLevel(ground.x - bedDistance, fault);
    // Compress the colony as a unit where the shelf approaches the swimming plane.
    float clearance = 15.0 - bedDistance - bottom;
    float scale = clamp((clearance - 1.3) / max(0.001, towerHeight), 0.0, 1.0);
    float anchor = bottom + (towerHeight > 0.001 ? elevation * scale : radius * 0.35);
    traits = INSTANCE_CUSTOM.zw;
    coverage = detail * smoothstep(0.31, 0.79, ground.y) * (1.0 - smoothstep(0.12, 0.49, abs(fault)));

    if (streamer) {
        // The base uses the very same shelf sample, tilt-free anchor and offset as its host cell.
        float t = 0.5 + 0.5 * VERTEX.y;
        vec2 ringPos = VERTEX.xz;
        VentSite source = nearestVent(p + layer);
        vec3 tangent;
        vec3 path = streamerPath(t, span, p, INSTANCE_CUSTOM.yz, source, tangent);
        float headroom = max(0.1, 15.0 - bedDistance - anchor - 0.65);
        float compression = exp(-path.y / headroom);
        float rise = headroom * (1.0 - compression);
        tangent.y *= compression;
        vec3 lateral = normalize(vec3(-tangent.z, 0.0, tangent.x));
        vec3 ring = lateral * VERTEX.x + cross(lateral, normalize(tangent)) * VERTEX.z;
        float width = radius * (1.0 - 0.53 * t * t) * (1.0 - smoothstep(0.95, 1.0, t));
        width *= 1.0 + 0.12 * sin(span * t * 2.1 + INSTANCE_CUSTOM.z * 13.0);
        vec3 delta3 = path + ring * width;
        vec2 end = centre + layer + delta3.xz;
        VERTEX = vec3(end.x, -end.y, anchor + rise + ring.y * width);
        POSITION = projectBed(VERTEX, PROJECTION_MATRIX);
        NORMAL = vec3(ring.x, -ring.z, ring.y);
        shell = vec3(t, ringPos);
        cellPosition = vec2(t * span / (2.6 * radius * INSTANCE_CUSTOM.x), ringPos.x);
        distanceFade = ventMatDistance(bedDistance + VERTEX.z, end / VERTEX.z);
        // Fade the whole tuft with the attachment site, even if a tip crosses a hot outlet.
        coverage *= smoothstep(4.0, 9.0, length(source.offset / source.scale));
    } else {
        float aspect = span / radius;
        axis = transpose(MAT_ROTATION) * normalize(axis);
        vec2 side = vec2(-axis.y, axis.x);

        // Extend the poles of a low-resolution sphere, then bend and taper it
        // with the same coefficients as the cells painted onto the rock.
        vec3 unit = gel ? VERTEX : vec3(VERTEX.y, -VERTEX.x, VERTEX.z);
        float along = unit.x + (aspect - 1.0) * clamp(4.0 * unit.x, -1.0, 1.0);
        float pole = (along / aspect) * (along / aspect);
        float across = unit.z * (1.0 - INSTANCE_CUSTOM.y * pole) - INSTANCE_CUSTOM.x * (pole - 0.35);
        // The same mesh also encloses the colony in two overlapping volumes of hydrated
        // matrix. Broaden the upper shoulder and break up the outline around the cells.
        float thickness = 0.74 * radius;
        if (gel) {
            float phase = INSTANCE_CUSTOM.z * 6.283185;
            float bulge = 1.0 + INSTANCE_CUSTOM.y * unit.y + 0.20 * sin(4.5 * unit.x + phase)
                * cos(3.7 * unit.z + 2.2 * unit.y);
            along = unit.x * aspect * bulge + 0.26 * unit.y * sin(phase);
            across = unit.z * bulge;
            thickness = INSTANCE_CUSTOM.x;
        }

        // A cell sits on the shelf as a unit. Let the ends follow a gentle incline
        // without draping the membrane down every step in the rock beneath it.
        vec2 local = (axis * along + side * across) * radius;
        float under = textureLod(bedMap, uv + local / 256.0, 0.0).r;
        float limit = 0.34 * length(local);
        float tilt = towerHeight > 0.001 ? 0.0 : clamp((under - ground.x) * 0.5, -limit, limit);
        float height = anchor + tilt + thickness * unit.y * scale;
        vec2 offset = centre + layer + local;
        vec3 point = vec3(offset.x, -offset.y, height);
        VERTEX = point;
        POSITION = projectBed(point, PROJECTION_MATRIX);

        // Retain depth testing and full parallax between cells. Use weak perspective
        // within each small shell to avoid radial stretching at the edge of the view.
        POSITION.xy *= mix(height / anchor, 1.0, gel ? 1.0 : LOCAL_PERSPECTIVE);
        distanceFade = ventMatDistance(bedDistance + anchor, centre / -anchor);

        vec2 facing = axis * unit.x + side * unit.z;
        NORMAL = vec3(facing.x, -facing.y, gel ? unit.y * radius / thickness : unit.y);
        cellPosition = vec2(along, unit.z);
        shell = vec3(along / aspect, unit.z, unit.y);
    }

    if (detail <= 0.0 || scale <= 0.0)
        POSITION = vec4(0.0, 0.0, 0.0, 1.0);
}

void fragment() {
    vec2 p = worldPos + vec2(VERTEX.x, -VERTEX.y);
    bool streamer = traits.y > 1.5;
    float opacity = coverage;
    if (!streamer) {
        VentSite site = nearestVent(p);
        opacity *= smoothstep(4.0, 9.0, length(site.offset / site.scale));
    }
    vec2 footprint = fwidth(cellPosition);
    float pixel = max(footprint.x, footprint.y);
    if (opacity < 0.01)
        discard;

    vec3 n = normalize(vec3(NORMAL.x, NORMAL.z, -NORMAL.y));
    bool gel = traits.y < -0.5;
    float perspective = gel || streamer ? 1.0 : LOCAL_PERSPECTIVE;
    vec3 eye = normalize(vec3(-VERTEX.x * perspective, -VERTEX.z, VERTEX.y * perspective));
    float face = max(dot(n, VENT_KEY), 0.0);
    float grazing = 1.0 - clamp(dot(n, eye), 0.0, 1.0);
    float rim = smoothstep(0.43, 0.91, grazing);
    float seed = traits.x;
    vec3 pigment = max(COLOR.rgb, vec3(0.035));
    if (wireframeMode) {
        // Keep scenery a step below the live membranes. The gel is only a faint enclosing film.
        vec3 colour = wireframeTint(pigment);
        float trace = rim;
        float alpha = 0.34;
        if (gel) {
            trace *= 0.24;
            alpha = 0.08;
        } else if (streamer) {
            float segment = cellPosition.x + seed;
            float wall = smoothstep(0.34, 0.48, abs(fract(segment) - 0.5));
            trace += 0.48 * wall * (1.0 - smoothstep(0.16, 0.56, footprint.x));
            alpha = 0.22;
        } else {
            float resolved = 1.0 - smoothstep(0.13, 0.42, pixel);
            trace = max(trace, smoothstep(0.76, 1.0, length(shell.xy)));
            if (resolved > 0.0) {
                if (traits.y > 0.5) {
                    trace += 0.7 * resolved * nucleoid(shell.xy * 1.36, pixel, seed * 13.0).x;
                } else {
                    float core = length(cellPosition + vec2(0.23 * seed, -0.08));
                    trace += 0.62 * resolved * (1.0 - smoothstep(0.0, 0.08 + pixel, abs(core - 0.34)));
                }
            }
        }
        ALBEDO = colour * (0.013 + 0.19 * trace) * (0.62 + 0.38 * seed) * (1.0 - 0.52 * distanceFade);
        ALPHA = opacity * (alpha + 0.39 * trace);
    } else {
        vec3 scatter = mix(vec3(0.44, 0.86, 0.98), sqrt(pigment), 0.46);
        vec3 body = pigment * (0.035 + 0.045 * seed);

        // Use the live-cell textures in local coordinates. At a distance the water
        // already filters out individual inclusions, so skip those samples entirely.
        vec2 inner = cellPosition + 0.09 * eye.xz * shell.z;
        float resolved = (1.0 - smoothstep(0.13, 0.42, pixel)) * (1.0 - 0.34 * distanceFade);
        if (!gel && !streamer && resolved > 0.0) {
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
        float alpha = 0.34 + 0.12 * seed + 0.35 * border;
        float sunlit = smoothstep(0.22, 0.8, colony);
        colour *= 0.74 + (0.05 + 0.36 * exposure) * sunlit;
        colour += pigment * sunlit * exposure * (0.015 + 0.047 * face);
        alpha += 0.094 * sunlit;

        if (gel) {
            // A thin cool glint at grazing angles, with fine suspended material inside.
            // Keep the centre clear so individual bacteria remain visible through the film.
            vec2 uv = 0.049 * (p + shell.xy) + seed;
            float cloud = texture(detailNoise, uv * 0.7).r;
            float grain = texture(detailNoise, uv * 3.6).r;
            float fleck = smoothstep(0.67, 0.94, grain * 0.72 + cloud * 0.4);
            float fringe = smoothstep(0.45, 0.94, grazing + (grain - 0.5) * 0.26);
            float threads = 1.0 - smoothstep(0.0, 0.08, abs(cloud + grain * 0.17 - 0.56));
            vec3 matrix = mix(vec3(0.11, 0.58, 0.59), scatter, 0.18);
            float veil = 0.5 * cloud + 0.45 * grain + 0.2 * threads;
            colour = matrix * (0.02 + 0.23 * veil + 0.34 * fleck + 0.68 * fringe);
            colour *= (0.32 + 1.02 * face) * (0.38 + 0.54 * sunlit);
            colour += vec3(0.46, 0.85, 0.97) * (0.36 * specular * veil + 0.36 * fleck * fringe + 0.10 * threads);
            alpha = 0.135 + 0.16 * veil + 0.39 * fringe + 0.12 * specular + 0.24 * fleck;
            alpha *= 1.0 - smoothstep(0.81, 1.0, grazing) * 0.82;
        }
        // Darker, more opaque sheltered cores give way to fresh, clear growth at the edges.
        float coreShade = COLOR.a * (1.0 - 0.74 * sunlit) * smoothstep(0.0, 0.18, colony);
        colour *= 1.0 - 0.61 * coreShade;
        alpha += 0.21 * coreShade - 0.08 * (1.0 - COLOR.a);
        if (streamer) {
            // Short cellular compartments enclosed in a longer translucent sheath. Suppress
            // unresolved cross walls to keep the distant forest from flickering in motion.
            float segment = cellPosition.x + seed;
            segment += 0.12 * sin(1.68 * segment + 5.4 * seed);
            float visible = 1.0 - smoothstep(0.16, 0.56, footprint.x);
            float end = abs(fract(segment) - 0.5);
            float wall = smoothstep(0.34, 0.48, end) * visible;
            float granule = texture(detailNoise, vec2(segment * 0.037, cellPosition.y * 0.041 + seed)).r;
            float inclusion = smoothstep(0.39, 0.78, granule) * visible;
            vec3 sheath = mix(vec3(0.38, 0.79, 0.87), scatter, 0.57);
            vec3 core = mix(vec3(0.19, 0.23, 0.12), pigment, 0.75);
            colour = core * (0.058 + 0.30 * inclusion) * (0.38 + face);
            colour += sheath * (0.042 + 0.28 * rim + 0.155 * wall + 0.42 * specular);
            colour *= 0.56 + 0.37 * face + 0.44 * smoothstep(0.0, 0.27, shell.x);
            alpha = (0.34 + 0.26 * rim + 0.13 * wall + 0.17 * inclusion) * (1.0 - 0.24 * shell.x);
        }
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
        ALPHA = opacity * min(alpha, 1.0) * (1.0 - 0.14 * distanceFade);
    }
}
