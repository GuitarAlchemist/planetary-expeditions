using System.Numerics;
using System.Security.Cryptography;
using System.Text.Json;
using PlanetaryExpeditions.SceneReload;

namespace PlanetaryExpeditions;

/// <summary>Separate, bounded CPU-prepared regional prototype. The source
/// crops are native measured posts; only the C0 strip is explicitly modeled.
/// No renderer activation or change to the ordinary Jezero scene.</summary>
internal sealed class RegionalExpeditionStage
{
    private const string BundleSchema="planetary.regional-expedition-bundle.v1",TransitionSchema="planetary.native-west-transition.v1";
    private const string NativeCtx="16a1aa66c3f48c1bca252795827db7b417876217aff0f5e1aff18027fab2327b";
    private sealed record Bundle(string Schema,string NearSHA256,string RegionalSHA256,string TransitionSHA256,int NearColumns,int NearRows,int RegionalColumns,int RegionalRows,int NativeTriangles,int ModeledTriangles);
    private sealed record Source(string ProductId,string SHA256);
    private sealed record Frame(double FirstPixelEast,double FirstPixelNorth,double EastPerColumn,double NorthPerRow);
    private sealed record Anchor(float LatitudeDeg,float LongitudeDegEast,float ElevationMeters);
    private sealed record Header(string SHA256,int Columns,int Rows,Source Source,Frame LocalFrame,Anchor Anchor,JsonElement? VisualOnly=null);
    private sealed record Row(double North,double InnerElevation,double OuterElevation);
    private sealed record Strip(double InnerEast,double OuterEast,Row[] Rows);
    private sealed record Point(double E,double N);
    private sealed record Transition(string Schema,string Status,string SourceSHA256,string NearLandingSHA256,string NearSouthSHA256,Strip Strip,string RouteName,Point[] RouteEN,double RouteDistanceM,double MaxBoundaryResidualM,double PreflightMaxGrade,double StartClearanceM=0);
    private static readonly JsonSerializerOptions Names=new(JsonSerializerDefaults.Web){RespectRequiredConstructorParameters=true,RespectNullableAnnotations=true,AllowDuplicateProperties=false};
    private readonly TerrainTile near,regional;
    private readonly Transition transition;
    private readonly Vertex[] vertices;
    private readonly Vector2[] points;
    private readonly double[] cumulative;
    private readonly float anchor;
    private readonly float eastInner,eastOuter;
    private readonly Vector3[] inner,outer;

    public const double ScenicSpeed=30; // accelerated virtual camera, not physical walking or rover speed
    public const float ScenicClearance=8;
    public float StartClearance=>transition.StartClearanceM==2?2:ScenicClearance;
    public string DepartureName=>StartClearance==2?"NASA waypoint Sol 91":"Jezero landing reference";
    public float ClearanceAt(double metres){float u=(float)Math.Clamp(metres/60,0,1);u=u*u*(3-2*u);var progress=(float)Math.Clamp(metres/Distance,0,1);var reveal=MathF.Sin(progress*MathF.PI);return StartClearance+(ScenicClearance-StartClearance)*u+16*reveal*reveal;}
    public double Distance => cumulative[^1];
    public double Duration => Distance/ScenicSpeed;
    public Stage Stage {get;}
    public int VertexCount=>vertices.Length;

