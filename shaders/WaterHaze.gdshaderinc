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

vec3 applyWaterHaze(vec3 composition, float layerOpacity, vec2 distortedUV1, vec2 distortedUV2, vec2 noise1) {
    // The distant layer loses contrast first. Scatter blue light towards jade as minerals
    // accumulate, keeping the nearer drifting particles and the day/night response intact.
    if (mineralHaze > 0.0f) {
        float distanceHaze = mineralHaze * (1.0f - 0.35f * layerOpacity);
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

    return composition.rgb * LightInfluence(lightLevel);
}
