using System.Globalization;
using System.Numerics;

namespace PlanetaryExpeditions;

/// <summary>Isolated visual study using static NASA meshes baked to the existing terrain vertex contract.</summary>
internal sealed partial class RobotPilot
{
    private const float Separation = 3.9f;
    private const float HelicopterScale = 1.08f;
    private readonly Vertex[] roverBody;
    private readonly Vertex[] wheels;
    private readonly Vertex[][] heliBody;
    private readonly Vertex[][] rotors;
    private readonly Pose rover, parkedHeli;
    private readonly bool roverVisible, heliVisible;
    private readonly Vector3[] wheelContacts; // in the rover's own axes
    internal Vector3? CinemaAnchor => roverVisible ? rover.Position : null;
    internal Vector3? IngenuityAnchor => heliVisible ? parkedHeli.Position : null;
    internal bool RoverVisible=>roverVisible;
    internal int RoverBodyVertexCount=>roverBody.Length;
    internal Dictionary<ExploreAction,ExploreThumbnail> ExplorePortraits() => new()
    {
        [ExploreAction.Rover] = ExploreThumbnail.Robot(roverBody.Concat(wheels)),
        [ExploreAction.Drone] = ExploreThumbnail.Robot(heliBody.Concat(rotors).SelectMany(mesh=>mesh))
    };

    private readonly record struct Pose(Vector3 Position, Matrix4x4 Basis)
    {
        public Vector3 Place(Vector3 local) => Position + Vector3.TransformNormal(local, Basis);
    }

    public RobotPilot(string assets, Stage stage)
    {
        Vertex[] Load(string key)
        {
            var path = Path.Combine(assets, key + ".f32");
            var info = new FileInfo(path);
            const int BytesPerTriangle = 3 * 9 * sizeof(float);
            if (info.Length is <= 0 or > 32_000_000 || info.Length % BytesPerTriangle != 0)
                throw new InvalidDataException($"Invalid triangle stream: {key}");
            using var reader = new BinaryReader(File.OpenRead(path));
            Vector3 Vec() => new(reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle());
            var output = new Vertex[info.Length / (9 * sizeof(float))];
            for (int i = 0; i < output.Length; i++)
                output[i] = new Vertex(Vec(), Vec(), Vec());
            // In this renderer a zero normal means screen-space label, not unshaded geometry.
            for (int i=0; i<output.Length; i+=3)
            {
                if (output[i].Normal.LengthSquared() > 1e-12f && output[i+1].Normal.LengthSquared() > 1e-12f
                    && output[i+2].Normal.LengthSquared() > 1e-12f) continue;
                var face = Vector3.Cross(output[i+1].Position-output[i].Position,output[i+2].Position-output[i].Position);
                var repaired = face.LengthSquared() > 1e-12f ? Vector3.Normalize(face) : Vector3.UnitY;
                for(int j=i;j<i+3;j++)
                    if (output[j].Normal.LengthSquared()<=1e-12f) output[j]=output[j] with { Normal=repaired };
                Console.WriteLine($"Repaired invalid mesh normal in {key} triangle {i/3}.");
            }
            return output;
        }

        roverVisible = Environment.GetEnvironmentVariable("PLANETARY_ROVER_VISIBLE") != "0";
        heliVisible = Environment.GetEnvironmentVariable("PLANETARY_HELI_VISIBLE") != "0";
        roverBody = Load("perseverance-body");
        wheels = Load("perseverance-wheels");
        var legs = Enumerable.Range(1, 4).Select(i => Load($"ingenuity-leg_{i:00}")).ToArray();
        heliBody = [Load("ingenuity-body"), ..legs];
        rotors = [Load("ingenuity-rotors_01"), Load("ingenuity-rotors_02")];

        // The six lowest tread points are clustered by side and axle.
        wheelContacts = (from side in new[]{-1,1}
                             from axle in new[]{-1,0,1}
                             select wheels.Where(v => Math.Sign(v.Position.X) == side
                                 && (v.Position.Z < -0.55f ? -1 : v.Position.Z > 0.5f ? 1 : 0) == axle)
                                 .MinBy(v => v.Position.Y).Position).ToArray();
        var feet = legs.Select(leg => leg.MinBy(v => v.Position.Y).Position * HelicopterScale).ToArray();
        var ground = stage.Ground ?? throw new InvalidOperationException("Robot proof needs measured ground.");
        // Illustrative layout, not registered WATSON telemetry. The two origin points are 3.9 m apart.
        rover = Grounded(new Vector3(-2.2f, 0, 3.4f), wheelContacts, ground, "ROVER");
        parkedHeli = Grounded(new Vector3(-2.2f + Separation, 0, 3.4f), feet, ground, "HELICOPTER");
        Console.WriteLine($"ROBOTS {roverBody.Length / 3 + wheels.Length / 3} rover triangles; {heliBody.Concat(rotors).Sum(v=>v.Length) / 3} helicopter triangles");
    }

