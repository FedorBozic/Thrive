// A breaker crosses the whole patch, including neighbouring streamed tiles. Travel
// time is measured on the free surface in water and on the actual ledge over land.
const vec2 SURF_DIRECTION = vec2(0.46, 0.888);
const float SURF_SPEED = 36.0;
const float SURF_SHELTER_DELAY = 0.24;
const float SURF_WAVE_OFFSET = 19.0;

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
    float drop = age + 0.29 * fall - 1.7 * ribbons;
    float trailing = 1.0 - smoothstep(2.45, 4.35, drop);
    float lip = 1.0 - smoothstep(0.03, 0.38, abs(drop - 3.05));
    float film = trailing * (0.14 + 0.86 * ribbons);
    float froth = surfNoise(bend * 0.123 + 0.047 * travel, 0.14 * pixel);
    float sparkle = smoothstep(0.48, 0.77, runoff + 0.29 * (stream - 0.5) + 0.47 * (froth - 0.5));
    vec3 sheet = mix(colour, POOL_WASH, 0.5 * film);
    sheet += POOL_FOAM * (film * (0.12 + 0.82 * sparkle) + lip * froth * 0.56);

    // On entering the pool the streams fan out into a broken line of bubbles.
    float foam = smoothstep(0.32, 0.68, 0.62 * stream + 0.38 * froth);
    float pulse = age + 0.36 * edge - 1.9 + 1.68 * (channel - 0.5) + 0.73 * (foam - 0.5);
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

// Long sections of a crest race ahead of their neighbours. Keep this part of the
// offset independent of the travel distance so the mesh, ledge and spray agree.
float surfDelay(vec2 coordinates, float wave, float shelter, float pixel, out float surge) {
    vec2 front = coordinates + vec2(wave * SURF_WAVE_OFFSET, 0.0);
    float lobe = surfNoise(vec2(front.x * 0.00051, wave * 0.163), 0.009);
    float shoulder = sin(front.x * 0.061 + 1.36 * cos(0.031 * front.x + wave));
    surge = smoothstep(0.22, 0.78, lobe + 0.18 * shoulder + 0.12 * cos(wave * (TAU * 2.0 / 9.0)));
    float curl = surfNoise(front * vec2(0.00096, 0.00038), 0.0011 * max(pixel, 6.0));
    float fingers = surfNoise(front * vec2(0.008, 0.003), 0.008 * pixel);
    return 0.78 * (curl - 0.5) + 0.31 * (fingers - 0.5) + SURF_SHELTER_DELAY * shelter - 0.39 * (surge - 0.5);
}

// Trace the foam back towards the ledge it spilled from. Carry it along
// the bank where the returning water meets a point at an angle.
vec2 backwash(vec2 point, vec2 p, float pull, float shore) {
    // Sample in world space before moving into the wave's frame of reference.
    vec2 scale = 1.0 / (poolOrigin.z * vec2(textureSize(poolBanks, 0)));
    vec2 uv = (point - poolOrigin.xy + 0.5 * poolOrigin.z) * scale;
    vec2 span = scale * 5.0;
    float west = textureLod(poolBanks, uv - vec2(span.x, 0.0), 0.0).r;
    float east = textureLod(poolBanks, uv + vec2(span.x, 0.0), 0.0).r;
    float north = textureLod(poolBanks, uv - vec2(0.0, span.y), 0.0).r;
    float south = textureLod(poolBanks, uv + vec2(0.0, span.y), 0.0).r;
    vec2 slope = surfCoordinates(vec2(east - west, south - north));
    // Let opposing banks cancel in a narrow channel.
    vec2 bank = slope * inversesqrt(dot(slope, slope) + 0.009);
    vec2 tangent = vec2(-bank.y, bank.x);
    float chop = surfNoise(p * 0.005 + pull * 0.002, 0.003) - 0.5;
    vec2 ebb = vec2(0.0, 0.85) + bank * (0.46 - 0.85 * bank.y) + 0.55 * chop * tangent;
    float turn = shore * pull / (3.8 + pull);
    p += 6.5 * turn * ebb;

    // Stagger the eddies and let each one fall away before the next one
    // starts. The foam at the centre turns faster than the outer strands.
    const float width = 12.0;
    vec2 cell = floor(p / width);
    float offset = 0.5 * mod(cell.y, 2.0);
    cell.x = floor(p.x / width + offset) - offset;
    vec2 local = p - (cell + 0.5) * width;
    float spin = sin(dot(cell, vec2(2.42, 1.86)) + 1.8);
    float angle = 5.6 * turn * spin * (1.0 - smoothstep(0.5, 0.5 * width, length(local)));
    return p + (cos(angle) - 1.0) * local + sin(angle) * vec2(-local.y, local.x);
}

