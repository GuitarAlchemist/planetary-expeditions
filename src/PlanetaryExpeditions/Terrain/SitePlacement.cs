using System.Collections.Immutable;
using System.Globalization;
using System.Numerics;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Xml.Linq;
using PlanetaryExpeditions.SceneReload;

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

    internal static void CheckSynthetic()
    {
        var origin = new SitePlacement(3, 1, 0, new Vector3(10, 20, 30), Quaternion.Identity, new Vector3(1, 2, 3));
        var turned = new SitePlacement(3, 2, 0, new Vector3(10, 20, 30), Quaternion.CreateFromAxisAngle(Vector3.UnitZ, MathF.PI / 2), new Vector3(1, 2, 3));
        if (origin.CameraSite != new Vector3(11, 22, 33) || origin.CameraWorld != new Vector3(22, -33, -11))
            throw new InvalidDataException("Synthetic site NED to EUS conversion failed.");
        if (Vector3.Distance(turned.CameraSite, new Vector3(8, 21, 33)) > 1e-5f ||
            Vector3.Distance(turned.CameraOffsetFrom(origin), new Vector3(-1, 0, 3)) > 1e-5f ||
            Vector3.Distance(turned.InverseSitePoint(turned.TransformRoverPoint(new Vector3(2, 3, 4))), new Vector3(2, 3, 4)) > 1e-5f)
            throw new InvalidDataException("Synthetic site transform or inverse failed.");
        if (origin.CameraOffsetFrom(origin) != Vector3.Zero || origin.CameraOffsetFrom(turned) != -turned.CameraOffsetFrom(origin))
            throw new InvalidDataException("Synthetic site displacement identity failed.");
        try { _ = origin.CameraOffsetFrom(turned with { Site = 4 }); }
        catch (InvalidDataException)
        {
            Console.WriteLine("PASS: synthetic NED/EUS site placement, inverse and cross-site refusal");
            return;
        }
        throw new InvalidDataException("Synthetic different site was accepted.");
    }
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

    // Bookmarks are distinct acquisitions and retain their own fixed view and shadow footprint.
    // The survey is a third illustrative camera, not a NASA observation. It alone draws both
    // patches at once. No bridges, background ground, visual smoothing or texture projection.
    public static Stage SurveyStage(ObservedStereoZone first, ObservedStereoZone second, string view, LightingSettings sun)
    {
        if (first.Placement.Drive == 386) (first,second)=(second,first);
        if (first.Placement.Drive != 110 || second.Placement.Drive != 386 || first.Placement.Site != 3 || second.Placement.Site != 3)
            throw new InvalidDataException("Survey requires the distinct pinned Sol15 and Sol16 SITE_FRAME 3 acquisitions.");
        var anchor = first.Placement;
        if (view is "sol15" or "sol16")
        {
            var is15 = view=="sol15";
            var expectedAz = is15 ? 201.281 : 186.605;
            var expectedEl = is15 ? 75.9686 : 76.9911;
            if (Math.Abs(sun.Azimuth-expectedAz)>1e-5 || Math.Abs(sun.Elevation-expectedEl)>1e-5)
                throw new InvalidDataException("Source camera bookmark requires its own pinned SUN angles.");
            // Render precision origin is per acquisition: use the EXACT existing source-relative
            // Stage (including its shadow centre and vertex bytes). Common placement stays metadata.
            var selected=is15?first:second;
            var origin=selected.Placement.CameraOffsetFrom(anchor);
            Console.WriteLine(FormattableString.Invariant($"SITE_BOOKMARK_ORIGIN {view}; site={anchor.Site}; drive={selected.Placement.Drive}; shared_origin_world_eus={origin}; native_camera_site_ned={selected.Placement.CameraSite}; render_origin=own optical centre; no geometry translation in renderer"));
            return selected.Stage;
        }
        if (view!="survey") throw new InvalidDataException("Unknown common-site bookmark.");
        // Both patch centres fit in a top-down, baseline-horizontal survey at the same metric scale.
        var a = Place(first,anchor);
        var b = Place(second,anchor);
        var center=(a.ShadowCenter+b.ShadowCenter)/2;
        var horizontal=b.ShadowCenter-a.ShadowCenter;
        horizontal.Y=0;
        var right=Vector3.Normalize(horizontal);
        var up=Vector3.Cross(Vector3.UnitY,right);
        var distance=horizontal.Length();
        if (!float.IsFinite(distance) || distance<1 || distance>100)
            throw new InvalidDataException("Unexpected same-site survey extent.");
        var radius=Vector3.Distance(a.ShadowCenter,b.ShadowCenter)/2+Math.Max(a.ShadowRadius,b.ShadowRadius);
        var height=(distance+4)/(2*MathF.Tan(MathF.PI/8)*(ObservedStereoZone.Width/(float)ObservedStereoZone.Height));
        // Minimum 10 percent screen margin, with additional headroom for observed patch bounds.
        height*=1.25f;
        Console.WriteLine(FormattableString.Invariant($"SITE_SURVEY illustrative shared illumination {sun.Azimuth:R}/{sun.Elevation:R}; gap UNKNOWN; metric patch separation {distance:R} m; no walkability"));
        return new("NASA SITE 3 survey - observed islands, unknown gap (illustration only)",center+height*Vector3.UnitY,
            center,120f,center,radius,marker=>Combine(first,second,anchor),FieldOfView:MathF.PI/4,FixedViewUp:up);
    }

    private static StageMesh Combine(ObservedStereoZone first, ObservedStereoZone second, SitePlacement anchor)
    {
        var a=first.BuildMesh();
        var b=second.BuildMesh();
        var result=ImmutableArray.CreateBuilder<Vertex>(checked(a.Vertices.Length+b.Vertices.Length));
        var offsetA=first.Placement.CameraOffsetFrom(anchor);
        foreach(var v in a.Vertices) result.Add(offsetA==Vector3.Zero?v:v with { Position=v.Position+offsetA });
        var offset=second.Placement.CameraOffsetFrom(anchor);
        foreach(var v in b.Vertices) result.Add(v with { Position=v.Position+offset });
        return new StageMesh(result.MoveToImmutable());
    }

    public static void CheckSurvey(Stage stage, string view, LandingMarker marker, ObservedStereoZone first, ObservedStereoZone second)
    {
        if (stage.Ground is not null || stage.Gravity != 0 || stage.FixedViewUp is not { } up)
            throw new InvalidDataException("Survey must not imply supported ground.");
        var camera=new WalkCamera(stage);
        var eye=camera.Eye; var direction=camera.Direction;
        camera.Walk(1,1,1); camera.Look(.3f,.4f);
        if (camera.CanWalk || camera.Eye != eye || camera.Direction!=direction || camera.Hop())
            throw new InvalidDataException("Survey camera escaped its fixed bookmark.");
        if(Math.Abs(Vector3.Dot(direction,up))>2e-6f || Math.Abs(up.Length()-1)>2e-6f)
            throw new InvalidDataException("Invalid bookmark view basis.");
        var mesh=stage.BuildMesh(marker);
        var expected=view=="sol15"?7_447_926:view=="sol16"?8_800_923:16_248_849;
        if(mesh.Vertices.Length!=expected) throw new InvalidDataException("Unexpected bookmark geometry count.");
        var hash=Convert.ToHexStringLower(SHA256.HashData(MemoryMarshal.AsBytes(mesh.Vertices.AsSpan())));
        if(view is "sol15" or "sol16")
        {
            var drive=view=="sol15"?110:386;
            var source=first.Placement.Drive==drive?first:second;
            var reference=source.Stage;
            var pinnedHash=view=="sol15"?"b9fef1a884fcb73f32997c2add2c4e5f6d8830fe7da3b20a91e6f2eb8dba251d":"16ff0253be20580ded37c36dacf5bf95265dd2896cd7cfc6291db6095f101487";
            if ((stage with { BuildMesh=reference.BuildMesh })!=reference || hash!=pinnedHash)
                throw new InvalidDataException("Source bookmark differs from its original stage or observed mesh bytes.");
            Console.WriteLine($"PASS: local source stage exact; reference mesh SHA256={hash}");
        }
        else
        {
            // Check survey ordering and offsets against stock source meshes directly (no Combine).
            if(first.Placement.Drive==386)(first,second)=(second,first);
            int start=0;
            foreach(var source in new[]{first,second})
            {
                var sourceMesh=source.BuildMesh();
                var shift=source.Placement.CameraOffsetFrom(first.Placement);
                for(var i=0;i<sourceMesh.Vertices.Length;i++)
                {
                    var sourceV=sourceMesh.Vertices[i];
                    var v=mesh.Vertices[start+i];
                    var position=shift==Vector3.Zero?sourceV.Position:sourceV.Position+shift;
                    if(v.Position!=position || v.Normal!=sourceV.Normal || v.Color!=sourceV.Color)
                        throw new InvalidDataException("Survey vertex differs from its original common placement.");
                }
                start+=sourceMesh.Vertices.Length;
            }
            if(start!=mesh.Vertices.Length) throw new InvalidDataException("Survey contains unaccounted vertices.");
            Console.WriteLine($"PASS: survey positions, normals and colors exact against common-site placement oracle; mesh SHA256={hash}");
        }
        var right=Vector3.Normalize(Vector3.Cross(direction,up));
        var fovy=MathF.Tan(stage.FieldOfView/2);
        float maxX=0,maxY=0;
        foreach(var v in mesh.Vertices)
        {
            var rel=v.Position-eye; var depth=Vector3.Dot(rel,direction);
            if(!float.IsFinite(depth) || depth<=.1f || depth>=stage.ViewDistance) throw new InvalidDataException("Bookmark clips measured geometry in depth.");
            maxX=Math.Max(maxX,Math.Abs(Vector3.Dot(rel,right)/(depth*fovy*ObservedStereoZone.Width/ObservedStereoZone.Height)));
            maxY=Math.Max(maxY,Math.Abs(Vector3.Dot(rel,up)/(depth*fovy)));
        }
        if(view=="survey" && (maxX>.95f || maxY>.95f)) throw new InvalidDataException("Wide survey framing clips measured patches.");
        Console.WriteLine(FormattableString.Invariant($"PASS: SITE_BOOKMARK {view}; eye={eye}; target={stage.Target}; fov_deg={float.RadiansToDegrees(stage.FieldOfView):R}; vertices={mesh.Vertices.Length}; ndc_max_abs={maxX:R},{maxY:R}; no ground or synthetic links"));
    }
    private static StageMesh Translate(StageMesh original, Vector3 offset)
    {
        if (original.Lod is not null)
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
                    placed.FieldOfView != local.FieldOfView || placed.Ground is not null ||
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
