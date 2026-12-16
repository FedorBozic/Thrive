uniform sampler2D organelleMap : filter_linear, repeat_disable, hint_default_black;
uniform float organelleMapScale = 0.0;
uniform float cytoplasmPhase = 0.0;
uniform float compactCytoplasm : hint_range(0.0, 1.0) = 0.0;
// XY are sampling offsets in the membrane's XZ plane. Z is angular lag in radians.
uniform vec3 cytoplasmMotion = vec3(0.0);
varying vec2 cellPosition;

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

// Broad clusters stay readable after individual vesicles become too small to resolve.
// The field travels with the cell. Only a fraction of the liquid motion reaches it.
vec3 packedInterior(vec2 p, float pixel, float radius, vec3 pigment, float bloom)
{
    float coarse = textureLod(dissolveTexture, p * 0.14, 0.0).r;
    float fine = textureLod(dissolveTexture, p * 0.73, 0.0).r;
    float flecks = (fine - 0.5) * (1.0 - smoothstep(0.025, 0.10, pixel));

    // Overlap soft, offset lobes. Each contributes only within one grid interval.
    vec2 grid = p * (1.54 + 0.38 * bloom) + 0.21 * sin(p.yx * 4.3);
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
    // Pigmented clusters fill more of the interior and lose the usual green cast.
    mass = mix(mass, sqrt(mass), bloom);
    vec3 balance = mix(vec3(0.78, 1.0, 0.65), vec3(1.0), bloom);
    vec3 colour = pigment * (0.017 + (0.42 + 0.25 * bloom) * mass) * balance;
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
