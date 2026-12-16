shader_type spatial;
render_mode depth_prepass_alpha;

// Any changes to these two must be matched in EngulfEffect.gdshader
// Set to 0 to disable wiggle
uniform float wigglyNess = 1.0f;
uniform float movementWigglyNess = 1.0f;

uniform sampler2D albedoTexture : source_color;
uniform sampler2D damagedTexture : source_color;

uniform sampler2D normalTexture;
uniform sampler2D normal2Texture;

uniform sampler2D dissolveTexture : source_color;
uniform float dissolveValue : hint_range(0, 1) = 0.0f;

uniform float healthFraction : hint_range(0, 1) = 0.5f;
uniform vec4 tint : source_color = vec4(1.0f, 1.0f, 1.0f, 1.0f);

uniform bool opticalSurface = true;
uniform float cytoplasmStrength : hint_range(0.0, 1.0) = 0.7f;
global uniform float microbeFluorescence;

#include "res://shaders/Cytoplasm.gdshaderinc"

#include "res://shaders/Filament.gdshaderinc"

void vertex(){
    vec2 restPosition = VERTEX.xz;
    float slope = bendFilament(VERTEX);
    vec2 axis = filamentFrame.xy;
    vec2 side = vec2(-axis.y, axis.x);
    NORMAL.xz -= axis * (slope * dot(NORMAL.xz, side));
    TANGENT.xz += side * (slope * dot(TANGENT.xz, axis));
    vec3 worldVertex = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
    float size = length(VERTEX);
    float modelHeight = abs(VERTEX.y);
    float scaledModelHeight = modelHeight * length(MODEL_MATRIX[1].xyz);

    // Copy non-distorted vertex for normal map
    UV2 = restPosition * -0.07f;

    // Any changes to this must be matched in EngulfEffect.gdshader
    VERTEX.x += sin(worldVertex.z * movementWigglyNess + TIME / 4.0f) / 10.f
        * wigglyNess * size;
    VERTEX.z += sin(worldVertex.x * movementWigglyNess - TIME / 4.0f) / 10.f
        * wigglyNess * size;

    cellPosition = filamentFrame.w > 0.0 ? restPosition : VERTEX.xz;

    float verticalAngle = NODE_POSITION_WORLD.z * movementWigglyNess * 0.25f
        + wigglyNess * worldVertex.z * 1.5f + TIME / 4.0f;
    float horizontalAngle = NODE_POSITION_WORLD.x * movementWigglyNess * 0.25f
        + wigglyNess * worldVertex.x * 1.5f + TIME / 4.0f;
    VERTEX.y += (sin(verticalAngle) + sin(horizontalAngle) + 2.0f)
        * 0.20f * wigglyNess * modelHeight;

    vec2 verticalDerivative = vec2(cos(verticalAngle), 1.0f);
    vec2 horizontalDerivative = vec2(cos(horizontalAngle), 1.0f);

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
    vec4 final = ((albedo * healthFraction) +
        (damaged * (1.0f - healthFraction))) * tint;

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

    ALBEDO = final.rgb;
    METALLIC = 0.0f;
    if (opticalSurface) {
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
        ALPHA = mix(0.24f, 0.88f, thickness) + 0.11f * rim + 0.14f * innerBand;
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
        if (visibility > 0.0) {
            float time = TIME + cytoplasmPhase;
            float freeSpace;
            vec2 inertia;
            vec2 flow = currentOffset(cellPosition, time, freeSpace, inertia);
            inertia *= 1.0 - 0.58 * smoothstep(0.36, 0.82, radius);
            vec2 local = cellPosition + cytoplasmPhase * vec2(2.71, -1.49);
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
            vec4 slow = inclusions((local.yx + flow.yx * 0.42 + inertia.yx * 0.56) * 1.18 + time * vec2(0.027, 0.035),
                pixel * 1.18, false);
            float cover = visibility * freeSpace;
            float weight = cover * max(vesicle.a, slow.a);
            vec3 light = vesicle.rgb * vesicle.a + slow.rgb * slow.a * (1.0 - vesicle.a);
            ALBEDO *= 1.0 - 0.69 * weight;
            ALPHA += (1.0 - ALPHA) * weight;
            EMISSION += cover * light;
        }
    } else {
        ALPHA = fresnel(2.0f + clamp(1.5f * wigglyNess, 0.0f, 1.0f), adjustedNormals, adjustedView);
        ROUGHNESS = 0.5f;
        SPECULAR = 1.0f;
    }
    ALPHA *= round(cutoff);
}
