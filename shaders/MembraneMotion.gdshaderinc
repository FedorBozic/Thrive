// The surface and its attachments sample the same motion after bending, in cell-local coordinates.
vec3 membraneDisplacement(vec3 point, vec3 worldPoint, vec3 cellCentre, out vec2 angles) {
    vec2 lateral = sin(worldPoint.zx * movementWigglyNess + vec2(1.0, -1.0) * (TIME * 0.25))
        * (0.1 * wigglyNess * length(point));
    angles = cellCentre.zx * movementWigglyNess * 0.25 + wigglyNess * worldPoint.zx * 1.5 + TIME * 0.25;
    float height = (sin(angles.x) + sin(angles.y) + 2.0) * 0.20 * wigglyNess * abs(point.y);
    return vec3(lateral.x, height, lateral.y);
}
