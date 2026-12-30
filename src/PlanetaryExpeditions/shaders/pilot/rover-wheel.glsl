// A wheel of the rover turns on its axle before anything else happens to it. AXLE, MIDDLES and the two names come before.
// The mesh is one piece in the scene's axes, so the wheel turns around its own middle there.
// RockToneGain holds 16 * wheel + 8 + angle: only the ground's rocks read it otherwise.
vec3 wheelRolled(vec3 v)
{
    float angle = mod(pc.RockToneGain, 16.0) - 8.0; // radians, forward
    return v * cos(angle) + cross(AXLE, v) * sin(angle) + AXLE * dot(AXLE, v) * (1.0 - cos(angle));
}

vec3 wheelPosition()
{
    vec3 middle = MIDDLES[int(pc.RockToneGain / 16.0)];
    return middle + wheelRolled(WHEEL_POSITION - middle);
}

vec3 wheelNormal() { return wheelRolled(WHEEL_NORMAL); }
