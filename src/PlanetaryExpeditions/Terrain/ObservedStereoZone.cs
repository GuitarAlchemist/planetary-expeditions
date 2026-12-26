using System.Buffers.Binary;
using System.Collections.Immutable;
using System.Globalization;
using System.Numerics;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Xml.Linq;

namespace PlanetaryExpeditions;

/// <summary>One independent, native Mastcam-Z stereo surface. No hole closure, photograph texturing, rescaling,
/// georeferencing to a terrain tile or walkable surface. It is camera-relative in the SITE_FRAME.</summary>
internal sealed class ObservedStereoZone
{
    public const int Width = 1648, Height = 1200;
    private const int Header = 59328;
    public const float MaxEdge = 0.0033f;
    private const float MinFacing = 0.17364818f; // cosine of 80 degrees
    // Closed identity table: a matching label selects a source, then every other byte payload is pinned.
    // No arbitrary source, stride, geometry threshold or camera override can enter this diagnostic.
    private sealed record Contract(int Sol, string Source, string Utc, string RadHash, string LabelHash,
        string PhotoHash, string PointsHash, int ObservedPoints);
    private static readonly Contract[] Contracts =
    [
        new(16, "zlf_0016_0668361165_087xyr_n0030386zcam03101_0630luj", "2021-03-07T03:56:53.367Z",
            "335a0a9383d32c2656f16d9b6617fbe85e4da66fb447ed50ac2943d04643efe1",
            "b4acdbf77abcb6abea3144db58f944b4c02e587a1eadf91fdf001710cc32dfde",
            "b61747b07583d366ea2420894b5ace3f0df824ade00d4ac446f9668c82118247",
            "69654fa2891ee559d29f09400e366b17f93577bd8f8e69086b09863f3653a37a", 1_484_896),
        new(15, "zlf_0015_0668273255_213xyr_n0030110zcam08000_1000luj", "2021-03-06T03:32:22.675Z",
            "704b3d8ff8fe9b62bc5b3a37e02afd854f6d6a9298e5193a9ed4e424a413191e",
            "8158a659217717a9bca1fd3188e6199b7640620b305eae329e384b4f492d483d",
            "de3ddb43c16ec1436137cb60f44a06e8e926ca16e9a68d71f406d46f7ef8c1ac",
            "a3ccf71a68d4a905d25331dfa0c4af977f3ca8d91c5927149d4162f6e1dc843d", 1_257_738),
    ];
    private readonly Contract _contract;
    private readonly Vector3[] _points;
    private readonly bool[] _valid;
    private readonly Vector3 _axis, _up, _center;
    private readonly float _fov, _radius;
    private readonly bool _provenance, _smooth, _pigment;

    private ObservedStereoZone(Contract contract, Vector3[] points, bool[] valid, Vector3 axis, Vector3 up, float focal, bool provenance, bool smooth = false, bool pigment = false)
    {
        (_contract, _points, _valid, _axis, _up, _provenance, _smooth, _pigment) = (contract, points, valid, axis, up, provenance, smooth, pigment);
        _fov = 2 * MathF.Atan(Height / (2 * focal));
        var lo = new Vector3(float.PositiveInfinity); var hi = new Vector3(float.NegativeInfinity);
        for (var i = 0; i < points.Length; i++)
        {
            if (!valid[i]) continue;
            lo = Vector3.Min(lo, points[i]); hi = Vector3.Max(hi, points[i]);
        }
        _center = (lo + hi) / 2;
        _radius = (hi - lo).Length() / 2 + 0.1f;
        if (!float.IsFinite(_radius) || _radius <= 0 || _radius > 5 || !float.IsFinite(_fov) || _fov <= 0 || _fov >= MathF.PI / 2)
            throw new InvalidDataException("Observed stereo bounds or camera focal length out of range.");
        Console.WriteLine(FormattableString.Invariant($"SOL{contract.Sol}-CALIBRATED source={contract.Source}; observed points={valid.Count(x => x)}; eye=<0,0,0>; axis={axis}; up={up}; vfov_deg={float.RadiansToDegrees(_fov):R}; pixels={Width}x{Height}; relative SITE_FRAME; no hole fill"));
    }

