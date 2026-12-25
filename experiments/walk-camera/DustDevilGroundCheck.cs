using System.Globalization;
using System.Numerics;
using PlanetaryExpeditions;

/// <summary>Checks when and where the dust devil stands, and what must be refused, without a window.</summary>
internal static class DustDevilGroundCheck
{
    public static void Run(Action<string, bool, string> check)
    {
        check("no dust devil unless asked", DustDevil.Read(null, "4") is null && DustDevil.Read("", null) is null && DustDevil.Read("0", "not a number") is null, "unset, empty and 0");
        check("the dust devil's settings are read", DustDevil.Read("1", "4.25") == new DustDevil.Request(false, 4.25f) && DustDevil.Read("probe", null) == new DustDevil.Request(true, 10.5f), "1 at 4.25 s, probe at the middle");
        check("gust and diagnostic explicitly opt in to the local skirt", DustDevil.Read("gust", "8") == new DustDevil.Request(false,8,true) && DustDevil.Read("gust-probe", "8") == new DustDevil.Request(true,8,true), "legacy modes unchanged");
        foreach (var (mode, seconds) in new[] { ("yes", "4"), ("1", ""), ("1", "soon"), ("1", "4,5"), ("1", "NaN"), ("1", "Infinity"), ("1", "-0.1"), ("probe", "21.01") })
        {
            Refused($"setting {mode} at '{seconds}'", DustDevil.Variable, () => DustDevil.Read(mode, seconds));
        }

        var (start, end) = (DustDevil.PlaceAt(0), DustDevil.PlaceAt(DustDevil.LastSecond));
        var length = Math.Sqrt(Math.Pow(end.East - start.East, 2) + Math.Pow(end.North - start.North, 2));
        var uneven = Enumerable.Range(0, 21).Max(s => Math.Abs(Vector2.Distance(At(s), At(s + 1)) - 5.3f));
        check("it moves 5.3 m every second, in a line", Math.Abs(length - 111.3) < 0.01 && uneven < 1e-3, $"{length:F1} m in 21 s");

        static float? Slope(float east, float north) => (0.05f * east) - (0.03f * north);
        foreach (var second in new[] { 0f, 4, 21 })
        {
            var devil = DustDevil.OnGround(new(false, second), Slope);
            var (east, north) = DustDevil.PlaceAt(second);
            var foot = Geometry.World(east, north, Slope(east, north)!.Value);
            var card = devil.Card();
            check($"at second {second} it stands on the ground", devil.Foot == foot && card.Length == 6 && card.All(v => v.Position == foot && v.Color.X == second), $"{devil.Foot}");
        }

        Refused("no terrain", "--terrain", () => DustDevil.OnGround(new(false, 4), null));
        Refused("ground that is not a number", "no ground on its path", () => DustDevil.OnGround(new(false, 4), (_, _) => float.NaN));
        var hole = DustDevil.PlaceAt(16);
        Refused("a 1 m hole elsewhere on the path", "no ground on its path", () => DustDevil.OnGround(new(false, 4),
            (e, n) => Math.Abs(e - hole.East) < 0.5f && Math.Abs(n - hole.North) < 0.5f ? null : Slope(e, n)));

        void Refused(string name, string reason, Action run)
        {
            var message = "accepted";
            try { run(); }
            catch (InvalidDataException e) { message = e.Message; }
            check($"dust devil refused, {name}", message.Contains(reason, StringComparison.Ordinal), message);
        }

        static Vector2 At(float second) => new(DustDevil.PlaceAt(second).East, DustDevil.PlaceAt(second).North);
    }

