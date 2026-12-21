shader_type spatial;
render_mode unshaded, depth_draw_never, skip_vertex_transform;

instance uniform float hazardRadius = 1.5;

varying flat float pixel;
varying flat float phase;

void vertex() {
    // Face the camera regardless of the random rotation of the physical chunk.
    vec3 centre = (VIEW_MATRIX * MODEL_MATRIX[3]).xyz;
    pixel = -2.0 * centre.z / (PROJECTION_MATRIX[1][1] * VIEWPORT_SIZE.y);
    phase = dot(MODEL_MATRIX[0].xz, vec2(4.9, 7.1));
    VERTEX = centre + vec3(VERTEX.xy * (hazardRadius / 1.5), 0.0);
}

// Each row holds its displacement for a few frames, then locks onto a new sample.
float noiseAt(vec2 address) {
    vec3 hash = fract(address.xyx * vec3(0.1031, 0.1030, 0.0973));
    hash += dot(hash, hash.yzx + 33.33);
    return fract((hash.x + hash.y) * hash.z);
}

void fragment() {
    vec2 p = (UV - 0.5) * 5.0;
    float t = TIME + phase;
    float radius = max(0.42, 5.5 * pixel);
    float rowHeight = max(0.062, 1.8 * pixel);
    float row = floor(p.y / rowHeight);
    float tick = floor(t * 14.0);
    float jump = noiseAt(vec2(row, tick));
    float block = noiseAt(vec2(floor(row / 3.0), floor(t * 7.0)));
    float bits = noiseAt(vec2(floor(p.x / (rowHeight * 1.8)) + tick, row));
    float intensity = exp(-1.6 * length(p));
    float strength = (0.32 + 0.68 * intensity) * (0.42 + 0.58 * sin(4.7 * t) * sin(4.7 * t));

    // Break the signal across the point itself, strongest at its centre. Keep a
    // stable base under the displaced rows so the danger never blinks out.
    float shift = (jump - 0.5) * 1.17 + (block - 0.5) * 0.74;
    vec2 samplePos = p - vec2(shift * strength, 0.0);
    float d = length(samplePos);
    float core = 1.0 - smoothstep(0.51, 1.08, d / radius);
    float bleed = exp(-2.0 * length(samplePos * vec2(0.72, 1.1)));
    float glitch = smoothstep(0.43, 0.85, abs(jump - 0.5) + bits * 0.53);
    float scan = exp(-abs(p.y) * 3.6 - abs(p.x - shift * 0.64) * 1.05);
    float data = glitch * (0.55 * bleed + 0.83 * scan) * (0.62 + 0.38 * block);
    float dropout = strength * smoothstep(0.48, 0.93, 1.0 - bits);
    float stable = exp(-2.4 * length(p) / radius);
    float signal = core * (1.0 - 0.92 * dropout) + data + 0.4 * stable;

    vec3 crimson = vec3(2.65, 0.001, 0.042);
    ALBEDO = crimson + vec3(1.5, 0.16, 0.21) * (glitch * core + 0.35 * stable);
    ALPHA = min(1.0, signal + 0.23 * bleed) * (1.0 - smoothstep(1.72, 2.45, length(p)));
}
