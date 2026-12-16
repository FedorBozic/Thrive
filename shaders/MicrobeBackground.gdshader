shader_type spatial;
render_mode unshaded;

// this is 1 by default to keep the dark BGs looking nice
uniform float lightLevel = 1.0f;

uniform vec2 repeats = vec2(1.0f, 1.0f);
uniform sampler2D layer0 : source_color;
uniform sampler2D layer1 : source_color;
uniform sampler2D layer2 : source_color;
uniform sampler2D layer3 : source_color;

// The noise textures, distortion amount, and distortion speed for the distortion shader
uniform sampler2D noiseTex1;
uniform sampler2D noiseTex2;
uniform float distortionFactor : hint_range(0.0, 1.0, 0.1);
uniform float distortionSpeed : hint_range(0.0, 0.01, 0.0001) = 0.001f;

// When defined all (even the bubble layers) are distorted, if false time based
// movement is applied to the other layers
// #define DISTORT_ALL_LAYERS

uniform float layerAnimateSpeed : hint_range(0.0, 2.0, 0.1) = 1.0f;
uniform float waterLightStrength : hint_range(0.0, 1.0) = 0.55f;
uniform vec3 waterColour : source_color = vec3(1.0f);
uniform vec4 plankton = vec4(0.0);
uniform float ironPrecipitate : hint_range(0.0, 1.0) = 0.0f;
uniform float mineralHaze : hint_range(0.0, 1.0) = 0.0f;

uniform vec2 worldPos;

const vec2 speed0 = vec2(3300.0f);
const vec2 speed1 = vec2(2550.0f);
const vec2 speed2 = vec2(1800.0f);
const vec2 speed3 = vec2(1050.0f);

varying vec2 UV3;
varying vec2 UV4;

vec3 LightInfluence(float amount)
{
    if (amount > 0.5f)
    {
        // Day
        return mix(vec3(0.75f, 0.5f, 0.5f), vec3(1.0f, 1.0f, 1.0f), 2.0f * amount - 1.0f);
    }
    else if (amount > 0.25f)
    {
        // Dawn and Dusk
        return mix(vec3(0.25f, 0.25f, 0.25f), vec3(0.75f, 0.5f, 0.5f), 4.0f * amount - 1.0f);
    }
    else
    {
        // Night
        return mix(vec3(0.052f, 0.05f, 0.17f), vec3(0.25f, 0.25f, 0.25f), 4.0f * amount);
    }
}

void vertex(){
    vec2 offset = (repeats - 1.0f) / 2.0f;

    UV = (UV + worldPos / (speed0 * repeats)) * repeats - offset;
    UV2 = (0.12f + UV + worldPos / (speed1));
    UV3 = (0.512f + UV + worldPos / (speed2));
    UV4 = (0.05f + UV + worldPos / (speed3));
}

