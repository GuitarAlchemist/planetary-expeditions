using System.Numerics;
using PlanetaryExpeditions;

// dotnet run --project experiments/circuit-check [the file of the shots]
var failed = 0;
void Check(string what, bool ok, string? seen = null) { if (!ok) failed++; Console.WriteLine($"{(ok ? "pass" : "FAIL")}  {what}{(seen is null ? "" : ": " + seen)}"); }
bool Throws(Action act) { try { act(); return false; } catch (InvalidDataException) { return true; } }

// A ground with hills, a stone and an edge.
static float? Hills(float e, float n) => MathF.Abs(e) > 100 || MathF.Abs(n) > 100 ? null : (MathF.Sin(e / 9) * .6f) + (MathF.Cos(n / 7) * .5f);
static bool Free(Vector3 p) => Hills(p.X, -p.Z) is { } g && p.Y - g >= 1.6f && Vector2.Distance(new(p.X, p.Z), new(40, -40)) > 2;
var ground = new CircuitGround(Hills, Free, null);
CircuitKey[] good = [new(0, 0, 2, 0, 14, .5f), new(1, 6, 1.9f, 3, 22, .5f), new(3, 12, 1.9f, 8, 28, .6f), new(6, 18, 2.2f, 14, 34, .8f)];
CircuitShot Shot(string id, double seconds = 10, params CircuitKey[] keys) => new(id, ("Name " + id, "Nom " + id), ("line", "ligne"), seconds, keys.Length == 0 ? good : keys);
string? Refused(CircuitShot s, CircuitGround? g = null) => CircuitRail.Lay(s, g ?? ground, out var why) is null ? why ?? "?" : null;

// ---- the rails
var rail = CircuitRail.Lay(Shot("a"), ground, out var none)!;
Check("a good rail is laid", rail is not null && none is null, FormattableString.Invariant($"{rail!.Measured}"));
Check("the same shot is the same rail", rail.Sha256 == CircuitRail.Lay(Shot("a"), ground, out _)!.Sha256);
{
    var (least, most, bend, turn) = (float.MaxValue, 0f, 0f, 0f);
    const double dt = 1 / 60d;
    for (var t = 2 * dt; t <= rail.Seconds; t += dt)
    {
        var (a, b, c) = (rail.At(t - (2 * dt)), rail.At(t - dt), rail.At(t));
        var v = Vector3.Distance(b.Eye, c.Eye) / (float)dt;
        (least, most) = (MathF.Min(least, v), MathF.Max(most, v));
        bend = MathF.Max(bend, (c.Eye - (2 * b.Eye) + a.Eye).Length() / (float)(dt * dt));
        turn = MathF.Max(turn, MathF.Abs(c.Direction.Length() - 1));
    }

    Check("it moves at one speed from the first picture to the last", least > .97f * most, $"{least:F3} to {most:F3} m/s");
    Check("no step in the speed", bend < 1.5f, $"at most {bend:F2} m/s2");
    Check("the look is always a direction", turn < 1e-3f);
    Check("it passes by its first and last keys", Vector3.Distance(rail.At(0).Eye, Geometry.World(0, 0, Hills(0, 0)!.Value + 2)) < .01f && Vector3.Distance(rail.At(99).Eye, Geometry.World(6, 18, Hills(6, 18)!.Value + 2.2f)) < .01f);
}

