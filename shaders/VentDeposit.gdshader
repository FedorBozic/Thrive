shader_type spatial;

// The mesh stores linear mineral tint and cavity exposure in COLOR, growth
// coordinates in UV, and the mineral family in UV2.x. This allows one surface
// per specimen even for fine intergrowths on the host rock.
uniform sampler2D grainTexture : filter_linear_mipmap_anisotropic, repeat_enable;
varying vec3 position;
varying vec3 localNormal;

void vertex() {
    position = VERTEX;
    localNormal = NORMAL;
}

void fragment() {
    vec3 weights = localNormal * localNormal;
    weights *= weights;
    weights /= max(dot(weights, vec3(1.0)), 0.001);
    vec3 p = position * 0.78;
    float stone = dot(weights, vec3(texture(grainTexture, p.zy).r,
        texture(grainTexture, p.xz).r, texture(grainTexture, p.xy).r));
    float fine = texture(grainTexture, (p.xy + vec2(0.52, -0.69) * p.z) * 5.1).r;
    float family = UV2.x;
    vec3 base = COLOR.rgb;
    float exposure = COLOR.a;
    float relief;
    if (family < 0.5) {
        // The fractured host grades from matt basalt to flecks of metallic sulphide.
        float ore = smoothstep(0.09, 0.34, base.r + 0.34 * (stone - 0.5));
        float fleck = smoothstep(0.73, 0.88, fine + 0.23 * (stone - 0.5));
        base *= (0.24 + 1.08 * stone + 0.46 * fine);
        base += vec3(0.52, 0.28, 0.09) * fleck;
        METALLIC = clamp(0.14 + ore * 0.57 + fleck, 0.0, 1.0);
        ROUGHNESS = clamp(0.86 - 0.32 * stone - 0.21 * ore - 0.23 * fleck, 0.32, 0.91);
        relief = 0.011 * stone + 0.0024 * fine;
    } else {
        // Uneven spacing along the growth axis, coherent across the face.
        vec2 striae = UV * vec2(4.4, 0.092);
        float groove = texture(grainTexture, striae).r - 0.5;
        groove += 0.44 * (texture(grainTexture, striae * 2.41).r - 0.5);
        float polish = 0.5 * stone + 0.5 * fine;
        relief = stone * 0.002 + fine * 0.0004;
        if (family < 2.5) {
            if (family > 1.5) {
                // Thin tarnish patches interrupt the brassy faces of chalcopyrite.
                float film = texture(grainTexture, (p.xz + p.y * 0.6) * 0.21).r + 0.19 * (stone - 0.5);
                vec3 patina = mix(vec3(0.18, 0.058, 0.10), vec3(0.031, 0.176, 0.212),
                    smoothstep(0.56, 0.75, film));
                base = mix(base, patina, smoothstep(0.475, 0.763, film));
            }
            float stain = smoothstep(0.62, 0.85, stone + 0.20 * (fine - 0.5));
            base = mix(base, base * vec3(0.66, 0.48, 0.34), stain);
            base *= 0.56 + 0.69 * polish + 0.43 * groove;
            ROUGHNESS = 0.21 + 0.21 * polish + 0.16 * groove;
            METALLIC = 0.82;
            relief = 0.0008 * stone + 0.00019 * fine + 0.0009 * groove;
        } else if (family < 4.5) {
            // Give the thinner edges a pale, transmitted-light tint.
            base *= 0.425 + 0.65 * polish + 0.21 * groove;
            base *= mix(vec3(0.32, 0.52, 0.62), vec3(1.0), smoothstep(-0.23, 0.37, p.y));
            BACKLIGHT = base * 0.145;
            RIM = 0.14;
            RIM_TINT = 0.48;
            ROUGHNESS = 0.19 + 0.28 * polish;
            relief += 0.00064 * groove;
        } else if (family < 5.5) {
            base *= 0.10 + 1.18 * stone + 0.43 * fine;
            base *= mix(vec3(0.19, 0.34, 0.51), vec3(1.0), smoothstep(-0.33, 0.26, p.y));
            METALLIC = 0.59;
            ROUGHNESS = 0.31 + 0.28 * fine;
            relief *= 2.0;
        } else {
            float band = sin(74.0 * position.y + 3.4 * stone);
            base *= 0.54 + 0.56 * stone + 0.09 * band;
            ROUGHNESS = 0.32 + 0.38 * polish;
            RIM = 0.075;
            RIM_TINT = 0.54;
        }
    }

    // Perturb in the tangent plane, including faces that have no texture seams.
    vec3 point = VERTEX;
    vec3 dx = dFdx(point);
    vec3 dy = dFdy(point);
    vec3 a = cross(dy, NORMAL);
    vec3 b = cross(NORMAL, dx);
    float det = dot(dx, a);
    vec3 gradient = a * dFdx(relief) + b * dFdy(relief);
    NORMAL = normalize(NORMAL - sign(det) * gradient / max(abs(det), 0.00000001));
    ALBEDO = base * mix(0.38, 1.0, exposure);
    AO = exposure;
}