// The wash slows as it spreads out, then pulls the foam back off the ledge.
// Warp the larger white seams with smaller eddies so they stretch and split
// around clear pockets of water as the bubbles disperse.
vec3 whitewater(vec3 colour, vec2 point, vec2 coordinates, float travel, float age, float edge, float surge,
        float pixel) {
    float shore = 1.0 - smoothstep(0.0, 15.0, -edge);
    // Advect the foam on the free surface. Local impact times control its
    // coverage, but using them for motion stretches bubbles across a whole bank.
    float spread = max(0.0, travel + 0.5);
    float pull = max(0.0, travel - 0.8);
    // Arrest the forward drift at the ledge while the open water keeps moving.
    float push = spread - smoothstep(0.0, 0.72, shore) * pull * pull / (0.55 + pull);
    float drift = 16.0 * push / (1.0 + 0.85 * push) - 1.6 * shore * push;
    vec2 p = coordinates - vec2(0.0, drift);
    // The smallest bubbles disperse in the drawdown. Rotating them with
    // the larger foam patches stretches them into solid streaks.
    vec2 fine = p + vec2(0.0, 0.54 * pull * shore);
    if (pull > 0.0 && shore > 0.0)
        p = backwash(point, p, pull, shore);
    vec2 eddy = vec2(surfNoise(p * 0.0021 + travel * 0.002, 0.002 * pixel),
        surfNoise(p.yx * 0.0027 - travel * 0.003, 0.003 * pixel)) - 0.5;
    vec2 bend = p + (2.4 + 0.6 * push) * eddy;
    float pool = surfNoise(bend * vec2(0.0032, 0.0024), 0.004 * pixel);
    float froth = surfNoise(bend * 0.012 + eddy * 0.027, 0.018 * pixel);
    float specks = surfNoise(fine * 0.056 + 0.08 * eddy, 0.068 * pixel);
    float spray = surfNoise(fine * 0.19 + 0.14 * froth, 0.22 * max(0.05, pixel));
    float bubbles = 0.24 * (specks - 0.5) + 0.22 * (spray - 0.5);
    float seam = abs(pool - 0.5 + 0.22 * (froth - 0.5) + 0.38 * bubbles);
    float strand = 1.0 - smoothstep(0.004, 0.048, seam);
    float lace = 1.0 - smoothstep(0.0, 0.047, abs(froth - 0.5 + bubbles));
    float retreat = age + 4.2 * eddy.x + 2.1 * eddy.y - 0.85 * surge;
    float cover = smoothstep(0.0, 0.4, age) * (1.0 - smoothstep(0.54 + 2.7 * shore, 2.75 + 7.6 * shore, retreat));
    float churn = smoothstep(0.39, 0.75, froth + 0.75 * eddy.y + bubbles);
    float thin = smoothstep(1.9, 6.8, retreat);
    float foam = strand + (0.48 + 0.27 * thin) * lace + churn * (0.26 + 0.84 * shore) * (1.0 - 0.9 * thin);
    vec3 aerated = mix(POOL_WASH, vec3(0.27, 0.52, 0.53), smoothstep(0.14, 0.74, pool + eddy.y));
    vec3 wash = mix(aerated, POOL_FOAM * (0.63 + 0.65 * spray), min(1.0, foam));
    return mix(colour, wash, cover * min(1.0, 0.18 + 0.54 * foam + 0.28 * shore + 0.16 * surge));
}

