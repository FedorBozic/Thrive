uniform sampler2D organelleMap : filter_linear, repeat_disable, hint_default_black;
uniform float organelleMapScale = 0.0;
uniform float cytoplasmPhase = 0.0;
uniform float compactCytoplasm : hint_range(0.0, 1.0) = 0.0;
// Inherited fold, phase, spread and skew. Motion uses the individual cytoplasm phase instead.
uniform vec4 nucleoidPattern = vec4(0.0);

// RGB is the pigment of the internal sheets, A their share of available cytoplasm.
uniform vec4 thylakoids : source_color = vec4(0.0);
// Arrangement, phase, spacing variation and skew from the system's inherited origin.
uniform vec4 thylakoidPattern = vec4(0.0);
// Signed half-width (negative along X), aspect ratio, taper and bow of the resting capsule.
uniform vec4 bacterialFrame = vec4(0.0);
// Equal-area scale (-1 for tubes, -2 for branches), pear asymmetry or tip distance, angularity and width / height.
// Closed loops use -3, centreline radius and signed section thickness (negative for a left twist).
// For cubes Y is minus the inner box half-width. All lengths are relative to the half-width.
uniform vec4 bacterialOutline = vec4(0.0, 0.0, 0.0, 1.0);

// Retained elemental sulfur per cell volume, scaled for display.
uniform float sulfurDeposit : hint_range(0.0, 1.0) = 0.0;
// Inherited arrangement, phase and first grain in fractions of the capsule's half-length and half-width.
uniform vec4 sulfurPattern = vec4(0.0, 0.0, 0.44, 0.0);

// XY are sampling offsets in the membrane's XZ plane. Z is angular lag in radians.
uniform vec3 cytoplasmMotion = vec3(0.0);
varying vec2 cellPosition;

// Separate lineages in the cool part of the spectrum, leaving warm colours for chemistry.
vec3 wireframeTint(vec3 pigment) {
    vec3 hue = pigment / max(0.001, max(pigment.r, max(pigment.g, pigment.b)));
    float mint = smoothstep(-0.12, 0.58, hue.g - hue.r);
    vec3 cool = mix(vec3(0.48, 0.52, 1.0), vec3(0.055, 1.0, 0.79), mint);
    cool = mix(cool, vec3(0.08, 0.51, 1.0), smoothstep(0.0, 0.67, hue.b - hue.r));
    return mix(cool, hue, 0.42);
}

vec3 tileRandom(vec2 position)
{
    vec3 seed = fract(floor(position).xyx * vec3(0.1031f, 0.1030f, 0.0973f));
    seed += dot(seed, seed.yzx + 33.33f);
    return fract((seed.xxy + seed.yzz) * seed.zyx);
}

// The perpendicular to the density gradient follows the organelle contour.
// Sample at a fixed distance in cell space regardless of the membrane radius.
vec2 currentOffset(vec2 p, float time, out float freeSpace, out vec2 inertia)
{
    // Sampling ahead shifts the visible particles back. Turning has a longer lever arm at the edge.
    inertia = cytoplasmMotion.xy + vec2(-p.y, p.x) * cytoplasmMotion.z;
    vec2 drift = sin(p.yx * vec2(0.92, 0.71) + time * vec2(0.48, -0.36));
    freeSpace = 1.0;
    if (organelleMapScale <= 0.0) {
        return drift * 0.19;
    }

    vec2 uv = p * organelleMapScale + 0.5;
    vec2 delta = vec2(0.24 * organelleMapScale, 0.0);
    float density = textureLod(organelleMap, uv, 0.0).r;
    vec2 gradient = vec2(
        textureLod(organelleMap, uv + delta, 0.0).r - textureLod(organelleMap, uv - delta, 0.0).r,
        textureLod(organelleMap, uv + delta.yx, 0.0).r - textureLod(organelleMap, uv - delta.yx, 0.0).r);
    vec2 tangent = vec2(-gradient.y, gradient.x);
    // Deflect the motion along occupied areas without shifting the mask itself.
    inertia -= gradient * dot(inertia, gradient) / (0.09 + dot(gradient, gradient));
    freeSpace = 1.0 - smoothstep(0.21, 0.74, density);
    return drift * (0.19 - 0.12 * density) + tangent * (0.36 * sin(time * 0.49 + p.y * 0.33));
}

