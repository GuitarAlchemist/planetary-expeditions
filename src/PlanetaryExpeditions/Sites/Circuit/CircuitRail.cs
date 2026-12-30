using System.Numerics;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.Json;

namespace PlanetaryExpeditions;

/// <summary>One shot, as it is written in the file: where the eye passes and what it looks at, in metres east and north of the place, and above its drawn ground.</summary>
internal sealed record CircuitShot(string Id, (string En, string Fr) Name, (string En, string Fr) Line, double Seconds, CircuitKey[] Keys)
{
    /// <summary>In place of keys: a way that was drawn elsewhere, one point every so many of a second, played as it is.</summary>
    public CircuitWay? Way { get; init; }

    /// <summary>The camera of a film and not a visitor's: it may pass nearer the ground, under <see cref="CircuitGround.Film"/>.</summary>
    public bool Film { get; init; }

    /// <summary>The first need that is not there, or null.</summary>
}

internal readonly record struct CircuitKey(float East, float North, float Above, float LookEast, float LookNorth, float LookAbove);

/// <param name="Every">Seconds between two points.</param>
/// <param name="Points">Eye and look, east north up in metres from the anchor of the place.</param>
internal sealed record CircuitWay(double Every, (Vector3 Eye, Vector3 Look)[] Points)
{
    /// <summary>Uniform Catmull-Rom through the points, straight on at both ends.</summary>
    public (Vector3 Eye, Vector3 Look) At(double seconds)
    {
        var x = Math.Clamp(seconds / Every, 0, Points.Length - 1);
        var i = Math.Min((int)x, Points.Length - 2);
        var t = (float)(x - i);
        var (a, b, c, d) = (i > 0 ? Points[i - 1] : Beyond(Points[0], Points[1]), Points[i], Points[i + 1], i + 2 < Points.Length ? Points[i + 2] : Beyond(Points[^1], Points[^2]));
        return (Vector(a.Eye, b.Eye, c.Eye, d.Eye), Vector(a.Look, b.Look, c.Look, d.Look));

        Vector3 Vector(Vector3 p, Vector3 q, Vector3 r, Vector3 s) => .5f * ((2 * q) + ((r - p) * t) + (((2 * p) - (5 * q) + (4 * r) - s) * (t * t)) + (((3 * q) - p - (3 * r) + s) * (t * t * t)));
        static (Vector3 Eye, Vector3 Look) Beyond((Vector3 Eye, Vector3 Look) end, (Vector3 Eye, Vector3 Look) inside) => ((2 * end.Eye) - inside.Eye, (2 * end.Look) - inside.Look);
    }
}

/// <summary>What a place answers to a rail. It is asked, never changed.</summary>
/// <param name="Relief">The drawn ground, by east and north. Null outside.</param>
/// <param name="Free">Whether the eye may be there: the place's own rule, not a softer one.</param>
/// <param name="Standing">The one place of the eye where nothing moves, or null.</param>
internal sealed record CircuitGround(Func<float, float, float?> Relief, Func<Vector3, bool> Free, Vector3? Standing)
{
    /// <summary>
    /// Whether the camera of a film may be there: inside, clear of the stones, and this far above the drawn ground, right under it and half as far
    /// a third of a metre around. Null: the place is only for a visitor's height.
    /// </summary>
    public Func<Vector3, bool>? Film { get; init; }

    internal const float FilmClearance = .6f; // CHOSEN: under it the ground's own drawing is too coarse, and the near plane is a tenth of a metre

    internal static bool ClearForFilm(Func<float, float, float?> relief, Vector3 eye)
    {
        for (var i = 0; i < 9; i++)
        {
            var (sin, cos) = i == 0 ? (0, 0) : MathF.SinCos(i * MathF.PI / 4);
            if (!(eye.Y - relief(eye.X + (sin / 3), -eye.Z + (cos / 3)) >= (i == 0 ? FilmClearance : FilmClearance / 2))) return false;
        }

        return true;
    }
}

/// <summary>
/// A shot laid over the real ground of its place, and checked from end to end before a single frame of it is shown. The way is a natural cubic
/// spline: place, speed and acceleration go on without a step. The eye goes along it at one speed, so the shot already moves when it appears and
/// still moves when it goes. No clock here: the same instant is always the same pose, whatever the frames did.
/// </summary>
internal sealed class CircuitRail
{
    // CHOSEN, for a large screen: slower reads as a still picture, faster cannot be followed.
    internal const float LeastTravel = 4, LeastTurn = 30, MostSpeed = 4, MostTurnPerSecond = 16, MostJerk = 40;
    internal const double LeastSeconds = 4, MostSeconds = 30, Step = 1 / 120d;