vec3 breakingWave(vec3 colour, vec2 p, float height, float edge, vec3 normal, float seconds, float pixel,
        bool separateCrest) {
    float wave;
    // Keep the previous wave for three more seconds on the bed. The crest
    // still needs the next wave early enough to enter a wide camera view.
    float age = surfAge(p, seconds - 3.0, wave) + 3.0;
    if (age < -1.8 || age > 11.0 || (age > 8.0 && edge >= 0.6))
        return colour;

    float shelter = surfShelter(p);
    float facing = max(0.0, -dot(normal.xz, SURF_DIRECTION));
    float water = 1.0 - smoothstep(-0.6, 0.6, edge);
    float shore = smoothstep(-5.0, 0.0, edge);
    vec2 coordinates = surfCoordinates(p);
    float surge;
    float delay = surfDelay(coordinates, wave, shelter, pixel, surge);
    float head = 5.6 + 5.9 * surge - 3.1 * shelter + 2.1 * facing;
    float reach = (1.0 - smoothstep(head - 1.6, head + 1.0, height)) *
        (1.0 - smoothstep(5.0 + 5.0 * surge, 16.0, edge)) * (1.0 - 0.61 * shelter);
    if (reach <= 0.0)
        return colour;

    // Shift the foam pattern for every wave. The drainage channels stay fixed on the stone.
    coordinates.x += wave * SURF_WAVE_OFFSET;
    vec2 flow = vec2(coordinates.x, coordinates.y * 0.62 - SURF_SPEED * 0.38 * age + 0.53 * height);
    float travel = age;
    age -= delay + 0.041 * height;
    float spill = smoothstep(0.64, 1.42, age) * smoothstep(-7.5, -0.45, edge) *
        (1.0 - smoothstep(4.3, 6.2, age));
    vec3 result = colour;
    if (spill > 0.0)
        result = mix(result, drainLedge(colour, p, normal, height, edge, age, pixel), spill);

    if (water > 0.0 && age > 0.0 && age < 10.0) {
        vec3 foam = whitewater(result, p, coordinates, travel, age, edge, surge, pixel);
        result = mix(result, foam, water * (1.0 - smoothstep(7.5, 10.0, age)));
    }

    if (age > -0.85 && age < 2.65) {
        float foam = breakerFoam(flow, pixel);
        float t = age + 0.29 * (foam - 0.5);
        float impact = shore * (0.46 + 0.54 * facing);
        float lip = smoothstep(-0.16, 0.02, t) * (1.0 - smoothstep(0.19, 0.67 + 0.63 * impact, t));
        float wash = smoothstep(-0.14, 0.18, t) * (1.0 - smoothstep(0.54, 2.42, t));
        float trough = 1.0 - smoothstep(0.0, 0.31, abs(t + 0.36));
        float face = 1.0 - smoothstep(0.0, 0.23, abs(t + 0.10));
        if (separateCrest) {
            // Leave the wash and run-up on the bed. The curling sheet casts a shadow
            // into the trough and supplies the white lip out in open water.
            float sheet = 1.0 - smoothstep(-2.0, 1.5, edge);
            lip *= 1.0 - 0.82 * sheet;
            face *= 1.0 - sheet;
            result *= 1.0 - 0.48 * sheet * (1.0 - smoothstep(0.02, 0.22, abs(age + 0.08)));
        }
        result *= 1.0 - 0.69 * trough;
        result = mix(result, POOL_WASH, wash * mix(0.48, 0.07, water));
        result += vec3(0.13, 0.21, 0.16) * face * (0.45 + foam);
        float white = lip * (0.39 + 1.14 * foam) + wash * smoothstep(0.35, 0.76, foam) * (0.92 - 0.66 * water);
        result = mix(result, POOL_FOAM * (0.74 + 0.52 * foam),
            min(1.0, white * (0.66 + 0.73 * impact) * (0.73 + 0.56 * surge)));
    }
    return mix(colour, result, reach);
}