// The same radial scale as BacterialMorphology.MapToOutline for a rounded plate.
float plateNorm(vec2 p)
{
    vec2 unit = p / max(length(p), 0.00001);
    float polygon = bacterialOutline.z > 0.0 ?
        max(unit.x, abs(unit.y) * 0.8660254 - 0.5 * unit.x) : max(abs(unit.x), abs(unit.y));
    return mix(1.0, polygon, abs(bacterialOutline.z));
}

// Unwarp the resting shape in the same frame as BacterialMorphology.Generate.
// X follows its long axis. Both coordinates are in units of the resting half-width.
vec2 bacterialCoordinates(vec2 rest)
{
    vec2 p = (bacterialFrame.x < 0.0 ? vec2(rest.x, -rest.y) : rest.yx) / abs(bacterialFrame.x);
    if (bacterialOutline.x > 0.0) {
        p /= bacterialOutline.x;
        if (bacterialOutline.y > 0.0) {
            p.x = p.x / 1.45 + 0.25 * bacterialOutline.y;
            p.y /= max(0.25, 1.0 + bacterialOutline.y * p.x);
        } else if (bacterialOutline.z != 0.0) {
            p *= plateNorm(p);
        }
        return p;
    }
    float along = p.x / bacterialFrame.y;
    float pole = min(1.0, along * along);
    p.y = (p.y - bacterialFrame.w * (pole - 0.35)) / (1.0 - bacterialFrame.z * pole);
    return p;
}

// A sphere has no preferred direction. Elongation aligns inherited patterns to the long axis.
vec2 bacterialPatternAxis(vec2 p, float aspect, float phase)
{
    float tilt = (phase < PI ? phase : phase - TAU) * (1.0 - smoothstep(1.0, 1.55, aspect));
    vec2 axis = vec2(cos(tilt), sin(tilt));
    return vec2(dot(p, axis), dot(p, vec2(-axis.y, axis.x)));
}

