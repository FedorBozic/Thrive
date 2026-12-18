shader_type spatial;
render_mode diffuse_lambert_wrap, specular_disabled, depth_draw_never, skip_vertex_transform;

#include "res://shaders/WaterLight.gdshaderinc"

uniform bool foreground = false;

varying float bloom;
varying float rust;
varying float blur;
varying float opacity;
varying float shape;
varying float grain;
varying vec3 illumination;

void vertex() {
    float seed = float(INSTANCE_ID) + 1.0f;
    vec3 variation = fract(seed * vec3(0.618034f, 0.414214f, 0.732051f));
    shape = fract(seed * 0.5698403f);
    grain = fract(seed * 0.438579f);
    float age = INSTANCE_CUSTOM.y;
    float fade = smoothstep(0.0f, 0.16f, age) * (1.0f - smoothstep(0.74f, 1.0f, age));

    // The emitter follows the camera, but particles keep their world positions as it moves.
    // Widen the distribution when zoomed out to keep the emitter edges off screen.
    vec3 centre = MODEL_MATRIX[3].xyz;
    float height = CAMERA_POSITION_WORLD.y;
    float spread = max(1.0f, (height + 14.0f) / 46.0f);
    float diameter;
    float aspect;
    if (foreground) {
        // Keep the softest flecks between the lens and the cell even at minimum zoom.
        centre.y = min(9.0f, height * 0.46f) * (0.56f + 0.44f * variation.x);
        spread = max(1.0f, height / 26.0f);
        blur = 0.82f + 0.18f * variation.x;
        diameter = min(0.38f * height, 2.1f + 4.6f * variation.y);
        opacity = 0.045f + 0.055f * variation.z;
        aspect = 0.68f + 0.32f * grain;
    } else {
        // The backdrop is 15 units below the gameplay plane. Small fragments are sharp
        // just beneath the cells, then spread into low-contrast patches with distance.
        centre.y = -0.8f - 11.0f * variation.x;
        blur = smoothstep(0.24f, 1.0f, variation.x);
        float size = 0.19f + 0.55f * variation.y * variation.y;
        aspect = 0.48f + 0.45f * grain;
        if (shape < 0.16f) {
            size *= 2.5f;
            aspect = 0.28f;
        } else if (shape < 0.42f) {
            size *= 1.92f;
            aspect = 0.8f;
        }
        diameter = size + blur * blur * (1.0f + 2.8f * grain);
        aspect = mix(aspect, 0.92f, blur);
        opacity = mix(0.59f, 0.057f, sqrt(blur)) * (0.42f + 0.58f * variation.z);
    }

    centre.xz = CAMERA_POSITION_WORLD.xz + (centre.xz - CAMERA_POSITION_WORLD.xz) * spread;
    // Nearby fragments share a slow eddy. Fine grains wobble independently within it.
    vec2 flow = centre.xz * 0.115f + TIME * vec2(0.32f, -0.24f);
    float phase = seed + TIME * (0.38f + variation.y * 0.4f);
    centre.xz += vec2(sin(flow.y), cos(flow.x)) * 1.4f;
    centre.xz += vec2(sin(phase), cos(phase * 1.37f)) * 0.22f;
    float concentration = 0.76f + 0.24f * sin(flow.x + sin(flow.y * 1.7f));
    opacity *= fade * concentration;
    diameter *= sqrt(spread);

    // Leave some plankton visible among the drifting rust flakes. Retain some neutral
    // debris and let oxidised grains keep their own colour.
    rust = ironPrecipitate * smoothstep(0.06f, 0.34f, fract(seed * 0.754878f));
    bloom = plankton.a * (1.0f - rust) * smoothstep(0.04f, 0.34f, fract(seed * 0.52813f));
    if (!foreground) {
        centre.y -= rust * age * 3.0f;
        diameter *= 1.0f + rust * (0.85f - blur) + 0.34f * bloom * (1.0f - blur);
        opacity *= 1.0f + 1.9f * rust + 1.6f * bloom;
    }

    // Evaluate illumination per particle, keeping even the large foreground
    // flecks soft. Their short optical path preserves more of the original colour.
    float distanceThroughWater = foreground ? 0.04f : -centre.y / 15.0f;
    WaterLight water = sampleWaterLight(centre.xz, distanceThroughWater, TIME);
    illumination = water.transmission * (0.86f + 1.45f * water.shafts + 1.8f * water.caustics);

    float angle = seed * 3.17f + TIME * (grain - 0.5f) * 0.72f + 0.24f * sin(phase);
    vec2 axis = vec2(cos(angle), sin(angle));
    vec2 flake = VERTEX.xy * vec2(1.0f, aspect);
    VERTEX = (VIEW_MATRIX * vec4(centre, 1.0f)).xyz;
    NORMAL = vec3(0.0f, 0.0f, 1.0f);
    VERTEX.xy += mat2(axis, vec2(-axis.y, axis.x)) * flake * diameter;
}

