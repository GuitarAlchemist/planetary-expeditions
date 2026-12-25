#version 450
// Stands the dust devil's card on its foot and turns it to the eye. The six corners never change on the CPU side.
#include "../terrain-contract.glsl"
#include "dust-devil.glsl"
layout(location = ATTR_POSITION) in vec3 inFoot; // on the measured ground, world metres
layout(location = ATTR_NORMAL) in vec3 inCorner; // -1 or 1 across, 0 or 1 up, unused
layout(location = ATTR_COLOR) in vec3 inWhen;    // simulated second, seed, unused
layout(location = 0) out vec3 outCard;           // metres across, metres up, presence
layout(location = 1) flat out vec4 outMoment;    // second, seed, card's direction across: world x and z
void main()
{
    mat4 rows = transpose(pc.ViewProjection);
#ifdef WEATHER_MOVING_DUST
    // Only this veil draw uses these translation/viewport scalars; the normal sun/draw constants are restored after it.
    vec3 foot = vec3(pc.LightX.w, pc.LightY.w, pc.LightDepth.w);
    vec2 level = fromEye(rows[0], rows[1], rows[3], foot).xz;
#else
    vec2 level = fromEye(rows[0], rows[1], rows[3], inFoot).xz;
#endif
    float shown = presence(level);
#ifdef WEATHER_MOVING_DUST
    shown *= pc.Viewport.y; // continuous fade before/after the passing column
#endif
    if (shown <= 0.0)
    {
        // Too close: every corner outside the view, so nothing is drawn and no direction is needed.
        outCard = vec3(0.0);
        outMoment = vec4(0.0);
        gl_Position = vec4(2.0, 2.0, 2.0, 1.0);
        return;
    }

    vec2 across = cardAcross(level);
    vec2 meters = cardMeters(inCorner.xy);
    outCard = vec3(meters, shown);
#ifdef WEATHER_MOVING_DUST
    outMoment = vec4(pc.Viewport.x, inWhen.y, across);
    gl_Position = pc.ViewProjection * vec4(cardPlace(foot, across, meters), 1.0);
#else
    outMoment = vec4(inWhen.xy, across);
    gl_Position = pc.ViewProjection * vec4(cardPlace(inFoot, across, meters), 1.0);
#endif
}
