using System.Collections.Concurrent;
using System.Numerics;

namespace PlanetaryExpeditions;

/// <summary>
/// Broken blocks and slabs for Candor's second look. A stone is a solid cut by flat breaks, so its faces are flat and its
/// edges sharp; each face is then cut finer and worn by noise, and layered stones have beds that stand out or are eaten back.
/// INVENTED: every shape. Places, widths and the boulders' heights come from the photos.
/// </summary>
internal static class FinerStones
{
    private const int Shapes = 72;
    private static readonly ConcurrentDictionary<(int Shape, int Level), Vertex[]> Cache = new();

    /// <summary>How high a stone stands above its place, in metres: drawn as <see cref="Add"/> draws it.</summary>
    public static float Tall(OrbitalDress.Stone stone, float? measured)
    {
        if (measured is { } read) return read;
        var random = new Random(stone.Seed);
        var slab = random.NextSingle() < .25f + (.55f * (stone.Light >= 0 ? stone.Light : .5f));
        random.Next(Shapes / 2);
        return stone.Width * stone.Height * (slab ? .30f + (.30f * random.NextSingle()) : .42f + (.36f * random.NextSingle()));
    }

    /// <summary>The same coding of colours as <see cref="StoneShapes.Add"/>; the shader tells the two apart by nothing else than the look it belongs to.</summary>
    public static void Add(List<Vertex> mesh, OrbitalDress.Stone stone, float seen, float? measured, Func<float, float, float?> ground)
    {
        var random = new Random(stone.Seed);
        // Light stones fell from the layers: more slabs among them. Dark ones are lumps.
        var light = stone.Light >= 0 ? stone.Light : .5f;
        var kind = random.NextSingle() < .25f + (.55f * light) ? 0 : 1;
        var level = seen > .20f ? 3 : seen > .065f ? 2 : seen > .022f ? 1 : 0;
        var shape = Cache.GetOrAdd(((random.Next(Shapes / 2) * 2) + kind, level), key => Make(key.Shape, key.Level));
        var tall = measured ?? stone.Width * stone.Height * (kind == 0 ? .30f + (.30f * random.NextSingle()) : .42f + (.36f * random.NextSingle()));
        var deep = tall * (stone.Sunk >= 0 ? stone.Sunk / (1 - (.5f * stone.Sunk)) : .3f);
        if (ground(stone.Place.X, -stone.Place.Y) is not { } up) return;
        // None across the tile's end: past it there is no ground to stand on.
        var whole = (.8f * stone.Width) + .2f;
        for (var i = 0; i < 4; i++) if (ground(stone.Place.X + ((i & 1) == 0 ? whole : -whole), -(stone.Place.Y + ((i & 2) == 0 ? whole : -whole))) is null) return;
        // Lies on its slope, a little askew.
        float G(float x, float y) => (ground(stone.Place.X + x, -(stone.Place.Y + y)) ?? up) - up;
        var half = MathF.Max(.5f * stone.Width, .5f);
        var lie = Vector3.Normalize(new Vector3(G(-half, 0) - G(half, 0), 2 * half, G(0, -half) - G(0, half)));
        lie = Vector3.Normalize(Vector3.Lerp(Vector3.UnitY, lie, stone.Measured ? .25f : .8f) + ((stone.Measured ? .2f : .42f) * new Vector3(random.NextSingle() - .5f, 0, random.NextSingle() - .5f)));
        var side = Vector3.Normalize(Vector3.Cross(lie, Vector3.UnitZ));
        var (sin, cos) = MathF.SinCos(MathF.Tau * random.NextSingle());
        var ahead = Vector3.Cross(side, lie);
        var (x, z) = ((cos * side) + (sin * ahead), (cos * ahead) - (sin * side));
        // On a slope its foot goes down to the lowest ground around it, so that no edge hangs in the air.
        var lowest = up;
        for (var i = 0; i < 8; i++)
        {
            var (s, c) = MathF.SinCos(i * MathF.Tau / 8);
            lowest = MathF.Min(lowest, up + G(.55f * stone.Width * c, .55f * stone.Width * s));
        }

        deep += MathF.Max(0, up - lowest);
        var tone = stone.Light >= 0 ? stone.Light : random.NextSingle();
        var middle = new Vector3(stone.Place.X, up, stone.Place.Y) + (lie * (tall - ((tall + deep) / 2)));
        Vector3 Turn(Vector3 v) => (v.X * x) + (v.Y * lie) + (v.Z * z);
        foreach (var v in shape)
        {
            var at = middle + Turn(v.Position * new Vector3(stone.Width, tall + deep, stone.Width));
            var normal = Vector3.Normalize(Turn(v.Normal / new Vector3(stone.Width, tall + deep, stone.Width)));
            mesh.Add(new(at, normal, new(tone, Math.Clamp((at.Y - up) / tall, 0, 1), kind == 0 ? 3 : 2)));
        }
    }

