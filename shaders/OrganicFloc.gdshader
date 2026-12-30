shader_type spatial;
render_mode unshaded, depth_draw_never, skip_vertex_transform;

#include "res://shaders/WaterLight.gdshaderinc"
#include "res://shaders/IceLight.gdshaderinc"
#include "res://shaders/WireframeModeVirus.gdshaderinc"

uniform sampler2D detailNoise : repeat_enable;
#include "res://shaders/SnowMatrix.gdshaderinc"

uniform bool chemicalView = false;
instance uniform vec2 flow = vec2(0.0);
instance uniform vec4 parts0 = vec4(1.0);
instance uniform vec4 parts1 = vec4(1.0);
instance uniform vec4 parts2 = vec4(1.0);
instance uniform vec4 parts3 = vec4(1.0);

// OrganicFloc.Kind. The long axis of each piece is local Y.
const int MATRIX = 0;
const int HUSK = 1;
const int SHRED = 2;
const int DROPLET = 3;
const int STRAND = 4;
const int CRUMB = 5;
const int ORGANELLE = 6;
const int MUCUS = 7;
const int SWARM = 8;

varying vec3 shell;
varying vec3 world;
varying vec4 traits;
varying float defocus;
varying float remaining;
varying flat float night;

void vertex() {
    shell = VERTEX;
    traits = INSTANCE_CUSTOM;
    int part = int(round(COLOR.a * 16.0));
    vec4 group = part < 4 ? parts0 : (part < 8 ? parts1 : (part < 12 ? parts2 : parts3));
    remaining = group[part % 4];
    int kind = int(traits.x + 0.5);
    float seed = traits.y * 6.283185;
    float age = traits.z;
    bool anchored = traits.w >= 2.0;
    bool loose = traits.w < 0.0;
    night = loose ? 0.0 : snowNight();
    float drift = loose ? 0.0 : traits.w - (anchored ? 2.0 : 0.0);
    float t = TIME * layerAnimateSpeed;
    vec3 p = VERTEX;
    vec3 origin = MODEL_MATRIX[3].xyz;
    vec3 axis = MODEL_MATRIX[1].xyz;
    vec3 side = MODEL_MATRIX[0].xyz;
    vec3 up = MODEL_MATRIX[2].xyz;
    float wave = dot(origin.xz, vec2(0.37, 0.29)) + t * 1.52;
    float u = p.y;
    float fold = sin(5.1 * u + seed) + 0.43 * sin(9.7 * u + 2.0 * seed + p.x * 3.0);
    float buckle = sin(4.6 * p.x + seed + u * 2.7) * cos(4.0 * u - seed);

    if (kind == SWARM) {
        // For envelopes, the decay slot holds the host's stable selection threshold.
        // Collapse inactive geometry without changing the host's own lifetime or motion.
        p *= vec3(2.8, 1.95, 0.22) * (1.0 - step(virusDensity, traits.z));
    } else if (kind == MUCUS) {
        p.x += 0.37 * sin(u * 3.2 + wave) + 0.16 * fold;
        p.xz *= 1.0 + 0.15 * buckle;
        p.z *= 0.48;
    } else if (kind == MATRIX) {
        p *= 1.0 + 0.09 * fold + 0.08 * buckle;
        p.z *= 0.62;
    } else if (kind == STRAND) {
        float bend = 0.115 * sin(4.0 * u + seed) + 0.051 * sin(wave - u * 3.0);
        origin += normalize(side) * length(axis) * bend * (1.0 - u * u);
    } else if (kind == SHRED) {
        p.x += 0.42 * fold;
        p.z = 0.18 * p.z + 0.7 * buckle + 0.35 * sin(wave + seed + 3.0 * u);
    } else if (kind == HUSK || kind == ORGANELLE) {
        p.xz *= 1.0 + 0.049 * fold + 0.11 * age * buckle;
        p.x += (0.27 + 0.44 * age) * (u * u - 0.5);
        p.z *= 0.83 - 0.48 * age;
    } else if (kind == CRUMB) {
        p *= 1.0 + 0.14 * buckle + 0.09 * fold;
    }

    // Keep edible material close to its contact site. Only decorative particles recirculate.
    vec2 current = flow / (0.72 + length(flow));
    float travel = fract(0.24 * t + traits.y);
    defocus = 0.0;
    if (loose) {
        float phase = -traits.w - 1.0;
        bool foreground = origin.y > 0.0;
        defocus = foreground ? 0.84 : smoothstep(2.0, 11.0, -origin.y) * 0.75;
        // Keep foreground scraps between the cell and lens even at minimum zoom.
        if (foreground) {
            origin.y = min(origin.y, CAMERA_POSITION_WORLD.y * 0.37);
            p *= min(1.0, CAMERA_POSITION_WORLD.y * 0.16);
        }
        float life = fract(phase + t * (0.11 + 0.05 * phase));
        float pulse = phase * 62.83 + t * 1.34;
        traits.w = 1.0;
        if (defocus > 0.0) {
            traits.w = smoothstep(0.0, 0.16, life) * (1.0 - smoothstep(0.76, 1.0, life));
            origin.xz += (life - 0.5) * (current * 13.0 + vec2(sin(phase * 31.0), cos(phase * 31.0)) * 4.0);
        }
        origin.xz += vec2(sin(pulse), cos(pulse * 0.78)) * 0.13;
        float angle = sin(pulse + seed * 0.28) * 0.46;
        mat2 turn = mat2(vec2(cos(angle), sin(angle)), vec2(-sin(angle), cos(angle)));
        axis.xz = turn * axis.xz;
        side.xz = turn * side.xz;
    } else if (kind == CRUMB && drift > 0.04) {
        traits.w = smoothstep(0.0, 0.18, travel) * (1.0 - smoothstep(0.73, 1.0, travel));
        origin.xz += current * (travel * 10.0 * drift);
    } else {
        traits.w = 1.0;
    }

    if (!anchored && !loose) {
        origin.xz += current * 0.18 * sin(t * 0.91) + 0.09 * vec2(sin(t), cos(t * 0.76));
    }

    origin.xz += (0.075 + drift * 0.54) * vec2(sin(wave + seed * drift), cos(wave * 0.86));
    origin.y += 0.12 * sin(wave + seed);
    world = origin + p.x * side + p.y * axis + p.z * up;
    VERTEX = (VIEW_MATRIX * vec4(world, 1.0)).xyz;
    NORMAL = mat3(VIEW_MATRIX) * normalize(normalize(side) * shell.x +
        normalize(axis) * shell.y * length(side) / length(axis) + normalize(up) * shell.z);
}

