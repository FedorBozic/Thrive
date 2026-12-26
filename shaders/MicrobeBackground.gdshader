shader_type spatial;
render_mode unshaded;

#include "res://shaders/WaterLight.gdshaderinc"

#include "res://shaders/BiomeScenery.gdshaderinc"
#include "res://shaders/WireframeModeTerrain.gdshaderinc"

uniform vec2 repeats = vec2(1.0f, 1.0f);
uniform sampler2D layer0 : source_color;
uniform sampler2D layer1 : source_color;
uniform sampler2D layer2 : source_color;
uniform sampler2D layer3 : source_color;

// Distortion uses the same noise textures as the water lighting.
uniform float distortionFactor : hint_range(0.0, 1.0, 0.1);
uniform float distortionSpeed : hint_range(0.0, 0.01, 0.0001) = 0.001f;

// When defined all (even the bubble layers) are distorted, if false time based
// movement is applied to the other layers
// #define DISTORT_ALL_LAYERS

#include "res://shaders/HydrothermalVents.gdshaderinc"

uniform vec2 worldPos;
uniform float backgroundCameraOffset = 0.0f;

const vec2 speed0 = vec2(3300.0f);
const vec2 speed1 = vec2(2550.0f);
const vec2 speed2 = vec2(1800.0f);
const vec2 speed3 = vec2(1050.0f);

varying vec2 waterPosition;
varying vec2 viewSlope;
varying vec2 UV3;
varying vec2 UV4;

#include "res://shaders/WaterHaze.gdshaderinc"

void vertex(){
    // The blur viewport has its own camera. Use the plane's local horizontal
    // coordinates and the main camera's position in both rendering paths.
    waterPosition = worldPos + VERTEX.xz;
    // Ray displacement per unit of height above the background, including the blur camera.
    viewSlope = -VERTEX.xz / max(1.0f, -MODELVIEW_MATRIX[3].z);
    // The pool's attachment plane lies 10 units below the cells, five above the backdrop.
    // Intersect it in both views so switching blur does not move the light across the bed.
    if (visualBiome == TIDEPOOL)
        waterPosition += viewSlope * (5.0f + backgroundCameraOffset);
    vec2 offset = (repeats - 1.0f) / 2.0f;

    UV = (UV + worldPos / (speed0 * repeats)) * repeats - offset;
    UV2 = (0.12f + UV + worldPos / (speed1));
    UV3 = (0.512f + UV + worldPos / (speed2));
    UV4 = (0.05f + UV + worldPos / (speed3));
}

// Open abyssal water stays black. Where there is a bed, trace the same
// cave strata or sediment banks as the ordinary background.
vec3 wireframeScenery(vec2 position) {
    if (visualBiome != CAVE && visualBiome != SEAFLOOR)
        return vec3(0.0);

    vec2 bed = position;
    if (visualBiome == CAVE)
        bed = vec2(position.x * 0.57 + position.y * 0.24, position.y * 0.29);
    float height = mineralNoise(bed);
    if (visualBiome == SEAFLOOR) {
        float bank = texture(noiseTex2, position * 0.009).r;
        height += 0.11 * sin(position.y * 0.58 + position.x * 0.15 + 13.0 * bank + 3.5 * height);
    }

    float strength = smoothstep(0.33, 0.7, height);
    strength *= visualBiome == CAVE ? 0.21 : 0.092;
    return terrainWireframe(vec3(position.x, 12.0 * height, position.y), strength);
}

