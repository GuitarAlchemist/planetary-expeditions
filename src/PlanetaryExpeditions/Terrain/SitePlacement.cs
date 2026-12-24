using System.Globalization;
using System.Numerics;
using System.Xml.Linq;

namespace PlanetaryExpeditions;

/// <summary>Native telemetry placement in a named rover site. Never a global Mars coordinate.
/// P_site = T_site + Q_rover_to_site * P_rover, north/east/down; world axes east/up/south.</summary>
internal sealed record SitePlacement(int Site, int Drive, int Pose, Vector3 RoverOffset, Quaternion Rotation, Vector3 CameraRover)
{
    public Vector3 CameraSite => Vector3.Transform(CameraRover, Rotation) + RoverOffset;
    public Vector3 CameraWorld => ToWorld(CameraSite);
    public SitePlacement WithCamera(Vector3 camera) => this with { CameraRover = camera };

    public Vector3 CameraOffsetFrom(SitePlacement anchor)
    {
        if (Site != anchor.Site) throw new InvalidDataException("Cannot compose different SITE_FRAME indices without a registered site transform.");
        return ToWorld(CameraSite - anchor.CameraSite);
    }

    public Vector3 TransformRoverPoint(Vector3 rover) => Vector3.Transform(rover, Rotation) + RoverOffset;
    public Vector3 InverseSitePoint(Vector3 site) => Vector3.Transform(site - RoverOffset, Quaternion.Conjugate(Rotation));

    private static Vector3 ToWorld(Vector3 site) => Geometry.World(site.Y, site.X, -site.Z);

    public static SitePlacement Read(XDocument doc)
    {
        static XElement One(XContainer p, string n) => p.Descendants().Single(x => x.Name.LocalName == n);
        static string Text(XContainer p, string n) => One(p, n).Value;
        static float Num(XContainer p, string n) => float.Parse(Text(p,n), CultureInfo.InvariantCulture);
        static int Index(XContainer indexed, string id) => int.Parse(Text(indexed.Descendants()
            .Single(x => x.Name.LocalName == "Coordinate_Space_Index" && Text(x,"index_id") == id),"index_value_number"), CultureInfo.InvariantCulture);

        var frame = doc.Descendants().Where(x => x.Name.LocalName == "Coordinate_Space_Definition").Single(x =>
            Text(One(x,"Coordinate_Space_Present"),"coordinate_space_frame_type") == "ROVER_NAV_FRAME");
        var current = One(frame,"Coordinate_Space_Present");
        var reference = One(frame,"Coordinate_Space_Reference");
        if (Text(reference,"coordinate_space_frame_type") != "SITE_FRAME")
            throw new InvalidDataException("Rover placement must reference SITE_FRAME.");
        var site = Index(reference,"SITE");
        if (Index(current,"SITE") != site)
            throw new InvalidDataException("Rover and origin SITE_FRAME indices differ.");
        var rotation = One(frame,"Quaternion_Plus_Direction");
        if (Text(rotation,"rotation_direction") != "Forward")
            throw new InvalidDataException("Expected Forward rover-to-site quaternion.");
        var q = new Quaternion(Num(rotation,"qsin1"), Num(rotation,"qsin2"), Num(rotation,"qsin3"), Num(rotation,"qcos"));
        if (!float.IsFinite(q.LengthSquared()) || MathF.Abs(q.LengthSquared()-1)>1e-4f)
            throw new InvalidDataException("Non-unit site rotation.");
        var t = One(frame,"Vector_Origin_Offset");
        foreach(var n in new[]{"x_position","y_position","z_position"})
            if ((string?)One(t,n).Attribute("unit") != "m") throw new InvalidDataException("Expected metre site offset.");
        var offset = new Vector3(Num(t,"x_position"),Num(t,"y_position"),Num(t,"z_position"));
        if (!float.IsFinite(offset.Length())) throw new InvalidDataException("Non-finite site offset.");
        return new(site,Index(current,"DRIVE"),Index(current,"POSE"),offset,Quaternion.Normalize(q),Vector3.Zero);
    }
}

/// <summary>Diagnostic only: placed observed patches have the same local axes and differ only by translation.
/// The stage has no Ground/Contact. No gap filling, terrain overlap, or claim of walkability.</summary>
internal static class ObservedCommonSite
{
    public static Stage Place(ObservedStereoZone zone, SitePlacement anchor)
    {
        var stage = zone.Stage;
        var offset = zone.Placement.CameraOffsetFrom(anchor);
        return stage with
        {
            Title = stage.Title + $" [SITE {anchor.Site}, shared origin]",
            Eye = stage.Eye + offset, Target = stage.Target + offset, ShadowCenter = stage.ShadowCenter + offset,
            BuildMesh = marker => Translate(stage.BuildMesh(marker), offset)
        };
    }

    private static StageMesh Translate(StageMesh original, Vector3 offset)
    {
        if (original.Lod is not null || original.Painted is not null)
            throw new InvalidDataException("Unexpected observed mesh ranges.");
        return offset == Vector3.Zero ? original : new StageMesh([.. original.Vertices.Select(v => v with { Position = v.Position + offset })]);
    }