    public static string? Conflict(bool hidden, bool captures, IEnumerable<string> variables) =>
        !hidden || !captures ? "needs --hidden and --capture-dir"
        : variables.FirstOrDefault(v => v.StartsWith("PLANETARY_", StringComparison.OrdinalIgnoreCase) &&
            !v.Equals("PLANETARY_GPU_TIMES", StringComparison.OrdinalIgnoreCase)) is { } extra ? $"{extra} is set" : null;

    // Uses the actual mesh builder and fixed-view camera contract. No external products or Vulkan required.
    public static void CheckSynthetic()
    {
        var points = new Vector3[Width * Height];
        var valid = new bool[points.Length];
        void Sample(int x, int y, float z = -1)
        {
            var i = y * Width + x;
            points[i] = new(x * .001f, y * .001f, z);
            valid[i] = true;
        }
        Sample(0, 0); Sample(1, 0); Sample(0, 1); Sample(1, 1);
        Sample(5, 0); Sample(6, 0); Sample(5, 1); // missing fourth corner
        Sample(10, 0); Sample(11, 0); Sample(10, 1, -2); // depth break
        Sample(15, 0); Sample(16, 0); // no triangle
        var axis = -Vector3.UnitZ;
        var up = Vector3.Normalize(new Vector3(1, 1, 0));
        var fixture = Contracts[0] with { Sol = 0, Source = "synthetic-fixture" };
        var zone = new ObservedStereoZone(fixture, points, valid, axis, up, 1000, false);
        var mesh = zone.BuildMesh().Vertices;
        var provenance = new ObservedStereoZone(fixture, points, valid, axis, up, 1000, true).BuildMesh().Vertices;
        if (mesh.Length != 9 || provenance.Length != 9 ||
            mesh.Any(v => !points.Contains(v.Position) || MathF.Abs(v.Normal.Length() - 1) > 1e-5f) ||
            mesh.Where((v, i) => v.Position != provenance[i].Position || v.Normal != provenance[i].Normal || v.Color == provenance[i].Color).Any())
            throw new InvalidDataException("Synthetic measured-only mesh, gap, depth or provenance invariant failed.");
        var stage = zone.Stage;
        var view = Matrix4x4.CreateLookTo(stage.Eye, stage.Target, stage.FixedViewUp!.Value);
        var expectedFov = 2 * MathF.Atan(Height / 2000f);
        if (stage.Ground is not null || stage.FieldOfView != expectedFov ||
            Vector3.Distance(Vector3.TransformNormal(up, view), Vector3.UnitY) > 2e-6f ||
            Vector3.Distance(Vector3.TransformNormal(axis, view), -Vector3.UnitZ) > 2e-6f)
            throw new InvalidDataException("Synthetic optical roll or fixed-camera invariant failed.");
        if (Conflict(true, true, ["PLANETARY_GPU_TIMES"]) is not null ||
            Conflict(false, true, []) is null || Conflict(true, false, []) is null ||
            Conflict(true, true, ["planetary_moon_fixture"]) is null)
            throw new InvalidDataException("Synthetic isolated-mode guard failed.");
        // Construct an isolated neighborhood: one compatible sloped normal, one crease, one missing sample.
        var area = new Vector3[points.Length];
        var tilted = Vector3.Normalize(new Vector3(0, .5f, 1));
        area[0] = Vector3.UnitZ;
        area[1] = tilted;
        area[Width] = Vector3.UnitX; // 90-degree crease, must not enter the weighted average
        var links = new byte[points.Length];
        Link(links, 0, 1); Link(links, 0, Width);
        // Close endpoints two pixels apart: no accepted edge through the missing middle.
        int disconnected = 20, connected = 3 * Width + 20;
        points[disconnected] = new(.02f, 0, -1); points[disconnected+2] = new(.021f, 0, -1);
        area[disconnected] = Vector3.UnitZ; area[disconnected+2] = tilted;
        for (int k=0;k<3;k++) points[connected+k] = new(.02f+k*.0005f,.003f,-1);
        area[connected] = area[connected+1] = Vector3.UnitZ; area[connected+2] = tilted;
        Link(links, connected, connected+1); Link(links, connected+1, connected+2);
        var shading = zone.CreaseNormals(area, links);
        if (shading[disconnected] != Vector3.UnitZ || Vector3.Distance(shading[connected], Vector3.Normalize(3*Vector3.UnitZ+tilted)) > 1e-6f)
            throw new InvalidDataException("Synthetic normal smoothing crossed disconnected geometry or lost the connected two-hop neighbor.");
        area[connected+1] = Vector3.UnitX;
        if (zone.CreaseNormals(area, links)[connected] != Vector3.UnitZ)
            throw new InvalidDataException("Synthetic normal smoothing crossed an intermediate crease.");
        if (Vector3.Distance(shading[0], Vector3.Normalize(2 * Vector3.UnitZ + tilted)) > 1e-6f ||
            shading[Width + 1] != Vector3.Zero || shading[Width] != Vector3.UnitX)
            throw new InvalidDataException("Synthetic normal smoothing crossed a crease or a gap.");

        // Independent frozen endpoint/midpoint checks, not values from the recipe implementation.
        CheckPigment(Contracts.Single(c => c.Sol == 15), -1.90212441f, new(.63743213f, .46710433f, .32349564f));
        CheckPigment(Contracts.Single(c => c.Sol == 16), -1.85624918f, new(.5985f, .4932f, .36498f));
        void CheckPigment(Contract contract, float intercept, Vector3 raised)
        {
            var source = new ObservedStereoZone(contract with { Source = "synthetic-fixture" },
                points, valid, axis, up, 1000, false);
            var soil = new Vector3(.42f, .30f, .21f);
            Vector3 At(float h) => source.GeologicalPigment(new(0, intercept + h, 0));
            if (Vector3.Distance(At(.004f), soil) > 1e-6f ||
                Vector3.Distance(At(.0165f), (soil + raised) / 2) > 1e-5f ||
                Vector3.Distance(At(.026f), raised) > 1e-6f)
                throw new InvalidDataException($"Synthetic Sol{contract.Sol} independent pigment endpoints or blend failed.");
        }

        var sol15 = Contracts.Single(c => c.Sol == 15);
        var sol16 = Contracts.Single(c => c.Sol == 16);
        ValidateVariants(sol15, false, true, false);
        ValidateVariants(sol16, true, true, false);
        MustRefuse(() => ValidateVariants(sol15, true, false, false));
        MustRefuse(() => ValidateVariants(sol16, true, false, true));
        MustRefuse(() => ValidateVariants(sol16, false, true, true));
        static void MustRefuse(Action action)
        {
            try { action(); }
            catch (InvalidDataException) { return; }
            throw new InvalidDataException("Synthetic incompatible mode was accepted.");
        }
        Console.WriteLine("PASS: observed stereo synthetic mesh, gaps, depth, provenance, camera roll, crease, separate pigments and mode guards");
    }
    private sealed record Camera(Vector3 C, Vector3 A, Vector3 H, Vector3 V, Vector3 O, Vector3 R);

