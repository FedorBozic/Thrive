shader_type spatial;
render_mode depth_prepass_alpha;

// Set to 0 to disable wiggle
uniform float wigglyNess = 1.0f;
uniform float movementWigglyNess = 1.0f;

#include "res://shaders/MembraneMotion.gdshaderinc"

uniform sampler2D albedoTexture : source_color;
uniform sampler2D damagedTexture : source_color;

uniform sampler2D normalTexture;
uniform sampler2D normal2Texture;

uniform sampler2D dissolveTexture : source_color;
uniform float dissolveValue : hint_range(0, 1) = 0.0f;

// Local perimeter point and outward normal scaled to the cell's effective radius.
uniform vec4 ruptureSite = vec4(0.0);
uniform vec2 ruptureCenter = vec2(0.0);

uniform float healthFraction : hint_range(0, 1) = 0.5f;
uniform vec4 tint : source_color = vec4(1.0f, 1.0f, 1.0f, 1.0f);

// RGB is the surface mixture. Alpha is occupied membrane area, capped at full coverage.
// A zero alpha keeps the common body tint for cells without a bacterial surface budget.
uniform vec4 membranePigment : source_color = vec4(0.0);
// Fraction of the maximum peptidoglycan thickness. Zero means no wall.
uniform float wallThickness : hint_range(0.0, 1.0) = 0.0;
uniform mat3 cubeRotation;

// Pump pigment and the fraction of the entire membrane occupied by rhodopsin.
uniform vec4 rhodopsin : source_color = vec4(0.0);
// Arrangement, phase, spacing and skew from the pump's inherited origin.
uniform vec4 rhodopsinPattern = vec4(0.0);

// Local hydrolase site and the current feeding pulse. Still visible below the model detail cutoff.
uniform vec4 digestionPulse = vec4(0.0);
uniform vec2 organicCoat = vec2(0.0);

// Retained ferric iron per unit of envelope area, scaled for display.
uniform float ironDeposit : hint_range(0.0, 1.0) = 0.0;
// Arrangement, angle of the first growth site, spread and skew from the iron pathways.
uniform vec4 ironPattern = vec4(0.0);

// Keep a reference for damage and signalling flashes across both pigment layers.
uniform vec4 restingTint : source_color = vec4(1.0);

uniform bool opticalSurface = true;
uniform bool wireframeMode = false;
uniform float cytoplasmStrength : hint_range(0.0, 1.0) = 0.7f;
global uniform float microbeFluorescence;

#include "res://shaders/Cytoplasm.gdshaderinc"

#include "res://shaders/Filament.gdshaderinc"

// UV2 carries the other two coordinates of the resting surface.
varying float restHeight;
varying vec2 physicalRest;
varying float physicalHeight;

// Projected section coordinates on rings and helices, or the view ray in the cube's own frame.
varying vec3 wallProjection;

// Rest coordinates keep the lips and the opening together on moving, articulated cells.
vec2 woundCoordinates(vec2 p, float width) {
    vec2 normal = ruptureSite.zw / width;
    vec2 relative = (p - ruptureSite.xy) / width;
    return vec2(dot(relative, vec2(-normal.y, normal.x)), -dot(relative, normal));
}

float pressurePulse(float t) {
    return smoothstep(0.0, 0.084, t) * (1.0 - smoothstep(0.093, 0.16, t));
}

// Project each section onto the direction across the visible tube. A steep turn can be nearly
// tangent to the eye everywhere, so the lighting normal alone cannot measure distance to the edge.
vec3 projectWall(vec3 point, vec3 normal, vec3 eye, vec3 tangent, float cap) {
    if (bacterialOutline.y < 0.0)
        return eye * cubeRotation;

    if (bacterialOutline.x == -3.0) {
        // The cross-section of a Möbius strip is a rotating ellipse. Its squared span uses the
        // double angle, which stays continuous where the two halves meet after one revolution.
        vec2 radial = normalize(point.xz);
        vec2 across = vec2(eye.y, -dot(eye.xz, radial));
        vec2 offset = vec2(length(point.xz), point.y) / bacterialFrame.x - vec2(bacterialOutline.y, 0.0);
        float thin = bacterialOutline.z;
        vec2 axis = vec2(radial.x, -radial.y * sign(thin));
        vec2 twice = vec2(across.x * across.x - across.y * across.y, 2.0 * across.x * across.y);
        float span2 = 0.5 * ((1.0 + thin * thin) * dot(across, across) + (1.0 - thin * thin) * dot(axis, twice));
        return vec3(dot(offset, across) * inversesqrt(max(0.000001, span2)), 0.0, 0.0);
    }

    // Helix. Only the rounded end caps can reach the contour along the projected axis.
    vec3 side = cross(eye, tangent);
    side *= inversesqrt(max(0.000001, dot(side, side)));
    float tip = max(0.0, sign(cap) * dot(normal, cross(side, normalize(eye))));
    return vec3(dot(normal, side), tip, 0.0);
}

