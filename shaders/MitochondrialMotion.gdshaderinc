// X is a stable shape phase, Y offsets motion between instances.
instance uniform vec2 variation = vec2(0.0);

float flexAngle(float time) {
    return 0.064 * sin(time * 0.54 + variation.y) + 0.028 * sin(variation.x * 2.1);
}

// Displacement and slope along the long axis, shared by the mesh and contact shadow.
vec2 bend(float x, float time) {
    float arc = 0.17 * sin(variation.x) + 0.018 * sin(time * 0.81 + variation.y);
    float wave = 2.5 * x + variation.x * 3.0 + time * 0.7 + variation.y;
    return vec2(arc * (x * x - 0.86) + 0.038 * sin(wave),
        2.0 * arc * x + 0.095 * cos(wave));
}
