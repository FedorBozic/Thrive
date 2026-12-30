shader_type spatial;
render_mode blend_mix;
render_mode unshaded;

#include "res://shaders/WaterLight.gdshaderinc"
#include "res://shaders/IceLight.gdshaderinc"

// B-Spline uses linear filtering and UVOffset wraps around the plane
uniform sampler2D densities : filter_linear, repeat_enable;
uniform sampler2D noise : repeat_enable;
uniform sampler2D detailNoise : repeat_enable, filter_linear_mipmap;

#include "res://shaders/SnowMatrix.gdshaderinc"

uniform vec4 colour1 : source_color = vec4(0, 0, 0, 0);
uniform vec4 colour2 : source_color = vec4(0, 0, 0, 0);
uniform vec4 colour3 : source_color = vec4(0, 0, 0, 0);
uniform vec4 colour4 : source_color = vec4(0, 0, 0, 0);

uniform vec2 UVOffset = vec2(0, 0);

uniform int mucilageChannel = -1;
uniform int sulfideChannel = -1;
uniform int organicChannel = -1;
uniform int particulateChannel = -1;
uniform bool chemicalView = false;
uniform float NoiseScale = 14;

uniform float BrightnessMultiplier = 1.0;
uniform float CLOUD_SPEED = 0.013;
uniform float turbulence : hint_range(0.0, 1.0) = 0.65f;

const float SULFIDE_FRINGE = 0.098;
const float SULFIDE_CORE = 0.208;

// Cubic B-Spline is used for 4 bilinear tap lookups, which reduces the blocky edges of clouds
// TODO: Consider LUT version from Fast Third-Order Texture Filtering, GPU Gems 2 ch. 20
vec4 sampleDensitiesBSpline(vec2 uv) {
    vec2 texSize = vec2(textureSize(densities, 0));
    vec2 invTexSize = 1.0 / texSize;

    vec2 st = uv * texSize - 0.5;
    vec2 baseTexel = floor(st);
    vec2 f = st - baseTexel;

    vec2 f2 = f * f;
    vec2 f3 = f2 * f;

    // Weights for the 4 nearest Cubic B-Spline texels
    vec2 w0 = (-f3 + 3.0 * f2 - 3.0 * f + 1.0) * (1.0 / 6.0);
    vec2 w1 = (3.0 * f3 - 6.0 * f2 + 4.0) * (1.0 / 6.0);
    vec2 w2 = (-3.0 * f3 + 3.0 * f2 + 3.0 * f + 1.0) * (1.0 / 6.0);
    vec2 w3 = f3 * (1.0 / 6.0);

    // Pairs of texels combined into bilinear tap
    vec2 g0 = w0 + w1;
    vec2 g1 = w2 + w3;
    vec2 p0 = (baseTexel - 0.5 + w1/g0) * invTexSize;
    vec2 p1 = (baseTexel + 1.5 + w3/g1) * invTexSize;

    return g0.y * (g0.x * textureLod(densities, p0, 0.0) +
                   g1.x * textureLod(densities, vec2(p1.x, p0.y), 0.0)) +
           g1.y * (g0.x * textureLod(densities, vec2(p0.x, p1.y), 0.0) +
                   g1.x * textureLod(densities, p1, 0.0));
}

// Move the visible strands within the density envelope. World coordinates keep
// the folds and the projected light continuous when the cloud grid wraps.
varying vec2 waterPosition;

void vertex() {
    waterPosition = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xz;
}

vec2 cloudFlow(vec2 p, float time) {
    vec2 flow = vec2(textureLod(noise, p + vec2(time, 0.0), 0.0).r,
        textureLod(noise, p + vec2(0.5, time), 0.0).r);
    return (flow - 0.79) * 2.0;
}

// A sparse layer of suspended grains catches the light inside the folds.
// Broaden the highlights as they approach a pixel and fade them at long range.
float suspendedGrains(vec2 point, float pixel, float coverage) {
    vec2 cell = floor(point);
    vec3 seed = fract(cell.xyx * vec3(0.1031, 0.1030, 0.0973));
    seed += dot(seed, seed.yzx + 33.33);
    vec3 grain = fract((seed.xxy + seed.yzz) * seed.zyx);
    vec2 offset = fract(point) - (0.18 + 0.64 * grain.xy);
    float radius = 0.034 + 0.082 * grain.z * grain.z;
    float width = radius * radius + pixel * pixel;
    // Fade individual grains in at stable thresholds rather than blinking on each update.
    float threshold = fract(dot(grain.xy, vec2(7.3, 19.1)));
    float visible = smoothstep(threshold - 0.14, threshold, coverage);
    return visible * exp(-dot(offset, offset) * 2.3 / width) * radius * radius / width;
}

