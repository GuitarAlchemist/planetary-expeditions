// Dust in Mars's air, as the eye sees it: the sky, and the same light added in front of distant ground.
// One function gives the light of the sky in a direction. The sky shows it as it is; ground fades towards it with
// distance, so far hills meet the sky without a line. Both take the sun from the same push constant as the shadows.
// All light here is linear RGB, relative to white = 1. The amounts are chosen to look right, not measured.
// The sky colors and sun elevations used below come from DaySkyGradient.cs, pasted in just before this file.

// How much dust: 0.5 is an assumed ordinary day, seen straight up (optical depth, no unit). Thinned out evenly with
// height over 11 km, it takes away this much light per metre. After 1 km 96% of the ground's light is left, after 10 km 63%.
const float dustOpticalDepth = 0.5;
const float dustScaleHeightMeters = 11000.0;
const float extinctionPerMeter = dustOpticalDepth / dustScaleHeightMeters;

// Dust sends light mostly forward, and blue stays closer to the sun's direction than red: NASA's explanation of the
// blue sunset. 0 would be even in all directions, 1 straight on. Red, green, blue; the spread between them is assumed.
const vec3 forwardness = vec3(0.76, 0.79, 0.82);
const vec3 aureoleLight = vec3(0.92, 0.96, 1.0); // right at the sun, before the colors part

// The sky's own pass draws a square from 0 to 1 and says so with a 1 x 1 viewport; labels use the window's size.
bool isSkyPass() { return pc.Viewport == vec2(1.0); }

// The direction from the eye through a place on screen (0 to 1, from the top left), as long as 1 m of forward depth.
// The first rows of the matrix are the eye's right and down, scaled by the field of view; the last one is forward.
vec3 viewRay(vec2 screen)
{
    mat4 rows = transpose(pc.ViewProjection);
    vec2 ndc = screen * 2.0 - 1.0;
    return rows[3].xyz + ndc.x * rows[0].xyz / dot(rows[0].xyz, rows[0].xyz)
                       + ndc.y * rows[1].xyz / dot(rows[1].xyz, rows[1].xyz);
}

// Henyey-Greenstein's curve for how light scatters at an angle, scaled to 1 for blue straight towards the sun.
vec3 aroundSun(float cosAngle)
{
    vec3 g = forwardness;
    vec3 curve = (1.0 - g * g) / pow(1.0 + g * g - 2.0 * g * cosAngle, vec3(1.5));
    return curve * (1.0 - g.b) * (1.0 - g.b) / (1.0 + g.b);
}

// The light of the dusty sky in a direction. toSun and direction have length 1; y is up.
vec3 dustySky(vec3 direction, vec3 toSun)
{
    float sunDegrees = degrees(asin(clamp(toSun.y, -1.0, 1.0)));
    float day = smoothstep(duskDegrees, dayDegrees, sunDegrees);
    float night = 1.0 - smoothstep(nightDegrees, duskDegrees, sunDegrees);
    vec3 horizon = mix(mix(duskHorizon, dayHorizon, day), nightHorizon, night);
    vec3 upper = mix(mix(duskUpper, dayUpper, day), nightUpper, night);
    vec3 sky = mix(horizon, upper, smoothstep(0.0, sin(radians(40.0)), direction.y)); // below the horizon: its color

    // The glow is strongest with the sun low, and goes out with the dusk after it has set.
    float low = 1.0 - smoothstep(5.0, 25.0, sunDegrees);
    float strength = mix(0.35, 0.9, low) * (1.0 - night);
    vec3 glow = strength * aroundSun(dot(direction, toSun));
    return sky * (1.0 - glow.b) + aureoleLight * glow;
}

// Lit ground seen through the air between. It changes only the light that arrives: the ground's own color, slope,
// sunlight and shadow are settled before.
vec3 throughAir(vec3 litGround, vec3 toSun)
{
    vec3 ray = viewRay(gl_FragCoord.xy / pc.Viewport);
    float meters = length(ray) / gl_FragCoord.w; // 1 / w is the forward depth in metres
    float left = exp(-extinctionPerMeter * meters);
    return litGround * left + dustySky(normalize(ray), toSun) * (1.0 - left);
}