vec4 huskSwarm(vec2 position, float seed) {
    // The envelope follows the husk's translation and rotation. Each occupied
    // pocket wanders on its own, clustering around the torn membrane.
    vec2 grid = position * vec2(6.5, 7.8) + seed * 191.0;
    vec3 hash = fract(floor(grid).xyx * vec3(0.1031, 0.1030, 0.0973));
    hash += dot(hash, hash.yzx + 33.33);
    vec3 random = fract((hash.xxy + hash.yzz) * hash.zyx);
    float phase = random.z * 181.0;
    vec2 motion = vec2(sin(1.8 * TIME + phase), cos(2.1 * TIME - phase));
    vec2 offset = fract(grid) - 0.5 - 0.19 * motion - (random.xy - 0.5) * 0.32;
    vec2 pixel = fwidth(grid);
    float size = clamp(1.4 * (pixel.x + pixel.y), 0.24, 0.46);
    vec4 point = virusDot(offset / size, phase, TIME);
    float radius = length(position);
    float band = smoothstep(0.08, 0.40, radius) * (1.0 - smoothstep(0.54, 0.96, radius));
    float rank = fract(dot(random.xy, vec2(7.3, 19.1)));
    float count = (0.25 + 0.75 * virusDensity) * (0.28 + 0.72 * band);
    point.a *= smoothstep(rank, rank + 0.1, count) * (0.3 + 0.7 * band);
    point.a *= 1.0 - smoothstep(0.65, 1.45, max(pixel.x, pixel.y));
    return point;
}

