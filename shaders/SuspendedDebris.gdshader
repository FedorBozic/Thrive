shader_type spatial;
render_mode diffuse_lambert_wrap, specular_disabled, depth_draw_never, skip_vertex_transform;

uniform vec4 plankton = vec4(0.0);
uniform float ironPrecipitate : hint_range(0.0, 1.0) = 0.0f;

varying float bloom;
varying float rust;
varying float blur;
varying float opacity;

void vertex() {
    // The emitter follows the camera, but particles keep their world positions as it moves.
    // Spread them between the gameplay plane and the backdrop, 15 units below it.
    float seed = float(INSTANCE_ID) + 1.0f;
    vec3 variation = fract(seed * vec3(0.618034f, 0.414214f, 0.732051f));
    blur = smoothstep(0.76f, 1.0f, variation.x);
    vec3 centre = MODEL_MATRIX[3].xyz;
    centre.y = -3.0f - 10.0f * variation.x;
    // Widen the distribution when zoomed out to keep the emitter edges off screen.
    float spread = max(1.0f, (CAMERA_POSITION_WORLD.y + 14.0f) / 46.0f);
    centre.xz = CAMERA_POSITION_WORLD.xz + (centre.xz - CAMERA_POSITION_WORLD.xz) * spread;
    float phase = seed + TIME * (0.38f + variation.y * 0.4f);
    centre.xz += vec2(sin(phase), cos(phase * 0.73f)) * 0.55f;

    float age = INSTANCE_CUSTOM.y;
    float fade = smoothstep(0.0f, 0.16f, age) * (1.0f - smoothstep(0.74f, 1.0f, age));
    opacity = fade * mix(0.36f, 0.085f, blur) * (0.45f + 0.55f * variation.z);
    float diameter = mix(0.24f + 0.46f * variation.y, 3.8f, blur) * sqrt(spread);
    // Leave some plankton visible among the drifting rust flakes. The same particle
    // pool follows the background particle setting and fades each grain over its lifetime.
    rust = ironPrecipitate * smoothstep(0.06f, 0.34f, fract(seed * 0.754878f));
    centre.y -= rust * age * 3.0f;
    diameter *= 1.0f + rust * (0.85f - blur);
    opacity *= 1.0f + 1.9f * rust;
    // Retain some neutral debris and let oxidised grains keep their own colour.
    bloom = plankton.a * (1.0f - rust) * smoothstep(0.04f, 0.34f, fract(seed * 0.52813f));
    opacity *= 1.0f + 1.6f * bloom;
    diameter *= 1.0f + 0.34f * bloom * (1.0f - blur);
    vec2 flake = VERTEX.xy * vec2(1.0f, mix(0.45f + 0.45f * variation.z, 1.0f, blur));
    vec2 axis = vec2(cos(phase), sin(phase));
    VERTEX = (VIEW_MATRIX * vec4(centre, 1.0f)).xyz;
    NORMAL = vec3(0.0f, 0.0f, 1.0f);
    VERTEX.xy += mat2(axis, vec2(-axis.y, axis.x)) * flake * diameter;
}

void fragment() {
    vec2 offset = UV * 2.0f - 1.0f;
    float radius = length(offset);
    float disc = 1.0f - smoothstep(0.15f, 1.0f, radius);
    float halo = 1.0f - smoothstep(0.0f, 0.32f, abs(radius - 0.61f));
    ALBEDO = mix(vec3(0.62f, 0.78f, 0.74f), vec3(0.32f, 0.64f, 0.72f), blur);
    vec3 oxide = mix(vec3(0.39f, 0.065f, 0.012f), vec3(0.95f, 0.24f, 0.035f), disc);
    ALBEDO = mix(ALBEDO, oxide, sqrt(rust));
    ALBEDO = mix(ALBEDO, plankton.rgb * (0.65f + 0.68f * disc), bloom);
    ALPHA = (disc + 0.26f * blur * halo) * opacity;
}