void fragment() {
    vec2 offset = UV * 2.0f - 1.0f;
    float radius = length(offset);
    float disc = 1.0f - smoothstep(0.12f, 1.0f, radius);
    float halo = 1.0f - smoothstep(0.0f, 0.32f, abs(radius - 0.61f));
    float coverage = 0.72f * disc + 0.36f * halo;
    if (!foreground) {
        // Round off the contours progressively as the particle falls out of focus.
        vec2 flecks = sin(offset.yx * (9.0f + 8.0f * grain) + grain * 24.0f + offset * 4.0f);
        vec2 point = offset + (1.0f - blur) * 0.048f * flecks;
        float contour;
        if (shape < 0.16f) {
            float bend = (grain - 0.5f) * (offset.x * offset.x - 0.35f) * 1.8f;
            float strand = point.y - bend + 0.12f * sin(point.x * 5.0f + grain * 19.0f);
            contour = length(vec2(point.x, strand * (3.0f + 2.0f * grain))) - 0.79f;
        } else if (shape < 0.42f) {
            // Loose aggregates with smaller grains attached to the central mass.
            contour = length(offset + vec2(0.18f, 0.1f)) - 0.38f;
            contour = min(contour, length(offset - vec2(0.32f, grain * 0.44f)) - 0.28f);
            contour = min(contour, length(offset - vec2(-0.22f, 0.5f)) - 0.16f);
            contour = min(contour, length(offset - vec2(0.38f, -0.41f)) - 0.13f);
        } else {
            vec2 facet = abs(point + vec2(0.24f * offset.y, grain * offset.x * 0.4f));
            contour = max(max(facet.x, facet.y), 0.72f * facet.x + 0.64f * facet.y) - 0.61f;
        }
        contour = mix(contour, radius - 0.48f, blur);
        float width = min(0.51f, 0.065f + 0.55f * fwidth(contour) + 0.55f * blur);
        float body = 1.0f - smoothstep(-width, width, contour);
        float rim = 1.0f - smoothstep(0.0f, width, abs(contour));
        float textureStrength = (1.0f - blur) * (1.0f - smoothstep(0.12f, 0.4f, width));
        float detail = body * (0.47f - 0.35f * offset.y + textureStrength * 0.22f * flecks.x * flecks.y);
        detail += 0.52f * rim * (1.0f - blur);
        coverage = mix(detail, coverage, blur);
    }
    ALBEDO = mix(vec3(0.62f, 0.78f, 0.74f), vec3(0.32f, 0.64f, 0.72f), blur);
    ALBEDO *= mix(vec3(0.61f, 0.92f, 1.2f), vec3(1.21f, 1.0f, 0.65f), grain);
    vec3 oxide = mix(vec3(0.39f, 0.065f, 0.012f), vec3(0.95f, 0.24f, 0.035f), disc);
    ALBEDO = mix(ALBEDO, oxide, sqrt(rust));
    ALBEDO = mix(ALBEDO, plankton.rgb * (0.65f + 0.68f * disc), bloom);
    ALBEDO *= illumination;
    ALPHA = min(0.78f, coverage * opacity);
}