// Only evaluate the nearest sheet, even at full expression. Depth counts repeat intervals
// across the stack. The ends taper as the use of available cytoplasm extends each sheet.
// Return the pigmented band, the two illuminated faces and the shadow underneath.
vec3 thylakoidSheets(vec2 rest, float pixel)
{
    float size = abs(bacterialFrame.x);
    vec2 p = bacterialCoordinates(rest);
    float aspect = bacterialFrame.y;
    float span = aspect - 1.0;
    float centre = clamp(p.x, -span, span);
    vec2 radial = p - vec2(centre, 0.0);
    float radius = length(radial);
    if (radius > 0.91)
        return vec3(0.0);

    float layoutType = thylakoidPattern.x;
    float phase = thylakoidPattern.y;
    float spread = thylakoidPattern.z;
    float skew = thylakoidPattern.w;
    float packing = thylakoids.a;
    float spacing = 0.108 + 0.009 * spread;
    float wave = 0.35 * sin(TIME * 0.62 + cytoplasmPhase);
    float angle;
    float depth;
    float tip;

    if (layoutType < 0.5) {
        // Concentric sheets trace the capsule, including the rounded ends. Stagger the gaps.
        if (radius < 0.12)
            return vec3(0.0);

        angle = atan(p.y, p.x / aspect);
        float fold = (0.021 + 0.012 * skew) * sin(4.0 * angle + phase) + 0.009 * sin(9.0 * angle - phase)
            + 0.006 * sin(15.0 * angle + phase + wave);
        depth = (0.793 + fold - radius) / spacing;
        depth += 0.09 * sin(6.0 * angle - depth * 1.27 + phase);
        float index = floor(depth + 0.5);
        float growth = 6.0 * packing * (2.0 - packing);
        float maturity = clamp(growth - index, 0.0, 1.0);
        float arc = sin(3.0 * angle + phase + 0.52 * index) + 0.41 * sin(5.0 * angle - phase + 1.35 * index);
        tip = smoothstep(0.0, 0.32, arc + 1.37 * maturity + 0.87 * packing - 1.04) * maturity;
    } else if (layoutType < 1.5) {
        // Two banks of parallel lamellae with staggered lengths and gently rippling edges.
        vec2 q = bacterialPatternAxis(p, aspect, phase);
        float along = q.x / aspect;
        float across = q.y;
        across += 0.14 * skew * along + 0.041 * sin(5.0 * along + phase) + 0.011 * sin(13.0 * along + wave);
        angle = along + sign(across) * phase;
        depth = (0.645 - abs(across)) / spacing + 0.08 * sin(7.0 * angle + 11.0 * across);
        float index = floor(depth + 0.5);
        float maturity = clamp(6.0 * sqrt(packing) - index, 0.0, 1.0);
        float offset = 0.145 * sin(phase + index * 1.73 + sign(across));
        float reach = 0.13 + 0.40 * maturity + 0.45 * packing + 0.09 * cos(phase + index * 2.2);
        tip = (1.0 - smoothstep(reach - 0.11, reach, abs(along - offset))) * maturity;
    } else if (layoutType < 2.5) {
        // Unroll the perimeter in half-widths. Equal intervals give the straight sides of a long
        // rod extra fans without stretching the ones at its poles. Each fan folds inwards.
        if (radius < 0.15)
            return vec3(0.0);

        float perimeter = TAU + 4.0 * span;
        float arc = atan(radial.y, radial.x) + (p.y < 0.0 ? -1.0 : 1.0) * (span - centre);
        angle = arc * TAU / perimeter;
        float count = round(perimeter * (3.9 + 0.52 * spread));
        float inward = 0.808 - radius + 0.018 * sin(6.0 * angle + phase + wave);
        float fan = sin(5.0 * angle + phase) + 0.34 * cos(9.0 * angle - phase);
        // Grow each blade from a fixed site. The longest stop short of the chromosome while the
        // smaller folds continue to lengthen, even when approaching full occupancy.
        float extent = min(0.62, sqrt(packing) * max(0.0, 0.54 + 0.46 * fan) + 0.18 * packing);
        depth = count * angle / TAU + phase + inward * (2.65 * skew + 1.4 * cos(5.0 * angle + phase));
        depth += 0.11 * sin(9.0 * inward + 7.0 * angle + phase);
        spacing = perimeter / count * mix(1.0, radius, smoothstep(span - 0.14, span + 0.14, abs(p.x)));
        tip = smoothstep(0.045, 0.13, extent) * smoothstep(-0.04, 0.035, inward)
            * (1.0 - smoothstep(extent - 0.12, extent, inward));
    } else {
        // Each pole carries a spiral. Extra investment adds turns around the same two centres.
        vec2 q = bacterialPatternAxis(p, aspect, phase);
        float side = q.x < 0.0 ? -1.0 : 1.0;
        q *= side;
        q -= vec2(0.50 * aspect, 0.125 * skew);
        float width = min(1.0, span);
        q.x /= 1.0 + max(0.0, span - 0.5) * 0.68;
        float distanceToCore = length(q);
        if (distanceToCore < 0.013)
            return vec3(0.0);

        angle = atan(q.y, q.x);
        distanceToCore += 0.014 * sin(3.0 * angle + phase) + 0.008 * sin(7.0 * angle + wave);
        float winding = skew < 0.0 ? -1.0 : 1.0;
        spacing *= 0.88 + 0.13 * width;
        depth = (distanceToCore - 0.10) / spacing + winding * (angle + side * phase) / TAU;
        float reach = (0.44 + 0.14 * width) * sqrt(packing * (2.0 - packing)) + 0.062 + 0.028 * side * skew;
        tip = smoothstep(0.035, 0.10, distanceToCore)
            * (1.0 - smoothstep(reach - 0.083, reach, distanceToCore));
    }

    float layer = floor(depth + 0.5);
    if (tip <= 0.0 || (layoutType < 1.5 && layer < 0.0))
        return vec3(0.0);

    float aa = pixel / (spacing * size);
    float fade = tip * (1.0 - smoothstep(0.25, 0.90, aa)) * (1.0 - smoothstep(0.84, 0.91, radius));
    float grain = textureLod(dissolveTexture, 0.61 * rest + phase, 0.0).r - 0.5;
    float d = depth - layer + 0.055 * grain;
    // Fan and spiral indices wrap at the angular seam. Keep highlights continuous across it.
    float variation = layoutType < 1.5 ? layer : 0.0;
    float thickness = 0.205 + 0.083 * packing + 0.045 * sin(7.0 * angle - variation) + 0.043 * grain;
    float halfBand = thickness * tip * min(1.0, 0.118 / spacing);
    float band = 1.0 - smoothstep(halfBand - aa, halfBand + aa, abs(d));
    float lip = 1.0 - smoothstep(0.0, 0.096 + aa, abs(abs(d) - halfBand));
    float shade = 1.0 - smoothstep(0.18, 0.49, abs(d - 0.025));
    float glint = (0.74 + 0.24 * sin(6.0 * angle + variation + phase)) * (1.0 + 0.88 * grain);
    return fade * vec3(band * (0.85 + 0.29 * grain), lip * glint, shade);
}