void vertex(){
    vec2 restPosition = VERTEX.xz;
    physicalRest = restPosition;
    physicalHeight = VERTEX.y;
    restHeight = VERTEX.y;
    // On a helix the entire cross-section rises and falls. Sample pigments in the uncoiled tube.
    bool helix = bacterialOutline.x == -1.0 && bacterialOutline.y > 0.0;
    if (helix)
        restHeight = (2.0 * COLOR.r - 1.0) * bacterialOutline.y;

    wallProjection = vec3(0.0);
    if (wallThickness > 0.0 && (helix || bacterialOutline.x == -3.0 || bacterialOutline.y < 0.0)) {
        // Transform the view ray to the resting mesh before adding ripples or bending. Keep its
        // length through interpolation to account for perspective across a large flat cube face.
        vec3 eye = PROJECTION_MATRIX[3][3] == 0.0 ? -(MODELVIEW_MATRIX * vec4(VERTEX, 1.0)).xyz
            : vec3(0.0, 0.0, 1.0);
        wallProjection = projectWall(VERTEX, NORMAL, eye * MODELVIEW_NORMAL_MATRIX, 2.0 * COLOR.gba - 1.0,
            UV.y - 0.5);
    }

    float t = dissolveValue;
    float width = length(ruptureSite.zw);
    if (width > 0.0 && t > 0.0) {
        vec2 wound = woundCoordinates(restPosition, width);
        vec2 outward = ruptureSite.zw / width;
        vec2 tangent = vec2(-outward.y, outward.x);
        float local = exp(-dot(wound, wound) * 5.8);
        float bulge = pressurePulse(t) * local;
        float opening = smoothstep(0.085, 0.18, t);
        float collapse = smoothstep(0.115, 0.64, t);
        vec2 p = (restPosition - ruptureCenter) / width;
        float fold = sin(8.0 * p.x + 2.0 * p.y + 1.2 * collapse + 1.3 * sin(4.0 * p.y));
        float crease = sin(14.0 * dot(p, tangent) + 3.0 * fold);

        // Inflate one patch, then pull its two edges apart as the cell loses pressure.
        VERTEX.xz += width * (outward * (0.34 * bulge - 0.09 * opening * local)
            + tangent * (0.11 * opening * local * smoothstep(0.0, 0.32, abs(wound.x)) * sign(wound.x)));
        VERTEX.y *= 1.0 + 0.48 * bulge;
        VERTEX.xz -= collapse * width * (0.11 * p + 0.13 * tangent * dot(p, tangent)
            + 0.13 * outward + normalize(p + vec2(0.0001)) * (0.039 * fold + 0.018 * crease));
        VERTEX.y *= 1.0 - collapse * (0.79 + 0.085 * fold + 0.05 * crease);
        NORMAL.xz += outward * bulge * 0.44 + collapse * (0.17 * tangent * crease + 0.21 * outward * fold);
    }
    float slope = bendFilament(VERTEX);
    vec2 axis = filamentFrame.xy;
    vec2 side = vec2(-axis.y, axis.x);
    NORMAL.xz -= axis * (slope * dot(NORMAL.xz, side));
    TANGENT.xz += side * (slope * dot(TANGENT.xz, axis));
    vec3 worldVertex = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
    float modelHeight = abs(VERTEX.y);
    float scaledModelHeight = modelHeight * length(MODEL_MATRIX[1].xyz);

    // Concave meshes supply a straight capsule frame or coordinates relative to the central body.
    bool concave = bacterialOutline.x == -1.0 || bacterialOutline.x == -2.0;
    vec2 interior = concave ? UV2 : restPosition;
    UV2 = interior * -0.07f;

    vec2 angles;
    VERTEX += membraneDisplacement(VERTEX, worldVertex, NODE_POSITION_WORLD, angles);

    cellPosition = (concave || filamentFrame.w > 0.0) ? interior : VERTEX.xz;

    vec2 verticalDerivative = vec2(cos(angles.x), 1.0f);
    vec2 horizontalDerivative = vec2(cos(angles.y), 1.0f);

    vec3 worldspaceNormal = normalize(vec3(-horizontalDerivative.x, (horizontalDerivative.y + verticalDerivative.y) * 0.5f, -verticalDerivative.x))
        * 0.1f * wigglyNess * scaledModelHeight;
    vec3 worldspaceTangent = normalize(vec3(horizontalDerivative.y, (-horizontalDerivative.x - verticalDerivative.x) * 0.5f, verticalDerivative.y))
        * 0.1f * wigglyNess * scaledModelHeight;

    // Convert worldspace normals into model space and apply,
    // also make wave normals less visible for faster microbes to reduce flickering
    NORMAL = normalize(NORMAL + (inverse(MODEL_MATRIX) * vec4(worldspaceNormal, 0.0f)).xyz
        * (1.5f - movementWigglyNess));
    TANGENT = normalize(TANGENT + (inverse(MODEL_MATRIX) * vec4(worldspaceTangent, 0.0f)).xyz
        * (1.5f - movementWigglyNess));
    BINORMAL = cross(NORMAL, TANGENT);
}

float fresnel(float power, vec3 normal, vec3 view)
{
    return clamp(pow(((1.0f - clamp(dot(normal, view), 0.1f, 1.0f)) * 0.85f + 0.15f) * 3.85f, power), 0.1f, 1.0f);
}

// One soft granule per randomly populated tile. Leave enough space around each centre
// for the whole granule so we never need to sample neighbouring tiles.
float granules(vec2 position, float footprint)
{
    vec3 random = tileRandom(position);
    vec2 offset = fract(position) - mix(vec2(0.18f), vec2(0.82f), random.xy);
    float size = mix(0.05f, 0.14f, random.z);
    float distanceToCentre = length(offset);
    float blur = min(0.04f, 0.015f + 0.2f * footprint);
    float body = 1.0f - smoothstep(size - blur, size + blur, distanceToCentre);
    float glint = 1.0f - smoothstep(0.0f, size + blur, length(offset + size * vec2(0.3f, -0.3f)));
    return (body * 0.32f + glint) * smoothstep(0.35f, 0.77f, random.z);
}

