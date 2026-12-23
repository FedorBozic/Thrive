// The inspector has a static body. Live cells supply membrane motion and the attachment frame.
uniform float wigglyNess = 0.0;
uniform float movementWigglyNess = 0.0;
instance uniform vec4 cellX;
instance uniform vec4 cellY;
instance uniform vec4 cellZ;

#include "res://shaders/MembraneMotion.gdshaderinc"

// Move the whole assembly by the displacement of its root, independent of shaft length.
vec3 attachmentDisplacement(vec3 worldRoot, mat3 toWorld) {
    mat3 toLocal = mat3(cellX.xyz, cellY.xyz, cellZ.xyz);
    vec3 root = vec3(cellX.w, cellY.w, cellZ.w);
    vec3 centre = worldRoot - toWorld * (toLocal * root);
    vec2 angles;
    return toLocal * membraneDisplacement(root, worldRoot, centre, angles);
}
