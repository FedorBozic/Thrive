// A breaker crosses the whole patch, including neighbouring streamed tiles. Travel
// time is measured on the free surface in water and on the actual ledge over land.
const vec2 SURF_DIRECTION = vec2(0.46, 0.888);
const float SURF_SPEED = 36.0;
const float SURF_SHELTER_DELAY = 0.17;

// Cloudy skylight on the pool, the lip of the breaker and the wet stone.
const vec3 POOL_SKY = vec3(0.33, 0.42, 0.57);
const vec3 POOL_FOAM = vec3(0.88, 0.85, 0.76);
const vec3 POOL_WASH = vec3(0.051, 0.085, 0.09);
const vec3 POOL_TROUGH = vec3(0.016, 0.024, 0.025);

float surfNoise(vec2 p, float footprint) {
    return textureLod(detailNoise, p, max(1.0, log2(1024.0 * footprint))).r;
}

// Foam stretches along a curling lip and tears apart behind it. The water in the
// broken wave carries the lace forward more slowly than the leading edge.
float breakerFoam(vec2 p, float pixel) {
    float eddy = surfNoise(p * vec2(0.009, 0.016), 0.016 * pixel);
    vec2 bend = p + 1.6 * (eddy - 0.5);
    float froth = surfNoise(bend * vec2(0.032, 0.046), 0.046 * pixel);
    // Filter the smallest bubbles over their travel during a frame as well as in
    // space. Otherwise spray at the leading edge twinkles even at close range.
    float bubbles = surfNoise(bend * 0.147 + 0.07 * froth, 0.147 * max(0.07, pixel));
    float lace = 1.0 - smoothstep(0.0, 0.095, abs(froth + 0.32 * (bubbles - 0.5) - 0.51));
    return 0.35 * lace + 0.65 * smoothstep(0.32, 0.73, eddy * 0.54 + froth * 0.23 + bubbles * 0.23);
}

// Keep channels fixed in the stone. A highlight follows decreasing height down a
// face and decreasing distance to the swimming cut across the flatter shelves.
vec3 drainLedge(vec3 colour, vec2 p, vec3 normal, float height, float edge, float age, float pixel) {
    float channel = surfNoise(p * 0.019, 0.019 * pixel);
    float fall = 0.72 * height + 0.48 * edge;
    float travel = fall + 3.5 * age + 1.45 * (channel - 0.5);
    vec2 bend = p + 0.72 * (channel - 0.5);
    float acrossX = surfNoise(vec2(bend.x * 0.076, travel * 0.026), 0.08 * pixel);
    float acrossZ = surfNoise(vec2(bend.y * 0.087, travel * 0.035), 0.09 * pixel);
    float runoff = mix(acrossX, acrossZ, 0.5 + 0.5 * (abs(normal.x) - abs(normal.z)));
    float stream = surfNoise(bend * 0.039 + 0.014 * travel, 0.06 * pixel);
    float ribbons = smoothstep(0.40, 0.68, 0.53 * channel + 0.33 * runoff + 0.14 * stream);
    float drop = age + 0.29 * fall - 1.2 * ribbons;
    float trailing = 1.0 - smoothstep(2.0, 3.58, drop);
    float lip = 1.0 - smoothstep(0.03, 0.29, abs(drop - 2.4));
    float film = trailing * (0.14 + 0.86 * ribbons);
    float froth = surfNoise(bend * 0.123 + 0.047 * travel, 0.14 * pixel);
    float sparkle = smoothstep(0.48, 0.77, runoff + 0.29 * (stream - 0.5) + 0.47 * (froth - 0.5));
    vec3 sheet = mix(colour, POOL_WASH, 0.5 * film);
    sheet += vec3(0.63, 0.68, 0.74) * (film * (0.095 + 0.68 * sparkle) + lip * froth * 0.38);

    // On entering the pool the streams fan out into a broken line of bubbles.
    float foam = smoothstep(0.32, 0.68, 0.62 * stream + 0.38 * froth);
    float pulse = age + 0.49 * edge - 1.63 + 1.68 * (channel - 0.5) + 0.73 * (foam - 0.5);
    float arc = 1.0 - smoothstep(0.0, 0.35, abs(pulse));
    float churn = 1.0 - smoothstep(0.2, 1.48, abs(pulse - 0.33));
    vec3 bubbles = POOL_FOAM * (foam * (0.42 * arc + 0.26 * churn) + 0.06 * arc);
    return mix(colour + bubbles, sheet, smoothstep(-0.9, 0.42, edge));
}