// Rank sites on the resting membrane from the first pumps to the last. Threshold the same
// field at every expression level so existing patches spread and merge without moving.
float rhodopsinRank(vec3 rest, float textureVariation)
{
    float layoutType = rhodopsinPattern.x;
    float phase = rhodopsinPattern.y;
    float spread = rhodopsinPattern.z;
    float skew = rhodopsinPattern.w;
    float aspect = bacterialFrame.y;
    bool ring = bacterialOutline.x == -3.0;
    vec2 position = bacterialCoordinates(rest.xz);
    // Use a continuous field for islands and ripples, even where the unrolled length wraps.
    vec2 q = ring ? physicalRest.yx / bacterialFrame.x : bacterialPatternAxis(position, aspect, phase);
    vec3 p = vec3(q, rest.y * bacterialOutline.w / abs(bacterialFrame.x));
    vec3 ripple = sin(p.yzx * (9.5 + 1.9 * spread) + p.zxy * 4.7 + phase);

    if (layoutType > 0.5 && layoutType < 1.5) {
        // On an ideal capsule equal axial lengths carry equal area. The mesh narrows towards
        // its top and bottom, so compensate for the smaller area near the ends.
        // A branched cell has several distal tips. Keep the polar patch near the ends
        // instead of saturating every arm beyond one core radius.
        float polePosition = bacterialOutline.x == -2.0 ? length(q) / bacterialOutline.y : q.x / aspect;
        if (ring)
            polePosition = abs(position.x) / aspect;
        float pole = abs(polePosition + 0.085 * skew + 0.056 * ripple.x);
        return (1.0 - pole) * (1.0 - 0.35 * pole * pole) + 0.038 * ripple.y + 0.19 * textureVariation;
    }

    if (layoutType > 1.5 && layoutType < 2.5) {
        // Oblique belts wrap around the sides. Distance within a repeat gives the fraction
        // of the belt occupied as the separate patches join up.
        float frequency = 1.54 + 0.27 * spread;
        // A whole number of repeats around the circumference makes both ends of a belt meet.
        float along = ring ? position.x * (round(2.0 * aspect * frequency) / (2.0 * aspect)) : q.x * frequency;
        float offset = 0.36 * skew * (ring ? position.y : q.y) + 0.074 * ripple.x
            + 0.039 * sin(3.25 * p.x - 5.2 * p.z + phase);
        float belt = along + offset * frequency + phase / TAU;
        return 2.0 * abs(fract(belt) - 0.5) + 0.36 * textureVariation;
    }

    // Dispersed islands start in the hollows of a mottled surface. Lace follows the contours
    // between them. Approximate the cumulative distribution to keep both area shares comparable.
    p = (p + 0.046 * ripple) * ((layoutType < 0.5 ? 2.10 : 1.35) + 0.23 * spread);
    p.x += 0.23 * skew * p.y;
    vec3 waves = sin(vec3(dot(p, vec3(7.3, 3.6, 1.1)), dot(p, vec3(-2.5, 4.9, 6.9)),
        dot(p, vec3(1.7, -6.3, 5.8))) + phase);
    float field = waves.x + waves.y + waves.z + 0.68 * sin(dot(p, vec3(9.4, 5.4, -8.1)) - phase);
    field += textureVariation;
    float rank = tanh(field * (0.57 + 0.019 * field * field));
    return layoutType < 0.5 ? 0.5 + 0.5 * rank : abs(rank);
}

vec3 rhodopsinPatches(vec3 rest)
{
    float phase = rhodopsinPattern.y;
    vec2 surface = bacterialOutline.x == -3.0 ? physicalRest : rest.xz;
    vec2 local = surface + rest.y * vec2(0.37, -0.61);
    float pixel = length(fwidth(vec3(surface, rest.y)));
    // At a distance the membrane already carries the area-weighted mixture.
    if (pixel >= 0.30)
        return vec3(0.0);

    float detail = 1.0 - smoothstep(0.035, 0.14, pixel);
    float grain = textureLod(dissolveTexture, local * 0.84, 0.0).r;
    float noise = textureLod(dissolveTexture, local * 0.14 + phase, 0.0).r;
    float rank = rhodopsinRank(rest, 1.55 * (noise - 0.5) + 0.63 * (grain - 0.5) * detail);
    float aa = clamp(0.5 * fwidth(rank), 0.034, 0.25);
    float mask = smoothstep(-aa, aa, rhodopsin.a - rank);
    float border = 1.0 - smoothstep(0.0, 0.075 + aa, abs(rank - rhodopsin.a));
    float flecks = granules(11.5 * local + phase, 11.5 * pixel);
    float density = 0.74 + 0.42 * grain - 0.31 * rank;
    float visibility = 1.0 - smoothstep(0.10, 0.30, pixel);
    return visibility * vec3(mask * density, border * detail, mask * detail * (grain * grain * 0.78 + flecks));
}

// Growth advances over a fixed field on the resting envelope. The angle is measured from
// the inherited site where flakes also come loose. Distance from the rim is in half-widths.
float ferricGrowth(float angle, float edge)
{
    float spread = ironPattern.z;
    float skew = ironPattern.w;
    float facing = cos(angle);
    float ripple = sin(5.0 * angle + skew) + 0.58 * sin(9.0 * angle - spread);
    if (ironPattern.x < 0.5) {
        // Two broad polar plates. The smaller cap fills in later.
        float cap = max(facing, -facing - 0.09 - 0.04 * skew);
        return 0.94 - (2.26 + 0.32 * spread) * (1.0 - cap) - 2.16 * abs(edge - 0.80) + 0.12 * ripple;
    }
    if (ironPattern.x < 1.5) {
        // A single scaly crescent that thins towards both ends along the flank.
        float ridge = 0.82 + 0.05 * sin(3.0 * angle + skew);
        return 0.85 - (0.65 + 0.09 * spread) * (1.0 - facing) - 2.66 * abs(edge - ridge) + 0.17 * ripple;
    }
    if (ironPattern.x < 2.5) {
        // Raked fans of inward-facing teeth. Whole turns keep the wrap around the cell seamless.
        float rays = floor(11.5 + 2.0 * spread) * angle + 1.78 * sin(3.0 * angle);
        float tooth = cos(rays + (3.5 + 2.1 * skew) * (edge - 0.86));
        return 0.13 + 0.26 * facing + 0.57 * tooth + 0.13 * ripple - 1.79 * abs(edge - 0.79);
    }

    // Two narrow, winding seams. Gaps in the inner seam expose the membrane between them.
    float outer = 0.89 + 0.047 * ripple;
    float inner = outer - 0.27 - 0.032 * spread + 0.04 * sin(4.0 * angle + skew);
    float ridge = max(0.73 - 7.55 * abs(edge - outer),
        0.48 + 0.19 * cos(4.0 * angle + skew) - 7.15 * abs(edge - inner));
    return ridge + 0.25 * facing + 0.14 * sin(3.0 * angle + spread);
}

