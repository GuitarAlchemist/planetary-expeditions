// Local Ingenuity part pose, one instance per draw. Same transform for shadow and visible pass.
layout(location = 3) in vec4 flightPositionAngle;
vec3 rotateFlight(vec3 p)
{
    float c = cos(flightPositionAngle.w), s = sin(flightPositionAngle.w);
    return vec3(c*p.x + s*p.z, p.y, -s*p.x + c*p.z);
}
vec3 placeFlight(vec3 p) { return flightPositionAngle.xyz + rotateFlight(p); }
