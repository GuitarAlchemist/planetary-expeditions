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