    public static ObservedStereoZone Load(string folder, bool provenance, bool smooth = false, bool pigment = false)
    {
        var radBytes = File.ReadAllBytes(Path.Combine(folder, "rad.xml"));
        var radHash = Convert.ToHexStringLower(SHA256.HashData(radBytes));
        var contract = Contracts.SingleOrDefault(x => x.RadHash == radHash)
            ?? throw new InvalidDataException("Observed stereo RAD label is not in the pinned source table.");
        ValidateVariants(contract, smooth, pigment, provenance);
        var rad = XDocument.Parse(System.Text.Encoding.UTF8.GetString(radBytes));
        var label = XDocument.Parse(System.Text.Encoding.UTF8.GetString(Pinned(folder, "xyr.xml", contract.LabelHash)));
        _ = Pinned(folder, "browse.png", contract.PhotoHash); // identity only, never texture the mesh
        var pointsFile = Pinned(folder, "xyr.IMG", contract.PointsHash);
        var raw = One(label, "Array_3D_Image");
        if (Text(raw, "offset") != Header.ToString(CultureInfo.InvariantCulture) || Text(raw, "data_type") != "IEEE754MSBSingle" ||
            !raw.Descendants().Where(x => x.Name.LocalName == "elements").Select(x => x.Value).SequenceEqual(["3", "1200", "1648"]) ||
            pointsFile.Length != Header + Width * Height * 3 * sizeof(float))
            throw new InvalidDataException("Observed stereo XYR layout is not the pinned band-major XYZ grid.");
        if (Text(label, "start_date_time") != contract.Utc || Text(rad, "start_date_time") != contract.Utc ||
            !Text(label, "logical_identifier").EndsWith(contract.Source, StringComparison.Ordinal))
            throw new InvalidDataException("Observed stereo acquisition identity differs.");
        var camera = ReadCamera(label);
        if (camera != ReadCamera(rad)) throw new InvalidDataException("Observed stereo XYR and RAD camera models differ.");

        var frame = label.Descendants().Where(x => x.Name.LocalName == "Coordinate_Space_Definition").Single(x =>
            x.Elements().FirstOrDefault(y => y.Name.LocalName == "Coordinate_Space_Present")?.Descendants().FirstOrDefault(y => y.Name.LocalName == "coordinate_space_frame_type")?.Value == "ROVER_NAV_FRAME");
        var reference = One(frame, "Coordinate_Space_Reference");
        if (Text(reference, "coordinate_space_frame_type") != "SITE_FRAME") throw new InvalidDataException("Expected rover-to-site transform.");
        var rotation = One(frame, "Quaternion_Plus_Direction");
        if (Text(rotation, "rotation_direction") != "Forward") throw new InvalidDataException("Expected forward quaternion.");
        var q = Quaternion.Normalize(new Quaternion(Number(rotation, "qsin1"), Number(rotation, "qsin2"), Number(rotation, "qsin3"), Number(rotation, "qcos")));
        Vector3 Rotate(Vector3 v)
        {
            var site = Vector3.Transform(v, q); // site convention +north,+east,+down
            return Geometry.World(site.Y, site.X, -site.Z);
        }

        var a = Vector3.Normalize(camera.A);
        var r = Vector3.Normalize(camera.H - Vector3.Dot(camera.H, a) * a);
        var u = Vector3.Normalize(Vector3.Cross(r, a));
        var focal = (camera.V - Vector3.Dot(camera.V, a) * a).Length();
        var axis = Vector3.Normalize(Rotate(a)); var up = Vector3.Normalize(Rotate(u));
        // Native coordinates are already metres. Subtract the actual optical centre, then rotate; do not fit any pose.
        var points = new Vector3[Width * Height]; var valid = new bool[points.Length];
        for (var i = 0; i < points.Length; i++)
        {
            float Read(int band) => BinaryPrimitives.ReadSingleBigEndian(pointsFile.AsSpan(Header + sizeof(float) * (band * points.Length + i)));
            var p = new Vector3(Read(0), Read(1), Read(2));
            if (p == Vector3.Zero || !float.IsFinite(p.X) || !float.IsFinite(p.Y) || !float.IsFinite(p.Z)) continue;
            points[i] = Rotate(p - camera.C);
            valid[i] = true;
        }
        return new(contract, points, valid, axis, up, focal, provenance, smooth, pigment);
    }