void fragment(){
    if (wireframeModeLocked) {
        ALBEDO = wireframeScenery(waterPosition);
    } else {
        // Application of noise textures on parallax layers, creating distortion.
        // Subtracting time results in a flip of the direction of distortion, and multiplying by factor amplifies speed.
        vec2 noiseUV1 = UV + TIME * distortionSpeed;
        vec2 noise1 = vec2(texture(noiseTex1, noiseUV1).r, texture(noiseTex2, noiseUV1).r);
        vec2 distortedUV0 = UV + noise1 * distortionFactor;

    #ifdef DISTORT_ALL_LAYERS
        vec2 noiseUV2 = UV2 + TIME * distortionSpeed * 0.8f;
        vec2 noiseUV3 = UV3 - TIME * distortionSpeed * 1.5f;
        vec2 noiseUV4 = UV4 - TIME * distortionSpeed;

        vec2 noise2 = vec2(texture(noiseTex1, noiseUV2).r, texture(noiseTex2, noiseUV2).r);
        vec2 noise3 = vec2(texture(noiseTex1, noiseUV3).r, texture(noiseTex2, noiseUV3).r);
        vec2 noise4 = vec2(texture(noiseTex1, noiseUV4).r, texture(noiseTex2, noiseUV4).r);

        vec2 distortedUV1 = UV2 + noise2 * distortionFactor;
        vec2 distortedUV2 = UV3 + noise3 * distortionFactor;
        vec2 distortedUV3 = UV4 + noise4 * distortionFactor;
    #else
        // Apply time-based movement to other layers instead of the distortion
        vec2 distortedUV1 = UV2 + vec2(TIME * 0.004f, TIME * 0.0035f + sin(TIME * 0.5f) * 0.01f) * layerAnimateSpeed;
        vec2 distortedUV2 = UV3 + vec2(TIME * 0.004f, -TIME * 0.005f) * layerAnimateSpeed;
        vec2 distortedUV3 = UV4 - vec2(TIME * 0.004f, TIME * 0.003f + cos(TIME * 0.2f) * 0.05f) * layerAnimateSpeed;
    #endif

        vec4 colour0 = texture(layer0, distortedUV0);
        vec4 colour1 = texture(layer1, distortedUV1);
        vec4 colour2 = texture(layer2, distortedUV2);
        vec4 colour3 = texture(layer3, distortedUV3);

        // The distant backdrop loses contrast first. Keep the nearer parallax layers
        // distinct, including the faint first layer between the backdrop and the motes.
        WaterLight water = sampleWaterLight(waterPosition, 1.0f, TIME);

        // Soften fine folds as they approach pixel size at wide zoom.
        if (visualBiome == TIDEPOOL)
            water.caustics *= 1.0f - 0.58f * smoothstep(0.06f, 0.22f, fwidth(waterPosition.y));

        vec3 distant = colour0.rgb * 0.5f + colour1.rgb * colour1.a * 0.18f;
        vec3 nearby = (colour2.rgb * colour2.a + colour3.rgb * colour3.a) * 0.25f;
        vec3 composition = distant * water.transmission + nearby * sqrt(water.transmission);

        // Tie diffuse backscatter to the available light so black areas stay black.
        // Keep it separate from cells and compound clouds so they retain their pigments.
        float brightness = dot(distant + nearby, vec3(0.21f, 0.72f, 0.07f));
        float ambient = sqrt(brightness);
        float scatter = 1.0f - dot(water.transmission, vec3(0.21f, 0.72f, 0.07f));
        composition += waterColour * ambient * scatter * (0.11f + 0.23f * waterLightStrength);

        float falloff = 1.0f - 0.76f * SCREEN_UV.y;
        vec3 sunlight = mix(waterColour, vec3(1.0f), 0.32f);
        composition += sunlight * ambient * (0.46f * water.shafts * falloff + 0.37f * water.caustics);

        if (visualBiome == VENTS)
            composition = ventField(composition, waterPosition, viewSlope, water, TIME * layerAnimateSpeed);
        else
            composition = biomeScenery(composition, waterPosition, viewSlope, SCREEN_UV.y, water, TIME);

        // The short, clear column exposes the repeating tiles of a dense bloom. Carry both
        // layers through broad eddies in world space, keeping their independent drift.
        if (visualBiome == TIDEPOOL && plankton.a > 0.0f) {
            vec2 flow = (waterPosition - vec2(1.8f, 0.7f) * TIME * layerAnimateSpeed) * 0.00071f;
            vec2 eddy = vec2(texture(detailNoise, flow).r, texture(detailNoise, flow.yx * 0.76f + 0.37f).r);
            distortedUV1 += eddy * 0.045f;
            distortedUV2 += eddy * 0.09f;
        }
        ALBEDO.rgb = applyWaterHaze(composition, max(colour2.a, colour3.a), distortedUV1, distortedUV2, noise1);
    }
    ALPHA = 1.0f;
}