(string, CircuitShot, string)[] bad =
[
    ("two keys only", Shot("x", 10, good[0], good[1]), "3 to 12"),
    ("two seconds", Shot("x", 2), "lasts"),
    ("no number", Shot("x", 10, good[0], good[1] with { Above = float.NaN }, good[2]), "no number"),
    ("no number of seconds", Shot("x", double.NaN), "lasts"),
    ("an eye outside", Shot("x", 10, good[0], good[1], new(300, 0, 2, 0, 0, 0)), "outside"),
    ("a look outside", Shot("x", 10, good[0], good[1], good[2] with { LookEast = 500 }), "not measured"),
    ("an eye too low", Shot("x", 10, good[0], good[1] with { Above = .5f }, good[2]), "in the ground"),
    ("through a stone between two free keys", Shot("x", 12, new(34, 34, 2, 60, 60, 0), new(37, 37, 2, 60, 60, 0), new(43, 43, 2, 60, 60, 0), new(46, 46, 2, 60, 60, 0)), "in a stone"),
    ("a still picture", Shot("x", 10, good[0], good[0] with { North = .1f }, good[0] with { North = .2f }), "not move"),
    ("almost a still picture", Shot("x", 10, good[0], good[0] with { North = 1 }, good[0] with { North = 2 }), "too still"),
    ("a race", Shot("x", 4, new(0, 0, 9, 0, 40, 0), new(1, 8, 9, 3, 50, 0), new(3, 16, 9, 8, 60, 0), new(6, 24, 9, 14, 70, 0)), "too fast"),
    ("a whirl", Shot("x", 4, new(0, 0, 2, 20, 0, 0), new(2, 0, 2, 0, 20, 0), new(5, 0, 2, -20, 0, 0)), "turn"),
    ("a look at its own feet", Shot("x", 10, new(0, 0, 9, 0, 3, 0), new(0, 6, 9, 0, 9, 0), new(0, 12, 9, 0, 15, 0)), "steeply"),
];
foreach (var (what, shot, word) in bad) Check($"refused: {what}", Refused(shot)?.Contains(word) == true, Refused(shot) ?? "LAID");
var fixedPoint = new CircuitGround(Hills, p => p == new Vector3(0, 3, 0), new Vector3(0, 3, 0));
CircuitKey[] around = [new(0, 0, 0, 20, 20, 0), new(0, 0, 0, 30, 5, 0), new(0, 0, 0, 25, -12, 0)];
var standing = CircuitRail.Lay(Shot("s", 12, around), fixedPoint, out var whyNot);
Check("where one only looks around, the eye stays and the look turns", standing is not null && standing.At(3).Eye == new Vector3(0, 3, 0) && standing.Measured.Travel == 0 && standing.Measured.Turned > 30, whyNot ?? $"{standing!.Measured.Turned:F0} degrees");
Check("refused: one only looks around, and hardly", Refused(Shot("s", 12, new(0, 0, 0, 20, 20, 0), new(0, 0, 0, 21, 19, 0), new(0, 0, 0, 22, 18, 0)), fixedPoint)?.Contains("too still") == true);

// ---- a way drawn elsewhere, and the camera of a film
{
    CircuitWay Points(float above, int n = 41, double every = .25) => new(every, [.. Enumerable.Range(0, n).Select(i => i * .4f).Select(x => (new Vector3(x, x / 2, Hills(x, x / 2)!.Value + above), Vector3.Normalize(new Vector3(1, .2f + (x / 60), -.1f))))]);
    CircuitShot Drawn(float above, bool film, double seconds = 10) => Shot("d", seconds) with { Keys = [], Way = Points(above), Film = film };
    var both = ground with { Film = p => CircuitGround.ClearForFilm(Hills, p) };
    var low = CircuitRail.Lay(Drawn(1.1f, true), both, out var whyLow);
    Check("a drawn way passes low with the camera of a film", low is not null, whyLow ?? FormattableString.Invariant($"{low!.Measured}"));
    Check("it is played as it was drawn, points included", low is not null && Enumerable.Range(0, 41).All(i => Vector3.Distance(low.At(i * .25).Eye, Geometry.World(i * .4f, i * .2f, Hills(i * .4f, i * .2f)!.Value + 1.1f)) < 2e-3f));
    Check("refused: the same way for a visitor's height", Refused(Drawn(1.1f, false), both)?.Contains("in the ground") == true);
    Check("refused: too low even for a film", Refused(Drawn(.5f, true), both)?.Contains("in the ground") == true);
    Check("refused: a film where the place allows none", Refused(Drawn(1.1f, true))?.Contains("no height") == true);
    Check("refused: a way that lasts longer than its shot", Refused(Drawn(1.1f, true, 9), both)?.Contains("last as long") == true);
    Check("where one only looks around, the camera of a film may still pass", CircuitRail.Lay(Drawn(1.1f, true), both with { Standing = new(0, 3, 0) }, out _) is { Measured.Travel: > 10 });
    Check("refused: a way where one only looks around", Refused(Drawn(2, false), fixedPoint)?.Contains("only looks") == true);
}

