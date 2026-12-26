shader_type spatial;
render_mode depth_prepass_alpha, diffuse_lambert_wrap;

#include "res://shaders/WireframeModeOrganelles.gdshaderinc"

uniform sampler2D texture : source_color;

uniform sampler2D dissolveTexture : source_color;
uniform float dissolveValue : hint_range(0, 1) = 0.f;
uniform float dissolveScale : hint_range(0.5, 5.0, 0.1) = 1.f;

uniform float fresnelValue : hint_range(0, 1, 0.01) = 1.f;
uniform bool fresnelActive = false;

uniform float outlineWidth : hint_range(0.0, 0.25, 0.01) = 0.f;
uniform vec4 growColor : source_color = vec4(0.1, 0.1, 0.1, 1.0);

uniform vec3 pigmentReflection = vec3(0.0);
uniform vec4 tint : source_color = vec4(1, 1, 1, 1);
uniform bool appendage = false;
instance uniform vec4 pilusGrip = vec4(0.0);
instance uniform float pilusLength = 0.0;

uniform float jiggleAmount = 0.0005f;
global uniform float microbeFluorescence;
uniform int interior : hint_enum("None", "Nucleus", "Mitochondrion", "Chloroplast", "Vacuole") = 0;

const int nucleus = 1;
const int mitochondrion = 2;
const int chloroplast = 3;
const int vacuole = 4;
varying vec3 localPosition;

const float jiggleMaxAngle = 15.f;
const float jiggleTimeMultiplier = 0.5f;

void vertex(){
    localPosition = VERTEX;
    if (interior == mitochondrion) {
        // Flex the envelope and cristae together along the long axis.
        float wave = sin(VERTEX.x * 2.3f - TIME * 1.25f);
        VERTEX.z += 0.033f * wave;
        VERTEX.y *= 1.0f + 0.025f * wave;
    } else if (interior == chloroplast) {
        // Tilt the stacks slightly so the sides of the discs show in the top-down camera.
        float tilt = 0.52f + 0.035f * sin(TIME * 0.7f);
        mat2 turn = mat2(vec2(cos(tilt), sin(tilt)), vec2(-sin(tilt), cos(tilt)));
        VERTEX.xy = turn * VERTEX.xy;
        NORMAL.xy = turn * NORMAL.xy;
    } else if (interior == vacuole) {
        float sway = 0.022f * sin(TIME * 1.15f + VERTEX.z * 2.0f);
        VERTEX.xz *= vec2(1.f + sway, 1.f - sway);
    }

    // Offset animation
    VERTEX.x += sin(TIME * 3.0f * jiggleTimeMultiplier) * jiggleAmount;
    VERTEX.z += sin(TIME * 2.0f * jiggleTimeMultiplier) * jiggleAmount;

    // Rotation animation
    float angle = cos(TIME * jiggleTimeMultiplier) * PI * jiggleMaxAngle / 360.f;
    mat4 rotation = mat4(
        vec4(cos(angle), 0.f, -sin(angle), 0.f),
        vec4(0.f, 1.f, 0.f, 0.f),
        vec4(sin(angle),  0.f, cos(angle), 0.f),
        vec4(0.f, 0.f, 0.f, 1.f)
    );

    VERTEX = (rotation * vec4(VERTEX, 1.0f)).xyz;
    if (appendage && pilusGrip.w > 0.0) {
        // Individually placed pili on nucleated cells run along +Y. Swing the shaft from
        // its root and retract along that axis, retaining the width of the authored mesh.
        vec3 tip = inverse(mat3(MODEL_MATRIX)) * (pilusGrip.xyz - NODE_POSITION_WORLD);
        vec3 end = mix(vec3(0.0, pilusLength, 0.0), tip, pilusGrip.w);
        vec3 axis = end / max(length(end), 0.000001);
        vec3 bisector = axis + vec3(0.0, 1.0, 0.0);
        bisector = dot(bisector, bisector) < 0.000001 ? vec3(1.0, 0.0, 0.0) : normalize(bisector);
        vec3 radial = vec3(mix(VERTEX.x, localPosition.x, pilusGrip.w), 0.0,
            mix(VERTEX.z, localPosition.z, pilusGrip.w));
        vec3 axial = localPosition.y < 0.0 ? axis * localPosition.y : end * (localPosition.y / pilusLength);
        VERTEX = radial - 2.0 * dot(radial, bisector) * bisector + axial;
        NORMAL.y = -NORMAL.y;
        NORMAL -= 2.0 * dot(NORMAL, bisector) * bisector;
    }
    if (interior != 0) {
        NORMAL = mat3(rotation) * NORMAL;
    }
}