// Compare projected spheres by distance in radii. Shade only the nearest surface.
void sulfurGrain(vec2 offset, float size, float onset, inout vec4 nearest)
{
    // Reject pixels outside even the full-grown grain before evaluating the growth curve.
    float distanceSquared = dot(offset, offset);
    if (sulfurDeposit <= onset || distanceSquared >= nearest.w * size * size)
        return;

    size *= pow((sulfurDeposit - onset) / (1.0 - onset), 1.0 / 3.0);
    float d2 = distanceSquared / (size * size);
    if (d2 < nearest.w)
        nearest = vec4(offset, size, d2);
}

// Move the anchors with the outline but keep the inclusions round. MineralShedding uses
// the same transform for the first grain in each arrangement.
vec2 sulfurAnchor(vec2 centre)
{
    if (bacterialOutline.x > 0.0) {
        if (bacterialOutline.y > 0.0) {
            centre.y *= 1.0 + bacterialOutline.y * centre.x;
            centre.x = 1.45 * (centre.x - 0.25 * bacterialOutline.y);
        } else if (bacterialOutline.z != 0.0) {
            centre /= plateNorm(centre);
        }
        return centre.yx * bacterialOutline.x;
    }
    float along = centre.x / bacterialFrame.y;
    float pole = along * along;
    centre.y = centre.y * (1.0 - bacterialFrame.z * pole) + bacterialFrame.w * (pole - 0.35);
    return bacterialFrame.x < 0.0 ? vec2(centre.x, -centre.y) : centre.yx;
}

void sulfurPocket(vec2 p, float size, float angle, float onset, inout vec4 nearest)
{
    if (sulfurDeposit <= onset || dot(p, p) > 0.33 * size * size)
        return;

    // A large inclusion with smaller neighbours. The second pocket forms later and stays sparser.
    vec2 axis = size * vec2(cos(angle), sin(angle));
    vec2 side = vec2(-axis.y, axis.x);
    float spread = 1.0 + 0.17 * sin(3.0 * angle);
    sulfurGrain(p, 0.165 * size, onset, nearest);
    sulfurGrain(p - 0.259 * axis - 0.052 * side, 0.115 * size, onset + 0.09, nearest);
    sulfurGrain(p - 0.129 * axis + 0.19 * side * spread, 0.074 * size, onset + 0.28, nearest);
    sulfurGrain(p + 0.145 * axis + 0.216 * side, 0.103 * size, onset + 0.46, nearest);
    sulfurGrain(p - 0.342 * axis - 0.227 * side * spread, 0.066 * size, onset + 0.55, nearest);
    sulfurGrain(p - 0.046 * axis + 0.354 * side, 0.079 * size, onset + 0.76, nearest);
    sulfurGrain(p + 0.221 * axis - 0.086 * side * spread, 0.062 * size, onset + 0.86, nearest);
}