// ---- the file
var folder = Directory.CreateTempSubdirectory("circuit").FullName;
string File_(string text) { var p = Path.Combine(folder, "c.json"); File.WriteAllText(p, text); return p; }
string One(string more = "", string id = "a", string schema = "planetary.circuit/1", string fr = "Nom") =>
    $$"""{"schema":"{{schema}}","shots":[{"id":"{{id}}","name":{"en":"Name","fr":"{{fr}}"},"line":{"en":"l","fr":"l"},"seconds":10,{{more}}"keys":[{"eye":[0,0,2],"look":[0,14,0]},{"eye":[1,6,2],"look":[3,22,0]},{"eye":[3,12,2],"look":[8,28,0]}]}]}""";
Check("a good file is read", CircuitFile.Load(File_(One())) is { Shots: [{ Keys.Length: 3 }], Sha256.Length: 64 });
string WayText(string extra) => One().Replace("\"keys\":[{\"eye\":[0,0,2],\"look\":[0,14,0]},{\"eye\":[1,6,2],\"look\":[3,22,0]},{\"eye\":[3,12,2],\"look\":[8,28,0]}]", extra);
Check("a drawn way is read", CircuitFile.Load(File_(WayText("\"camera\":\"film\",\"way\":{\"every\":2.5,\"points\":[[0,0,2,1,0,0],[1,0,2,1,0,0],[2,0,2,1,0,0],[3,0,2,1,0,0],[4,0,2,1,0,0]]}"))) is { Shots: [{ Film: true, Way.Points.Length: 5, Keys.Length: 0 }] });
{
    const string Way = "\"way\":{\"points\":[[0,0,2,1,0,0],[1,0,2,1,0,0],[2,0,2,1,0,0],[3,0,2,1,0,0],[4,0,2,1,0,0]]}";
    string Paced(string root, string own) => WayText(Way).Replace("\"shots\"", root + "\"shots\"").Replace("\"seconds\":10,", own);
    Check("one number sets the pace of all: the shot and its points follow it", CircuitFile.Load(File_(Paced("\"seconds\":18,", ""))) is { Shots: [{ Seconds: 18, Way.Every: 4.5 }] });
    Check("a shot may still say its own", CircuitFile.Load(File_(Paced("\"seconds\":18,", "\"seconds\":8,"))) is { Shots: [{ Seconds: 8, Way.Every: 2 }] });
    Check("refused: no duration at all", Throws(() => CircuitFile.Load(File_(Paced("", "")))));
}

Check("refused: neither keys nor a way", Throws(() => CircuitFile.Load(File_(WayText("\"camera\":\"film\"")))));
Check("refused: a camera of another kind", Throws(() => CircuitFile.Load(File_(One("\"camera\":\"ghost\",")))));
Check("refused: another form", Throws(() => CircuitFile.Load(File_(One(schema: "planetary.circuit/2")))));
Check("refused: a name nobody could read", Throws(() => CircuitFile.Load(File_(One(fr: new string('n', 91))))));
Check("refused: no file", Throws(() => CircuitFile.Load(Path.Combine(folder, "none.json"))));
if (args.Length > 0)
{
    var real = CircuitFile.Load(args[0]);
    Check("the file that is delivered is read", real.Shots.Length > 0, $"{real.Shots.Length} shots, {real.Shots.Sum(s => s.Seconds):F0} s of pictures, {real.Sha256}");
}

