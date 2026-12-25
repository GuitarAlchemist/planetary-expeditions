// Opt-in visual-only world tilt, shared by body, both rotors, normals and both render passes.
layout(location = 3) in vec4 flightPositionAngle;
layout(location = 4) in vec4 flightLean;
vec3 rotateFlight(vec3 p)
{
    float c = cos(flightPositionAngle.w), s = sin(flightPositionAngle.w);
    vec3 yawed=vec3(c*p.x + s*p.z, p.y, -s*p.x + c*p.z);
    vec3 q=flightLean.xyz;
    return yawed + 2.0*cross(q, cross(q,yawed) + flightLean.w*yawed);
}
vec3 placeFlight(vec3 p) { return flightPositionAngle.xyz + rotateFlight(p); }