    private static Camera ReadCamera(XDocument document)
    {
        var model = One(document, "CAHVOR_Model");
        Vector3 Vector(string name, string x, string y, string z)
        {
            var v = One(model, name);
            return new(Number(v, x), Number(v, y), Number(v, z));
        }
        return new(
            Vector("Vector_Center", "x_position", "y_position", "z_position"),
            Vector("Vector_Axis", "x_unit", "y_unit", "z_unit"),
            Vector("Vector_Horizontal", "x_pixel", "y_pixel", "z_pixel"),
            Vector("Vector_Vertical", "x_pixel", "y_pixel", "z_pixel"),
            Vector("Vector_Optical", "x_unit", "y_unit", "z_unit"),
            Vector("Radial_Terms", "c0", "c1", "c2"));
    }

    private static XElement One(XContainer parent, string name) => parent.Descendants().SingleOrDefault(x => x.Name.LocalName == name)
        ?? throw new InvalidDataException($"Observed stereo label missing {name}.");
    private static string Text(XContainer parent, string name) => One(parent, name).Value;
    private static float Number(XContainer parent, string name) => float.Parse(Text(parent, name), CultureInfo.InvariantCulture);
    private static byte[] Pinned(string folder, string file, string hash)
    {
        var bytes = File.ReadAllBytes(Path.Combine(folder, file));
        return Convert.ToHexStringLower(SHA256.HashData(bytes)) == hash ? bytes : throw new InvalidDataException($"Observed stereo {file} SHA256 differs.");
    }