// Both the water and the spray use the same local impact time, including the
// irregular leading edge and the delay in the lee of an upstream bank.
float surfAge(vec2 p, float seconds, out float wave) {
    // Vary arrival and strength between waves. The quiet interval on either side
    // of the nearest crest lets the clock change cycles without a visible reset.
    float travel = seconds - 9.0 - dot(p, SURF_DIRECTION) / SURF_SPEED;
    float cycle = floor(travel / 20.0 + 0.5);
    // 180 nominal waves fit in the shader clock's one-hour rollover.
    wave = mod(cycle, 180.0);
    return travel - cycle * 20.0 - 1.9 * sin(wave * (TAU * 4.0 / 9.0));
}

float surfShelter(vec2 p) {
    vec2 scale = 1.0 / (poolOrigin.z * vec2(textureSize(poolBanks, 0)));
    vec2 uv = (p - poolOrigin.xy + 0.5 * poolOrigin.z) * scale;
    float ridge = textureLod(poolBanks, uv - 8.0 * SURF_DIRECTION * scale, 0.0).r;
    return smoothstep(0.48, 0.70, ridge);
}

vec2 surfCoordinates(vec2 p) {
    return vec2(dot(p, vec2(SURF_DIRECTION.y, -SURF_DIRECTION.x)), dot(p, SURF_DIRECTION));
}

float surfDelay(vec2 coordinates, float wave, float shelter, float pixel) {
    vec2 front = coordinates + vec2(wave * 19.0, 0.0);
    float curl = surfNoise(front * vec2(0.0018, 0.00048), 0.002 * pixel);
    float fingers = surfNoise(front * vec2(0.008, 0.003), 0.008 * pixel);
    return 0.87 * (curl - 0.5) + 0.38 * (fingers - 0.5) + SURF_SHELTER_DELAY * shelter;
}

vec3 breakingWave(vec3 colour, vec2 p, float height, float edge, vec3 normal, float seconds, float pixel,
        bool separateCrest) {
    float wave;
    float age = surfAge(p, seconds, wave);
    if (age < -1.6 || age > 7.0)
        return colour;

    float shelter = surfShelter(p);
    float facing = max(0.0, -dot(normal.xz, SURF_DIRECTION));
    float water = 1.0 - smoothstep(-0.6, 0.6, edge);
    float shore = smoothstep(-5.0, 0.0, edge);
    float head = 8.5 + 1.8 * cos(wave * (TAU * 2.0 / 9.0)) - 2.25 * shelter + 1.5 * facing;
    float reach = (1.0 - smoothstep(head - 1.6, head + 1.0, height)) *
        (1.0 - smoothstep(7.5, 16.0, edge)) * (1.0 - 0.45 * shelter);
    if (reach <= 0.0)
        return colour;

    vec2 coordinates = surfCoordinates(p);
    vec2 flow = vec2(coordinates.x, coordinates.y * 0.62 - SURF_SPEED * 0.38 * age + 0.53 * height);
    age -= surfDelay(coordinates, wave, shelter, pixel) + 0.045 * height;
    float spill = smoothstep(0.58, 1.33, age) * smoothstep(-5.8, -0.45, edge) *
        (1.0 - smoothstep(3.5, 5.1, age));
    vec3 result = colour;
    if (spill > 0.0)
        result = mix(result, drainLedge(colour, p, normal, height, edge, age, pixel), spill);

    if (age > -0.75 && age < 2.3) {
        float foam = breakerFoam(flow, pixel);
        float t = age + 0.22 * (foam - 0.5);
        float impact = shore * (0.46 + 0.54 * facing);
        float lip = smoothstep(-0.11, 0.02, t) * (1.0 - smoothstep(0.12, 0.47 + 0.38 * impact, t));
        float wash = smoothstep(-0.15, 0.15, t) * (1.0 - smoothstep(0.42, 2.05, t));
        float trough = 1.0 - smoothstep(0.0, 0.26, abs(t + 0.29));
        float face = 1.0 - smoothstep(0.0, 0.18, abs(t + 0.095));
        if (separateCrest) {
            // Leave the wash and run-up on the bed. The curling sheet casts a shadow
            // into the trough and supplies the white lip out in open water.
            float sheet = 1.0 - smoothstep(-2.0, 1.5, edge);
            lip *= 1.0 - 0.88 * sheet;
            face *= 1.0 - sheet;
            result *= 1.0 - 0.48 * sheet * (1.0 - smoothstep(0.02, 0.22, abs(age + 0.08)));
        }
        result *= 1.0 - 0.56 * trough;
        result = mix(result, POOL_WASH, wash * mix(0.42, 0.24, water));
        result += vec3(0.13, 0.21, 0.16) * face * (0.45 + foam);
        float white = lip * (0.28 + 1.06 * foam) + wash * smoothstep(0.42, 0.8, foam) * 0.72;
        result += POOL_FOAM * white * (0.49 + 0.68 * impact);
    }
    return mix(colour, result, reach);
}
