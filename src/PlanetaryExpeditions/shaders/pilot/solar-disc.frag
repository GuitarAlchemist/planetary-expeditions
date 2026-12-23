#version 450
// The sun's own light, added to the sky already drawn. No glow, flare or enlarged edge: haze belongs to the sky.
layout(location = 0) in vec2 disk;          // in solar radii: the disc is where the length is at most 1
layout(location = 1) in float aboveHorizon; // negative where the planet hides the sun
layout(location = 2) flat in float light;   // linear, 1 = white
layout(location = 0) out vec4 emission;

void main()
{
    // The disc is a few pixels wide, so its edge needs the share of each pixel it covers.
    vec2 diskX = dFdx(disk), diskY = dFdy(disk);
    float horizonX = dFdx(aboveHorizon), horizonY = dFdy(aboveHorizon);
    const int side = 4;
    int covered = 0;
    for (int i = 0; i < side; i++)
        for (int j = 0; j < side; j++)
        {
            vec2 offset = (vec2(i, j) + 0.5) / float(side) - 0.5;
            vec2 place = disk + offset.x * diskX + offset.y * diskY;
            float height = aboveHorizon + offset.x * horizonX + offset.y * horizonY;
            if (dot(place, place) <= 1.0 && height >= 0.0) covered++;
        }

    // Cut at white before the share is applied. The other way round, the real brightness would fill every pixel the
    // edge touches and make the disc look wider than it is.
    emission = vec4(vec3(min(light, 1.0) * float(covered) / float(side * side)), 0.0);
}