    private static Pose Grounded(Vector3 anchor, Vector3[] points, Func<float,float,float?> ground, string label)
    {
        float Height(float x, float z) => ground(x, -z)
            ?? throw new InvalidDataException("Missing measured terrain at robot support.");
        const float SampleDistance = 0.7f;
        float dx = (Height(anchor.X + SampleDistance, anchor.Z) - Height(anchor.X - SampleDistance, anchor.Z)) / (2 * SampleDistance);
        float dz = (Height(anchor.X, anchor.Z + SampleDistance) - Height(anchor.X, anchor.Z - SampleDistance)) / (2 * SampleDistance);
        var up = Vector3.Normalize(new(-dx, 1, -dz));
        var right = Vector3.Normalize(Vector3.Cross(up, Vector3.UnitZ));
        var fore = Vector3.Normalize(Vector3.Cross(right, up));
        var pose = new Pose(anchor, new Matrix4x4(right.X,right.Y,right.Z,0,up.X,up.Y,up.Z,0,fore.X,fore.Y,fore.Z,0,0,0,0,1));
        var offsets = points.Select(point =>
        {
            var p = pose.Place(point);
            return Height(p.X, p.Z)-p.Y;
        }).ToArray();
        var max = offsets.Max();
        Console.WriteLine(FormattableString.Invariant($"{label} support clearance metres: {string.Join(",", offsets.Select(x => (max-x).ToString("F4",CultureInfo.InvariantCulture)))}"));
        if (max - offsets.Min() > 0.08f)
            throw new InvalidDataException("A sampled contact is more than 8 cm above the ground.");
        return pose with { Position = anchor with { Y = max }};
    }

    private static IEnumerable<Vertex> Place(Vertex[] geometry, Pose pose, float scale = 1f, float rotorYaw = 0f)
    {
        var rotation = Matrix4x4.CreateRotationY(rotorYaw);
        foreach (var v in geometry)
        {
            var local = Vector3.TransformNormal(v.Position * scale, rotation);
            var normal = Vector3.TransformNormal(Vector3.TransformNormal(v.Normal, rotation), pose.Basis);
            yield return new Vertex(pose.Place(local), normal, v.Color);
        }
    }

    public Vertex[] RoverMesh() => roverVisible ? [..Place(roverBody,rover), ..Place(wheels,rover)] : [];

    // Same parked pose and local vertices as the original wheels. The material
    // stream differs solely in the last three vertex words (UV and flat layer).
    public Vertex[] MaterialWheelsMesh(RoverWheelMaterials materials)
    {
        if(!roverVisible)return [];
        if(materials.Geometry.Length!=wheels.Length||!materials.Geometry.Zip(wheels).All(p=>
            p.First.Position==p.Second.Position&&p.First.Normal==p.Second.Normal))
            throw new InvalidDataException("Material wheels disagree with the actual parked wheel mesh.");
        return [..Place(materials.Geometry,rover)];
    }