    public Stage Stage => new($"NASA Mars 2020 Sol {_contract.Sol} - observed stereo only (illustration)",
        Vector3.Zero, _axis, 10f, _center, _radius, _ => BuildMesh(_smooth, _pigment), FieldOfView: _fov, FixedViewUp: _up);

    private readonly record struct Triangle(int A, int B, int C);

    /// <summary>Only adjacent observed source pixels; reject long and near-edge-on links. No vertices are synthesized.</summary>
    public StageMesh BuildMesh(bool smooth = false, bool pigment = false)
    {
        ValidateVariants(_contract, smooth, pigment, _provenance);
        var normals = new Vector3[_points.Length];
        var adjacency = smooth ? new byte[_points.Length] : null;
        var triangles = new List<Triangle>(_valid.Count(x => x) * 2);
        var maxEdge = 0f;
        for (var y = 0; y + 1 < Height; y++)
        for (var x = 0; x + 1 < Width; x++)
        {
            var a = y * Width + x; var b = a + 1; var d = a + Width; var c = d + 1;
            // With a missing corner, use the opposite triangle only if all three corners were measured.
            // Four present: shorter diagonal is conservative; no connection beyond this 2x2 pixel cell.
            var count = (_valid[a] ? 1 : 0) + (_valid[b] ? 1 : 0) + (_valid[c] ? 1 : 0) + (_valid[d] ? 1 : 0);
            if (count < 3) continue;
            if (count == 3)
            {
                if (!_valid[a]) Add(b, c, d);
                else if (!_valid[b]) Add(a, c, d);
                else if (!_valid[c]) Add(a, b, d);
                else Add(a, b, c);
            }
            else if (Vector3.DistanceSquared(_points[a], _points[c]) <= Vector3.DistanceSquared(_points[b], _points[d]))
            { Add(a, b, c); Add(a, c, d); }
            else
            { Add(a, b, d); Add(b, c, d); }
        }

        var shaded = smooth ? CreaseNormals(normals, adjacency!) : null;
        var vertices = ImmutableArray.CreateBuilder<Vertex>(checked(triangles.Count * 3));
        foreach (var t in triangles)
        {
            Corner(t.A); Corner(t.B); Corner(t.C);
        }
        Console.WriteLine(FormattableString.Invariant($"SOL{_contract.Sol}-ZONE measured_triangles={triangles.Count}; max_edge_mm={maxEdge * 1000:R}; inferred_triangles=0; observed-only"));
        if (vertices.Count == 0) throw new InvalidDataException("Observed stereo has no drawable observed triangles.");
        return new StageMesh(vertices.MoveToImmutable());

        void Add(int ia, int ib, int ic)
        {
            var a = _points[ia]; var b = _points[ib]; var c = _points[ic];
            var edge2 = MathF.Max(Vector3.DistanceSquared(a, b), MathF.Max(Vector3.DistanceSquared(b, c), Vector3.DistanceSquared(c, a)));
            if (edge2 > MaxEdge * MaxEdge) return;
            var cross = Vector3.Cross(b - a, c - a);
            var len = cross.Length();
            var sight = Vector3.Normalize(-a);
            var facing = Vector3.Dot(cross, sight);
            if (!(len > 0) || MathF.Abs(facing) < MinFacing * len) return;
            if (facing < 0) cross = -cross;
            normals[ia] += cross; normals[ib] += cross; normals[ic] += cross;
            triangles.Add(new(ia, ib, ic));
            if (adjacency is not null) { Link(adjacency, ia, ib); Link(adjacency, ib, ic); Link(adjacency, ic, ia); }
            maxEdge = MathF.Max(maxEdge, MathF.Sqrt(edge2));
        }
        void Corner(int i)
        {
            var n = shaded is null ? Vector3.Normalize(normals[i]) : shaded[i];
            // Illustrative color or geometry-only calibrated apparent pigment; never a source photo texture.
            vertices.Add(new(_points[i], n, _provenance ? new(0.05f, 0.44f, 0.28f) : pigment ? GeologicalPigment(_points[i]) : SoilPigment));
        }
    }