// Separate the compounds spatially even where their concentration fields coincide.
// The phase comes from the compound colour, independent of its slot in a saved cloud plane.
vec3 chemicalTrail(vec2 flow, vec2 point, float pixel, float time, float density, float contour,
        vec3 colour, bool sulfide) {
    if (density < 0.045)
        return vec3(0.0);

    vec3 tint = colour / max(0.001, max(colour.r, max(colour.g, colour.b)));
    float phase = dot(tint, vec3(3.7, 1.8, 5.1));
    vec2 axis = vec2(cos(phase), sin(phase));
    vec2 local = vec2(dot(flow, axis), dot(flow, vec2(-axis.y, axis.x)));

    // A broken bundle of filaments and a few strays on either side. The water
    // moves the grains along the bundle without moving the concentration front.
    float lane = local.y * 0.205 + 0.31 * sin(local.x * 0.68 + phase) + phase;
    float distanceToLane = abs(fract(lane) - 0.5);
    float ribbon = exp(-29.0 * distanceToLane * distanceToLane);
    float strand = abs(fract(4.3 * lane + 0.19 * sin(1.7 * local.x + phase)) - 0.5);
    float width = 0.024 + 0.78 * pixel;
    float thread = exp(-strand * strand / (width * width)) * (0.024 / width);
    float pulse = 0.56 + 0.44 * sin(1.58 * local.x + 2.4 * lane - 26.0 * time);

    // Local motion is illustrative. Only the sampled cloud grid supplies transport.
    vec2 grains = point - axis * (0.67 * sin(time * 22.0 + phase)) + phase * vec2(1.35, 3.81);
    float coverage = 0.18 + 0.95 * density;
    float fine = suspendedGrains(grains * 5.4, pixel * 2.7, coverage);
    float coarse = suspendedGrains(grains * 2.3 + phase, pixel * 1.15, 0.32 + coverage);
    float particles = fine * 4.8 + coarse * 3.8;
    float distant = smoothstep(0.048, 0.19, pixel);
    if (distant > 0.0)
        particles += distant * 3.8 * suspendedGrains(grains * 0.93 - phase, pixel * 0.465, 0.32 + coverage);

    // Use the fourth-root display density for intensity and the number of visible
    // grains. The brighter sulfide core retains its golden warning colour.
    float amount = smoothstep(0.045, 0.105, density) * (0.11 + 1.33 * density);
    if (sulfide)
        tint.g *= 0.79 - 0.24 * smoothstep(0.14, 0.29, density);
    float cluster = (0.082 + 0.92 * ribbon) * (0.34 + 0.66 * pulse);
    float light = cluster * (0.024 + 1.21 * thread + particles * (1.0 + 2.35 * amount));
    // A dim residual signal makes concentration legible even between bundles.
    light += 0.002 + 0.017 * density + particles * (0.055 + 0.44 * density * density);
    // Use the undistorted contour as a string of glints with a faint connecting line.
    light += contour * (0.072 + 0.26 * pulse * pulse + 3.6 * particles);
    return tint * amount * light;
}

// At vents the same water can carry several solutes across the entire view.
// Compare each channel with water ten world units away, independent of zoom
// and grid resolution. Only the trails change, never the contour locations.
vec4 ventTrailStrength(vec2 uv, vec4 density) {
    vec2 stepUV = vec2(10.0 / 600.0, 0.0);
    vec4 surrounding = 0.25 * (textureLod(densities, uv + stepUV, 0.0) +
        textureLod(densities, uv - stepUV, 0.0) +
        textureLod(densities, uv + stepUV.yx, 0.0) +
        textureLod(densities, uv - stepUV.yx, 0.0));
    vec4 rise = density - surrounding;
    vec4 pocket = smoothstep(vec4(0.005), 0.023 + 0.058 * density, rise);
    vec4 core = smoothstep(vec4(0.37), vec4(0.55), density);
    vec4 strength = mix(vec4(0.012), vec4(1.0), max(pocket, core));

    // Restore the gold warning between the two sulfide bands even in a broad
    // plume. Sticky trails remain visible at their original strength.
    if (sulfideChannel >= 0) {
        float warning = smoothstep(SULFIDE_FRINGE, SULFIDE_CORE, density[sulfideChannel]);
        strength[sulfideChannel] = max(strength[sulfideChannel], warning);
    }
    if (mucilageChannel >= 0)
        strength[mucilageChannel] = 1.0;
    return strength;
}