    private readonly Vector3[] _eye, _look; // one every Step
    public string Id { get; }
    public double Seconds { get; }
    public string Sha256 { get; }
    /// <summary>Metres travelled, degrees turned, the greatest speed and the greatest turn in a second, and the nearest the eye comes to the drawn ground.</summary>
    public (float Travel, float Turned, float Speed, float TurnRate, float Lowest) Measured { get; }

    private CircuitRail(string id, double seconds, Vector3[] eye, Vector3[] look, (float, float, float, float, float) measured)
    {
        (Id, Seconds, _eye, _look, Measured) = (id, seconds, eye, look, measured);
        Sha256 = Convert.ToHexString(SHA256.HashData([.. MemoryMarshal.AsBytes<Vector3>(eye), .. MemoryMarshal.AsBytes<Vector3>(look)]));
    }

    public (Vector3 Eye, Vector3 Direction) At(double seconds)
    {
        var x = Math.Clamp(seconds, 0, Seconds) / Step;
        var i = Math.Min((int)x, _eye.Length - 2);
        var t = (float)(x - i);
        return (Vector3.Lerp(_eye[i], _eye[i + 1], t), Vector3.Normalize(Vector3.Lerp(_look[i], _look[i + 1], t)));
    }

    /// <summary>The rail, or why it can't be shown. It is refused whole: nothing is bent to make it pass.</summary>
    public static CircuitRail? Lay(CircuitShot shot, CircuitGround ground, out string? why)
    {
        why = null;
        if (shot.Film) ground = ground with { Standing = null }; // the eye of a film goes along its way even where a visitor stands still
        var free = shot.Film ? ground.Film : ground.Free;
        if (free is null) why = "this place has no height for the camera of a film";
        else if (!shot.Film && shot.Way is not null && ground.Standing is not null) why = "one only looks around there";
        else if (shot.Way is null && shot.Keys.Length is < 3 or > 12) why = "a rail has 3 to 12 keys";
        else if (!(shot.Seconds is >= LeastSeconds and <= MostSeconds)) why = $"a shot lasts {LeastSeconds} to {MostSeconds} s";
        else if (shot.Keys.Any(k => !float.IsFinite(k.East + k.North + k.Above + k.LookEast + k.LookNorth + k.LookAbove))) why = "a key is no number";
        if (why is not null) return null;

        var count = (int)Math.Round(shot.Seconds / Step) + 1;
        var (eye, look) = (new Vector3[count], new Vector3[count]);
        if (shot.Way is { } drawn)
        {
            if (drawn.Points.Length < 4 || !(drawn.Every > 0) || Math.Abs((drawn.Every * (drawn.Points.Length - 1)) - shot.Seconds) > 1e-6 || drawn.Points.Any(p => !float.IsFinite(p.Eye.LengthSquared()) || !(p.Look.Length() is > .9f and < 1.1f)))
            {
                why = "the points of the way are too few, or do not last as long as the shot, or are no numbers";
                return null;
            }

            for (var i = 0; i < count; i++)
            {
                var (at, to) = drawn.At(i * Step);
                (eye[i], look[i]) = (Geometry.World(at.X, at.Y, at.Z), Vector3.Normalize(Geometry.World(to.X, to.Y, to.Z)));
            }

            return Judge(shot, ground, free!, eye, look, out why);
        }

        var (eyes, looks) = (new Vector3[shot.Keys.Length], new Vector3[shot.Keys.Length]);
        foreach (var (i, k) in shot.Keys.Index())
        {
            if (ground.Relief(k.LookEast, k.LookNorth) is not { } there) { why = $"key {i + 1} looks at a ground that is not measured"; return null; }
            looks[i] = Geometry.World(k.LookEast, k.LookNorth, there + k.LookAbove);
            if (ground.Standing is { } only) { eyes[i] = only; continue; }
            if (ground.Relief(k.East, k.North) is not { } under) { why = $"key {i + 1} is outside the measured ground"; return null; }
            eyes[i] = Geometry.World(k.East, k.North, under + k.Above);
        }

        var way = new Spline(ground.Standing is null ? eyes : looks, ground.Standing is null ? eyes : looks); // the parameter: metres along whatever moves
        var place = new Spline(eyes, ground.Standing is null ? eyes : looks);
        var gaze = new Spline(looks, ground.Standing is null ? eyes : looks);
        if (!(way.Length > .5f)) { why = "it does not move"; return null; }
        for (var i = 0; i < count; i++)
        {
            var u = way.At(i / (float)(count - 1));
            eye[i] = ground.Standing ?? place.Value(u);
            var to = gaze.Value(u) - eye[i];
            if (to.Length() < 1.5f) { why = $"it looks at itself at {i * Step:F1} s"; return null; }
            look[i] = Vector3.Normalize(to);
        }

        return Judge(shot, ground, free!, eye, look, out why);
    }