    // Normal smoothing has only been evaluated on Sol16. Pigment is per-source and may only use
    // its own frozen calibration. The closed contract table still refuses arbitrary acquisitions.
    private static void ValidateVariants(Contract contract, bool smooth, bool pigment, bool provenance)
    {
        if (provenance && (smooth || pigment))
            throw new InvalidDataException("Observed stereo variants must be isolated from provenance.");
        if (contract.Sol != 16 && smooth)
            throw new InvalidDataException("Observed stereo smooth is a Sol16-only experiment.");
        if (contract.Sol is not (15 or 16) && pigment)
            throw new InvalidDataException("No geological pigment recipe is calibrated for this source.");
    }

    private static readonly Vector3 SoilPigment = new(.42f,.30f,.21f);
    // Geometry-only plane fitted to lower/middle heights of the actual Sol16 patch.
    // Relative channel factors from flat, well-oriented soil/raised calibration bins in the RAD image;
    // not reflectance. Holdout bins were reserved and did not set these values.
    private static readonly Vector3 RaisedPigment = SoilPigment * new Vector3(1.425f,1.644f,1.738f);
    // Sol15 has its own plane and ratios from the calibration half of the pinned spectral RAD.
    // Holdout checkerboard samples are not used for its coefficients; no Sol16 transfer.
    private static readonly Vector3 Sol15RaisedPigment = SoilPigment * new Vector3(1.51769555f,1.55701443f,1.54045541f);
    private float RaisedWeight(Vector3 p)
    {
        var residual = _contract.Sol == 15
            ? p.Y-(-.00521497f*p.X+.03836848f*p.Z-1.90212441f)
            : p.Y-(-.03297544f*p.X-.00729118f*p.Z-1.85624918f);
        // Same 8..25 mm blend as Sol16; those are rendering recipe bounds, not additional observations.
        var t=Math.Clamp((residual-.008f)/.017f,0,1);
        return t*t*(3-2*t);
    }
    private Vector3 GeologicalPigment(Vector3 p) => Vector3.Lerp(SoilPigment,
        _contract.Sol == 15 ? Sol15RaisedPigment : RaisedPigment,RaisedWeight(p));