    private static string SHA(string p){if(new FileInfo(p).Length>1024*1024)throw new InvalidDataException("unbounded regional metadata");return Convert.ToHexStringLower(SHA256.HashData(File.ReadAllBytes(p)));}
    private static T Read<T>(string p) where T:class {if(new FileInfo(p).Length>1024*1024)throw new InvalidDataException("unbounded regional metadata");return JsonSerializer.Deserialize<T>(File.ReadAllText(p),Names)??throw new InvalidDataException("missing regional metadata");}
    public static RegionalExpeditionStage Load(string folder)
    {
        var spec=Read<Bundle>(Path.Combine(folder,"bundle.json"));var file=Path.Combine(folder,"transition.json");
        if(spec.Schema!=BundleSchema||SHA(file)!=spec.TransitionSHA256||spec.NearColumns<2||spec.NearRows<2||spec.RegionalColumns<2||spec.RegionalRows<2||(long)spec.NearColumns*spec.NearRows>150000||(long)spec.RegionalColumns*spec.RegionalRows>20000||spec.NativeTriangles<1||spec.NativeTriangles>340000||spec.ModeledTriangles<2||spec.ModeledTriangles>1022)throw new InvalidDataException("invalid regional bundle");
        var trace=Read<Transition>(file);if(trace.Schema!=TransitionSchema||trace.Status!="MODELED_C0_ROUTE_CPU"||trace.SourceSHA256!=NativeCtx||trace.NearLandingSHA256!="5f0dbb0b69272fb482cb68a54cd9743de28f421cd0fb0512789e1e9f9b8c6802"||trace.NearSouthSHA256!="6eb969234c0fcbc21429d058ea73ffa33c938daa40f79ecef630b7980cc9dbef"||!double.IsFinite(trace.MaxBoundaryResidualM)||trace.MaxBoundaryResidualM<0||trace.MaxBoundaryResidualM>1e-7||!double.IsFinite(trace.PreflightMaxGrade)||trace.PreflightMaxGrade<0||trace.PreflightMaxGrade>.28||trace.StartClearanceM is not (0 or 2)||trace.Strip.Rows.Length is <2 or >512||trace.RouteEN.Length is <2 or >4096)throw new InvalidDataException("unsupported regional transition");
        var n=Path.Combine(folder,"near.json");var f=Path.Combine(folder,"regional.json");var a=Read<Header>(n);var b=Read<Header>(f);
        if(a.VisualOnly is not null||b.VisualOnly is not null||a.SHA256!=spec.NearSHA256||b.SHA256!=spec.RegionalSHA256||a.Columns!=spec.NearColumns||a.Rows!=spec.NearRows||b.Columns!=spec.RegionalColumns||b.Rows!=spec.RegionalRows||a.Anchor!=b.Anchor||a.Source.ProductId!="JEZ_hirise_soc_006_DTM_MOLAtopography_DeltaGeoid_1m_Eqc_latTs0_lon0_blend40"||b.Source.ProductId!="JEZ_ctx_B_soc_008_DTM_MOLAtopography_DeltaGeoid_20m_Eqc_latTs0_lon0"||b.Source.SHA256!=NativeCtx||Math.Abs(a.LocalFrame.FirstPixelEast-trace.Strip.InnerEast)>1e-7||Math.Abs(b.LocalFrame.FirstPixelEast+(b.Columns-1)*b.LocalFrame.EastPerColumn-trace.Strip.OuterEast)>1e-7)throw new InvalidDataException("regional source metadata/edge mismatch");
        if(new FileInfo(Path.ChangeExtension(n,".f32")).Length!=4L*a.Columns*a.Rows||new FileInfo(Path.ChangeExtension(f,".f32")).Length!=4L*b.Columns*b.Rows)throw new InvalidDataException("regional sample size mismatch");return new(TerrainTile.Load(n),TerrainTile.Load(f),trace,spec,a.Anchor.ElevationMeters);
    }
    private RegionalExpeditionStage(TerrainTile near,TerrainTile regional,Transition transition,Bundle bundle,float anchor)
    {
        this.near=near;this.regional=regional;this.transition=transition;this.anchor=anchor;
        eastInner=(float)transition.Strip.InnerEast; eastOuter=(float)transition.Strip.OuterEast;
        if(!float.IsFinite(eastInner)||!float.IsFinite(eastOuter)||eastInner<=eastOuter||eastInner-eastOuter>60)throw new InvalidDataException("unbounded transition width");
        inner=transition.Strip.Rows.Select(x=>Geometry.World(eastInner,(float)x.North,(float)(x.InnerElevation-anchor))).ToArray();
        outer=transition.Strip.Rows.Select(x=>Geometry.World(eastOuter,(float)x.North,(float)(x.OuterElevation-anchor))).ToArray();
        var mesh=new List<Vertex>();mesh.AddRange(near.RegionalNativeGroundMesh());mesh.AddRange(regional.RegionalNativeGroundMesh());
        if(mesh.Count!=bundle.NativeTriangles*3)throw new InvalidDataException("native triangle budget/support mismatch");
        for(int i=0;i<inner.Length;i++)
        {
            ValidateBoundary(inner[i],near);ValidateBoundary(outer[i],regional);
            if(i==0)continue;
            if(!(inner[i].Z<inner[i-1].Z))throw new InvalidDataException("unordered strip north rows");
            Add(outer[i-1],inner[i-1],inner[i]);Add(outer[i-1],inner[i],outer[i]);
            void Add(Vector3 a,Vector3 b,Vector3 c)
            {
                var n=Vector3.Normalize(Vector3.Cross(b-a,c-a));if(n.Y<0)n=-n;
                if(!float.IsFinite(n.Y)||n.Y<1/MathF.Sqrt(1+.28f*.28f))throw new InvalidDataException("unsupported modeled triangle grade");
                mesh.Add(new(a,n,PebbleLayout.GroundColor));mesh.Add(new(b,n,PebbleLayout.GroundColor));mesh.Add(new(c,n,PebbleLayout.GroundColor));
            }
        }
        if(mesh.Count!=(bundle.NativeTriangles+bundle.ModeledTriangles)*3)throw new InvalidDataException("modeled strip budget mismatch");vertices=[..mesh];
        points=transition.RouteEN.Select(p=>new Vector2((float)p.E,(float)p.N)).ToArray();cumulative=new double[points.Length];
        for(int i=1;i<points.Length;i++)cumulative[i]=cumulative[i-1]+Vector2.Distance(points[i-1],points[i]);
        if(StartClearance==2&&Vector2.Distance(points[0],new Vector2(79.118034f,-48.595177f))>.001f)throw new InvalidDataException("Sol 91 departure does not match the real waypoint");
        if(Math.Abs(Distance-transition.RouteDistanceM)>.01||Distance>3000||!double.IsFinite(Distance))throw new InvalidDataException("regional route length mismatch");
        for(double d=0;d<=Distance;d+=.5)if(TrySample(d) is null)throw new InvalidDataException("unsupported regional route segment");
        var first=TrySample(0)??throw new InvalidDataException("unsupported start");
        if(TrySample(Distance) is null)throw new InvalidDataException("unsupported destination");
        Stage=new Stage("Planetary Expeditions - Sol 434 REGIONAL [native + modeled seam]",first.Eye,first.Target,3000,Geometry.World(0,0,0),100,_=>new StageMesh([..vertices]),Ground,Gravity:0,WalkSpeed:1.4f);
        void ValidateBoundary(Vector3 p,TerrainTile t)
        {
            if(t.RegionalNativeGround(p.X,-p.Z) is not {} z||Math.Abs(z-p.Y)>.001f)throw new InvalidDataException("regional C0 boundary mismatch");
        }
    }
    public float? Ground(float east,float north)
    {
        if(!float.IsFinite(east)||!float.IsFinite(north))return null;
        if(east>eastInner)return near.RegionalNativeGround(east,north);
        if(east<eastOuter)return regional.RegionalNativeGround(east,north);
        if(north< -inner[0].Z||north> -inner[^1].Z)return null;
        var lo=0;var hi=inner.Length-1;while(hi-lo>1){int mid=(lo+hi)/2;if(north>= -inner[mid].Z)lo=mid;else hi=mid;}
        var x=(east-eastOuter)/(eastInner-eastOuter);var y=(north+inner[lo].Z)/(inner[lo].Z-inner[hi].Z);
        var a=outer[lo].Y;var b=inner[lo].Y;var d=inner[hi].Y;var e=outer[hi].Y;
        return x>=y?a+(b-a)*x+(d-b)*y:a+(d-e)*x+(e-a)*y;
    }
    private Vector2 At(double d)
    {
        d=Math.Clamp(d,0,Distance);var i=Array.BinarySearch(cumulative,d);
        if(i>=0)return points[i];i=~i;var f=(float)((d-cumulative[i-1])/(cumulative[i]-cumulative[i-1]));return Vector2.Lerp(points[i-1],points[i],f);
    }
    // At the destination, hold the geographically exact eye and slowly turn to reveal the mapped relief.
    internal RegionalMap BuildMissionMap(Vertex[]? visualContext)
    {
        var route=new List<Vector2>();var distances=new List<double>();
        for(double d=0;d<Distance;d+=20){route.Add(At(d));distances.Add(d);}
        route.Add(At(Distance));distances.Add(Distance);
        return RegionalMap.Create(route,visualContext??[],distances);
    }
    public ExploreView ArrivalPan(double seconds)
    {
        var end=TrySample(Distance)!.Value;
        if(!double.IsFinite(seconds))throw new ArgumentOutOfRangeException(nameof(seconds));
        var d=Vector3.Normalize(end.Target-end.Eye);
        var yaw=MathF.Atan2(d.X,-d.Z);
        float t=Math.Clamp((float)(seconds/8),0,1);t=t*t*(3-2*t);
        yaw-=float.DegreesToRadians(50)*t;
        float pitch=float.Lerp(MathF.Asin(d.Y),float.DegreesToRadians(4),t);
        var (sin,cos)=MathF.SinCos(yaw);
        var target=end.Eye+Geometry.World(sin*MathF.Cos(pitch),cos*MathF.Cos(pitch),MathF.Sin(pitch))*30;
        return new ExploreView(end.Eye,target);
    }
    public ExploreView? TrySample(double travelledMetres)
    {
        if(!double.IsFinite(travelledMetres)||travelledMetres<0||travelledMetres>Distance)return null;
        var p=At(travelledMetres);if(Ground(p.X,p.Y) is not {} h)return null;
        var look=At(Math.Min(Distance,travelledMetres+30));if(Vector2.DistanceSquared(look,p)<.001f){var before=At(Math.Max(0,travelledMetres-30));look=p+Vector2.Normalize(p-before)*30;}
        var clearance=ClearanceAt(travelledMetres);var eye=Geometry.World(p.X,p.Y,h+clearance);
        if(StartClearance==2&&travelledMetres<60)
        {
            // Reuse the measured end-of-Sol91 viewing direction, then turn gradually toward the regional route.
            var delta=look-p;double heading=Math.Atan2(delta.X,delta.Y);double initial=Math.Atan2(1.89786,-.630951);float u=(float)(travelledMetres/60);u=u*u*(3-2*u);
            var yaw=initial+Math.IEEERemainder(heading-initial,Math.Tau)*u;var aimDirection=Geometry.World((float)Math.Sin(yaw),(float)Math.Cos(yaw),-.066f*u);
            var target=eye+aimDirection*float.Lerp(2,Vector2.Distance(p,look),u);return new ExploreView(eye,target);
        }
        // Look toward the horizon rather than diving the view into the ground when altitude increases.
        float horizontalLook=Vector2.Distance(look,p);
        var aim=Geometry.World(look.X,look.Y,eye.Y-horizontalLook*.066f);return new ExploreView(eye,aim);
    }
}

