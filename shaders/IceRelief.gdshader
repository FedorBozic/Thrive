shader_type spatial;
render_mode unshaded, skip_vertex_transform, depth_draw_always;

#include "res://shaders/WaterLight.gdshaderinc"
#include "res://shaders/WaterHaze.gdshaderinc"

uniform sampler2D detailNoise : filter_linear_mipmap, repeat_enable;
#include "res://shaders/IceShelf.gdshaderinc"

uniform sampler2D inclusions : filter_linear_mipmap, repeat_enable;
uniform vec2 worldPos;
uniform float bedDistance;

varying vec3 point;
varying float height;
varying vec2 crystalAxis;

void vertex() {
    vec3 view = (MODELVIEW_MATRIX * vec4(VERTEX, 1.0)).xyz;
    crystalAxis = vec2(cos(TAU * UV2.y), sin(TAU * UV2.y));
    point = vec3(worldPos.x + view.x, VERTEX.y, worldPos.y - view.y);

    vec2 slope;
    height = iceElevation(point.xz, point.y, slope);
    view.z = -bedDistance + height;
    VERTEX = view;
    vec3 normal = NORMAL;
    normal.xz -= slope * (normal.y / 0.79);
    NORMAL = normalize(MODELVIEW_NORMAL_MATRIX * normal);
    POSITION = PROJECTION_MATRIX * vec4(view, 1.0);
    // Preserve geometric depth ordering behind the cell, including the direct render path.
    float depth = clamp((height + 42.0) / 54.0, 0.0, 1.0);
    vec4 proxy = PROJECTION_MATRIX * vec4(0.0, 0.0, -bedDistance + 0.5 + 11.0 * depth, 1.0);
    POSITION.z = POSITION.w * proxy.z / proxy.w;
}

// The mip chain averages the light admitted by nearby gaps and the shelter
// cast by crystals. Use a short path through cloudy ice and a wider blue
// component through clearer ice. All distances are in the undeformed tile.
vec3 diffuseIce(vec3 surface, vec2 towardsLight, float cloud, float thickness, float edge) {
    vec4 nearIce = sampleIce(surface.xz + towardsLight * 0.85, 1.6);
    vec4 farIce = sampleIce(surface.xz + towardsLight * 3.7, 3.8);
    float nearLight = smoothstep(-2.1, 1.8, surface.y - nearIce.b);
    float farLight = smoothstep(-3.8, 3.2, surface.y - farIce.b);
    float inlet = max(1.0 - nearIce.a, (1.0 - farIce.a) * 0.68);
    vec3 scatter = vec3(0.28, 0.58, 0.73) * nearLight * cloud * cloud;
    scatter += vec3(0.013, 0.29, 0.45) * farLight * (0.46 + inlet + edge);
    return scatter * exp(-vec3(3.3, 1.7, 1.05) * thickness);
}

// Thin air wedges can return different colours at different view angles.
// Below the critical angle, approximate interference at three wavelengths
// using the round trip through a submicron gap (all lengths in nanometres).
vec3 fractureColour(vec2 p, vec2 strike, float cosine, float seed) {
    float transmitted = sqrt(max(0.0, 1.0 - 1.31 * 1.31 * (1.0 - cosine * cosine)));
    // Keep the wedge in the crystal's local coordinates. Deriving its phase
    // from the packed fracture orientation would amplify quantisation noise.
    float wedge = dot(p, vec2(2.4, -1.7)) + 1.8 * seed;
    float thickness = 475.0 + 230.0 * sin(wedge * TAU);
    vec3 phase = TAU * (2.0 * thickness * transmitted) / vec3(645.0, 535.0, 455.0);
    vec3 colour = 0.5 - 0.5 * cos(phase);
    float thin = smoothstep(0.43, 0.92, abs(dot(strike, crystalAxis)));
    // Average some of the spectral contrast over a rough fracture face.
    vec3 sheen = mix(vec3(0.5), colour, 0.67);
    return sheen * thin * smoothstep(0.65, 0.78, cosine);
}

