// The air of a real place that is not at Jezero's height. Included after mars-atmosphere.glsl, which has the sky and the dust.
// The same dust as at Jezero, thinner by 63% every 11 km up, summed along the straight line from the eye. The frame touches
// Mars at its origin and the ground curves away below. The amounts are assumed there, and so they are here.
const float placeMarsRadiusMeters = 3396190.0;
const float placeJezeroElevation = -2569.83;

// Ground of the place is marked by normals longer than 1; the rest of the scene keeps the air of Jezero.
vec3 throughPlaceAir(vec3 litGround, vec3 toSun)
{
    if (dot(vNormal, vNormal) < 6.0) return throughAir(litGround, toSun);
    vec3 ray = viewRay(gl_FragCoord.xy / pc.Viewport);
    float meters = length(ray) / gl_FragCoord.w; // 1 / w is the forward depth in metres
    vec3 direction = normalize(ray);
    vec3 eye = vPos - direction * meters;
    vec2 h = vec2(eye.y, vPos.y) + vec2(dot(eye.xz, eye.xz), dot(vPos.xz, vPos.xz)) / (2.0 * (placeMarsRadiusMeters + PLACE_ORIGIN_ELEVATION)) + PLACE_ORIGIN_ELEVATION;
    float x = (h.y - h.x) / dustScaleHeightMeters;
    float mean = abs(x) < 1e-3 ? 1.0 - 0.5 * x : (1.0 - exp(-x)) / x;
    float left = exp(-extinctionPerMeter * exp((placeJezeroElevation - h.x) / dustScaleHeightMeters) * mean * meters);
    return litGround * left + dustySky(direction, toSun) * (1.0 - left);
}
