shader_type spatial;

// Setting this unshaded makes this very visible (but more glitchy at small sizes)
// render_mode unshaded;

// Set to 0 to disable wiggle
uniform float wigglyNess = 1.f;
uniform float movementWigglyNess = 1.f;

uniform float waviness = 20.f;
uniform float waveSpeed = 15.f;

uniform float fade : hint_range(0, 1) = 0.0f;

uniform vec3 tint : source_color = vec3(0, 0.55, 0.80);

#include "res://shaders/Filament.gdshaderinc"
#include "res://shaders/MembraneMotion.gdshaderinc"

void vertex(){
    bendFilament(VERTEX);
    vec3 worldVertex = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
    vec2 angles;
    VERTEX.xz += membraneDisplacement(VERTEX, worldVertex, NODE_POSITION_WORLD, angles).xz;
}

void fragment() {
    float waves = max(0, sin(UV.y * waviness + TIME * waveSpeed));
    vec3 final = vec3(waves) * tint;

    ALBEDO = final;
    ALPHA = waves * (1.f - UV.y) * fade;

	// Increase minimum visibility to help in certain backgrounds to be visible
	EMISSION = final * 0.18f;
}