// R is the height of a gas dome, G the optical depth of a brine pocket.
// BA store air fracture coverage and coverage-weighted orientation. Each
// slice follows the refracted ray, keeping the near and buried features
// stationary in the ice when the camera moves.
vec3 iceInterior(vec3 ice, vec3 ray, vec3 key, float seed, float thickness, float cloud, float pixel) {
    // Skip layers that have faded out at wide zoom or on thin, steep walls.
    float focus = 1.0 - smoothstep(0.025, 0.175, pixel);
    float strength = smoothstep(0.06, 0.41, thickness) * focus;
    if (strength <= 0.0)
        return ice;

    mat2 basis = mat2(crystalAxis, vec2(-crystalAxis.y, crystalAxis.x));
    // Gently bend the bands and interrupt them where the slab clears.
    vec2 p = basis * point.xz + seed * vec2(19.2, 31.4);
    p += 0.58 * sin(p.yx * 0.19) + 0.22 * sin(p * 0.36);
    vec2 offset = basis * ray.xz * thickness;
    vec2 upper = (p + 0.61 * offset) * 0.034;
    vec2 middle = (p + 1.45 * offset) * 0.023;
    vec2 lower = (p + 3.1 * offset) * 0.047 + 0.5;

    // Use the surface footprint computed before branching. Deeper inclusions
    // occupy less space and become indistinct before the nearer ones.
    float texels = float(textureSize(inclusions, 0).x);
    float lod = log2(max(1.0, pixel * texels));
    float upperLod = lod + log2(0.034);
    float lowerLod = lod + log2(0.047);
    vec4 shallow = textureLod(inclusions, upper, upperLod);
    vec4 sheet = textureLod(inclusions, middle, lod + log2(0.023));
    vec4 buried = textureLod(inclusions, lower, lowerLod);
    float clarity = 1.0 - 0.72 * cloud;

    // Closely spaced salinity gradients give a channel a dark side and a bright side.
    vec2 sun = basis * key.xz;
    vec2 delta = sun * (2.35 / texels);
    float vein = buried.g - textureLod(inclusions, lower + delta, lowerLod).g;
    ice *= 1.0 - strength * clarity * (0.45 * buried.g + 0.28 * shallow.g);
    float caustic = max(0.0, vein) + min(0.0, vein) * 0.17;
    ice += vec3(0.27, 0.65, 0.78) * (0.69 * caustic + 0.10 * buried.r) * clarity * strength;

    // Air-filled fractures turn silver at the critical angle for ice to air.
    // Give the interface some roughness to keep the transition continuous.
    float angle = TAU * sheet.a / max(0.001, sheet.b);
    vec2 strike = vec2(cos(angle), sin(angle));
    vec3 normal = normalize(vec3(strike.x, 0.78, strike.y));
    vec2 view = basis * ray.xz;
    vec3 incident = vec3(view.x, ray.y, view.y);
    float cosine = abs(dot(incident, normal));
    float mirror = 1.0 - smoothstep(0.55, 0.73, cosine);
    vec3 reflected = reflect(incident, normal);
    float sky = smoothstep(-0.78, 0.45, reflected.y);
    float sheetLight = mirror * (0.12 + 1.65 * sky);
    ice *= 1.0 - 0.43 * sheet.b * strength;
    ice += vec3(0.56, 0.88, 1.0) * sheet.b * sheetLight * strength * clarity;

    float film = sheet.b * strength * clarity * (1.0 - smoothstep(0.045, 0.11, pixel));
    if (film > 0.0 && cosine > 0.65)
        ice += fractureColour(middle, strike, cosine, seed) * film * vec3(0.69, 0.54, 0.61);

    // In a spherical cavity the outermost rays are reflected internally.
    // Preserve the clear centre and pick out the sunward lip.
    float dome = shallow.r;
    float lip = smoothstep(0.16, 0.48, dome) * (1.0 - smoothstep(0.66, 0.87, dome));
    vec2 highlight = upper + delta - view * (1.2 / texels);
    float spark = dome - textureLod(inclusions, highlight, upperLod).r;
    float band = smoothstep(0.14, 0.60, cloud);
    float glint = max(0.0, spark) * smoothstep(0.42, 0.84, dome);
    float gas = strength * (0.34 + band * 0.72) * (1.0 - 0.43 * cloud);
    ice *= 1.0 - gas * (0.72 * smoothstep(0.55, 0.95, dome) + 0.37 * max(0.0, -spark));
    ice += vec3(0.70, 0.91, 1.0) * (0.23 * lip + 1.62 * glint) * gas;
    return max(ice, vec3(0.0));
}