// A strand grows outwards from the first grain in both directions. Let it curve around
// the chromosome in spheres and follow one flank in rods. Space the ends more loosely.
void sulfurChainGrain(vec2 p, float stepAlong, float size, float onset, inout vec4 nearest)
{
    if (sulfurDeposit <= onset)
        return;

    vec2 centre = sulfurPattern.zw;
    float along = stepAlong * (0.94 + 0.06 * cos(sulfurPattern.y + stepAlong * 8.0));
    centre.x = (centre.x * (1.0 - abs(stepAlong)) + along) * bacterialFrame.y;
    centre.y *= 1.0 - 1.36 * stepAlong * stepAlong;
    centre.y += 0.046 * sin(stepAlong * 14.0) * cos(sulfurPattern.y + stepAlong * 5.0);
    sulfurGrain(p - sulfurAnchor(centre), size, onset, nearest);
}

vec3 sulfurGranules(vec2 rest, float pixel, out vec2 lensOffset)
{
    lensOffset = vec2(0.0);
    float width = abs(bacterialFrame.x);
    float phase = sulfurPattern.y;
    // Individual motion only displaces the group slightly. The sites stay fixed as sulfur accumulates.
    vec2 drift = 0.019 * sin(vec2(0.58, 0.42) * TIME + vec2(cytoplasmPhase, -cytoplasmPhase));
    vec2 p = (rest + 0.23 * cytoplasmMotion.xy) / width + drift;
    float size = 1.0 + 0.39 * min(1.0, bacterialFrame.y - 1.0);
    vec2 primary = sulfurPattern.zw * vec2(bacterialFrame.y, 1.0);
    vec2 first = sulfurAnchor(primary);
    vec2 offset = p - first;
    vec4 nearest = vec4(0.0, 0.0, 0.0, 2.0);

    if (sulfurPattern.x < 0.5) {
        // Leave broad gaps between the main deposit, a smaller pocket and isolated grains.
        vec2 axis = vec2(cos(phase), sin(phase));
        vec2 side = vec2(-axis.y, axis.x);
        vec2 secondary = -0.77 * primary + 0.29 * side;
        sulfurPocket(offset, size, phase * 2.3, 0.0, nearest);
        sulfurPocket(p - sulfurAnchor(secondary), size * 0.76, -phase * 3.7, 0.32, nearest);
        sulfurGrain(p - sulfurAnchor(-0.59 * side + 0.14 * axis), 0.088 * size, 0.18, nearest);
        sulfurGrain(p - sulfurAnchor(0.61 * side + 0.31 * primary), 0.062 * size, 0.68, nearest);
    } else if (sulfurPattern.x < 1.5) {
        // Two early globules at opposite poles, each with its own small satellites.
        vec2 other = p - sulfurAnchor(-primary);
        vec2 axis = -normalize(first) * size;
        vec2 side = vec2(-axis.y, axis.x);
        float shift = 0.055 * cos(phase);
        sulfurGrain(offset, 0.185 * size, 0.0, nearest);
        sulfurGrain(other, 0.166 * size, 0.025, nearest);
        sulfurGrain(other + (0.11 - shift) * axis + 0.23 * side, 0.081 * size, 0.27, nearest);
        sulfurGrain(offset - (0.13 + shift) * axis + 0.247 * side, 0.086 * size, 0.38, nearest);
        sulfurGrain(offset - 0.247 * axis + 0.064 * side, 0.054 * size, 0.61, nearest);
        sulfurGrain(other + 0.095 * axis - 0.213 * side, 0.053 * size, 0.74, nearest);
    } else if (sulfurPattern.x < 2.5) {
        sulfurGrain(offset, 0.15 * size, 0.0, nearest);
        sulfurChainGrain(p, 0.281, 0.123 * size, 0.04, nearest);
        sulfurChainGrain(p, -0.263, 0.105 * size, 0.09, nearest);
        sulfurChainGrain(p, -0.482, 0.113 * size, 0.17, nearest);
        sulfurChainGrain(p, 0.482, 0.078 * size, 0.31, nearest);
        sulfurChainGrain(p, 0.648, 0.105 * size, 0.43, nearest);
        sulfurChainGrain(p, -0.659, 0.077 * size, 0.52, nearest);
        sulfurChainGrain(p, 0.799, 0.074 * size, 0.68, nearest);
        sulfurChainGrain(p, -0.802, 0.055 * size, 0.83, nearest);
    } else {
        // One dominant inclusion. Only a short fringe of fine beads forms around it.
        vec2 axis = vec2(cos(phase * 2.0), sin(phase * 2.0)) * size;
        vec2 side = vec2(-axis.y, axis.x);
        // Keep the fringe on the side facing into the cell, away from the rim.
        if (dot(axis - 0.4 * side, first) > 0.0) {
            axis = -axis;
            side = -side;
        }
        sulfurGrain(offset, 0.23 * size, 0.0, nearest);
        sulfurGrain(offset - 0.291 * axis - 0.08 * side, 0.068 * size, 0.30, nearest);
        sulfurGrain(offset - 0.26 * axis + 0.086 * side, 0.048 * size, 0.41, nearest);
        sulfurGrain(offset - 0.187 * axis - 0.215 * side, 0.054 * size, 0.59, nearest);
        sulfurGrain(offset - 0.324 * axis - 0.192 * side, 0.039 * size, 0.67, nearest);
        sulfurGrain(offset - 0.151 * axis - 0.327 * side, 0.032 * size, 0.83, nearest);
    }

    if (nearest.z == 0.0)
        return vec3(0.0);

    vec2 q = nearest.xy / nearest.z;
    float aa = pixel / (nearest.z * width);
    float d = sqrt(nearest.w);
    float body = 1.0 - smoothstep(0.93 - 0.55 * aa, 1.0 + 0.55 * aa, d);
    float rim = 1.0 - smoothstep(0.0, 0.17 + aa, abs(d - 0.81));
    float glint = 1.0 - smoothstep(0.04, 0.32 + aa, length(q + vec2(0.32, 0.42)));
    float focus = 1.0 - smoothstep(0.0, 0.48 + aa, length(q - vec2(0.25, 0.42)));
    float shadow = 1.0 - smoothstep(0.80, 1.21, length(q - vec2(0.05, 0.08)));
    float light = body * (1.12 * glint + 0.44 * focus + 0.26 * rim);
    light *= 0.64 + 0.49 * smoothstep(0.04, 0.18, nearest.z);
    float fade = 1.0 - smoothstep(0.36, 1.1, aa);
    // Magnify cytoplasmic detail seen through each granule, tapering to zero at the rim.
    lensOffset = -0.46 * nearest.xy * width * fade * (1.0 - smoothstep(0.48, 0.98, d));
    return vec3(body, light, shadow) * fade;
}