    private static CircuitRail? Judge(CircuitShot shot, CircuitGround ground, Func<Vector3, bool> free, Vector3[] eye, Vector3[] look, out string? why)
    {
        why = null;
        var count = eye.Length;
        var (travel, turned, speed, rate, lowest) = (0f, 0f, 0f, 0f, float.MaxValue);
        for (var i = 0; i < count; i++)
        {
            if (ground.Standing is null && !free(eye[i])) { why = $"the eye would be in the ground, in a stone or outside at {i * Step:F2} s, {eye[i].X:F1} east {-eye[i].Z:F1} north"; return null; }
            if (ground.Relief(eye[i].X, -eye[i].Z) is { } below) lowest = Math.Min(lowest, eye[i].Y - below);
            if (i == 0) continue;
            var metres = Vector3.Distance(eye[i], eye[i - 1]);
            var degrees = float.RadiansToDegrees(MathF.Atan2(Vector3.Cross(look[i], look[i - 1]).Length(), Vector3.Dot(look[i], look[i - 1])));
            (travel, turned, speed, rate) = (travel + metres, turned + degrees, MathF.Max(speed, metres / (float)Step), MathF.Max(rate, degrees / (float)Step));
        }

        // A second difference that jumps is a jolt on the screen, whatever the speed.
        const int apart = 6; // a twentieth of a second: nearer, the rounding of the numbers is all one sees
        for (var i = 3 * apart; i < count; i++)
        {
            var jolt = (eye[i] - (3 * eye[i - apart]) + (3 * eye[i - (2 * apart)]) - eye[i - (3 * apart)]).Length() / MathF.Pow(apart * (float)Step, 3);
            if (jolt > MostJerk) { why = $"the eye jolts at {i * Step:F2} s"; return null; }
        }

        if (ground.Standing is null ? travel < LeastTravel : turned < LeastTurn) why = $"too still: {travel:F1} m, {turned:F0} degrees in {shot.Seconds:F0} s";
        else if (speed > MostSpeed) why = $"too fast: {speed:F1} m/s";
        else if (rate > MostTurnPerSecond) why = $"it turns too fast: {rate:F0} degrees a second";
        else if (look.Any(d => MathF.Abs(d.Y) > .8f)) why = "it looks too steeply";
        return why is null ? new(shot.Id, (count - 1) * Step, eye, look, (travel, turned, speed, rate, lowest)) : null;
    }

    /// <summary>A natural cubic spline over metres along its keys, with its own length measured, so that equal times are equal ways.</summary>
    private sealed class Spline
    {
        private readonly float[] _at;
        private readonly Vector3[] _value, _second;
        private readonly float[] _along = new float[2049];

        public Spline(Vector3[] values, Vector3[] metres)
        {
            var n = values.Length;
            (_value, _second, _at) = (values, new Vector3[n], new float[n]);
            for (var i = 1; i < n; i++) _at[i] = _at[i - 1] + MathF.Max(.01f, Vector3.Distance(metres[i], metres[i - 1]));
            var (upper, right) = (new float[n], new Vector3[n]);
            for (var i = 1; i < n - 1; i++)
            {
                var (before, after) = (_at[i] - _at[i - 1], _at[i + 1] - _at[i]);
                var pivot = (2 * (before + after)) - (before * upper[i - 1]);
                upper[i] = after / pivot;
                right[i] = ((6 * (((values[i + 1] - values[i]) / after) - ((values[i] - values[i - 1]) / before))) - (before * right[i - 1])) / pivot;
            }

            for (var i = n - 2; i > 0; i--) _second[i] = right[i] - (upper[i] * _second[i + 1]);
            var last = Value(0);
            for (var i = 1; i < _along.Length; i++)
            {
                var next = Value(_at[^1] * i / (_along.Length - 1));
                _along[i] = _along[i - 1] + Vector3.Distance(last, next);
                last = next;
            }
        }

        public float Length => _along[^1];

