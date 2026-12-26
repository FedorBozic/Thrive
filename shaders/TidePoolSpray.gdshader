shader_type spatial;
render_mode unshaded, skip_vertex_transform, cull_disabled, depth_draw_never;

#include "res://shaders/WaterLight.gdshaderinc"
#include "res://shaders/WaterHaze.gdshaderinc"

uniform sampler2D detailNoise : filter_linear_mipmap, repeat_enable;
uniform sampler2D poolBanks : filter_linear, repeat_disable;
uniform vec3 poolOrigin;
uniform vec2 cameraXZ;
uniform float cameraHeight;

#include "res://shaders/TidePoolSurf.gdshaderinc"

varying flat float kind;
varying flat float opacity;
varying flat float progress;
varying flat float variation;

void vertex() {
    vec3 view = (MODELVIEW_MATRIX * vec4(VERTEX.x, 0.0, VERTEX.z, 1.0)).xyz;
    vec2 start = cameraXZ + vec2(view.x, -view.y);
    float wave;
    float age = surfAge(start, TIME * layerAnimateSpeed * 2.5, wave);
    // Clip dormant quads before sampling any textures.
    POSITION = vec4(2.0, 2.0, 2.0, 1.0);
    if (layerAnimateSpeed > 0.0 && age > -1.0 && age < 4.7) {
        float pixel = 2.0 * cameraHeight / VIEWPORT_SIZE.y;
        float shelter = surfShelter(start);
        float surge;
        age -= surfDelay(surfCoordinates(start), wave, shelter, pixel, surge);
        float facing = smoothstep(-0.58, 0.85, -dot(normalize(UV2), SURF_DIRECTION));
        float force = (0.42 + 0.58 * facing) * (0.58 + 0.76 * surge) * (1.0 - 0.62 * shelter);
        // Neighbouring jets burst together, with gaps along the same exposed ledge.
        float burst = surfNoise(start * 0.0035 + vec2(0.17 * wave, 0.0), 0.004);
        force *= 0.43 + 0.57 * smoothstep(0.34, 0.60, burst);
        kind = floor(VERTEX.y);
        variation = fract(VERTEX.y + wave * 0.38197);
        float scatter = fract(variation * 37.19);
        // Only the heaviest drops survive the full flight on the sheltered side.
        if (kind < 0.5 && fract(variation * 5.317) > 0.65 * force)
            kind = 1.0;
        float t = age - 0.018 - 0.51 * scatter * scatter;
        float life = (1.08 + 0.63 * variation) * sqrt(force);
        if (kind > 0.5)
            life *= 0.78;

        float sinceImpact = t - life;
        if (t >= 0.0 && (sinceImpact < 0.0 || (kind < 0.5 && sinceImpact < 0.9))) {
            progress = min(1.0, t / life);
            vec2 centre = start + UV2 * progress;
            vec2 quad;
            float depth = 1.0;
            opacity = min(1.0, force * (0.79 + 0.29 * scatter));
            if (sinceImpact < 0.0) {
                // Project a ballistic arc with the same oblique view as the raised rock faces. Stretch along
                // the projected velocity, including the reversal as the drop falls back.
                vec2 up = vec2(-0.09, -0.64);
                float height = 20.0 * t * (life - t);
                vec2 velocity = UV2 / life + up * (20.0 * (life - 2.0 * t));
                centre += up * height;
                vec2 axis = velocity / max(0.001, length(velocity));
                vec2 extent;
                if (kind > 1.5) {
                    // Keep the foot of the plume on the rock until the fan breaks up.
                    vec2 jet = centre - start;
                    axis = jet / max(0.01, length(jet));
                    float release = smoothstep(0.31, 0.79, progress);
                    centre = start + jet * (0.53 + 0.47 * release);
                    extent = vec2(0.84 + 5.6 * progress * force, 0.83 + 0.73 * length(jet));
                    opacity *= 1.0 - smoothstep(0.18, 0.92, progress);
                } else {
                    float radius = (0.135 + 0.097 * scatter) * (kind > 0.5 ? 0.40 : 1.0);
                    radius = max(radius, pixel * (kind > 0.5 ? 0.62 : 1.05));
                    extent = vec2(radius, radius + 0.009 * length(velocity));
                    if (kind > 0.5)
                        opacity *= 1.0 - smoothstep(0.63, 1.0, progress);
                }
                quad = axis * UV.y * extent.y + vec2(axis.y, -axis.x) * UV.x * extent.x;
            } else {
                // The same quad now lies flat on the pool. Use the bed's depth convention
                // so a ring meeting the bank or a bridge disappears behind the rock.
                kind = 3.0;
                progress = sinceImpact / 0.9;
                depth = 8.0;
                quad = UV * (1.43 + 0.73 * variation);
                opacity *= 1.0 - smoothstep(0.02, 1.0, progress);
            }

            vec2 pos = (centre - cameraXZ + quad) * vec2(1.0, -1.0);
            opacity *= 0.58 + 0.42 * smoothstep(0.06, 0.39, length(pos) / cameraHeight);
            vec4 clip = PROJECTION_MATRIX * vec4(pos, -cameraHeight, 1.0);
            vec4 proxy = PROJECTION_MATRIX * vec4(0.0, 0.0, -cameraHeight - depth, 1.0);
            clip.z = clip.w * proxy.z / proxy.w;
            POSITION = clip;
        }
    }
}