    public Vertex[] MaterialBodyMesh(RoverBodyMaterials materials)
    {
        if(!roverVisible)return [];
        if(materials.Geometry.Length!=RoverBodyMaterials.BodyVertices||
            roverBody.Length<RoverBodyMaterials.FirstVertex+materials.Geometry.Length||
            !materials.Geometry.Zip(roverBody.Skip(RoverBodyMaterials.FirstVertex)).All(p=>
                p.First.Position==p.Second.Position&&p.First.Normal==p.Second.Normal))
            throw new InvalidDataException("Material Body disagrees with the actual parked body span.");
        return [..Place(materials.Geometry,rover)];
    }

    public Vertex[] MaterialMetalMesh(RoverMetalMaterials materials)
    {
        if(!roverVisible)return [];
        if(materials.Geometry.Length!=materials.MaterialSpans.Sum(s=>s.Vertices)||roverBody.Length!=RoverMetalMaterials.LegacyVertices)
            throw new InvalidDataException("Wrong material metal count.");
        foreach(var span in materials.MaterialSpans)
            for(int i=0;i<span.Vertices;i++)
            {
                var a=materials.Geometry[span.MaterialOffset+i];var b=roverBody[span.FirstVertex+i];
                if(a.Position!=b.Position||a.Normal!=b.Normal)throw new InvalidDataException("Metal material geometry disagrees with parked rover.");
            }
        return [..Place(materials.Geometry,rover)];
    }
    public Vertex[] HelicopterMesh(float seconds = 0, bool flight = false)
    {
        if (!heliVisible) return [];
        var pose = flight ? FlightPose(seconds) : parkedHeli;
        // A deliberately slowed, illustrative counter-rotation, not Ingenuity flight dynamics.
        float yaw = flight ? seconds * 5f : 0f;
        return [..heliBody.SelectMany(part => Place(part,pose,HelicopterScale)),
                ..Place(rotors[0],pose,HelicopterScale,yaw),
                ..Place(rotors[1],pose,HelicopterScale,-yaw)];
    }

    // Same 36-byte vertex ABI, but location 2 is (UV.x, UV.y, flat material layer) in this dedicated pass.
    public Vertex[] MaterialHelicopterMesh(string assets)
    {
        if (!heliVisible) return [];
        var streams=new[]{"body","leg_01","leg_02","leg_03","leg_04","rotors_01","rotors_02"};
        var mesh=new List<Vertex>();
        foreach(var stream in streams)
        {
            using var input=new BinaryReader(File.OpenRead(Path.Combine(assets,$"ingenuity-pbr-{stream}.f32")));
            if (input.BaseStream.Length<=0 || input.BaseStream.Length>2_000_000 || input.BaseStream.Length%(3*9*sizeof(float))!=0)
                throw new InvalidDataException("Malformed Ingenuity material geometry.");
            Vector3 Read()=>new(input.ReadSingle(),input.ReadSingle(),input.ReadSingle());
            while(input.BaseStream.Position<input.BaseStream.Length)
            {
                var local=Read();
                var normal=Read();
                var uvAndLayer=Read();
                mesh.Add(new Vertex(parkedHeli.Place(local*HelicopterScale),
                    Vector3.TransformNormal(normal,parkedHeli.Basis),uvAndLayer));
            }
        }
        return [..mesh];
    }