// Broken facets stay attached to the folded membrane. Only occasional bands lose
// registration, so even a flickering husk keeps its characteristic torn silhouette.
vec4 huskSignal(float seed, float age, float facing, float tear) {
    vec2 local = shell.xy + vec2(0.22, -0.16) * shell.z;
    vec2 grid = local * vec2(3.2, 4.6) + seed * 17.0;
    grid.x += grid.y * 0.42;
    vec3 edges = vec3(grid, grid.x - grid.y);
    vec3 width = max(fwidth(edges), vec3(0.001));
    float pixel = max(width.x, width.y);
    float band = floor(shell.y * 13.0);
    float signal = sin(TIME * 3.3 + 89.0 * seed + band * 2.7);
    float slip = smoothstep(0.82, 1.0, signal);
    edges.xz += slip * 0.39;
    vec3 distanceToEdge = abs(fract(edges + 0.5) - 0.5) / width;
    vec3 stroke = 1.0 - smoothstep(vec3(0.15), vec3(0.93), distanceToEdge);
    float wire = max(max(stroke.x, stroke.y), stroke.z) * (1.0 - smoothstep(0.23, 0.66, pixel));

    // Adjacent triangles fade independently. Retain a dim torn rim at distant LODs.
    float id = dot(floor(edges), vec3(19.1, 41.7, 7.3));
    float facet = fract(sin(id) * 1721.3);
    float flicker = sin(TIME * 4.2 + facet * 38.0 + seed * 11.0);
    float intact = smoothstep(0.04, 0.40, facet + 0.14 * flicker - 0.21 * age);
    float rupture = exp(-abs(tear) / max(0.018, fwidth(tear)));
    float rim = 1.0 - smoothstep(0.06, 0.42, facing);
    float contour = max(rupture, rim);
    float strength = (0.15 + 0.85 * intact) * (1.0 - 0.79 * slip);
    vec3 tint = mix(vec3(0.39, 0.25, 0.77), vec3(0.86, 0.65, 1.32), contour);
    float alpha = (0.08 + 0.56 * wire + 0.76 * contour) * strength + 0.13 * contour;
    return vec4(tint, alpha * smoothstep(-0.025, 0.04, tear));
}