// Four overlapping turns of one chromosome. Each fold arranges the same strands differently.
// Return the strand highlight, its shadow and the diffuse region around the coil.
vec3 nucleoid(vec2 position, float pixel, float time)
{
    float fold = nucleoidPattern.x;
    float phase = nucleoidPattern.y;
    float spread = nucleoidPattern.z;
    float skew = nucleoidPattern.w;

    // Background mat cells already sample in local coordinates. Living cells follow their capsule,
    // including the bow of a bent rod. Keep the same transverse clearance as it elongates.
    vec2 p = position;
    float aspect = max(1.0, bacterialFrame.y);
    if (bacterialFrame.x != 0.0) {
        p = bacterialCoordinates(position) / (0.61 * vec2(aspect, 1.0));
        pixel /= 0.61 * abs(bacterialFrame.x);
    }
    float radiusSquared = dot(p, p);
    if (radiusSquared > 1.82)
        return vec3(0.0);

    // Round cells can carry the same coil at different angles. Rods align it with the long axis.
    if (aspect < 1.5) {
        float rotation = skew * (1.0 - smoothstep(1.0, 1.5, aspect));
        p = mat2(vec2(cos(rotation), sin(rotation)), vec2(-sin(rotation), cos(rotation))) * p;
    }

    // A little slack between the strands keeps motion local to the inherited folds.
    p.y += (0.08 + 0.035 * skew) * sin(4.5 * p.x + phase) + 0.025 * sin(6.0 * p.x + time * 0.52);
    p += 0.042 * sin(p.yx * 8.0 + phase) + 0.019 * sin(p.yx * 16.0 + time * 0.37);
    float light = 0.0;
    float shadow = 0.0;
    float haze = 0.0;
    float grain = textureLod(dissolveTexture, position * 0.65, 0.0).r - 0.5;
    float aa = pixel * 0.54;
    for (int i = 0; i < 4; ++i) {
        float turn = float(i) - 1.5;
        float angle = phase + turn * (2.4 + 0.29 * skew);
        vec2 axis = vec2(cos(angle), sin(angle));
        vec2 q = p;
        vec2 spoke = vec2(1.0, 0.0);
        vec2 radii;
        if (fold < 0.5) {
            // A loose run of overlapping coils winding along the cell's long axis.
            q.x -= (0.368 + 0.035 * spread) * turn;
            q.y -= 0.10 * axis.y;
            q.x += q.y * (0.29 * skew + 0.34 * axis.x);
            radii = vec2(0.25 + 0.04 * axis.y, 0.51 + 0.09 * axis.x);
        } else if (fold < 1.5) {
            // The strands wind around an open centre, passing above and below one another.
            q -= 0.087 * axis;
            q.x += q.y * (0.19 * axis.y + 0.12 * skew);
            radii = vec2(0.72, 0.61) + 0.084 * spread + 0.049 * turn;
        } else if (fold < 2.5) {
            // Long loops radiate from a common knot, each folding back towards the centre.
            float direction = phase + turn * 1.57 + 0.27 * axis.y;
            spoke = vec2(cos(direction), sin(direction));
            q = vec2(dot(p, spoke), dot(p, vec2(-spoke.y, spoke.x)));
            q.x -= 0.353 + 0.053 * spread;
            q.y += 0.16 * axis.x * q.x;
            radii = vec2(0.46 + 0.063 * axis.x, 0.236 + 0.043 * axis.y);
        } else {
            // Two dense bundles meet at a narrow waist. Offset the inner and outer turns.
            float side = sign(turn);
            q -= vec2(side * (0.404 + 0.044 * spread), 0.115 * side * skew + 0.082 * axis.y);
            q.y += q.x * (0.4 * axis.x - 0.23 * side);
            radii = vec2(0.368, 0.445) + 0.12 * (abs(turn) - 1.0) + 0.058 * skew * side;
        }

        q.y += 0.064 * sin(q.x * 9.5 - angle + 0.28 * sin(time * 0.4));
        q.x += 0.037 * cos(q.y * 12.0 + angle);

        // Convert the ellipse field back to transverse cell units using its local gradient.
        // This keeps the threads thin at the tips of long loops as well as along their sides.
        vec2 ellipse = q / radii;
        vec2 gradient = ellipse / radii;
        gradient = gradient.x * spoke + gradient.y * vec2(-spoke.y, spoke.x);
        // Cap the correction where the small ripples across a long rod could break up a strand.
        gradient.x /= min(aspect, 2.1);
        float distanceToTurn = (length(ellipse) - 1.0) * inversesqrt(max(0.5, dot(gradient, gradient)));
        float d = abs(distanceToTurn + 0.012 * grain);
        float focus = 0.5 + 0.5 * sin(6.0 * q.y + angle + 0.4 * sin(0.46 * time));
        float width = 0.024 + 0.021 * (1.0 - focus) + aa;
        float line = 1.0 - smoothstep(0.0, width, d);
        float split = distanceToTurn - 0.052 - 0.035 * sin(q.y * 14.0 + angle);
        float filament = 1.0 - smoothstep(0.0, 0.72 * width, abs(split));
        light = max(light, (line + 0.48 * filament) * (0.35 + 0.65 * focus));
        shadow = max(shadow, 1.0 - smoothstep(0.02, 0.093 + aa, d));
        haze = max(haze, 1.0 - smoothstep(0.0, 0.24, d));
    }

    float fade = 1.0 - smoothstep(1.18, 1.82, radiusSquared);
    return fade * vec3(light * (1.0 + 0.52 * grain), shadow, haze);
}