/// <summary>Presented-frame commit for the accelerated scenic camera. A stall,
/// minimize or failed present never jumps the camera by a large wall-time delta.</summary>
internal sealed class RegionalScenicPlayback
{
    private readonly RegionalExpeditionStage stage;
    private bool began;
    public RegionalScenicPlayback(RegionalExpeditionStage stage)=>this.stage=stage;
    public double Travelled {get;private set;}
    public bool Arrived=>began&&Travelled>=stage.Distance;
    public (double Distance,ExploreView View) Next(double wallDelta)
    {
        if(!double.IsFinite(wallDelta)||wallDelta<0)throw new ArgumentOutOfRangeException(nameof(wallDelta));
        var distance=began?Math.Min(stage.Distance,Travelled+RegionalExpeditionStage.ScenicSpeed*Math.Min(wallDelta,1d/60)):0;
        return (distance,stage.TrySample(distance)??throw new InvalidDataException("regional route sample no longer supported"));
    }
    public void Present(double distance)
    {
        if(!double.IsFinite(distance)||distance<Travelled||distance>stage.Distance||distance-Travelled>.500000001||(!began&&distance!=0))throw new InvalidDataException("invalid regional presented-frame progress");
        began=true;Travelled=distance;
    }
}
/// <summary>Optional far-pass drawing only. It owns no Ground function or
/// route data. The existing renderer clears far depth before drawing the
/// authoritative regional stage, so a visual overlap never changes collision.</summary>
internal static class RegionalBackdrop
{
    private const string NativeSampleSha="95e0f863c03c7bfd27d5a9e1a1592770e0e94de6b3e807d03e79c23d01f359fa";
    private const string ExistingVisualSampleSha="7ce31e9e318e4157ca59afe313cfd5a1e66b771a93e08b3ed3793edd1b260f2a";
    private const string SourceSha="16a1aa66c3f48c1bca252795827db7b417876217aff0f5e1aff18027fab2327b";
    public static Vertex[] Load(string description,out string provenance)
    {
        if(new FileInfo(description).Length>1024*1024)throw new InvalidDataException("unbounded visual-only backdrop metadata");
        using var doc=JsonDocument.Parse(File.ReadAllText(description));var j=doc.RootElement;
        JsonElement Get(JsonElement o,string name)=>o.EnumerateObject().Single(x=>x.Name.Equals(name,StringComparison.OrdinalIgnoreCase)).Value;
        var source=Get(j,"source");var anchor=Get(j,"anchor");var frame=Get(j,"localFrame");var sha=Get(j,"sha256").GetString();
        if(sha is not (NativeSampleSha or ExistingVisualSampleSha)||Get(j,"columns").GetInt32()!=1596||Get(j,"rows").GetInt32()!=1512||Get(j,"visualOnly").ValueKind!=JsonValueKind.Object||Get(source,"productId").GetString()!="JEZ_ctx_B_soc_008_DTM_MOLAtopography_DeltaGeoid_20m_Eqc_latTs0_lon0"||Get(source,"sha256").GetString()!=SourceSha||Get(anchor,"latitudeDeg").GetDouble()!=18.4447||Get(anchor,"longitudeDegEast").GetDouble()!=77.4508||Math.Abs(Get(anchor,"elevationMeters").GetDouble()+2569.8335)>.0001||Math.Abs(Get(frame,"firstPixelEast").GetDouble()+16315.944982891688)>1e-5||Math.Abs(Get(frame,"firstPixelNorth").GetDouble()-16379.126779873623)>1e-5||Math.Abs(Get(frame,"eastPerColumn").GetDouble()-18.97258930923926)>1e-6||Get(frame,"northPerRow").GetDouble()!=-20||new FileInfo(Path.ChangeExtension(description,".f32")).Length!=1596L*1512*4)throw new InvalidDataException("backdrop must be a recognized visual-only CTX source in Jezero anchor frame");
        var tile=TerrainTile.Load(description);
        if(tile.RegionalNativeGround(0,0) is not null)throw new InvalidDataException("visual-only backdrop must not offer collision");
        provenance=sha==NativeSampleSha?"raw native CTX posts, coarse 80m display triangles; no curvature/blend":"existing visual-only CTX cache, modeled near blend and curvature";
        return tile.BuildDistantMesh(4);
    }
}