// ---- the round
CircuitFile Of(params CircuitShot[] shots) => new(shots, new string('0', 64));
(FakeScene, Circuit) New(params CircuitShot[] shots) { var s = new FakeScene(ground); return (s, new Circuit(s, Of(shots), true, s.Said.Add)); }
int Run(FakeScene s, Circuit c, double dt = 1 / 60d, int most = 20000) { var n = 0; while (c.Running && n < most) { c.Advance(dt); s.Frame(c); n++; } return n; }
{
    var (s, c) = New(Shot("a"), Shot("b"), Shot("c"));
    c.Start();
    var frames = Run(s, c);
    Check("three places, each to its end, then Jezero", c is { Running: false, Shown: 3, Refused.Count: 0 } && s.Entered.SequenceEqual(["a", "b", "c"]) && s.AtHome, $"{frames / 60d:F1} s");
    Check("a place enters and leaves in full darkness only", s.EnteredLit == 0 && s.LeftLit == 0);
    Check("the picture never leaps: no pose differs from the one before by more than its speed allows", s.Leap < .06f, $"{s.Leap:F3} m");
    Check("every picture of a place moves", s.Still == 0, $"{s.Still} still of {s.Poses}");
    Check("the dark between two places is short once the next is read", s.LongestDark < 1.4, $"{s.LongestDark:F2} s");
    Check("the next place is read during the shot before it", s.ReadWhile.SequenceEqual(["", "a", "b"]), string.Join(",", s.ReadWhile));
    Check("each name was fully legible for at least four seconds, French words", s.Legible.Count == 3 && s.Legible.All(l => l.Key.StartsWith("Nom") && l.Value > 4), string.Join(", ", s.Legible.Select(l => $"{l.Key} {l.Value:F1} s")));
    Check("at the end no dark and no words", s.Dark == 0 && s.Title is null);
    c.Start();
    Run(s, c);
    Check("it can be started again", c.Shown == 3 && s.AtHome);
}

{
    // Every way out, at every moment.
    var (homes, late, words, count) = (0, 0, 0, 0);
    for (var stop = 0; stop < 1750; stop += 7)
    {
        var (s, c) = New(Shot("a"), Shot("b"));
        c.Start();
        for (var i = 0; i < stop && c.Running; i++) { c.Advance(1 / 60d); s.Frame(c); }
        if (!c.Running) break;
        count++;
        c.Stop("a key");
        if (!s.AtHome) homes++;
        if (c.Running) late++;
        if (s.Dark != 0 || s.Title is not null) words++;
        var before = s.Calls;
        c.Advance(1 / 60d);
        c.Stop("again");
        if (s.Calls != before) late++;
    }

    Check("stopped at any of its moments, Jezero is back in that very call, without dark or words", homes + late + words == 0 && count > 200, $"{count} moments");
}

{
    var (s, c) = New(Shot("a"), Shot("bare"), Shot("card"), Shot("wall", 10, good[0], good[1] with { Above = .4f }, good[2]), Shot("late"), Shot("z"));
    s.FailRead.Add("bare"); s.FailEnter.Add("card"); s.RefuseAfter["late"] = 3;
    c.Start();
    Run(s, c);
    Check("a place without its data, refused by the card, with a rail in the ground, or that stops the camera is left with its reason; the others are shown", c.Shown == 2 && c.Refused.Select(r => r.Id).SequenceEqual(["bare", "card", "wall", "late"]) && s.AtHome, string.Join("; ", c.Refused.Select(r => $"{r.Id}: {r.Why}")));
    Check("none of the refused was seen: only the one that stopped half way, until it did", !s.Seen.Contains("bare") && !s.Seen.Contains("card") && !s.Seen.Contains("wall") && s.Seen.Contains("late"));
}

{
    var (s, c) = New(Shot("a"), Shot("b"));
    s.RefuseAfter["a"] = 0;
    c.Start();
    Run(s, c);
    Check("refused at its very first pose, the next one still comes", c.Shown == 1 && s.Seen.SequenceEqual(["b"]), string.Join(",", s.Seen));
}

{
    var (s, c) = New(Shot("a"));
    s.FailRead.Add("a");
    c.Start();
    var n = Run(s, c);
    Check("nothing to show: it ends at Jezero by itself", !c.Running && c.Shown == 0 && s.AtHome && s.Dark == 0, $"{n / 60d:F1} s");
}