void fragment() {
    vec3 colour = POOL_FOAM;
    float alpha;
    float r = length(UV);
    if (kind > 2.5) {
        // A bright dimple, then two outward-moving ridges with a dark trough between them.
        vec2 p = UV * 0.027 + vec2(variation, 0.019 * progress);
        float chop = texture(detailNoise, p).r - 0.5;
        float width = max(0.031, fwidth(r));
        float d = r + 0.14 * r * chop - (0.055 + progress * (1.29 - 0.40 * progress));
        float ridge = 1.0 - smoothstep(0.0, width * 1.62, abs(d));
        float trough = 1.0 - smoothstep(0.0, width * 2.3, abs(d + 0.073));
        float echo = 1.0 - smoothstep(0.0, width * 1.45, abs(d + 0.18));
        float dimple = (1.0 - smoothstep(0.0, 0.13, r)) * (1.0 - smoothstep(0.0, 0.19, progress));
        // The sky lights the arcs facing it. Leave gaps where the surrounding water is rough.
        float facing = abs(dot(UV, vec2(0.58, 0.815))) / max(r, 0.01);
        float sky = smoothstep(0.37, 1.18, facing + chop);
        float light = max(dimple, (ridge * 0.67 + echo * 0.36) * (0.14 + 0.86 * sky));
        colour = mix(POOL_TROUGH, colour, smoothstep(0.0, 0.39, light));
        alpha = max(light, trough * (0.21 + 0.46 * sky)) * min(1.0, 0.079 / width);
    } else if (kind > 1.5) {
        vec2 p = UV * vec2(0.11, 0.047) + vec2(variation, -progress * 0.095);
        float plume = texture(detailNoise, p).r;
        float flecks = texture(detailNoise, 3.9 * p + 0.11 * plume).r;
        float lace = smoothstep(0.36, 0.72, 0.62 * plume + 0.38 * flecks);
        float fan = length(vec2(UV.x * (1.46 - 0.54 * UV.y), UV.y));
        alpha = (1.0 - smoothstep(0.23, 1.0, fan)) * (0.13 + 1.02 * lace);
    } else {
        // A stretched glint on the leading shoulder and a thin reversed sky reflection below.
        vec2 glass = vec2(UV.x * (1.0 - 0.22 * UV.y), UV.y);
        r = length(glass);
        float glint = 1.0 - smoothstep(0.08, 0.56, length((glass - vec2(-0.24, 0.39)) * vec2(0.76, 1.32)));
        float rim = smoothstep(0.43, 0.91, r) + smoothstep(0.12, 0.65, -glass.y + 0.43 * glass.x);
        colour = mix(POOL_WASH, colour, 0.64 * kind + 0.60 * rim + 1.85 * glint);
        alpha = 1.0 - smoothstep(0.63, 1.0, r);
    }
    ALBEDO = colour * LightInfluence(lightLevel);
    ALPHA = alpha * opacity;
}
