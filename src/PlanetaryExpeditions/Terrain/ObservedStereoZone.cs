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
    private readonly bool _provenance;

    private ObservedStereoZone(Contract contract, Vector3[] points, bool[] valid, Vector3 axis, Vector3 up, float focal, bool provenance)
    {
        (_contract, _points, _valid, _axis, _up, _provenance) = (contract, points, valid, axis, up, provenance);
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
            Conflict(true, true, ["planetary_moon_fixture"]) is null ||
            Conflict(true, true, ["PLANETARY_HDR_COMPOSITE"]) is null ||
            Conflict(true, true, ["PLANETARY_PIPELINE_CACHE"]) is null)
            throw new InvalidDataException("Synthetic isolated-mode guard failed.");
        Console.WriteLine("PASS: observed stereo synthetic mesh, missing corner, depth break, provenance, camera roll and mode guard");
    }
    private sealed record Camera(Vector3 C, Vector3 A, Vector3 H, Vector3 V, Vector3 O, Vector3 R);

    public static ObservedStereoZone Load(string folder, bool provenance)
    {
        var radBytes = File.ReadAllBytes(Path.Combine(folder, "rad.xml"));
        var radHash = Convert.ToHexStringLower(SHA256.HashData(radBytes));
        var contract = Contracts.SingleOrDefault(x => x.RadHash == radHash)
            ?? throw new InvalidDataException("Observed stereo RAD label is not in the pinned source table.");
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
        return new(contract, points, valid, axis, up, focal, provenance);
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
        Vector3.Zero, _axis, 10f, _center, _radius, _ => BuildMesh(), FieldOfView: _fov, FixedViewUp: _up);

    private readonly record struct Triangle(int A, int B, int C);

    /// <summary>Only adjacent observed source pixels; reject long and near-edge-on links. No vertices are synthesized.</summary>
    public StageMesh BuildMesh()
    {
        var normals = new Vector3[_points.Length];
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
            maxEdge = MathF.Max(maxEdge, MathF.Sqrt(edge2));
        }
        void Corner(int i)
        {
            var n = Vector3.Normalize(normals[i]);
            // A single illustrative color, independent of the source image. Provenance shows only observed geometry.
            vertices.Add(new(_points[i], n, _provenance ? new(0.05f, 0.44f, 0.28f) : new(0.42f, 0.30f, 0.21f)));
        }
    }

    public void Check()
    {
        var mesh = BuildMesh();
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