    /// <summary>Use the existing NASA UV/layer streams with exactly the ordinary local flight vertices and normals.</summary>
    public Vertex[][] FlightMaterialParts(string assets)
    {
        if (!heliVisible) return [];
        var source = new[] { "body", "leg_01", "leg_02", "leg_03", "leg_04", "rotors_01", "rotors_02" };
        var raw = heliBody.Concat(rotors).ToArray();
        using var manifest = System.Text.Json.JsonDocument.Parse(File.ReadAllText(Path.Combine(assets, "ingenuity-materials.json")));
        var layers = manifest.RootElement.GetProperty("layers"u8).GetInt32() - 1; // exclude the diagnostic swatch
        string[] sourceLayers = ["carbon fiber", "binoculars", "gunmetal", "gunmetal_dark", "aluminum",
            "grey_brushed", "blades", "chopper_sp", "gold", "foil_silver", "test swatch"];
        if (layers != 10 || !manifest.RootElement.GetProperty("names"u8).EnumerateArray().Select(e=>e.GetString()).SequenceEqual(sourceLayers))
            throw new InvalidDataException("Unexpected Ingenuity source material layers.");
        var output = new Vertex[source.Length][];
        for (int i = 0; i < source.Length; i++)
        {
            using var reader = new BinaryReader(File.OpenRead(Path.Combine(assets, $"ingenuity-pbr-{source[i]}.f32")));
            if (reader.BaseStream.Length != raw[i].Length * 9L * sizeof(float))
                throw new InvalidDataException("Source flight material stream has different geometry length.");
            Vector3 Read() => new(reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle());
            output[i] = new Vertex[raw[i].Length];
            for (int j = 0; j < raw[i].Length; j++)
            {
                var position = Read();
                var normal = Read();
                var uvLayer = Read();
                if (position != raw[i][j].Position || normal != raw[i][j].Normal ||
                    !float.IsFinite(uvLayer.X) || !float.IsFinite(uvLayer.Y) || !float.IsFinite(uvLayer.Z) ||
                    uvLayer.Z < 0 || uvLayer.Z >= layers || uvLayer.Z != MathF.Truncate(uvLayer.Z) ||
                    j % 3 != 0 && uvLayer.Z != output[i][j - 1].Color.Z)
                    throw new InvalidDataException("Source flight material stream differs in geometry or layer.");
                output[i][j] = raw[i][j] with { Color = uvLayer };
            }
        }
        // The original local scale, normal transform and ordering are used by both passes.
        var pose = new Pose(Vector3.Zero, Matrix4x4.Identity);
        return [[..output.Take(5).SelectMany(part => Place(part, pose, HelicopterScale))],
            [..Place(output[5], pose, HelicopterScale)], [..Place(output[6], pose, HelicopterScale)]];
    }
    private Pose FlightPose(float t) => new(parkedHeli.Position+new Vector3(-0.65f*t,1.2f+0.5f*t,0.9f*t),Matrix4x4.Identity);

    public Stage View(Stage stage, string name, float t = 0)
    {
        var center = (rover.Position+parkedHeli.Position)/2;
        var subject = rover.Position+Vector3.UnitY;
        var flightCenter = FlightPose(t).Position;
        var facingRover = rover.Position-flightCenter;
        var cameraMount = flightCenter+Vector3.Normalize(facingRover with { Y=0 })*.30f+new Vector3(0,.18f,0);
        (Vector3 eye, Vector3 target, float fov) = name switch
        {
            "material-ref" => (new Vector3(2.65f,.57f,5.25f),new Vector3(1.58f,.30f,3.39f),float.RadiansToDegrees(2*MathF.Atan(36f*.74f/98f))),
            "material" => (parkedHeli.Position+new Vector3(1.12f,.56f,1.40f),parkedHeli.Position+new Vector3(0,.29f,0),33),
            "orbit" => (subject+new Vector3(7*MathF.Sin(t),1.1f,7*MathF.Cos(t)),subject,44),
            "rover-cam" => (rover.Place(new Vector3(0f,2.12f,0.2f)),rover.Place(new Vector3(0,1.4f,12)),58),
            "heli-cam" => (cameraMount,rover.Position+new Vector3(0,0.65f,0),57),
            "flight" => (center+new Vector3(1.2f,2.65f,8.4f),center+new Vector3(0,1.45f,0),49),
            _ => (center+new Vector3(1.2f,1.86f,8.4f),center+new Vector3(0,0.9f,0),43),
        };
        return stage with { Eye=eye, Target=target, FieldOfView=float.DegreesToRadians(fov) };
    }
}