void fragment(){
    vec4 normal = texture(texture, UV);
    // Keep the thylakoid texture's highlights and shadows when replacing chlorophyll.
    if (pigmentReflection.r > 0.0) {
        normal.rgb = pigmentReflection * normal.g + vec3(0.14 * min(normal.r, normal.b));
    }
    vec4 final = normal * tint;

    vec4 dissolveTex = texture(dissolveTexture, (UV * dissolveScale));

    float cutoff = dot(dissolveTex.rgb, vec3(0.3, 0.3, 0.3)) -
        float(-0.5 + dissolveValue);

    vec3 dissolveOutline = clamp(vec3(round(1.0 - float(cutoff - outlineWidth))) *
        growColor.rgb, 0, dissolveValue);

    ALBEDO = final.rgb;

    if (fresnelActive && interior != vacuole)
    {
		float fresnel = pow(dot(NORMAL, VIEW), 1.2f) * fresnelValue;
        ALPHA = clamp(round(cutoff) * final.a * (1.05f - fresnel) * 1.5f, 0.f, 1.f);
    }
    else
    {
        ALPHA = round(cutoff) * final.a;
    }

    EMISSION = clamp(dissolveOutline, 0, dissolveValue);

    if (interior != 0) {
        float facing = clamp(dot(NORMAL, VIEW), 0.f, 1.f);
        float rim = (1.f - facing) * (1.f - facing);
        vec3 pigment = sqrt(max(final.rgb, vec3(0.f)));

        if (interior == nucleus) {
            // Project into the spherical body in mesh space to keep the chromatin
            // continuous across UV seams and clear of the attached sheets.
            vec2 p = localPosition.xz / 2.24f;
            float body = 1.f - smoothstep(0.87f, 1.f, length(p));
            vec2 drift = sin(p.yx * 4.f + TIME * vec2(0.51f, -0.37f)) * 0.044f;
            float chromatin = texture(dissolveTexture, (p + drift) * 0.63f).r;
            float specks = texture(dissolveTexture, (p - drift * 0.4f) * 2.3f).r;
            vec2 core = p - vec2(0.19f, -0.16f) + drift;
            float coreDistance = length(core) + 0.085f * chromatin;
            float nucleolus = 1.f - smoothstep(0.21f, 0.29f, coreDistance);
            float density = smoothstep(0.12f, 0.52f, 0.62f * chromatin + 0.38f * specks);
            ALPHA *= mix(1.f, 0.48f + 0.28f * density + 0.24f * nucleolus, body);
            ALBEDO *= 1.f + body * (0.32f - 0.68f * density);
            ALBEDO *= 1.f - 0.68f * body * nucleolus;
            float shell = 1.f - smoothstep(1.f, 1.1f, length(p));
            EMISSION += pigment * (0.23f * rim * shell + body * 0.075f * (1.f - density));
            ROUGHNESS = 0.41f;
        } else if (interior == mitochondrion) {
            // The texture stores the translucent envelope at 60% alpha and the folds at 100%.
            float folds = smoothstep(0.68f, 0.94f, normal.a);
            float pulse = 0.5f + 0.5f * sin(3.7f * localPosition.x - TIME * 1.6f);
            vec2 flow = localPosition.xz + TIME * vec2(0.012f, -0.018f);
            float matrixDensity = texture(dissolveTexture, flow).r;
            float ridge = smoothstep(0.12f, 0.44f, normal.b) * (0.45f + 0.55f * facing);
            ALPHA *= mix(0.48f + 0.45f * rim, 0.91f, folds);
            ALBEDO *= 0.85f + 0.35f * matrixDensity;
            vec3 highlight = pigment * vec3(1.28f, 0.96f, 0.88f);
            EMISSION += mix(0.31f * rim * pigment, highlight * (0.055f + ridge *
                (0.29f + 0.22f * pulse + 0.10f * matrixDensity)), folds);
            ROUGHNESS = mix(0.34f, 0.55f, folds);
        } else if (interior == chloroplast) {
            // The atlas separates the faint envelope from opaque stacks of thylakoids.
            float stack = smoothstep(0.3f, 0.85f, normal.a);
            vec2 p = localPosition.xz;
            float mottling = texture(dissolveTexture, p * 1.4f).r;
            float gleam = 0.5f + 0.5f * sin(3.f * p.y + TIME * 0.78f);
            float layer = localPosition.y * 10.f;
            float contrast = 1.f - smoothstep(0.15f, 0.5f, fwidth(layer));
            float bands = 0.5f + 0.5f * cos(TAU * layer) * contrast * (1.f - facing);
            vec3 green = mix(vec3(0.015f, 0.14f, 0.045f), vec3(0.36f, 0.88f, 0.12f),
                0.48f * bands + 0.27f * facing + 0.25f * mottling);
            ALBEDO = mix(final.rgb, green * tint.rgb, stack);
            // Keep solid discs in the depth prepass so hidden layers don't bleed through.
            ALPHA *= mix(1.25f + rim, 1.f, stack);
            EMISSION += mix(pigment * (0.09f + 0.36f * rim), green * tint.rgb *
                (0.24f + 0.10f * gleam + 0.18f * bands), stack);
            ROUGHNESS = mix(0.32f, 0.52f, stack);
        } else if (interior == vacuole) {
            // Keep the middle clear. A moving density gradient catches light inside the fluid.
            vec2 p = localPosition.xz / 0.8f;
            vec2 drift = 0.09f * sin(p.yx * 3.f + TIME * vec2(0.72f, -0.58f));
            float fluid = texture(dissolveTexture, (p + drift) * 0.42f).r;
            float edge = smoothstep(0.58f, 0.99f, length(p));
            float ripple = length(p + drift * 0.55f) + 0.06f * fluid;
            float caustic = 1.f - smoothstep(0.f, 0.11f, abs(ripple - 0.77f));
            vec3 reflection = normalize(vec3(-0.48f, 0.55f, 0.65f) + vec3(drift, 0.f));
            float glint = smoothstep(0.89f, 1.f, dot(NORMAL, reflection));
            vec3 water = pigment * vec3(0.72f, 1.23f, 1.46f);
            ALPHA *= 0.25f + 0.16f * fluid + 0.95f * edge + 0.55f * glint;
            ALBEDO = water * (0.52f + 0.36f * fluid);
            EMISSION += water * (0.10f + 0.5f * rim + 0.32f * edge + 0.42f * caustic) + vec3(0.36f) * glint;
            ROUGHNESS = 0.24f;
        }

        // Converging normals indicate folds that receive less ambient light. Measure
        // the change per unit of surface distance so it stays stable as we zoom.
        vec3 dx = dFdx(VERTEX);
        vec3 dy = dFdy(VERTEX);
        float bend = dot(dFdx(NORMAL), dx) + dot(dFdy(NORMAL), dy);
        float curvature = -bend / max(dot(dx, dx) + dot(dy, dy), 0.000001f);
        float crease = smoothstep(0.4f, 4.f, curvature);
        float flank = 1.f - smoothstep(0.05f, 0.78f, facing);
        float occlusion = 0.28f * crease + flank * (interior == vacuole ? 0.16f : 0.34f);
        ALBEDO *= 1.f - occlusion;
        AO = 1.f - occlusion;

        // Keep pigment visible through a faint blue reflection on the envelope.
        EMISSION += vec3(0.015f, 0.24f, 0.68f) * microbeFluorescence * rim * (1.f - occlusion);
    }

    if (wireframeMode) {
        if (appendage) {
            applyAppendageWireframe(NORMAL, VIEW, ALBEDO, EMISSION, ALPHA, tint.rgb);
        } else {
            applyOrganelleWireframe(NORMAL, VIEW, ALBEDO, EMISSION, ALPHA);
        }
        SPECULAR = 0.0;
    }
}