    private static Vertex[] Make(int seed, int level)
    {
        var random = new Random(70001 + seed);
        float Next(float a, float b) => float.Lerp(a, b, random.NextSingle());
        var slab = seed % 2 == 0;
        // Breaks: a ring of steep ones, a top that is nearly flat for a slab, then corners knocked off.
        var cuts = new List<(Vector3 Normal, float Reach)>();
        void Cut(float around, float up, float reach)
        {
            var (s, c) = MathF.SinCos(around);
            var (su, cu) = MathF.SinCos(up);
            cuts.Add((new(c * cu, su, s * cu), reach));
        }

        var sides = random.Next(5, 8);
        var turn = Next(0, MathF.Tau);
        for (var i = 0; i < sides; i++) Cut(turn + ((i + Next(-.32f, .32f)) * MathF.Tau / sides), slab ? Next(-.12f, .38f) : Next(-.05f, .70f), Next(.66f, 1));
        if (slab) Cut(Next(0, MathF.Tau), MathF.PI / 2 - Next(.02f, .22f), Next(.42f, .60f));
        else
        {
            var way = Next(0, MathF.Tau);
            Cut(way, Next(.85f, 1.35f), Next(.55f, .75f));
            Cut(way + MathF.PI + Next(-.8f, .8f), Next(.6f, 1.2f), Next(.55f, .8f));
        }

        for (var i = random.Next(5, 10); i > 0; i--) Cut(Next(0, MathF.Tau), Next(.25f, 1.25f), Next(.58f, .88f));
        var faces = Solid(cuts);

        // Triangles around each face's middle, then every one in four, once per level.
        var triangles = new List<(Vector3 A, Vector3 B, Vector3 C, int Face)>();
        for (var f = 0; f < faces.Count; f++)
        {
            if (level == 0)
            {
                for (var i = 1; i + 1 < faces[f].Count; i++) triangles.Add((faces[f][0], faces[f][i], faces[f][i + 1], f));
                continue;
            }

            var middle = faces[f].Aggregate(Vector3.Add) / faces[f].Count;
            for (var i = 0; i < faces[f].Count; i++) triangles.Add((middle, faces[f][i], faces[f][(i + 1) % faces[f].Count], f));
        }

        for (var l = 0; l < level; l++)
            triangles = [.. triangles.SelectMany(t =>
            {
                var (ab, bc, ca) = ((t.A + t.B) / 2, (t.B + t.C) / 2, (t.C + t.A) / 2);
                return ((Vector3, Vector3, Vector3, int)[])[(t.A, ab, ca, t.Face), (t.B, bc, ab, t.Face), (t.C, ca, bc, t.Face), (ab, bc, ca, t.Face)];
            })];

        var shift = new Vector3(Next(-40, 40), Next(-40, 40), Next(-40, 40));
        var beds = slab ? Next(.05f, .11f) : 0;
        var thick = Next(5, 9);
        Vector3 Worn(Vector3 p)
        {
            var out_ = Vector3.Normalize(p + new Vector3(0, .15f, 0));
            var wear = (.055f * StoneShapes.Noise((p * 2.3f) + shift)) + (.030f * StoneShapes.Noise((p * 5.7f) - shift));
            if (level > 1) wear += .016f * StoneShapes.Noise((p * 13f) + shift);
            if (level > 2) wear += .008f * StoneShapes.Noise((p * 29f) - shift);
            // A flake gone here and there: a clean hollow with an edge.
            wear -= .09f * Math.Clamp((StoneShapes.Noise((p * 1.9f) - (2 * shift)) - .42f) * 7, 0, 1);
            p += out_ * wear;
            if (beds > 0 && level > 0)
            {
                var bed = StoneShapes.Noise(new((p.X * .8f) + shift.X, (p.Y * thick) + shift.Y, (p.Z * .8f) + shift.Z));
                p *= new Vector3(1 + (beds * MathF.Tanh(3 * bed)), 1, 1 + (beds * MathF.Tanh(3 * bed)));
            }

            return p.Y < -.3f ? p * new Vector3(1 - (.3f * (p.Y + .3f)), 1, 1 - (.3f * (p.Y + .3f))) : p; // broad at the foot
        }

        var worn = triangles.ConvertAll(t => (A: Worn(t.A), B: Worn(t.B), C: Worn(t.C), t.Face));
        var low = worn.Aggregate(new Vector3(9), (m, t) => Vector3.Min(m, Vector3.Min(t.A, Vector3.Min(t.B, t.C))));
        var high = worn.Aggregate(new Vector3(-9), (m, t) => Vector3.Max(m, Vector3.Max(t.A, Vector3.Max(t.B, t.C))));
        // The width is that of what stands out: the foot below it may be broader.
        var (wideLow, wideHigh) = (new Vector3(9), new Vector3(-9));
        foreach (var t in worn)
            foreach (var p in (Vector3[])[t.A, t.B, t.C])
                if (p.Y > float.Lerp(low.Y, high.Y, .42f)) (wideLow, wideHigh) = (Vector3.Min(wideLow, p), Vector3.Max(wideHigh, p));
        var wide = MathF.Max(wideHigh.X - wideLow.X, wideHigh.Z - wideLow.Z);
        Vector3 Fit(Vector3 p) => (p - ((low + high) / 2)) / new Vector3(wide, high.Y - low.Y, wide);

        for (var i = 0; i < worn.Count; i++)
        {
            var (a, b, c, face) = worn[i];
            if (Vector3.Dot(Vector3.Cross(Fit(b) - Fit(a), Fit(c) - Fit(a)), Fit((a + b + c) / 3)) < 0) worn[i] = (a, c, b, face); // out of the stone
        }

        // Round within a face, broken from one face to the next, but for a little wear.
        (int, int, int) Key(Vector3 p) => ((int)MathF.Round(p.X * 20000), (int)MathF.Round(p.Y * 20000), (int)MathF.Round(p.Z * 20000));
        var (own, all) = (new Dictionary<((int, int, int), int), Vector3>(), new Dictionary<(int, int, int), Vector3>());
        foreach (var (a, b, c, face) in worn)
        {
            var n = Vector3.Cross(Fit(b) - Fit(a), Fit(c) - Fit(a));
            foreach (var p in (Vector3[])[a, b, c])
            {
                var key = Key(p);
                own[(key, face)] = own.GetValueOrDefault((key, face)) + n;
                all[key] = all.GetValueOrDefault(key) + n;
            }
        }

        var mesh = new List<Vertex>(worn.Count * 3);
        foreach (var (a, b, c, face) in worn)
        {
            var flat = Vector3.Normalize(Vector3.Cross(Fit(b) - Fit(a), Fit(c) - Fit(a)));
            if (!float.IsFinite(flat.X)) continue; // a corner cut to nothing
            foreach (var p in (Vector3[])[a, b, c])
            {
                var key = Key(p);
                mesh.Add(new(Fit(p), Vector3.Normalize((.72f * Vector3.Normalize(own[(key, face)])) + (.28f * Vector3.Normalize(all[key])) + (.10f * flat)), default));
            }
        }

        return [.. mesh];
    }