    internal static void RunMoonCompatibility(Action<string,bool,string> check,string fixture,string shapes,string terrain)
    {
        bool Rejected(DustDevil.Request request){try{DustDevil.RequireCompatibleSky(request,true);return false;}catch(InvalidDataException){return true;}}
        check("legacy moon-fixture refusal remains exact",Rejected(new(false,4))&&Rejected(new(true,4))&&!Rejected(new(false,4,true))&&!Rejected(new(true,4,true)),"only explicit gust variants can seek runtime proof");
        static Vertex Ray(Vector3 position)=>new(position,Vector3.Zero,Vector3.One);
        static Matrix4x4 View(Vector3 eye,Vector3 direction)
        {
            var p=Matrix4x4.CreatePerspectiveFieldOfView(float.DegreesToRadians(38),16/9f,.1f,1200);p.M22=-p.M22;
            return Matrix4x4.CreateLookTo(eye,Vector3.Normalize(direction),Vector3.UnitY)*p;
        }
        var foot=new Vector3(0,0,-100);
        var occupied=Vector3.Normalize(foot+Vector3.UnitY*19);
        var overlap=DustMoonExclusion.FromGeometry([Ray(occupied),Ray(occupied+.001f*Vector3.UnitX),Ray(occupied+.001f*Vector3.UnitY)])!.Value;
        var high=Vector3.Normalize(new Vector3(0,1,-.2f));
        var separate=DustMoonExclusion.FromGeometry([Ray(high),Ray(high+.01f*Vector3.UnitX),Ray(high+.01f*Vector3.UnitZ)])!.Value;
        var v=View(Vector3.Zero,-Vector3.UnitZ);
        check("overlapping moon rays prevent a dust draw",!overlap.Clear(v,foot)&&separate.Clear(v,foot),"actual angular cones: overlap refused, distinct admitted");
        check("moon protection ignores which way the camera looks",separate.Clear(View(Vector3.Zero,Vector3.UnitX),foot)&&!overlap.Clear(View(Vector3.Zero,Vector3.UnitX),foot),"same positions, turned 90 degrees");
        check("near camera and invalid bounds fail closed",!separate.Clear(View(foot+Vector3.UnitY*19,Vector3.UnitX),foot)&&!separate.Clear(default,foot)&&DustMoonExclusion.FromGeometry([Ray(Vector3.UnitX),Ray(-Vector3.UnitX)]) is null&&DustMoonExclusion.FromGeometry([Ray(new(float.NaN,0,1))]) is null,"inside card bound, invalid frame, contradictory or invalid sky");

        // Use actual GPU geometry inputs, including the measured shape variant used in the demonstration.
        var sky=MoonSky.Load(fixture);
        var ground=TerrainTile.Load(terrain).GroundLevelStage().Ground!;
        var geometry=MeasuredMoonShapes.Build(shapes,sky);
        var real=DustMoonExclusion.FromGeometry(geometry);
        check("actual measured moon mesh yields a protective angular cone",real is {} cap&&geometry.All(ray=>Vector3.Dot(Vector3.Normalize(ray.Position),cap.Axis)>=MathF.Cos(cap.HalfAngle)-1e-6f),$"{geometry.Length} vertices, half angle {float.RadiansToDegrees(real?.HalfAngle??0):F3} degrees");
        if(real is null)return;
        int admitted=0,refused=0;double leastGap=double.PositiveInfinity;
        foreach(var second in new[]{0f,4,10.5f,17,21})
        {
            var supported=DustDevil.OnGround(new(false,second,true),ground).Foot;
            foreach(var observer in new[]{new Vector2(-129,20),new Vector2(-20,0),new Vector2(60,-40),new Vector2(140,-30)})
            {
                if(ground(observer.X,observer.Y) is not {} h)continue;
                var eye=Geometry.World(observer.X,observer.Y,h+2);
                var look=Vector3.Normalize(supported-eye);
                if(!real.Value.Clear(View(eye,look),supported)){refused++;continue;}
                admitted++;
                // Independent angular interval: use explicit eye coordinate and all actual sky vertices, not the cap axis.
                var toCenter=supported+19*Vector3.UnitY-eye;
                var direction=Vector3.Normalize(toCenter);
                var cone=Math.Asin(Math.Sqrt(9*9+21*21)/toCenter.Length());
                var nearest=geometry.Min(vertex=>Math.Acos(Math.Clamp(Vector3.Dot(Vector3.Normalize(vertex.Position),direction),-1d,1d)));
                leastGap=Math.Min(leastGap,nearest-cone);
            }
        }
        check("current demo fixture admits separated dust, abstains near overlap",admitted>0&&refused>0&&leastGap>.01,$"admitted {admitted}, skipped {refused}, individual-ray gap >= {leastGap*180/Math.PI:F3} deg (CPU angular bound, not GPU pixels)");
    }
    /// <summary>On the real tile, from the camera of mars-atmosphere/views/away.json: on the ground, and in sight.</summary>
    public static void RunMeasured(Func<float, float, float?> ground, Action<string, bool, string> check)
    {
        var eye = Geometry.World(4.990911f, -5.155246f, 1.919826f);
        var look = Geometry.World(0.9848078f, -0.1736482f, 0);
        var projection = Matrix4x4.CreatePerspectiveFieldOfView(float.DegreesToRadians(38), 1280 / 720f, 0.1f, 1200);
        projection.M22 = -projection.M22;
        var view = Matrix4x4.CreateLookTo(eye, look, Vector3.UnitY) * projection;
        foreach (var second in new[] { 0f, 4, 10.5f, 17, 21 })
        {
            var foot = DustDevil.OnGround(new(false, second), ground).Foot;
            check($"dust devil on measured ground at second {second}", foot.Y == ground(foot.X, -foot.Z), string.Create(CultureInfo.InvariantCulture, $"{foot.X:F2} m east, {-foot.Z:F2} m north, {foot.Y:F3} m up"));

            // The lowest part of the axis that the ground between does not hide.
            var hidden = 0f;
            for (var t = 0.01f; t < 0.995f; t += 0.002f)
            {
                var (x, z) = (float.Lerp(eye.X, foot.X, t), float.Lerp(eye.Z, foot.Z, t));
                if (ground(x, -z) is { } g) hidden = MathF.Max(hidden, eye.Y + ((g - eye.Y) / t) - foot.Y);
            }

            Vector2 Screen(float up)
            {
                var p = Vector4.Transform(new Vector4(foot + new Vector3(0, up, 0), 1), view);
                return new((p.X / p.W + 1) * 640, (p.Y / p.W + 1) * 360);
            }

            var (low, high) = (Screen(0), Screen(40));
            var across = 9 * 1280 / (2 * MathF.Tan(float.DegreesToRadians(19)) * (1280 / 720f) * Vector3.Distance(foot, eye));
            check($"and in sight of the fixed camera at second {second}", hidden < 10 && low.X - across > 0 && low.X + across < 1280 && high.Y > 0, string.Create(CultureInfo.InvariantCulture,
                $"at 1280 x 720 foot at {low.X:F0}, {low.Y:F0}, top at {high.X:F0}, {high.Y:F0}, card {across:F0} px to each side; the lowest {hidden:F1} m behind the ground between"));
        }
    }
}