vec3 ferricCrust(vec3 rest, float localRadius)
{
    float width = abs(bacterialFrame.x);
    vec2 p = bacterialCoordinates(rest.xz);
    float along = p.x / bacterialFrame.y;
    float halfSpan = bacterialFrame.y - 1.0;
    vec2 radial = p - vec2(clamp(p.x, -halfSpan, halfSpan), 0.0);
    // Arms and closed rings have their own equators. Rings have no end caps at the angle seam.
    bool ring = bacterialOutline.x == -3.0;
    vec2 surface = ring ? physicalRest : rest.xz;
    float edge = bacterialOutline.x <= -2.0 ? localRadius : length(radial);
    float pixel = length(fwidth(vec3(surface, rest.y))) / width;
    if (edge < 0.39 || pixel > 0.19)
        return vec3(0.0);

    float phase = ironPattern.y;
    // BacterialShell.MapDeposit puts the first flake at cos(phase) half-turns.
    float angle = ring ? PI * (along - cos(phase)) : atan(p.y, along) - phase;
    // Unroll the curved rim along its outward direction to avoid stretching the flakes on one side.
    vec2 outward = normalize(bacterialFrame.x < 0.0 ? vec2(radial.x, -radial.y) : radial.yx);
    if (ring)
        outward = normalize(surface) * sign(p.y);
    vec2 local = (surface - 0.26 * rest.y * outward) / width;
    float detail = 1.0 - smoothstep(0.021, 0.086, pixel);
    float grain = textureLod(dissolveTexture, local * 1.65 + phase, 0.0).r;
    float field = ferricGrowth(angle, edge) + 0.82 * (grain - 0.5) * detail;
    field -= 0.85 * (1.0 - smoothstep(0.39, 0.54, edge));
    float threshold = 1.12 - 1.14 * sqrt(ironDeposit);
    float aa = 0.063 + 2.15 * pixel;
    float visibility = smoothstep(0.0, 0.065, ironDeposit) * (1.0 - smoothstep(0.08, 0.19, pixel));
    if (detail == 0.0)
        return vec3(visibility * smoothstep(threshold - aa, threshold + aa, field), 0.40, 0.0);
    if (field + 0.5 * detail < threshold - aa)
        return vec3(0.0);

    // Two nearest centres give an angular face and a recessed seam between neighbours.
    float flecks = textureLod(dissolveTexture, local * 3.65 - phase, 0.0).r;
    float scale = ironPattern.x < 0.5 ? 11.0 : (ironPattern.x < 1.5 ? 15.0 : 19.0);
    vec2 samplePoint = local * scale + phase + 0.32 * sin(local.yx * 17.0 + phase);
    samplePoint += 0.41 * vec2(grain, flecks);
    vec2 tile = floor(samplePoint);
    vec2 offset = fract(samplePoint);
    vec2 closest = vec2(0.0);
    vec2 distances = vec2(4.0);
    float tone = 0.0;
    for (int y = -1; y <= 1; ++y) {
        for (int x = -1; x <= 1; ++x) {
            vec2 stepToTile = vec2(float(x), float(y));
            vec3 seed = tileRandom(tile + stepToTile + vec2(17.0, 31.0));
            vec2 delta = offset - stepToTile - (0.08 + 0.84 * seed.xy);
            float d = dot(delta, delta);
            if (d < distances.x) {
                distances = vec2(d, distances.x);
                closest = delta;
                tone = seed.z;
            } else {
                distances.y = min(distances.y, d);
            }
        }
    }

    float seam = sqrt(distances.y) - sqrt(distances.x);
    float gap = 0.13 * (1.0 - smoothstep(0.0, 0.19, seam));
    float height = field + detail * (0.53 * (tone - 0.5) + 0.47 * (flecks - 0.5) - gap);
    float mask = visibility * smoothstep(threshold - aa, threshold + aa, height);
    float face = 0.40 + detail * (0.77 * (tone - 0.5) - 1.9 * gap - dot(closest, vec2(0.25, 0.38))
        + 0.98 * (flecks - 0.5));
    float lip = (1.0 - smoothstep(0.03, 0.19, abs(seam - 0.16))) * max(0.0, -closest.x - closest.y);
    return vec3(mask, clamp(face, 0.0, 1.0), lip * detail);
}

// A cube projects to three pairs of parallel supporting lines, one pair per edge direction.
// Measure the gap to each in units of the cube half-width, then account for its rounded corners.
float cubeWallDistance(vec3 point, vec3 eye, float core) {
    vec3 ray = normalize(eye);
    vec3 direction = abs(ray);
    vec3 span = core * (direction.yzx + direction.zxy);
    vec3 gap = (span - abs(cross(point, ray))) * inversesqrt(max(vec3(0.000001), 1.0 - ray * ray));
    float nearest = min(gap.x, min(gap.y, gap.z));
    vec3 corner = point - clamp(point, vec3(-core), vec3(core));
    corner -= ray * dot(ray, corner);
    corner *= inversesqrt(max(0.000001, dot(corner, corner)));
    nearest = min(nearest, dot(abs(corner), vec3(core)) - dot(corner, point));
    return nearest + (1.0 - core);
}