    /// <summary>The faces left of a box once every cut has taken its side, each going round the same way, seen from outside.</summary>
    internal static List<List<Vector3>> Solid(List<(Vector3 Normal, float Reach)> cuts)
    {
        const float s = 1.15f, h = .8f;
        Vector3 P(int x, int y, int z) => new(x * s, y * h, z * s);
        List<List<Vector3>> faces =
        [
            [P(1, -1, -1), P(1, 1, -1), P(1, 1, 1), P(1, -1, 1)], [P(-1, -1, 1), P(-1, 1, 1), P(-1, 1, -1), P(-1, -1, -1)],
            [P(-1, 1, -1), P(-1, 1, 1), P(1, 1, 1), P(1, 1, -1)], [P(-1, -1, 1), P(-1, -1, -1), P(1, -1, -1), P(1, -1, 1)],
            [P(-1, -1, 1), P(1, -1, 1), P(1, 1, 1), P(-1, 1, 1)], [P(1, -1, -1), P(-1, -1, -1), P(-1, 1, -1), P(1, 1, -1)],
        ];
        foreach (var (normal, reach) in cuts)
        {
            var (kept, rim) = (new List<List<Vector3>>(), new List<Vector3>());
            foreach (var face in faces)
            {
                var left = new List<Vector3>();
                for (var i = 0; i < face.Count; i++)
                {
                    var (a, b) = (face[i], face[(i + 1) % face.Count]);
                    var (da, db) = (Vector3.Dot(a, normal) - reach, Vector3.Dot(b, normal) - reach);
                    if (da <= 0) left.Add(a);
                    if ((da < 0 && db > 0) || (da > 0 && db < 0))
                    {
                        // Always from the same end, so that both faces of an edge get the very same point.
                        var (p, q, dp, dq) = da < 0 ? (a, b, da, db) : (b, a, db, da);
                        var cross = p + ((q - p) * (dp / (dp - dq)));
                        left.Add(cross);
                        rim.Add(cross);
                    }
                }

                if (left.Count > 2) kept.Add(left);
            }

            if (rim.Count > 2)
            {
                var middle = rim.Aggregate(Vector3.Add) / rim.Count;
                var u = Vector3.Normalize(Vector3.Cross(normal, MathF.Abs(normal.Y) < .9f ? Vector3.UnitY : Vector3.UnitX));
                var v = Vector3.Cross(normal, u);
                var round = rim.OrderBy(p => MathF.Atan2(Vector3.Dot(p - middle, v), Vector3.Dot(p - middle, u))).ToList();
                var cap = new List<Vector3>();
                foreach (var p in round) if (cap.Count == 0 || (Vector3.DistanceSquared(cap[^1], p) > 1e-9f && Vector3.DistanceSquared(cap[0], p) > 1e-9f)) cap.Add(p);
                if (cap.Count > 2) kept.Add(cap);
            }

            faces = kept;
        }

        return faces;
    }
}
