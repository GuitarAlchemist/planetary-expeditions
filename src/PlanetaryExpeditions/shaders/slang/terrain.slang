// terrain.vert, terrain.frag and its moon variant in Slang. Opt-in: the app reads the GLSL unless PLANETARY_SLANG_TERRAIN=1.
// The build compiles one SPIR-V file per entry point when it is given a slangc (see SlangShaders.targets).
module terrain;
import terrain_contract;
import ground_detail;
import moon_ground;

[shader("vertex")]
TerrainVaryings terrainVertex(TerrainVertexInput corner)
{
    TerrainVaryings o;
    // Labels use pixel coordinates measured from the top-left corner.
    if (isLabelVertex(corner.Normal))
        o.ClipPosition = float4(corner.Position.xy / pc.Viewport * 2.0 - 1.0, 0.0, 1.0);
    else // The contract declares the matrix row_major, as C# stores it: the vector goes on the left.
        o.ClipPosition = mul(float4(corner.Position, 1.0), pc.ViewProjection);
    o.Position = corner.Position;
    o.Normal = corner.Normal;
    o.Color = corner.Color;
    return o;
}

// How much of the sun reaches the point: 0 in full shadow, softened over 3 x 3 texels.
float sunlight(float3 position)
{
    float4 p = float4(position, 1.0);
    // The same sun-space coordinates as shadow.vert; past the map's depth: lit.
    float3 at = float3(float2(dot(pc.LightX, p), dot(pc.LightY, p)) * 0.5 + 0.5, min(dot(pc.LightDepth, p), 1.0));
    uint width, height;
    shadowMap.GetDimensions(width, height);
    float2 texel = 1.0 / float2(width, height);
    float lit = 0.0;
    for (int x = -1; x <= 1; x++)
        for (int y = -1; y <= 1; y++)
            lit += shadowMap.SampleCmp(at.xy + float2(x, y) * texel, at.z);
    return lit / 9.0;
}

// The airless lighting shared by every variant. Detail is chosen at compile time: no branch is left in the SPIR-V.
float4 shadeAirless<Detail : IGroundDetail>(TerrainVaryings point)
{
    if (isLabelVertex(point.Normal)) return float4(point.Color, 1.0);

    float3 n = normalize(point.Normal);
    float3 material = point.Color;
    Detail.apply(point.Position, n, material);
    float3 toSun = -normalize(pc.LightDepth.xyz); // depth grows away from the sun
    // Facing the sun and not being blocked are separate: multiply the two factors.
    float sun = max(dot(n, toSun), 0.0) * sunlight(point.Position);
    float sky = 0.5 + 0.5 * n.y;
    return float4(material * (0.05 + 0.10 * sky + 1.1 * sun), 1.0);
}

[shader("fragment")]
float4 terrainFragment(TerrainVaryings point) : SV_Target0 { return shadeAirless<PlainGround>(point); }

[shader("fragment")]
float4 moonFragment(TerrainVaryings point) : SV_Target0 { return shadeAirless<MoonGround>(point); }