// Broad clusters stay readable after individual vesicles become too small to resolve.
// The field travels with the cell. Only a fraction of the liquid motion reaches it.
vec3 packedInterior(vec2 p, float pixel, float radius, vec3 pigment, float packing)
{
    float coarse = textureLod(dissolveTexture, p * 0.14, 0.0).r;
    float fine = textureLod(dissolveTexture, p * 0.73, 0.0).r;
    float flecks = (fine - 0.5) * (1.0 - smoothstep(0.025, 0.10, pixel));

    // Overlap soft, offset lobes. Each contributes only within one grid interval.
    vec2 grid = p * (1.54 + 0.38 * packing) + 0.21 * sin(p.yx * 4.3);
    float density = 0.0;
    float relief = 0.0;
    for (int i = 0; i < 4; ++i) {
        vec2 corner = vec2(float(i % 2), float(i / 2));
        vec3 seed = tileRandom(floor(grid) + corner);
        vec2 d = fract(grid) - corner + (seed.xy - 0.5) * 0.53;
        float lobe = max(0.0, 1.0 - dot(d, d) * (1.95 + seed.z));
        density += lobe * lobe;
        relief -= lobe * (d.x + d.y);
    }

    float mass = smoothstep(0.02, 1.17, density + 0.63 * (coarse - 0.5) + 0.42 * flecks);
    // Denser clusters coalesce without introducing a second tint.
    mass = mix(mass, sqrt(mass), packing);
    vec3 colour = pigment * (0.017 + (0.42 + 0.25 * packing) * mass);
    colour *= 1.0 + 0.63 * relief + 0.58 * flecks;
    colour += sqrt(pigment) * (0.19 * max(relief, 0.0) + 0.22 * max(flecks, 0.0));
    return colour * (1.0 - 0.46 * smoothstep(0.28, 0.60, radius));
}