void fragment(){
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

    vec3 mixture0 = mix(colour1.rgb, colour2.rgb * colour2.a, 1.0f);
    vec3 mixture1 = mix(colour2.rgb, colour3.rgb * colour3.a, 1.0f);
    vec3 mixture2 = mix(mixture0.rgb, mixture1.rgb, 0.5f);
    vec3 composition = mix(colour0.rgb, mixture2.rgb, 0.5f);

    // Absorb more of the complementary colours in the darker layers. Keep this
    // separate from the cells and compound clouds so they retain their own pigments.
    float brightness = dot(composition, vec3(0.21f, 0.72f, 0.07f));
    float absorption = mix(0.55f, 0.22f, smoothstep(0.02f, 0.55f, brightness));
    composition *= mix(vec3(1.0f), waterColour, absorption);
    // A small amount of diffuse backscatter preserves shadow detail in the deep ocean.
    // Tie it to the texture so black areas stay black and night still follows LightInfluence.
    composition += waterColour * (0.05f * brightness + 0.055f * sqrt(brightness));

    // Moving bands of scattered light follow the distant parallax layer. Deep
    // patches can have a constant full day/night multiplier even without sunlight.
    if (waterLightStrength > 0.0f) {
        vec2 water = vec2(UV.x + UV.y * 0.36f, UV.y);
        float drift = TIME * layerAnimateSpeed;
        float broad = texture(noiseTex1, water * vec2(7.0f, 1.1f) + drift * 0.014f).r;
        float fine = texture(noiseTex2, water * vec2(19.0f, 2.0f) + broad * 0.36f - drift * 0.025f).r;
        float shafts = smoothstep(0.34f, 0.72f, broad * 0.56f + fine * 0.44f);
        shafts *= 1.0f - 0.65f * SCREEN_UV.y;
        vec3 scattered = mix(waterColour, vec3(1.0f), 0.46f) * brightness * shafts;
        composition += waterLightStrength * (scattered - composition * 0.22f);
    }
    // The distant layer loses contrast first. Scatter blue light towards jade as minerals
    // accumulate, keeping the nearer drifting particles and the day/night response intact.
    if (mineralHaze > 0.0f) {
        float distanceHaze = mineralHaze * (1.0f - 0.35f * max(colour2.a, colour3.a));
        float luminance = dot(composition, vec3(0.21f, 0.72f, 0.07f));
        float diffuse = mix(luminance, 0.25f * sqrt(luminance), 0.72f * distanceHaze);
        vec3 jade = mix(vec3(0.20f, 1.21f, 0.77f), vec3(0.65f, 1.32f, 0.47f),
            smoothstep(0.018f, 0.085f, luminance)) * diffuse;
        composition = mix(composition, jade, mineralHaze);
    }

    // Suspended iron hydroxides scatter warm light and obscure distant detail.
    // Use the existing parallax coordinates so patches of sediment drift with the water.
    if (ironPrecipitate > 0.0f) {
        float sheet = texture(noiseTex1, distortedUV1 * vec2(3.2f, 5.0f) + noise1 * 0.08f).r;
        float sediment = smoothstep(0.18f, 0.82f, sheet);
        float veil = ironPrecipitate * mix(0.84f, 0.98f, sediment);
        float light = dot(composition, vec3(0.21f, 0.72f, 0.07f));
        float diffuse = mix(light, 0.26f * sqrt(light), 0.88f * veil);
        vec3 amber = mix(vec3(2.15f, 0.67f, 0.12f), vec3(3.1f, 1.36f, 0.24f), sediment);
        // Blue attenuates before the last sediment has cleared, leaving olive shallows.
        composition.b *= 1.0f - 0.84f * veil;
        composition.g += diffuse * veil * 0.85f;
        composition = mix(composition, amber * diffuse, veil);
    }

    // Pigmented layers drift at different speeds. Dense streaks hide the distant
    // parallax detail, leaving pockets of clearer water between them.
    if (plankton.a > 0.0f) {
        vec2 flow = distortedUV2 * vec2(8.5f, 12.5f);
        float shoal = texture(noiseTex2, flow + 0.22f * noise1).r;
        float tendrils = texture(noiseTex1, distortedUV1 * vec2(19.0f, 41.0f) + shoal * 1.45f).r;
        float concentration = smoothstep(0.22f, 0.78f, 0.56f * shoal + 0.44f * tendrils);
        float cover = min(0.95f, plankton.a * mix(0.59f, 1.17f, concentration));
        cover *= 1.0f - 0.42f * ironPrecipitate;
        float light = dot(composition, vec3(0.21f, 0.72f, 0.07f));
        float scattered = mix(light, 0.25f * sqrt(light), cover);
        vec3 pigment = vec3(0.13f) + plankton.rgb * vec3(2.42f, 1.52f, 2.08f);
        composition = mix(composition, pigment * scattered * (0.74f + 0.52f * concentration), cover);
    }

    ALBEDO.rgb = composition.rgb * LightInfluence(lightLevel);

    ALPHA = 1.0f;
}