{
    var (s, c) = New(Shot("a"));
    s.Never = true;
    c.Start();
    var n = Run(s, c);
    Check("a place that is never read is left", !c.Running && c.Refused is [("a", _)] && s.AtHome, $"{n / 60d:F0} s");
}

{
    var (s, c) = New(Shot("a"));
    c.Start();
    for (var i = 0; i < 200; i++) { c.Advance(1 / 60d); s.Frame(c); }
    var at = c.At.Seconds;
    c.Advance(3);
    Check("a frame three seconds late moves the camera by a tenth of a second", c.At.Seconds - at <= .1001, $"{c.At.Seconds - at:F3} s");
    s.Size = (1280, 720);
    c.Advance(1 / 60d);
    Check("another size of the picture ends it", !c.Running && s.AtHome && s.Dark == 0);
    foreach (var t in new[] { double.NaN, -1 })
    {
        (s, c) = New(Shot("a"));
        c.Start();
        c.Advance(t);
        Check($"a time of {t} ends it", !c.Running && s.AtHome);
    }
}

Directory.Delete(folder, true);
Console.WriteLine(failed == 0 ? "CIRCUIT CHECK: all pass" : $"CIRCUIT CHECK: {failed} FAILED");
return failed == 0 ? 0 : 1;

internal sealed class FakeScene(CircuitGround ground) : ICircuitScene
{
    private string? _on, _reading;
    private int _frames, _lookedAt, _since;
    private double _dark;
    private Vector3? _last;
    public HashSet<string> FailRead = [], FailEnter = [];
    public Dictionary<string, int> RefuseAfter = [];
    public Dictionary<string, double> Legible = [];
    public List<string> Said = [], Entered = [], ReadWhile = [], Seen = [];
    public bool Never;
    public int EnteredLit, LeftLit, Still, Poses, Calls;
    public float Leap, Dark;
    public double LongestDark;
    public CircuitTitle? Title;
    public bool AtHome => _on is null;
    public (int Width, int Height) Size { get; set; } = (1920, 1080);

    public void Read(CircuitShot shot) { Calls++; ReadWhile.Add(_on ?? ""); (_reading, _since) = (shot.Id, _frames); }
    public bool HasRead(string id) => !Never && _reading == id && _frames - _since > 30;

    public CircuitGround Enter(string id)
    {
        Calls++;
        if (_reading != id) throw new InvalidOperationException("entered without being read");
        _reading = null;
        if (FailRead.Contains(id)) throw new InvalidDataException("\"briques\" is missing");
        if (FailEnter.Contains(id)) throw new InvalidDataException("the card has no room");
        if (Dark < 1) EnteredLit++;
        (_on, _last, _lookedAt) = (id, null, 0);
        Entered.Add(id);
        return ground;
    }

    public bool Look(Vector3 eye, Vector3 direction, bool film)
    {
        Calls++;
        if (_on is null) throw new InvalidOperationException("a look at no place");
        if (RefuseAfter.TryGetValue(_on, out var after) && _lookedAt++ >= after * 60) return false;
        if (_last is { } last) { var d = Vector3.Distance(last, eye); Leap = MathF.Max(Leap, d); if (d == 0) Still++; }
        (_last, Poses) = (eye, Poses + 1);
        return true;
    }

    public void Veil(float dark, CircuitTitle? title) { Calls++; (Dark, Title) = (dark, title); }

    public void Home() { Calls++; if (_on is not null && Dark < 1) LeftLit++; (_on, _last) = (null, null); }

    // What a person sees once the frame is drawn.
    public void Frame(Circuit c)
    {
        _frames++;
        if (Dark < 1 && _on is not null && !Seen.Contains(_on)) Seen.Add(_on);
        _dark = Dark >= 1 ? _dark + (1 / 60d) : 0;
        LongestDark = Math.Max(LongestDark, _dark);
        if (Title is { Opacity: > .95f } t) Legible[t.Name] = Legible.GetValueOrDefault(t.Name) + (1 / 60d);
    }
}