vec4 ventTrails(vec4 density, vec4 contours, vec4 strength, float pixel, float time) {
    vec2 p = waterPosition * (NoiseScale / 600.0);
    vec2 drift = cloudFlow(p * 0.42, time * 0.53);
    vec2 curl = cloudFlow(p * 1.1 + 0.17 * drift, time * 0.61);
    vec2 fold = cloudFlow(p * 2.7 + 0.23 * curl, time * 0.76);
    vec2 flow = waterPosition + turbulence * (9.8 * drift + 1.72 * curl + 0.45 * fold);
    vec2 point = waterPosition + turbulence * (1.18 * drift + 0.28 * curl);
    vec3 light = vec3(0.0);
    vec3 colours[4] = { colour1.rgb, colour2.rgb, colour3.rgb, colour4.rgb };
    for (int i = 0; i < 4; ++i) {
        light += strength[i] * chemicalTrail(flow, point, pixel, time, density[i], contours[i],
            colours[i], i == sulfideChannel);
    }

    // The two transparent planes draw in priority order. Leave gaps for the
    // weaker channels on the other plane and bound the brightest intersections.
    float peak = max(light.r, max(light.g, light.b));
    float opacity = min(0.78, 1.65 * peak);
    return vec4(light / max(0.0001, opacity + 0.36 * peak), opacity);
}

vec4 shadedCloud(vec4 density, vec4 contours, float pixel, float peak, float time) {
    // NoiseScale measures repeats across the 600-unit plane.
    vec2 p = waterPosition * (NoiseScale / 600.0);
    vec2 drift = cloudFlow(p * 0.68, time);
    vec2 fold = cloudFlow(p * 1.65 + drift * 0.16, time * 0.72);

    // The moving concentration front bends the veils without displacing the
    // sample used for colour or coverage.
    vec2 q = p + (0.21 * drift + 0.054 * fold + peak * vec2(0.063, -0.085)) * turbulence;
    float detail = 1.0 - smoothstep(0.05, 0.22, pixel);
    float veil = textureLod(noise, q + vec2(time, -0.31 * time), 0.0).r;
    float curl = textureLod(noise, q * 2.4 + 0.52 + time * 0.38, 0.0).r;
    float grain = textureLod(noise, q * 8.7 + time * 1.65, 0.0).r;
    grain = mix(0.79, grain, detail);
    float wisps = smoothstep(0.71, 0.985, 0.41 * veil + 0.33 * curl + 0.26 * grain);
    float threads = exp(-26.0 * abs(veil + 0.62 * curl - 1.32));
    threads += 0.68 * exp(-25.0 * abs(curl + 0.27 * grain - 0.97));

    float grains = suspendedGrains(waterPosition * 2.3 + drift * 0.8 + time * vec2(6.1, -9.0), pixel * 1.15, 1.0);
    grains *= detail * (0.22 + wisps + 0.38 * threads);

    // Give the stronger signal more weight without blowing out mixed colours.
    vec4 weights = density * density;
    float sum = dot(weights, vec4(1.0));
    vec3 tint = (colour1.rgb * weights.r + colour2.rgb * weights.g +
        colour3.rgb * weights.b + colour4.rgb * weights.a) / sum;
    float gel = 0.0;
    if (mucilageChannel >= 0) {
        gel = weights[mucilageChannel] / sum;
    }

    // Preserve the compound colours against the water, with clear gaps between
    // folds. Mucilage gathers into more pronounced translucent strands.
    float concentration = smoothstep(0.045, 0.15, peak) * (1.0 - exp(-2.5 * sqrt(sum)));
    if (chemicalView) {
        // False colour is independent of depth and sunlight. Use the undistorted
        // field for the bands, with a little suspended texture between them.
        vec3 bands = colour1.rgb * contours.r + colour2.rgb * contours.g +
            colour3.rgb * contours.b + colour4.rgb * contours.a;
        float line = min(1.0, dot(contours, vec4(1.0)));
        vec3 signal = tint / max(0.25, max(tint.r, max(tint.g, tint.b)));
        // A dark shoulder keeps the fine bright centre visible even over white ice.
        float shoulder = smoothstep(0.012, 0.21, line);
        vec3 field = signal * (0.45 + 0.56 * peak + 0.32 * wisps) +
            vec3(0.018 + 0.10 * threads * detail + grains);
        if (sulfideChannel >= 0) {
            float core = smoothstep(0.14, 0.29, density[sulfideChannel]);
            field += vec3(0.32, 0.24, 0.085) * core * (weights[sulfideChannel] / sum);
        }
        vec3 colour = field * (1.0 - 0.84 * shoulder) + bands * (2.6 * line) + 0.17 * line;
        float alpha = min(0.88, concentration * (0.54 + 0.24 * wisps + 0.16 * peak) + 0.48 * shoulder);
        return vec4(colour, alpha);
    } else {
        float structure = 0.08 + 1.04 * wisps * wisps + threads * (0.73 + 1.22 * gel) * detail;
        float opacity = concentration * (mix(0.55, structure, turbulence) + grains * 2.4 + gel * 0.48);
        float brightness = sqrt(BrightnessMultiplier);

        WaterLight water = sampleWaterLight(waterPosition, 0.19, TIME);
        float lighting = 0.84 + 0.86 * water.shafts + 1.36 * water.caustics;
        if (visualBiome == ICE_SHELF) {
            IceLight ice = sampleIceLight(waterPosition, 15.0, vec2(0.0), 0.0, 1.0, TIME * layerAnimateSpeed);
            lighting += 0.33 + 0.42 * ice.beam + 0.87 * ice.focus;
        }

        // A trace of scattered light preserves dark mineral colours in deep water.
        float edge = threads * detail * (0.18 + gel * 0.28);
        vec3 scatter = mix(tint, vec3(0.54), min(0.74, 0.066 + edge + grains * 0.38));
        scatter += 0.24 * tint * (1.0 - max(tint.r, max(tint.g, tint.b)));
        scatter += grains * (0.42 + tint * 0.52);
        vec3 colour = scatter * water.transmission * lighting * brightness;
        // Keep the original warning contrast for sulfide and sticky trails.
        float warning = gel;
        if (sulfideChannel >= 0) {
            warning += weights[sulfideChannel] / sum;
        }
        return vec4(colour, min(0.60, mix(0.135, 0.255, warning) * opacity * brightness));
    }
}