// RGB holds reflected light and alpha controls how much of the cell shows through.
vec4 inclusions(vec2 p, float pixel, bool fast)
{
    vec3 seed = tileRandom(p);
    vec2 offset = fract(p) - mix(vec2(0.26), vec2(0.74), seed.xy);
    float size = mix(0.073, 0.177, fract(seed.z * 13.71));
    vec2 q = offset / size;
    float r = length(q);
    float aa = min(0.30, pixel * 0.49 / size);
    float disc = 1.0 - smoothstep(0.94 - aa, 0.98 + aa, r);
    if (disc == 0.0) {
        return vec4(0.0);
    }

    float highlight = 1.0 - smoothstep(0.04, 0.32 + aa, length(q + vec2(0.32, 0.38)));
    float sparkle = max(0.0, dot(q, vec2(0.6, 0.8)));
    vec3 blue = microbeFluorescence * vec3(0.06, 0.52, 1.0);
    vec3 colour;
    float opacity;
    if (fast) {
        // A thin vesicle wall surrounds clear fluid and a small off-centre cargo.
        float wall = smoothstep(0.47 - aa, 0.86, r);
        float cargo = 1.0 - smoothstep(0.06, 0.24 + aa, length(q - (seed.yx - 0.5) * 0.72));
        colour = (vec3(0.23, 0.63, 0.65) + blue) * (0.06 + wall * (0.31 + 0.69 * sparkle) + 0.48 * cargo);
        opacity = (0.12 + 0.66 * wall + 0.36 * cargo) * smoothstep(0.24, 0.40, seed.z);
    } else if (seed.z > 0.64) {
        // Warm lipid globules with a crescent of transmitted light.
        colour = vec3(1.0, 0.61, 0.13) * (0.12 + 0.27 * (1.0 - r) + 0.65 * sparkle * sparkle);
        colour += blue * 0.14;
        opacity = 0.87;
    } else {
        // Overlapping lobes with a granular edge form a loose protein aggregate.
        q.x *= seed.x < 0.5 ? -1.0 : 1.0;
        float lobes = min(length(q + vec2(0.31, 0.10)) - 0.46, length(q - vec2(0.38, 0.24)) - 0.52);
        lobes = min(lobes, length(q - vec2(0.15, -0.46)) - 0.32);
        float flecks = textureLod(dissolveTexture, p * 4.0, 0.0).r;
        disc *= 1.0 - smoothstep(-0.12 - aa, 0.06 + aa, lobes + (flecks - 0.4) * 0.28);
        colour = (vec3(0.54, 0.33, 0.23) + 0.52 * blue) * (0.09 + 0.84 * flecks);
        opacity = 0.83 * smoothstep(0.17, 0.32, seed.z);
        highlight *= 0.24;
    }
    colour += highlight * (vec3(0.98, 1.0, 0.94) + blue);
    return vec4(colour, disc * opacity);
}