    // One bounded normal-only neighborhood. No interpolation of positions or invented mesh.
    // A 1.5 mm world-space radius and 45-degree crease guard prevent indiscriminate blur.
    private Vector3[] CreaseNormals(Vector3[] areaNormals, byte[] adjacency)
    {
        var unit = new Vector3[areaNormals.Length];
        for (var i=0;i<unit.Length;i++)
            if (areaNormals[i].LengthSquared()>0) unit[i]=Vector3.Normalize(areaNormals[i]);
        var result = new Vector3[unit.Length];
        for (var i=0;i<unit.Length;i++)
        {
            if(unit[i]==Vector3.Zero) continue;
            var x=i%Width; var y=i/Width; var original=unit[i]; var sum=2*original;
            for(var oy=-2;oy<=2;oy++)for(var ox=-2;ox<=2;ox++)
            {
                if((ox==0&&oy==0)||x+ox<0||x+ox>=Width||y+oy<0||y+oy>=Height) continue;
                var j=(y+oy)*Width+x+ox;
                if(unit[j]==Vector3.Zero||Vector3.Dot(original,unit[j])<.70710678f) continue;
                if(Vector3.DistanceSquared(_points[i],_points[j])>.0015f*.0015f || !Connected(i,j)) continue;
                sum+=unit[j];
            }
            result[i]=Vector3.Normalize(sum);
            // A candidate must have an actual accepted triangle edge, or two
            // such edges through another compatible observed normal. This
            // prevents mixing nearby disconnected islands or crossing a crease.
            bool Connected(int start,int end)
            {
                if(Linked(adjacency,start,end)) return true;
                for(int dy=-1;dy<=1;dy++)for(int dx=-1;dx<=1;dx++)
                {
                    if(dx==0&&dy==0||x+dx<0||x+dx>=Width||y+dy<0||y+dy>=Height)continue;
                    var middle=(y+dy)*Width+x+dx;
                    if(!Linked(adjacency,start,middle)||!Linked(adjacency,middle,end)||unit[middle]==Vector3.Zero||
                       Vector3.Dot(original,unit[middle])<.70710678f||Vector3.Dot(unit[middle],unit[end])<.70710678f||Vector3.DistanceSquared(_points[start],_points[middle])>.0015f*.0015f)continue;
                    return true;
                }
                return false;
            }
        }
        return result;
    }

    private static byte NeighborBit(int from,int to)
    {
        int dx=to%Width-from%Width,dy=to/Width-from/Width;
        if(Math.Abs(dx)>1||Math.Abs(dy)>1||dx==0&&dy==0)return 0;
        int bit=(dy+1)*3+dx+1;return (byte)(1<<(bit>4?bit-1:bit));
    }
    private static bool Linked(byte[] edges,int a,int b)=>(edges[a]&NeighborBit(a,b))!=0;
    private static void Link(byte[] edges,int a,int b)
    {
        edges[a]|=NeighborBit(a,b);edges[b]|=NeighborBit(b,a);
    }