// Borrow the broken violet facets of cellular remains. Bend the wires more than
// the grains and fade them out before each triangle spans only a few pixels.
vec4 particulateWireframe(vec2 point, float pixel, float cover, float pocket, float opacity) {
    vec2 grid = (point + 1.8 * (point - waterPosition)) * vec2(2.35, 2.7);
    grid.x += 0.5 * grid.y;
    vec3 edges = abs(fract(vec3(grid, grid.x - grid.y) + 0.5) - 0.5);
    float nearest = min(min(edges.x, edges.y), edges.z);
    float width = max(0.001, 1.96 * pixel);
    float distant = smoothstep(0.06, 0.20, pixel);
    float wire = (1.0 - smoothstep(0.10 * width, 0.94 * width, nearest)) * (1.0 - distant);
    float intact = smoothstep(0.28, 0.65, pocket);
    float mesh = (0.034 + 0.105 * distant + 0.72 * wire) * (0.11 + 0.89 * intact);

    float grains = suspendedGrains(point * 3.7, pixel * 1.85, cover);
    grains += suspendedGrains(point * 1.55 + 0.31, pixel * 0.775, cover);
    float fleck = min(1.0, grains * 2.75);
    vec3 tint = mix(vec3(0.49, 0.27, 1.02), vec3(1.18, 0.46, 0.23), fleck);
    return vec4(tint, min(0.78, (mesh + fleck) * opacity * (0.23 + 0.77 * cover)));
}