    private static void CheckMesh(ObservedStereoZone zone, Vector3 offset)
    {
        var original = zone.BuildMesh();
        var translated = Translate(original, offset);
        var a = original.Vertices.AsSpan();
        var b = translated.Vertices.AsSpan();
        var maxRoundTrip = 0f; var maxEdgeDelta = 0f;
        var lo = new Vector3(float.PositiveInfinity); var hi = new Vector3(float.NegativeInfinity);
        if(a.Length != b.Length) throw new InvalidDataException("Placement changed triangle count.");
        for(var i=0;i<a.Length;i++)
        {
            if(a[i].Normal!=b[i].Normal || a[i].Color!=b[i].Color || b[i].Position!=a[i].Position+offset)
                throw new InvalidDataException("Placement changed geometry except translation.");
            maxRoundTrip=Math.Max(maxRoundTrip,Vector3.Distance(a[i].Position,b[i].Position-offset));
            lo=Vector3.Min(lo,b[i].Position); hi=Vector3.Max(hi,b[i].Position);
            if(i%3==0)
                for(var j=1;j<=2;j++)
                    maxEdgeDelta=Math.Max(maxEdgeDelta,Math.Abs(Vector3.Distance(a[i].Position,a[i+j].Position)-Vector3.Distance(b[i].Position,b[i+j].Position)));
        }
        if(maxRoundTrip>1e-5f || maxEdgeDelta>1e-5f) throw new InvalidDataException("Common-site float precision exceeds 10 micrometre tolerance.");
        Console.WriteLine(FormattableString.Invariant($"PASS: shared-site measured mesh vertices={a.Length}; world_bounds_min={lo}; world_bounds_max={hi}; max_vertex_roundtrip_m={maxRoundTrip:R}; max_edge_delta_m={maxEdgeDelta:R}; no synthesized triangles"));
    }

    public static int Check(string first, string second)
    {
        try
        {
            var a = ObservedStereoZone.Load(first,false);
            var b = ObservedStereoZone.Load(second,false);
            var anchor = a.Placement;
            if (a.Placement.Site != b.Placement.Site || a.Placement.Drive == b.Placement.Drive)
                throw new InvalidDataException("Expected two different acquisitions in the same SITE_FRAME.");
            var delta = b.Placement.CameraOffsetFrom(anchor);
            if (a.Placement.CameraOffsetFrom(b.Placement) != -delta || anchor.CameraOffsetFrom(anchor) != Vector3.Zero)
                throw new InvalidDataException("Camera offset antisymmetry or identity failed.");
            try
            {
                _ = b.Placement.CameraOffsetFrom(anchor with { Site = anchor.Site + 1 });
                throw new InvalidOperationException("Cross-site guard accepted an unregistered site.");
            }
            catch (InvalidDataException) { }
            Console.WriteLine("PASS: different SITE_FRAME IDs rejected; same-site translation antisymmetry and identity");
            foreach(var zone in new[]{a,b})
            {
                var pose = zone.Placement;
                var local = zone.Stage;
                var placed = Place(zone,anchor);
                var offset = pose.CameraOffsetFrom(anchor);
                if (placed.Eye != offset || placed.Target != local.Target+offset || placed.FixedViewUp != local.FixedViewUp ||
                    placed.FieldOfView != local.FieldOfView || placed.Ground is not null || placed.Contact is not null ||
                    Vector3.Distance(placed.Target-placed.Eye, local.Target-local.Eye)>5e-6f)
                    throw new InvalidDataException("Common-site camera or non-walkability invariant failed.");
                var maxInverse = 0f;
                var maxAlgebra = 0f;
                // Deliberately include rover origin, optical centre, and a bounded empty-space test grid.
                foreach(var p in new[]{Vector3.Zero,pose.CameraRover,new Vector3(1,2,3),new Vector3(-2,3,-4),new Vector3(3,0,0)})
                {
                    var site = pose.TransformRoverPoint(p);
                    maxInverse = Math.Max(maxInverse,Vector3.Distance(p,pose.InverseSitePoint(site)));
                    var diff = site-pose.CameraSite;
                    var rel = Vector3.Transform(p-pose.CameraRover,pose.Rotation);
                    maxAlgebra=Math.Max(maxAlgebra,Vector3.Distance(diff,rel));
                }
                if(maxInverse>1e-5f || maxAlgebra>1e-5f) throw new InvalidDataException("Rover-site inverse or camera-relative translation failed.");
                CheckMesh(zone,offset);
                Console.WriteLine(FormattableString.Invariant($"SITE_CAMERA site={pose.Site}; drive={pose.Drive}; pose={pose.Pose}; camera_site_ned={pose.CameraSite}; camera_world_eus={pose.CameraWorld}; offset_world_eus={offset}; max_inverse_m={maxInverse:R}; max_translation_m={maxAlgebra:R}"));
            }
            Console.WriteLine(FormattableString.Invariant($"PASS: shared SITE_FRAME camera separation_m={delta.Length():R}; no global placement; no walkability"));
            return 0;
        }
        catch(Exception e) when(e is IOException or InvalidDataException or InvalidOperationException or FormatException or ArgumentException)
        {
            Console.Error.WriteLine($"Cannot establish common site: {e.Message}");
            return 2;
        }
    }
}