void fragment() {
    int kind = int(traits.x + 0.5);
    float age = traits.z;
    float seed = traits.y;
    vec3 n = normalize(NORMAL);
    float facing = clamp(dot(n, VIEW), 0.0, 1.0);
    float rim = pow(1.0 - facing, 1.8);
    float key = dot(n, vec3(-0.57, 0.67, 0.46));
    float light = 0.57 + 0.47 * key;
    float glint = pow(max(dot(n, vec3(-0.34, 0.42, 0.84)), 0.0), 27.0);
    vec3 pigment = COLOR.rgb * COLOR.rgb;
    vec3 color = pigment * light;
    float alpha = 0.82;
    float erosion = seed;

    bool wireframeMode = wireframeModeLocked || (chemicalView && visualBiome == VENTS);
    bool remains = wireframeMode && (kind == HUSK || kind == SHRED);
    if (kind == SWARM) {
        vec4 swarm = huskSwarm(shell.xy, seed);
        color = swarm.rgb;
        alpha = swarm.a;
    } else if (kind == MATRIX) {
        // The background's higher resolution noise needs less distortion to resolve individual grains.
        float algae = smoothstep(0.0, 0.37, pigment.g - pigment.r);
        vec4 gel = snowMatrix(shell.xy, seed, traits.z, algae, night, 0.45, erosion);
        color = gel.rgb * 1.24;
        // Several lobes overlap in a clump. Let the water and buried cell walls show through.
        alpha = gel.a * 0.42;
        if (chemicalView) {
            // Amber identifies the particulate matrix. Solutes have their own advected signal.
            color += vec3(0.92, 0.45, 0.12) * 0.28;
        }
    } else if (kind == CRUMB) {
        vec4 grain = snowGrain(shell.xy, seed, traits.z, night);
        color = grain.rgb;
        alpha = grain.a;
    } else if (kind == DROPLET) {
        color = pigment * (0.09 + 0.45 * abs(key)) + vec3(2.7 * glint + rim * 0.85);
        color += vec3(0.52, 0.31, 0.08) * smoothstep(0.45, 0.89, -key);
    } else if (kind == STRAND) {
        color = mix(pigment, vec3(0.63, 0.72, 0.60), 0.49);
        alpha = (0.095 + glint * 0.22 + rim * 0.13) * (1.0 - shell.y * shell.y);
    } else {
        vec2 uv = shell.xy * vec2(0.065, 0.109) + vec2(seed, seed * 2.37);
        float coarse = texture(detailNoise, uv).r;
        float fine = texture(detailNoise, 3.8 * uv + 0.041 * coarse).r;
        float grain = texture(detailNoise, 14.0 * uv + fine * 0.025).r;
        float mottling = 0.49 * coarse + 0.32 * fine + 0.19 * grain;
        float flecks = smoothstep(0.62, 0.78, grain);
        float seam = exp(-55.0 * abs(mottling - 0.50));
        // Both views follow the same torn edge.
        float margin = shell.y + 1.45 * (coarse - 0.5) + 0.53 * (fine - 0.5);
        float tear = (kind == ORGANELLE ? 1.49 : 1.08) - 0.86 * age - margin;
        if (remains) {
            vec4 broken = huskSignal(seed, age, facing, tear);
            color = broken.rgb;
            alpha = broken.a;
        } else if (kind == MUCUS) {
            // Nearly clear slime with folded fibrils and trapped fine inclusions. Keep its
            // tint subdued so it cannot be mistaken for a gameplay mucilage trail.
            float threads = exp(-36.0 * abs(0.74 * coarse + 0.26 * fine - 0.48));
            float fringe = 1.0 - smoothstep(0.23, 1.0, dot(shell.xy, shell.xy) + 0.36 * (fine - 0.5));
            color = mix(pigment, vec3(0.63, 0.79, 0.74), 0.32 + 0.43 * threads) + 0.24 * flecks;
            alpha = fringe * (0.035 + 0.16 * threads + 0.11 * flecks + 0.09 * seam);
        } else {
            // A weak secondary internal reflection and a jagged edge bordering each tear.
            float exposed = exp(-18.0 * abs(tear));
            float ring = exp(-30.0 * abs(facing - 0.39));
            float edge = rim + 0.46 * ring + 0.57 * exposed;
            color *= (0.14 + 1.21 * fine) * (0.32 + 1.17 * grain);
            color += vec3(0.67, 0.78, 0.71) * (edge + 0.38 * glint + flecks * 0.28);
            alpha = 0.32 + edge * 0.81 + 0.32 * flecks + 0.12 * seam;
            if (kind == SHRED) {
                color += 0.13 * seam;
                alpha *= 0.76;
            } else if (kind == ORGANELLE) {
                float folds = sin(21.0 * shell.y + 3.7 * coarse + shell.x * 2.8);
                color += pigment * smoothstep(0.2, 1.0, folds) * 0.42;
                alpha += 0.3;
            } else {
                // Residual cytoplasm draws into small vesicles as the empty membrane folds.
                vec2 cell = uv * 52.0;
                vec2 id = floor(cell);
                vec3 hash = fract(id.xyx * vec3(0.1031, 0.1030, 0.0973));
                hash += dot(hash, hash.yzx + 33.33);
                vec3 rnd = fract((hash.xxy + hash.yzz) * hash.zyx);
                vec2 offset = fract(cell) - (0.32 + 0.36 * rnd.xy);
                float radius = 0.055 + 0.19 * rnd.z;
                float r = length(offset) / radius;
                float vesicle = (1.0 - smoothstep(0.75, 1.04, r)) *
                    (1.0 - smoothstep(0.06, 0.31, length(fwidth(cell))));
                color = mix(color, 0.064 * pigment + vec3(0.61, 0.52, 0.29) *
                    (0.74 * r * r + smoothstep(0.0, 0.83, -offset.x / radius)), vesicle);
                alpha += vesicle * 0.53;
            }
            alpha *= smoothstep(-0.025, 0.04, tear);
        }
    }

    WaterLight water = sampleWaterLight(world.xz, 0.29, TIME);
    float lighting = 0.78 + 0.78 * water.shafts + 1.23 * water.caustics;
    if (visualBiome == ICE_SHELF) {
        IceLight ice = sampleIceLight(world.xz, 15.0, vec2(0.0), 0.0, 1.0, TIME * layerAnimateSpeed);
        lighting += 0.23 + 0.38 * ice.beam + 0.86 * ice.focus;
    }

    // Dim the remnants with the surrounding gel, preserving the wireframe signal.
    if (kind != MATRIX && kind != CRUMB && !remains) {
        color = mix(color, vec3(0.27, 0.47, 0.62) * (0.18 + dot(color, vec3(0.33))), night);
        alpha *= 1.0 - 0.35 * night;
    }

    // Off-plane material loses contrast and edge detail, with the strongest attenuation
    // between the player and the camera.
    float soft = 1.0 - smoothstep(0.09, 1.0, dot(shell.xy, shell.xy));
    color = mix(color, pigment * 0.64 + 0.23, defocus);
    alpha = mix(alpha, soft * 0.16, defocus);
    ALBEDO = kind == SWARM || remains ? color : color * lighting * water.transmission;
    // Erode the matrix and its inclusions together, keeping adjacent lobes intact.
    if (remaining < 1.0) {
        if (kind != MATRIX)
            erosion = texture(detailNoise, shell.xy * 0.33 + vec2(seed, 0.7 * seed)).r;
        alpha *= smoothstep(0.0, 0.32, remaining * 1.32 - erosion) * sqrt(remaining);
    }
    ALPHA = min(0.94, alpha) * traits.w;
}