// The measured density supplies the silhouette in place of the radius of an individual tuft.
// Keep the fine texture in world space so it doesn't jump as the grid changes sectors.
vec4 particulateCloud(float density, float pixel, float time, bool wireframeMode) {
    vec2 drift = cloudFlow(waterPosition * 0.021, time);
    vec2 point = waterPosition + turbulence * (0.54 * drift + 0.17 * cloudFlow(waterPosition * 0.08, time));

    // Break up the smooth outline at two scales. Limit thinning in dense cores and
    // keep the gel and grains together as the edges disperse.
    float clump = texture(detailNoise, point * 0.0085 + vec2(0.27, 0.67)).r;
    float pocket = texture(detailNoise, point * 0.026).r;
    float variation = 1.54 * (clump - 0.5) + 0.86 * (pocket - 0.5);
    float cover = smoothstep(0.25, 1.02, density + max(-0.36, variation));
    float opacity = smoothstep(0.16, 0.83, density) * (0.12 + 0.88 * cover);
    if (wireframeMode)
        return particulateWireframe(point, pixel, cover, pocket, opacity);

    float edge = 1.16 - 0.94 * cover + 0.54 * (pocket - 0.5);
    float night = snowNight();
    float grain;
    vec4 gel = snowGel(point * 0.145, edge, 0.18 + 0.69 * pocket, 0.24, night, 0.45, grain);
    float grains = suspendedGrains(point * 5.3, pixel * 2.65, cover);
    gel.a = min(0.79, (0.045 + gel.a + 0.25 * grains) * opacity);
    gel.rgb += grains * (0.82 - 0.61 * night);
    if (chemicalView) {
        gel.rgb += vec3(0.26, 0.13, 0.034);
    } else {
        WaterLight water = sampleWaterLight(waterPosition, 0.29, TIME);
        gel.rgb *= water.transmission * (0.97 + water.shafts + 1.52 * water.caustics);
    }
    return gel;
}

void fragment() {
    float pixel = length(fwidth(waterPosition));
    vec4 encoded = sampleDensitiesBSpline(UV + UVOffset);
    vec4 density = encoded;
    bool wireframeMode = wireframeModeLocked || (chemicalView && visualBiome == VENTS);

    // Keep the particulate layer separate from the colour weights and contours of solutes.
    float particles = 0.0;
    if (particulateChannel >= 0) {
        particles = density[particulateChannel];
        density[particulateChannel] = 0.0;
        encoded[particulateChannel] = 0.0;
    }

    // Dissolved substrates are nearly transparent. Reveal their gradient in chemical
    // view without letting them mask iron, slime or other compounds in ordinary light.
    if (organicChannel >= 0) {
        float dom = density[organicChannel];
        density[organicChannel] = chemicalView ? dom * (0.48 + 0.78 * smoothstep(0.06, 0.20, dom)) : dom * 0.27;
    }

    // Trace each compound separately so weaker deposits remain legible inside
    // stronger ones. Measure screen-space slopes before discarding empty pixels.
    vec4 contours = vec4(0.0);
    if (chemicalView) {
        vec4 width = max(fwidth(density), vec4(0.0001));
        vec4 distanceToBand = min(abs(density - 0.14), abs(density - 0.32));
        distanceToBand = min(distanceToBand, abs(density - 0.55));
        if (sulfideChannel >= 0) {
            // Seep gradients are much shallower than the old five-point pickups. Keep the
            // receptor threshold and resolve the dilute fringe and the feeding core on either side.
            float s = density[sulfideChannel];
            distanceToBand[sulfideChannel] = min(distanceToBand[sulfideChannel],
                min(abs(s - SULFIDE_FRINGE), abs(s - SULFIDE_CORE)));
        }
        contours = exp(-distanceToBand / width) * smoothstep(vec4(0.0001), vec4(0.002), width);
    }

    // Keep the usual organic contour thresholds but compare particle intensities on one scale.
    if (wireframeMode)
        density = encoded;

    // Fourth-root encoding keeps dilute trails visible. Fade the lowest texels to
    // zero so interpolation across empty water doesn't expand their apparent reach.
    float peak = max(max(density.r, density.g), max(density.b, density.a));
    if (peak < 0.045 && particles < 0.16) {
        discard;
    }

    float time = TIME * CLOUD_SPEED;
    vec4 cloud = vec4(0.0);
    if (peak >= 0.045 && wireframeMode) {
        vec4 strength = vec4(1.0);
        if (visualBiome == VENTS)
            strength = max(ventTrailStrength(UV + UVOffset, density), 0.35 * contours);
        cloud = ventTrails(density, contours, strength, pixel, time);
    } else if (peak >= 0.045) {
        cloud = shadedCloud(density, contours, pixel, peak, time);
    }

    if (particles >= 0.16) {
        vec4 gel = particulateCloud(particles, pixel, time, wireframeMode);
        float behind = gel.a * (1.0 - cloud.a);
        cloud.rgb = (cloud.rgb * cloud.a + gel.rgb * behind) / max(0.00001, cloud.a + behind);
        cloud.a += behind;
    }
    ALBEDO = cloud.rgb;
    ALPHA = cloud.a;
}
