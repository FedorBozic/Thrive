shader_type spatial;
render_mode depth_prepass_alpha, diffuse_lambert_wrap;

#include "res://shaders/WireframeModeOrganelles.gdshaderinc"
#include "res://shaders/WireframeModeCell.gdshaderinc"
#include "res://shaders/AppendageMotion.gdshaderinc"

uniform sampler2D dissolveTexture : source_color;
uniform float dissolveValue = 0.0;
uniform vec4 tint : source_color = vec4(1.0);
// Contraction, fraction assembled from the collar, presence of the inner tube.
uniform vec3 stroke = vec3(0.0, 1.0, 1.0);
instance uniform float site = 0.0;
uniform float firingSite = 0.0;
uniform float penetration = 0.0;
// Fraction of the stroke before hitting an impenetrable wall (zero for a clear shot), elapsed seconds.
uniform vec2 block = vec2(0.0);

varying float shade;
varying float opening;
varying float flash;
varying float edge;

// Axial distance into the cell and radius. Each part closes on the axis so the connecting
// triangles have zero area even as the tube leaves the collar.
const vec2 tube[] = {
    vec2(0.012, 0.0), vec2(0.126, 0.040), vec2(0.164, 0.043), vec2(0.174, 0.023),
    vec2(0.194, 0.023), vec2(0.210, 0.029), vec2(0.96, 0.029), vec2(0.98, 0.022), vec2(0.98, 0.0)
};
const vec2 collar[] = {
    vec2(0.016, 0.0), vec2(0.016, 0.047), vec2(0.0, 0.052), vec2(0.0, 0.085),
    vec2(0.021, 0.105), vec2(0.047, 0.105), vec2(0.055, 0.085), vec2(0.080, 0.085),
    vec2(0.082, 0.135), vec2(0.095, 0.155), vec2(0.126, 0.155), vec2(0.145, 0.138),
    vec2(0.15, 0.096), vec2(0.17, 0.075), vec2(0.17, 0.0)
};
// Narrow the assembly across its axis without shortening the stroke.
const float width = 0.70;

void vertex() {
    // 80 intervals for the injector and three for the impact. Local -Z is forward.
    int ring = int(round((1.0 - VERTEX.y) * 41.5));
    // One material and animation clock per cell. The other sheaths stay loaded.
    bool firing = site == firingSite;
    vec3 cycle = firing ? stroke : vec3(0.0, 1.0, 1.0);
    vec2 radial = VERTEX.xz;
    vec2 profile;
    vec2 slope;
    opening = 0.0;
    flash = 0.0;
    edge = 0.0;
    float recoil = 0.0;
    if (ring < 9) {
        profile = tube[ring];
        slope = tube[min(ring + 1, 8)] - tube[max(ring - 1, 0)];
        profile.x = min(profile.x, 0.16 + 0.82 * cycle.y) - 0.60 * cycle.x;
        if (firing && block.x > 0.0) {
            float buckle = smoothstep(0.09, 0.20, block.y);
            profile.x = max(profile.x, tube[ring].x - 0.012 - 0.588 * block.x);
            if (ring < 3) {
                recoil = 0.13 * buckle * cycle.z;
                profile.x += 0.08 * buckle;
            }
        }
        profile.y *= cycle.z;
        shade = ring < 3 ? 0.91 : 0.69;
    } else if (ring < 24) {
        int index = ring - 9;
        profile = collar[index];
        slope = collar[min(index + 1, 14)] - collar[max(index - 1, 0)];
        shade = mix(0.20, 0.52, smoothstep(0.06, 0.15, profile.y));
    } else if (ring <= 80) {
        // Nine pitched ribs bunch up against the fixed collar. Disassembly and rebuilding
        // move the free end one rib at a time, keeping the pitch of the remaining ribs.
        float section = clamp(float(ring - 25) / 6.0, 0.0, 9.0);
        float pitch = mix(0.092, 0.044, cycle.x);
        float turn = TAU * section;
        float ridge = 0.5 - 0.5 * cos(turn);
        float radius = mix(0.095, 0.132, cycle.x) * (1.0 + 0.06 * penetration);
        float built = cycle.y * 9.0;
        float taper = smoothstep(0.0, 0.48, built - section);
        float twist = (0.56 * abs(radial.x) - 0.30) * sin(PI * section / 9.0);
        profile.x = 0.16 + pitch * min(built, section + twist);
        profile.y = radius * (0.74 + 0.26 * ridge) * taper;
        slope = vec2(pitch, radius * 0.26 * PI * sin(turn));
        if (ring == 24 || ring == 80) {
            profile.y = 0.0;
            slope = vec2(0.0, ring == 24 ? 1.0 : -1.0);
        }
        // Leave a narrow viewing slot between the two banks of ribs.
        opening = radial.y;
        shade = mix(0.17, 0.54, ridge);
    } else {
        // A short amber spark in the swimming plane. Collapse the entire fan between impacts.
        profile = vec2(0.0);
        slope = vec2(1.0, 0.0);
        shade = 0.0;
        flash = 1.0;
    }

    NORMAL = normalize(vec3(radial * slope.x, -slope.y * width));
    VERTEX = vec3(radial * profile.y * width, profile.x);
    VERTEX.x += recoil;
    if (ring > 80) {
        float pulse = smoothstep(0.045, 0.09, block.y) * (1.0 - smoothstep(0.12, 0.36, block.y));
        float arm = 0.24 + 0.15 * cos(8.0 * atan(radial.y, radial.x));
        vec2 spark = ring == 82 && firing && block.x > 0.0 ? radial * arm * pulse : vec2(0.0);
        // Lift the spark clear of both wall rims in the overhead view.
        VERTEX = vec3(spark.x, 0.74, spark.y - 0.588 * block.x);
        edge = ring == 82 ? 1.0 : 0.0;
        NORMAL = vec3(0.0, 1.0, 0.0);
    }
    if (wigglyNess > 0.0)
        VERTEX += attachmentDisplacement(NODE_POSITION_WORLD, mat3(MODEL_MATRIX));
}

void fragment() {
    if (opening > 0.93)
        discard;

    // Keep the rib valleys dark and soften highly saturated membrane colours on the exposed tip.
    vec3 film = wireframeMode ? wireframeMembraneTint(tint.rgb) : tint.rgb;
    float peak = max(film.r, max(film.g, film.b));
    vec3 pigment = mix(film, vec3(peak), 0.09) * shade;
    float grain = texture(dissolveTexture, UV).r;
    vec3 colour = pigment * (0.88 + 0.24 * grain);
    ALBEDO = colour;
    EMISSION = colour * 0.12;
    ROUGHNESS = 0.55;
    SPECULAR = 0.18;
    ALPHA = smoothstep(dissolveValue - 0.03, dissolveValue + 0.03, 0.04 + 0.92 * grain);
    if (wireframeMode) {
        applyTintedWireframe(NORMAL, VIEW, ALBEDO, EMISSION, ALPHA, pigment);
        EMISSION += pigment * 0.18;
        SPECULAR = 0.0;
    }
    if (flash > 0.5) {
        vec3 amber = mix(vec3(1.0, 0.98, 0.70), vec3(1.0, 0.39, 0.035), smoothstep(0.08, 0.86, edge));
        ALBEDO = amber;
        EMISSION = amber * (1.8 - edge);
    }
}