void fragment(){
    const float blendAmount = 0.4f;

    vec4 normalmap1 = texture(normalTexture, UV);
    vec4 normalmap2 = texture(normal2Texture, UV2);

    vec3 scaledNormal1 = normalmap1.xyz * 2.0f - 1.0f;
    vec3 scaledNormal2 = normalmap2.xyz * 2.0f - 1.0f;
    vec3 normalMix = vec3((scaledNormal1.xy * (1.0f - blendAmount)) + (scaledNormal2.xy * blendAmount),
        scaledNormal1.z * scaledNormal2.z);
    normalMix = normalize(normalMix);
    normalMix = normalMix * 0.5f + 0.5f;
    NORMAL_MAP = normalMix;
    NORMAL_MAP_DEPTH = 0.5f;

    // FinishMesh maps the equator to a circle of radius 0.49, even on elongated cells.
    // Bend the pigment pattern inside the membrane without sampling through transparent organelles.
    float radius = length(UV - vec2(0.5f)) / 0.49f;
    vec2 pigmentUV = UV;
    if (opticalSurface) {
        pigmentUV += scaledNormal2.xy * 0.012f * (1.0f - radius);
    }

    vec4 albedo = texture(albedoTexture, pigmentUV);
    vec4 damaged = texture(damagedTexture, pigmentUV);
    vec3 bodyTint = tint.rgb;
    float coverage = membranePigment.a;
    float flash = smoothstep(0.01, 0.39, distance(bodyTint, restingTint.rgb));
    // The edge presents a longer optical path through the membrane. Pigment builds inward
    // as more sites are occupied, leaving the cytoplasmic clusters on their own colour.
    float filmWeight = smoothstep(0.65 - 0.13 * coverage, 0.92 - 0.10 * coverage, radius);
    filmWeight *= (coverage > 0.0 ? 1.0 : 0.0) * (1.0 - flash);
    vec3 surfaceTint = mix(bodyTint, membranePigment.rgb, filmWeight);
    vec4 final = ((albedo * healthFraction) +
        (damaged * (1.0f - healthFraction))) * vec4(surfaceTint, tint.a);

    vec4 dissolveTex = texture(dissolveTexture, UV);

    float cutoff = dot(dissolveTex.rgb, vec3(0.34f, 0.34f, 0.34f)) -
        float(-0.482f + clamp(dissolveValue, 0.0f, 1.0f));

    vec3 adjustedView = VIEW;

    // Move fresnel's center closer to membrane's top
    // Not an absolutely necessary step, but it makes fresnel look better
    adjustedView = normalize(adjustedView + vec3(0.0f, 0.0f, 2.0f));

    normalmap2 = normalmap2 * 2.0f - 1.0f;

    vec3 adjustedNormals = normalmap2.z * NORMAL
        + normalmap2.x * TANGENT
        + normalmap2.y * BINORMAL;

    // Mix base normals with detail normals in some proportion (0.0 - 1.0)
    adjustedNormals = normalize(mix(NORMAL, adjustedNormals, clamp(0.3f * wigglyNess, 0.0f, 0.2f)));

    vec3 sulfur = vec3(0.0);
    vec2 interiorPosition = cellPosition;
    vec2 chromosomePosition = cellPosition;
    vec2 resting = UV2 / -0.07;
    if (bacterialOutline.x == -3.0) {
        // Invert the projection of a rotating ellipse. The two sides of a Möbius band
        // exchange places after one revolution. Keep the chromosome at the broad section.
        float r = length(physicalRest);
        float along = atan(physicalRest.y, physicalRest.x);
        float thin = abs(bacterialOutline.z);
        float span = sqrt(0.5 * (1.0 + thin * thin + (1.0 - thin * thin) * physicalRest.x / r));
        float middle = bacterialOutline.y * bacterialFrame.x;
        resting = vec2((r - middle) / span, along * middle);
        chromosomePosition = resting;
        // Only anchored structures use the unrolled length. Fluid, vesicles and clusters must
        // remain continuous across ±π. Centre the flow map on the broad section at positive X.
        interiorPosition = physicalRest - vec2(middle, 0.0);
    }

    if (sulfurDeposit > 0.0 && bacterialFrame.x != 0.0 && cytoplasmStrength > 0.0) {
        vec2 lensOffset;
        sulfur = sulfurGranules(resting, length(fwidth(resting)), lensOffset);
        float visible = (1.0 - smoothstep(0.53, 0.74, radius)) * (1.0 - flash) * min(1.0, 1.5 * cytoplasmStrength);
        if (dot(ruptureSite.zw, ruptureSite.zw) > 0.0)
            visible *= 1.0 - smoothstep(0.10, 0.43, dissolveValue);
        sulfur *= visible;
        interiorPosition += lensOffset * visible;
        chromosomePosition += lensOffset * visible;
    }

    ALBEDO = final.rgb;
    METALLIC = 0.0f;
    if (wireframeMode) {
        float grazing = 1.0 - clamp(dot(NORMAL, VIEW), 0.0, 1.0);
        float halo;
        vec3 colour = wireframeTint(bodyTint);
        float packing = compactCytoplasm * (0.56 + 0.44 * healthFraction);
        vec3 membrane = wireframeMembraneTint(membranePigment.rgb);
        colour = mix(colour, membrane, filmWeight);
        colour = mix(colour, bodyTint, flash);
        float grain = 0.81 + 0.19 * scaledNormal2.x;
        float signal = wireframeMembraneSignal(radius, grazing, grain, halo);
        signal += coverage * filmWeight * (0.34 + 0.18 * scaledNormal2.y);
        float pixel = length(fwidth(cellPosition));
        float detail = (1.0 - smoothstep(0.14, 0.34, pixel)) * (1.0 - smoothstep(0.66, 0.89, radius));
        float threads = 0.0;
        if (detail > 0.0 && cytoplasmStrength > 0.0) {
            float time = TIME + cytoplasmPhase;
            float freeSpace;
            vec2 inertia;
            vec2 flow = currentOffset(interiorPosition, time, freeSpace, inertia);
            if (bacterialFrame.x != 0.0) {
                vec3 dna = nucleoid(chromosomePosition + 0.32 * flow + 0.23 * inertia, pixel, time);
                threads = detail * (0.91 * dna.x + 0.042 * dna.z);
            }
            vec2 local = interiorPosition + flow + inertia + cytoplasmPhase;
            float points = granules(local * 3.5 + time * vec2(0.07, -0.11), pixel * 3.5);
            signal += detail * freeSpace * (0.12 + 0.88 * packing) * (1.71 * points + 0.08 * dissolveTex.r);
            if (packing > 0.0) {
                vec2 body = interiorPosition + cytoplasmPhase * vec2(2.71, -1.49) + 0.36 * flow + 0.44 * inertia;
                vec3 content = packedInterior(body, pixel, radius, vec3(1.0), packing);
                signal += detail * packing * mix(0.25, 1.0, freeSpace) * (0.08 + 0.68 * content.g);
            }
        }
        ALBEDO = vec3(0.0);
        SPECULAR = 0.0;
        ROUGHNESS = 1.0;
        EMISSION = colour * signal + mix(colour, vec3(1.0), 0.62) * threads;
        ALPHA = min(0.97, 0.16 + 0.45 * packing + 0.22 * halo + 0.72 * (signal + threads));
    } else if (opticalSurface) {
        // Grazing rays travel through more material. Keep fine ripples out of the silhouette.
        float grazing = 1.0f - clamp(dot(adjustedNormals, adjustedView), 0.0f, 1.0f);
        float thickness = smoothstep(0.06f, 0.84f, 0.45f * radius + 0.55f * grazing);
        float rim = smoothstep(0.52f, 0.96f, radius);
        vec2 detail = texture(normal2Texture, UV2 * 5.0f).xy * 2.0f - 1.0f;
        float grain = clamp(dot(detail + scaledNormal2.xy, vec2(0.65f, 0.35f)), -1.0f, 1.0f);

        // A narrow reflective lip and a softer inner band give the boundary depth at close range.
        float innerBand = 4.0f * thickness * (1.0f - thickness);
        vec3 scatter = sqrt(max(final.rgb, vec3(0.0f)));
        ALBEDO *= 1.0f - 0.24f * thickness + 0.35f * grain;
        ALBEDO = mix(ALBEDO, scatter, 0.65f * rim);
        EMISSION = scatter * (0.045f * innerBand + 0.22f * rim * rim) * (1.0f + grain * 0.8f);
        ALPHA = mix(0.12f, 0.88f, thickness) + 0.11f * rim + 0.14f * innerBand;
        NORMAL_MAP.xy += 0.19f * detail;
        NORMAL_MAP_DEPTH = 0.46f - 0.12f * rim;
        ROUGHNESS = 0.41f - 0.12f * rim + 0.10f * grain + 0.13f * (1.0f - healthFraction);
        SPECULAR = 0.65f;

        // A cobalt band through the cell cortex narrows to cyan at the optical edge.
        // Break up the outline with the membrane's existing surface detail.
        float response = microbeFluorescence * (1.0f + 0.52f * grain);
        float edge = smoothstep(0.82f, 1.0f, radius) * (0.24f + 0.76f * grazing);
        EMISSION += response * (vec3(0.004f, 0.105f, 0.48f) * (rim + 0.24f * innerBand)
            + vec3(0.035f, 0.86f, 1.12f) * edge);

        // Use deformed positions to keep currents aligned with the organelles as
        // the membrane flexes. Fade small structures before they become subpixel.
        float pixel = length(fwidth(cellPosition));
        float visibility = cytoplasmStrength * (1.0 - smoothstep(0.11, 0.29, pixel))
            * (1.0 - smoothstep(0.52, 0.81, radius)) * (1.0 - smoothstep(0.28, 0.82, grazing));
        float packing = compactCytoplasm * min(1.0, 1.5 * cytoplasmStrength)
            * (0.56 + 0.44 * healthFraction)
            * (1.0 - smoothstep(0.20, 0.42, pixel));
        if (dot(ruptureSite.zw, ruptureSite.zw) > 0.0) {
            float remaining = 1.0 - smoothstep(0.10, 0.43, dissolveValue);
            visibility *= remaining;
            packing *= remaining;
        }
        float edgeDensity = coverage > 0.0 ? coverage : packing;
        EMISSION += edgeDensity * mix(scatter, surfaceTint, 0.74 * filmWeight)
            * smoothstep(0.63, 0.83, radius) * (0.48 + 0.16 * grain);
        ALPHA += (1.0 - ALPHA) * coverage * filmWeight * 0.55;
        packing *= (1.0 - smoothstep(0.47, 0.67, radius - 0.065 * compactCytoplasm))
            * (1.0 - smoothstep(0.38, 0.86, grazing));
        if (visibility > 0.0 || packing > 0.0) {
            float time = TIME + cytoplasmPhase;
            float freeSpace;
            vec2 inertia;
            vec2 flow = currentOffset(interiorPosition, time, freeSpace, inertia);
            inertia *= 1.0 - 0.58 * smoothstep(0.36, 0.82, radius);
            vec2 local = interiorPosition + cytoplasmPhase * vec2(2.71, -1.49);
            // Leave a narrow clear zone between the packed material and the reflective edge.
            if (packing > 0.0) {
                float amount = packing * mix(0.30, 1.0, freeSpace);
                vec2 body = local + 0.36 * flow + 0.44 * inertia;
                vec3 content = packedInterior(body, pixel, radius, bodyTint, compactCytoplasm);
                ALBEDO = mix(ALBEDO, content, amount);
                EMISSION += amount * (0.16 * content + 0.009 * scatter);
                ALPHA += (1.0 - ALPHA) * amount * 0.86;
            }

            if (visibility > 0.0) {
                if (bacterialFrame.x != 0.0) {
                    vec3 dna = nucleoid(chromosomePosition + 0.32 * flow + 0.23 * inertia, pixel, time);
                    float strength = visibility * (0.61 + 0.39 * freeSpace);
                    vec3 thread = mix(vec3(0.57, 0.85, 1.0), sqrt(bodyTint), 0.33);
                    ALBEDO *= 1.0 - strength * (0.64 * dna.y + 0.36 * dna.z);
                    EMISSION += strength * thread * (0.62 * dna.x + 0.045 * dna.z);
                    ALPHA += (1.0 - ALPHA) * strength * min(1.0, dna.x + 0.3 * dna.z);
                }

                // The chromosome is present even before the cell invests in other systems.
                visibility *= 0.12 + 0.88 * compactCytoplasm;
                vec2 current = (local + flow + 0.74 * inertia) * 5.18;
                float footprint = pixel * 5.18;
                float nearLayer = granules(current + TIME * vec2(0.22f, -0.14f), footprint);
                vec2 farPosition = current.yx * 1.63f + vec2(8.7f, 5.3f) - TIME * 0.17f;
                float farLayer = granules(farPosition, footprint * 1.63f) * (1.0f - smoothstep(0.10f, 0.32f, footprint));
                float density = textureLod(dissolveTexture, current * 0.045f + TIME * 0.004f, 0.0f).r;
                float depth = visibility * (1.0 - smoothstep(0.16, 0.54, footprint)) * (0.42 + 0.58 * freeSpace);
                float particles = (nearLayer + 0.48f * farLayer) * smoothstep(0.16f, 0.65f, density);
                EMISSION += scatter * depth * (0.43f * particles + 0.08f * density);
                EMISSION += vec3(0.04f, 0.55f, 1.0f) * microbeFluorescence * depth *
                    (1.3f * particles + 0.15f * density);
                ALPHA += (1.0f - ALPHA) * depth * (0.18f * particles + 0.12f * density);

                vec4 vesicle = inclusions(local + flow + inertia + time * vec2(-0.14, 0.071), pixel, true);
                vec4 slow = inclusions((local.yx + flow.yx * 0.42 + inertia.yx * 0.56) * 1.18 +
                    time * vec2(0.027, 0.035), pixel * 1.18, false);
                float cover = visibility * freeSpace;
                float weight = cover * max(vesicle.a, slow.a);
                vec3 light = vesicle.rgb * vesicle.a + slow.rgb * slow.a * (1.0 - vesicle.a);
                ALBEDO *= 1.0 - 0.69 * weight;
                ALPHA += (1.0 - ALPHA) * weight;
                EMISSION += cover * light;
            }
        }
    } else {
        ALPHA = fresnel(2.0f + clamp(1.5f * wigglyNess, 0.0f, 1.0f), adjustedNormals, adjustedView);
        ALPHA += (1.0 - ALPHA) * 0.70 * compactCytoplasm;
        ROUGHNESS = 0.5f;
        SPECULAR = 1.0f;
    }

    // Anchor sheets to the flexing envelope, independent of cytoplasmic drift.
    if (thylakoids.a > 0.0 && bacterialFrame.x != 0.0 && cytoplasmStrength > 0.0) {
        vec3 sheets = thylakoidSheets(resting, length(fwidth(resting)));
        sheets *= (1.0 - smoothstep(0.59, 0.79, radius)) * (1.0 - flash) * min(1.0, 1.5 * cytoplasmStrength);
        if (dot(ruptureSite.zw, ruptureSite.zw) > 0.0)
            sheets *= 1.0 - smoothstep(0.10, 0.43, dissolveValue);
        vec3 pigment = thylakoids.rgb;
        if (wireframeMode) {
            pigment = wireframeTint(pigment);
            EMISSION = EMISSION * (1.0 - 0.74 * sheets.z) + pigment * (0.18 * sheets.x + 0.71 * sheets.y);
        } else {
            ALBEDO = mix(ALBEDO * (1.0 - 0.74 * sheets.z), pigment * 0.43, 0.74 * sheets.x);
            EMISSION = EMISSION * (1.0 - 0.84 * sheets.z) + pigment * 0.064 * sheets.x
                + mix(pigment, vec3(1.0), 0.41) * 0.42 * sheets.y;
        }
        ALPHA += (1.0 - ALPHA) * min(1.0, 0.76 * sheets.x + 0.81 * sheets.y + 0.46 * sheets.z);
    }

    if (sulfur.z > 0.0 || sulfur.x > 0.0) {
        vec3 amber = vec3(1.0, 0.76, 0.12);
        vec3 cream = vec3(1.0, 0.97, 0.61);
        if (!wireframeMode)
            ALBEDO = mix(ALBEDO * (1.0 - 0.83 * sulfur.z), amber * 0.68, 0.65 * sulfur.x);
        EMISSION = EMISSION * (1.0 - 0.82 * sulfur.z) + amber * (wireframeMode ? 0.27 : 0.21) * sulfur.x
            + cream * (wireframeMode ? 1.31 : 0.93) * sulfur.y;
        ALPHA += (1.0 - ALPHA) * min(1.0, 0.77 * sulfur.x + 0.55 * sulfur.y + 0.38 * sulfur.z);
    }

    // The longer light path at the edge brings out surface patches. Keep the chromosome
    // and the internal sheets visible through the upper face of the cell.
    if (rhodopsin.a > 0.0 && bacterialFrame.x != 0.0) {
        vec3 patches = rhodopsinPatches(vec3(resting.x, restHeight, resting.y));
        float grazing = 1.0 - clamp(dot(NORMAL, VIEW), 0.0, 1.0);
        float side = smoothstep(0.4, 0.82, radius + 0.28 * grazing);
        patches *= (0.26 + 0.74 * side) * (1.0 - flash);
        vec3 pigment = rhodopsin.rgb;
        if (wireframeMode) {
            pigment = mix(wireframeTint(pigment), pigment, 0.59);
            EMISSION = mix(EMISSION, pigment * 0.67, 0.76 * patches.x);
        } else {
            ALBEDO = mix(ALBEDO, pigment * 0.74, 0.86 * patches.x);
            EMISSION = mix(EMISSION, pigment * 0.27, 0.74 * patches.x);
            ROUGHNESS *= 1.0 - 0.28 * patches.x;
        }
        EMISSION += mix(pigment, vec3(1.0), 0.27) * (0.16 * patches.y + 0.94 * patches.z);
        ALPHA += (1.0 - ALPHA) * min(1.0, 0.78 * patches.x + 0.45 * patches.y + 0.84 * patches.z);
    }

    // Softly separate the two pigments on the rim, including when individual pores fade out.
    if (organicCoat.x > 0.0) {
        vec3 p = vec3(physicalRest.x, physicalHeight, physicalRest.y) / max(0.3, abs(bacterialFrame.x));
        float mottling = sin(dot(p, vec3(4.4, -2.7, 3.9)) + 1.3 * sin(3.4 * p.z + 2.7 * p.y));
        float amber = smoothstep(1.0 - 1.6 * organicCoat.y, 1.4 - 1.1 * organicCoat.y, mottling);
        vec3 pigment = mix(vec3(0.17, 0.46, 0.42), vec3(0.62, 0.39, 0.18), amber);
        float amount = mix(organicCoat.x, organicCoat.y, amber) * (1.0 - flash);
        amount *= smoothstep(0.44, 0.97, radius) * (0.32 + 0.24 * abs(mottling));
        if (wireframeMode) {
            EMISSION = mix(EMISSION, pigment * (0.38 + 1.25 * length(EMISSION)), amount * 0.76);
        } else {
            ALBEDO = mix(ALBEDO, pigment * 0.56, amount * 0.34);
            EMISSION += pigment * amount * 0.41;
        }
        ALPHA += (1.0 - ALPHA) * 0.36 * amount;
    }

    if (digestionPulse.w > 0.0) {
        vec3 fromSite = vec3(physicalRest.x, physicalHeight, physicalRest.y) - digestionPulse.xyz;
        float glow = exp(-7.0 * dot(fromSite, fromSite)) * digestionPulse.w * (1.0 - flash);
        EMISSION += vec3(0.86, 0.51, 0.20) * glow * (wireframeMode ? 0.92 : 0.58);
        ALPHA += (1.0 - ALPHA) * 0.42 * glow;
    }

    // Follow the silhouette without increasing cell size. Keep surface deposits above the wall.
    if (wallThickness > 0.0) {
        float inset;
        float width = 0.025 + 0.16 * wallThickness;
        if (bacterialOutline.y < 0.0) {
            vec3 point = vec3(physicalRest.x, restHeight, physicalRest.y) / bacterialFrame.x;
            inset = cubeWallDistance(point * cubeRotation, wallProjection, -bacterialOutline.y);
            width *= 0.64;
        } else if (bacterialOutline.x == -3.0 || (bacterialOutline.x == -1.0 && bacterialOutline.y > 0.0)) {
            inset = 1.0 - length(wallProjection.xy);
        } else if (bacterialOutline.x < 0.0 || filamentFrame.w > 0.0) {
            // Planar tubes and branches encode their local radius, including caps and shoulders.
            inset = 1.0 - radius;
        } else {
            float facing = clamp(abs(dot(NORMAL, VIEW)), 0.0, 1.0);
            inset = 1.0 - sqrt(1.0 - facing * facing);
        }

        float aa = clamp(0.65 * fwidth(inset), 0.005, 0.14);
        float band = 1.0 - smoothstep(width - aa, width + aa, inset);
        float strength = band * (0.92 + 0.06 * wallThickness) * (1.0 - flash);
        vec3 pigment = coverage > 0.0 ? membranePigment.rgb : bodyTint;
        if (wireframeMode)
            pigment = wireframeMembraneTint(pigment);

        // A fibrous, darker version of the same pigment, with a little light on the outer lip.
        float lip = 1.0 - smoothstep(0.0, 0.54 * width, inset);
        float grain = 0.65 * normalmap2.x + 0.35 * scaledNormal1.y;
        float peak = max(pigment.r, max(pigment.g, pigment.b));
        vec3 wall = mix(pigment, vec3(peak), 0.075) * (0.115 + 0.10 * lip + 0.065 * grain);
        if (!wireframeMode) {
            ALBEDO = mix(ALBEDO, wall, strength);
            SPECULAR = mix(SPECULAR, 0.22, strength);
            ROUGHNESS = mix(ROUGHNESS, 0.69, strength);
        }
        EMISSION = mix(EMISSION, wall * (wireframeMode ? 1.65 : 0.22), strength);
        ALPHA += (1.0 - ALPHA) * strength;
    }

    if (ironDeposit > 0.0 && bacterialFrame.x != 0.0) {
        vec3 crust = ferricCrust(vec3(resting.x, restHeight, resting.y), radius);
        float cover = 0.93 * crust.x * (1.0 - flash);
        vec3 rust = mix(vec3(0.076, 0.007, 0.004), vec3(0.96, 0.134, 0.021), crust.y);
        if (!wireframeMode) {
            ALBEDO = mix(ALBEDO, rust * 0.76, cover);
            ROUGHNESS = mix(ROUGHNESS, 0.87, cover);
            SPECULAR = mix(SPECULAR, 0.21, cover);
        }
        vec3 light = rust * (wireframeMode ? 0.94 : 0.35) + vec3(0.78, 0.35, 0.16) * crust.z;
        EMISSION = mix(EMISSION, light, cover);
        ALPHA += (1.0 - ALPHA) * cover;
    }

    float width = length(ruptureSite.zw);
    if (width > 0.0) {
        float t = dissolveValue;
        vec2 wound = woundCoordinates(physicalRest, width);
        float bulge = pressurePulse(t) * exp(-dot(wound, wound) * 5.8);
        float opening = smoothstep(0.085, 0.18, t);
        float collapse = smoothstep(0.115, 0.64, t);

        // A widening, crooked split starts at the edge. The lips remain opaque longer than the film.
        float seam = wound.x + 0.079 * sin(8.0 * wound.y) + 0.014 * sin(24.0 * wound.y);
        float depth = max(wound.y, 0.0);
        float torn = abs(seam) + 0.24 * depth + 0.14 * depth * depth + 0.032 * (dissolveTex.r - 0.5);
        float gap = torn - 0.205 * opening;
        float aa = clamp(fwidth(gap), 0.006, 0.07);
        float lip = opening * (1.0 - smoothstep(0.006, 0.029 + aa, abs(gap)));
        float curl = opening * exp(-140.0 * gap * gap);
        float glint = 0.62 + 0.38 * sin(13.0 * wound.y + 4.0 * seam + 2.5 * normalmap2.x);
        float rim = smoothstep(0.68, 0.99, radius);
        vec2 p = (physicalRest - ruptureCenter) / width;
        float fold = 8.0 * p.x + 2.0 * p.y + 1.2 * collapse + 1.3 * sin(4.0 * p.y);
        float ridge = smoothstep(0.86, 1.0, sin(fold + 0.45 * normalmap2.x));
        float crease = smoothstep(0.92, 1.0, sin(fold - 0.65 + 0.36 * normalmap2.x));
        float film = 0.5 + 0.5 * sin(4.0 * p.y + 1.7 * sin(3.0 * p.x));
        vec3 pearl = mix(vec3(0.55, 0.80, 0.87), sqrt(max(surfaceTint, vec3(0.0))), 0.36);

        ALBEDO = mix(ALBEDO, pearl * (0.28 + 0.38 * rim + 0.16 * ridge * film), collapse);
        ALBEDO *= 1.0 - 0.46 * (curl - lip) - 0.12 * crease * collapse;
        EMISSION *= 1.0 - 0.88 * collapse;
        EMISSION += pearl * (0.27 * bulge + 0.41 * lip * glint + collapse * (0.17 * rim + 0.045 * ridge * film));
        ROUGHNESS = mix(ROUGHNESS, 0.22, max(bulge, lip));
        ALPHA = mix(ALPHA, 0.09 + 0.49 * rim + 0.085 * ridge * film + 0.048 * crease, collapse);
        ALPHA = mix(ALPHA, 0.90, max(mix(curl, lip, 0.76), bulge));
        ALPHA *= mix(1.0, smoothstep(-aa, aa, gap), smoothstep(0.085, 0.102, t));
        ALPHA *= 1.0 - smoothstep(0.71, 1.0, t);
    } else {
        ALPHA *= round(cutoff);
    }
}