        /// <summary>The parameter at a share of the whole way.</summary>
        public float At(float share)
        {
            var wanted = Math.Clamp(share, 0, 1) * Length;
            var i = Array.BinarySearch(_along, wanted);
            if (i < 0) i = ~i - 1;
            i = Math.Clamp(i, 0, _along.Length - 2);
            var part = _along[i + 1] > _along[i] ? (wanted - _along[i]) / (_along[i + 1] - _along[i]) : 0;
            return _at[^1] * (i + part) / (_along.Length - 1);
        }

        public Vector3 Value(float u)
        {
            var i = 0;
            while (i < _at.Length - 2 && u > _at[i + 1]) i++;
            var h = _at[i + 1] - _at[i];
            var (a, b) = ((_at[i + 1] - u) / h, (u - _at[i]) / h);
            return (a * _value[i]) + (b * _value[i + 1]) + ((((a * a * a) - a) * _second[i]) + (((b * b * b) - b) * _second[i + 1])) * (h * h / 6);
        }
    }
}

/// <summary>The file of the shots. Small, for a person to read and correct; its hash is said at each start.</summary>
internal sealed record CircuitFile(CircuitShot[] Shots, string Sha256)
{
    public const string Schema = "planetary.circuit/1";

    public static CircuitFile Load(string path)
    {
        if (new FileInfo(path) is not { Exists: true, Length: > 0 and <= 512 * 1024 }) throw new InvalidDataException("the file of the shots is missing or too long");
        var bytes = File.ReadAllBytes(path);
        using var json = JsonDocument.Parse(bytes);
        var root = json.RootElement;
        if (root.GetProperty("schema").GetString() != Schema) throw new InvalidDataException("the file of the shots is of another form");
        // One number for all the shots; a shot may still say its own. The points of a way then share it out: a slower round is this number and nothing else.
        double? all = root.TryGetProperty("seconds", out var every) ? every.GetDouble() : null;
        double Seconds(JsonElement s) => s.TryGetProperty("seconds", out var own) ? own.GetDouble() : all ?? throw new InvalidDataException("no duration: neither for all the shots nor for one");
        var shots = root.GetProperty("shots").EnumerateArray().Select(s => new CircuitShot(s.GetProperty("id").GetString()!, Words(s, "name"), Words(s, "line"), Seconds(s),
            s.TryGetProperty("keys", out var keys) ? [.. keys.EnumerateArray().Select(Key)] : []) { Way = s.TryGetProperty("way", out var w) ? Way(w, Seconds(s)) : null, Film = s.TryGetProperty("camera", out var c) && (c.GetString() is "film" ? true : c.GetString() is "visitor" ? false : throw new InvalidDataException("a camera is visitor or film")) }).ToArray();
        if (shots.Any(s => s.Way is null == s.Keys.Length is 0)) throw new InvalidDataException("a shot has keys or a way, one of them");
        if (shots.Length is < 1 or > 40 || shots.Select(s => s.Id).Distinct().Count() != shots.Length) throw new InvalidDataException("no shot, too many, or one twice");
        return new(shots, Convert.ToHexString(SHA256.HashData(bytes)));

        static (string, string) Words(JsonElement e, string name) => e.GetProperty(name) is var w && w.GetProperty("en").GetString() is { Length: > 0 and <= 90 } en && w.GetProperty("fr").GetString() is { Length: > 0 and <= 90 } fr ? (en, fr) : throw new InvalidDataException(name + " is missing or too long to be read");
        static CircuitWay Way(JsonElement w, double seconds) => new(w.TryGetProperty("every", out var step) ? step.GetDouble() : seconds / Math.Max(1, w.GetProperty("points").GetArrayLength() - 1), [.. w.GetProperty("points").EnumerateArray().Select(p => p.GetArrayLength() == 6
            ? (new Vector3(p[0].GetSingle(), p[1].GetSingle(), p[2].GetSingle()), new Vector3(p[3].GetSingle(), p[4].GetSingle(), p[5].GetSingle())) : throw new InvalidDataException("a point is an eye and a look, six numbers"))]);
        static CircuitKey Key(JsonElement k) => k.GetProperty("eye") is var e && k.GetProperty("look") is var l && e.GetArrayLength() == 3 && l.GetArrayLength() == 3
            ? new(e[0].GetSingle(), e[1].GetSingle(), e[2].GetSingle(), l[0].GetSingle(), l[1].GetSingle(), l[2].GetSingle()) : throw new InvalidDataException("a key is an eye and a look, three numbers each");
    }
}
