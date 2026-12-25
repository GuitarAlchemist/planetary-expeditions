using System.Numerics;

namespace PlanetaryExpeditions;

/// <summary>Diagnostic IDs are written only to the existing colour lane of the fixed large pieces.
/// The geometry and vertex ABI are untouched. Negative sentinels cannot collide with terrain colours.</summary>
internal static class RockPieceIdMask
{
    public static void Apply(List<Vertex> mesh,IReadOnlyList<ClusteredRocks.RockPieceRange> ranges)
    {
        var seen=new HashSet<int>();
        var previousEnd=0;
        foreach(var range in ranges)
        {
            if(range.Id is <1 or >36 || !seen.Add(range.Id) || range.FirstVertex<previousEnd ||
               range.FirstVertex%3!=0 || range.VertexCount<=0 || range.VertexCount%3!=0 ||
               range.FirstVertex>mesh.Count-range.VertexCount)
                throw new InvalidDataException("Invalid fixed-rock identity range.");
            previousEnd=range.FirstVertex+range.VertexCount;
        }
        // Validate all ranges before altering anything, even in a malformed diagnostic run.
        foreach(var range in ranges)
            for(var i=range.FirstVertex;i<range.FirstVertex+range.VertexCount;i++)
                mesh[i]=mesh[i] with { Color=new Vector3(-2,range.Id,-2) };
    }

    // Little-endian records: uint/int piece ID then 9 float32 world positions.
    // A separate CPU ray consumer can identify the visible physical triangle independently.
    public static void Export(string path,List<Vertex> mesh,IReadOnlyList<ClusteredRocks.RockPieceRange> ranges)
    {
        using var data=new BinaryWriter(new FileStream(path,FileMode.CreateNew,FileAccess.Write));
        foreach(var range in ranges)
            for(var i=range.FirstVertex;i<range.FirstVertex+range.VertexCount;i+=3)
            {
                data.Write(range.Id);
                for(var j=0;j<3;j++)
                {
                    var p=mesh[i+j].Position;
                    data.Write(p.X);data.Write(p.Y);data.Write(p.Z);
                }
            }
    }
}