    public void Check()
    {
        var mesh = BuildMesh();
        if(_smooth)
        {
            var candidate=BuildMesh(smooth:true).Vertices.AsSpan();
            var stock=mesh.Vertices.AsSpan();
            if(candidate.Length!=stock.Length)throw new InvalidDataException("normal-only variant changed vertex count");
            int changed=0;float minDot=1;
            for(var i=0;i<stock.Length;i++)
            {
                if(candidate[i].Position!=stock[i].Position||candidate[i].Color!=stock[i].Color)
                    throw new InvalidDataException("normal-only variant changed measured geometry or pigment");
                var dot=Vector3.Dot(candidate[i].Normal,stock[i].Normal);
                if(!float.IsFinite(dot)||Math.Abs(candidate[i].Normal.Length()-1)>1e-5f||dot<.70710f)
                    throw new InvalidDataException("normal-only variant violated crease bound");
                if(candidate[i].Normal!=stock[i].Normal)changed++;
                minDot=Math.Min(minDot,dot);
            }
            if(changed==0)throw new InvalidDataException("no effective normal change");
            Console.WriteLine($"PASS: crease normals only; {stock.Length} exact positions and colors; {changed} changed normals; minimum normal dot={minDot:R}");
        }
        if(_pigment)
        {
            if (_contract.Sol == 15)
            {
                // Independent expected endpoint/midpoint colors from the Sol15 source receipt.
                // At X=Z=0 the plane intercept is -1.90212441 m, blend starts at 8 mm.
                var soil = new Vector3(.42f,.30f,.21f);
                var raised = new Vector3(.63743213f,.46710433f,.32349564f);
                Vector3 At(float h) => GeologicalPigment(new Vector3(0,-1.90212441f+h,0));
                if (Vector3.Distance(At(.004f),soil)>1e-6f ||
                    Vector3.Distance(At(.0165f),(soil+raised)/2)>1e-5f ||
                    Vector3.Distance(At(.026f),raised)>1e-6f)
                    throw new InvalidDataException("Sol15 pigment endpoint or transition differs from its own calibration.");
                Console.WriteLine("PASS: Sol15-only independent pigment endpoints and midpoint (8..25 mm blend)");
            }
            var baseline=BuildMesh(_smooth).Vertices.AsSpan();
            var painted=BuildMesh(_smooth,true).Vertices.AsSpan();
            if(painted.Length!=baseline.Length)throw new InvalidDataException("pigment changed source mesh count");
            int changed=0;
            for(var i=0;i<baseline.Length;i++)
            {
                if(painted[i].Position!=baseline[i].Position||painted[i].Normal!=baseline[i].Normal)
                    throw new InvalidDataException("pigment changed geometry or shading normals");
                var expected=GeologicalPigment(baseline[i].Position);
                if(painted[i].Color!=expected)throw new InvalidDataException("color not from geometry-only recipe");
                if(painted[i].Color!=baseline[i].Color)
                {
                    if(RaisedWeight(baseline[i].Position)<=0)throw new InvalidDataException("pigment escaped raised support");
                    changed++;
                }
            }
            if(changed==0)throw new InvalidDataException("pigment recipe had no raised surfaces");
            Console.WriteLine($"PASS: geological pigment only; {baseline.Length} exact positions and normals; {changed} changed pigment vertices");
        }
        var span = mesh.Vertices.AsSpan();
        var hash = Convert.ToHexStringLower(SHA256.HashData(MemoryMarshal.AsBytes(span)));
        if (_valid.Count(x => x) != _contract.ObservedPoints || span.Length % 3 != 0 || span.Length < 3_000_000 ||
            MathF.Abs(Vector3.Dot(_axis, _up)) > 2e-6f || MathF.Abs(_axis.Length() - 1) > 2e-6f || MathF.Abs(_up.Length() - 1) > 2e-6f)
            throw new InvalidDataException("Observed stereo source/mesh/camera invariant failed.");
        for (var i = 0; i < span.Length; i++)
        {
            var v = span[i];
            if (!float.IsFinite(v.Normal.Length()) || MathF.Abs(v.Normal.Length() - 1) > 1e-5f || !float.IsFinite(v.Position.Length()))
                throw new InvalidDataException("Observed stereo vertex or normal not finite/unit.");
            if (i % 3 == 0 && (Vector3.Distance(v.Position, span[i + 1].Position) > MaxEdge + 1e-7f ||
                Vector3.Distance(v.Position, span[i + 2].Position) > MaxEdge + 1e-7f ||
                Vector3.Distance(span[i + 1].Position, span[i + 2].Position) > MaxEdge + 1e-7f))
                throw new InvalidDataException("Observed stereo unbounded edge.");
        }
        Console.WriteLine($"PASS: Sol{_contract.Sol} measured-only geometry, camera basis and finite normals; {span.Length} vertices; mesh_sha256={hash}");
    }
}
