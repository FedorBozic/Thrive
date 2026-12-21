uniform bool wireframeMode = false;

// Preserve internal structures, animation and cutouts. Trace the silhouette of each
// model in emission so even slender pili stay visible away from the membrane.
void applyOrganelleWireframe(vec3 normal, vec3 view, inout vec3 albedo, inout vec3 emission, inout float alpha) {
    float facing = clamp(abs(dot(normal, view)), 0.0, 1.0);
    float edge = 1.0 - smoothstep(0.12, 0.63, facing);
    float detail = clamp(dot(albedo + emission, vec3(0.29, 0.56, 0.15)), 0.0, 1.0);
    vec3 colour = mix(vec3(0.12, 0.85, 1.0), vec3(0.58, 0.48, 1.0), smoothstep(-0.15, 0.37, albedo.r - albedo.g));
    emission = colour * (0.094 + 0.52 * detail + 0.73 * edge);
    albedo = vec3(0.0);
    alpha *= 0.55 + 0.39 * edge;
}