void fragment() {
    vec3 n = normalize(vec3(NORMAL.x, NORMAL.z, -NORMAL.y));
    vec3 eye = normalize(vec3(-VERTEX.x, -VERTEX.z, VERTEX.y));
    vec3 key = normalize(vec3(-0.55, 0.69, -0.61));
    float face = max(0.0, dot(n, key));
    float grazing = pow(1.0 - clamp(dot(n, eye), 0.0, 1.0), 2.5);
    float seed = UV2.y;
    float rim = COLOR.g;
    float exposure = COLOR.a;
    // Entering ice from seawater. Fade out the transmitted image near
    // total reflection, where refract returns a zero vector.
    float entry = smoothstep(0.212, 0.32, dot(n, eye));
    vec3 ray = normalize(mix(-eye, refract(-eye, n, 1.34 / 1.31), entry));
    vec3 inside = point + ray * COLOR.r * 2.2;
    vec2 p = point.xz + vec2(0.21, -0.28) * point.y;
    float frost = texture(detailNoise, p * 0.093).r;
    float grain = texture(detailNoise, p * 0.018).r;
    float fog = texture(detailNoise, (inside.xz + inside.y * vec2(0.4, -0.33)) * 0.0031).r;
    float depth = smoothstep(5.0, 43.0, 15.0 - height);
    float drift = TIME * layerAnimateSpeed;
    vec4 relief = sampleIce(point.xz, 0.0);
    float visibility = smoothstep(-1.4, 1.2, point.y - relief.b);
    float shelter = sampleIce(point.xz, 3.7).a;
    float pixel = max(fwidth(point.x), fwidth(point.z));
    vec2 viewSlope = eye.xz / max(0.01, eye.y);
    float pathToCell = min(18.0, 15.0 - height);
    IceLight rays = sampleIceLight(point.xz, height, viewSlope, pathToCell, log2(max(1.0, 4.0 * pixel)), drift);
    float beam = rays.beam;
    float skylight = 0.29 + 0.71 * visibility;
    float openness = 1.0 - shelter;
    vec3 scattered;
    float edge;
    float opacity = 1.0;
    vec3 ice;
    if (UV2.x > 1.5) {
        // Strata continue down the sides of the cut. The red channel encodes
        // thickness and blue separates the eroded faces from the upper crust.
        float wall = COLOR.b;
        float strata = inside.y + 0.71 * fog + sin(inside.x * 0.14 + inside.z * 0.18);
        float layers = texture(detailNoise, vec2(strata * 0.018, dot(inside.xz, vec2(0.002, 0.003)))).r;
        float vein = texture(detailNoise, (inside.xz + inside.y * 0.28) * 0.0025 + seed).r;
        float crack = 1.0 - smoothstep(0.003, 0.021, abs(vein + 0.064 * grain - 0.53));
        float milk = 0.22 + 0.22 * fog + 0.19 * layers + 0.09 * grain;
        vec2 q = mat2(crystalAxis, vec2(-crystalAxis.y, crystalAxis.x)) * p;
        float lamina = texture(detailNoise, q * vec2(0.034, 0.00083) + fog * 0.008).r;
        float hair = abs(texture(detailNoise, q * vec2(0.0029, 0.00036) + grain * 0.0008).r - 0.5);
        float split = 1.0 - smoothstep(0.002, 0.014, hair);
        float footprint = max(fwidth(p.x), fwidth(p.y));
        vec2 frostFan = frostLayer((p + 0.24 * grain) * 0.095, footprint * 0.095);
        float deposit = smoothstep(0.43, 0.72, fog + grain * 0.12);
        milk += 0.12 * (lamina - 0.45) + 0.095 * (seed - 0.5);
        // Looking obliquely through a dense vein increases the optical path.
        // Thinner shelves admit the blue-green light coming from the channel.
        float edgeLight = 1.0 - sampleIce(point.xz + ray.xz * 1.8, 2.5).a;
        edge = clamp(0.84 * rim + 0.58 * edgeLight + 0.33 * openness, 0.0, 1.0);
        opacity = 1.0 - 0.25 * entry * edge * (1.0 - wall) * (1.0 - grazing);
        float column = max(0.08, COLOR.r + 0.41 * wall - 0.46 * edge);
        float path = column * (1.0 + 0.57 * grazing + 0.54 * milk);
        vec3 transmitted = exp(-vec3(4.6, 1.73, 0.96) * path);
        vec3 core = mix(vec3(0.002, 0.020, 0.066), vec3(0.011, 0.149, 0.27), openness);
        ice = core * (0.40 + 0.65 * fog) + transmitted * vec3(0.12, 0.39, 0.47) * (0.29 + 0.83 * edge);
        ice += vec3(0.29, 0.57, 0.76) * milk * milk * (0.14 + 0.47 * face) * (0.48 + layers);
        ice *= 0.57 + 0.28 * grain + 0.21 * frost + 0.32 * lamina;
        ice += vec3(0.42, 0.82, 0.96) * (crack * 0.17 * grain + 0.23 * rim + 0.11 * grazing);
        ice += vec3(0.21, 0.44, 0.55) * (0.15 * split + 0.21 * frostFan.x * deposit) * (1.0 - wall);
        float cloud = smoothstep(0.40, 0.76, milk + 0.44 * (fog - 0.5));
        scattered = diffuseIce(point, key.xz, cloud, column, edge);
        ice *= 0.69 + 0.27 * cloud;
        ice = iceInterior(ice, ray, key, seed, column * (1.0 - wall) * entry, cloud, pixel);
        ice *= 1.0 - wall * (0.54 - 0.21 * layers);
    } else {
        // The projected relief approximates light passing through overlapping
        // plates. The outer faces also transmit the colour drawn beneath them.
        float gap = clamp(point.y - relief.r, 0.0, 6.0);
        vec2 under = point.xz + ray.xz * (0.65 + 0.72 * gap);
        vec4 lower = sampleIce(under, 0.45);
        float contact = smoothstep(-7.0, 1.5, lower.r - point.y) * lower.a;
        float backing = 0.26 + 0.74 * smoothstep(-2.0, 0.5, lower.r - lower.b);
        vec3 substrate = mix(vec3(0.004, 0.039, 0.088), vec3(0.056, 0.21, 0.32), contact * backing);
        float detail;
        if (UV2.x < 0.5) {
            float radius = COLOR.b;
            float bands = radius * (11.0 + radius * 4.0) + 0.18 * grain;
            float lines = 1.0 - smoothstep(0.01, 0.12 + fwidth(bands), abs(fract(bands) - 0.5));
            detail = lines * (1.0 - smoothstep(0.11, 0.51, fwidth(bands))) * 0.24;
        } else {
            detail = 0.19 * (1.0 - abs(UV.y));
        }

        float frostiness = clamp(0.51 * fog + 0.54 * seed + 0.24 * grazing, 0.0, 1.0);
        ice = mix(vec3(0.013, 0.13, 0.21), vec3(0.33, 0.68, 0.82), frostiness);
        ice *= (0.16 + 0.92 * face) * (0.35 + grain * 0.65 + frost * 0.38);
        float clarity = (1.0 - rim) * (1.0 - 0.75 * frostiness) * (UV2.x < 0.5 ? 0.86 : 0.55);
        opacity = 1.0 - entry * clarity * (1.0 - 0.53 * grazing);
        ice = mix(ice, substrate, 0.68 * entry * clarity);
        edge = clamp(0.66 * rim + 0.23 * grazing + 0.11, 0.0, 1.0);
        scattered = diffuseIce(point, key.xz, frostiness, 0.33 * COLOR.r, edge) * 0.29;
        if (UV2.x < 0.5) {
            ice = iceInterior(ice, ray, key, seed, COLOR.r * 0.41 * entry, frostiness, pixel);
        }
        ice += vec3(0.49, 0.87, 0.98) * (0.43 * rim + detail * (0.22 + fog) + 0.20 * grazing) * (0.25 + grain);
    }

    // Leave light in shallow fractures, then lose red and green rapidly below
    // the shelf. Bright rims are limited to exposed facets facing the light.
    float glint = pow(max(0.0, dot(n, normalize(eye + key))), 61.0);
    float sun = (0.30 + 1.52 * beam) * skylight;
    WaterLight light = sampleWaterLight(point.xz, 0.18 + 0.72 * depth, TIME);
    ice *= (0.15 + 0.21 * beam + sun) * exposure;
    ice += scattered * (0.11 + 0.96 * beam) * (0.55 + 0.50 * grain + 0.41 * fog) * exposure;
    ice += vec3(0.042, 0.57, 0.53) * edge * beam * (face + 0.54) * visibility * exposure;
    ice += vec3(0.51, 0.85, 0.99) * glint * (0.19 + frost) * sun * exposure;

    // Only exposed crystal edges return a narrow specular highlight.
    // Follow the half-vector so a glint moves with the observer. Fade
    // unresolved tips before they can flash from pixel to pixel.
    if (UV2.x < 1.5) {
        float polish = smoothstep(0.31, 0.65, grain + 0.24 * (frost - 0.5));
        float resolved = 1.0 - smoothstep(0.05, 0.22, pixel);
        float flash = pow(glint, 3.8) * polish * smoothstep(0.05, 0.73, rim);
        ice += vec3(2.15, 2.62, 2.91) * flash * resolved * sun * exposure;
    }

    // Small pockets of trapped gas catch glancing light, mainly in hazy bands.
    float pocket = smoothstep(0.755, 0.94, frost + 0.24 * (grain - 0.5));
    ice += vec3(0.14, 0.32, 0.37) * pocket * sun * fog * exposure;
    // Concentrated sunlight falls across lit facets and disappears in deep cuts.
    ice += vec3(0.52, 1.17, 1.32) * rays.focus * (0.29 + face) * skylight * exposure;
    ice *= exp(-vec3(2.39, 1.76, 1.16) * depth) * light.transmission;
    vec3 deep = vec3(0.0007, 0.008, 0.026) + vec3(0.003, 0.042, 0.11) * beam * openness;
    ice = mix(ice, deep, depth * depth);
    ice += vec3(0.031, 0.30, 0.4) * rays.scatter * light.transmission;
    vec2 uv = point.xz * 0.001 + TIME * layerAnimateSpeed * vec2(0.001, -0.002);
    ALPHA = opacity;
    ALBEDO = applyWaterHaze(ice, exposure, uv, uv.yx, vec2(grain, frost));
}
