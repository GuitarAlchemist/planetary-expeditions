using System.Numerics;

namespace PlanetaryExpeditions;

/// <summary>
/// The ground of a moon around one place: where the body's +X axis comes out, chosen for illustration, not a landing
/// site. East is the body's +Y, north its +Z and up its +X, in metres from that place.
/// Near it, a 1 m grid is laid on the measured facets and given small made-up bumps; everything farther is the measured
/// facets themselves, to the horizon. The drawn triangles and <see cref="Height"/> read the same grid.
/// </summary>
internal sealed partial class MoonGround
{
    /// <summary>Half the side of the grid, in metres.</summary>
    public const int Half = 128;

    /// <summary>Half the side of the square that can be walked on, in metres. The bumps fade out between it and the grid's edge.</summary>
    public const int Walkable = 96;

    /// <summary>The bumps never rise or sink more than this, in metres. They are synthetic: no moon is mapped this finely.</summary>
    public const float LargestBump = 0.26f;

    private const int Side = (2 * Half) + 1;
    private const int Bin = 16;
    private const int Bins = 2 * Half / Bin;
    private static readonly Vector3 Regolith = new(.23f, .20f, .19f); // assumed

    private readonly (double E, double N, double U)[] _corners;
    private readonly int[] _triangles;
    private readonly List<int>[] _near = new List<int>[Bins * Bins];
    private readonly float?[] _up = new float?[Side * Side];
    private readonly uint _seed;
    private readonly bool _surfaceStyle;

    /// <param name="regolith">Opt-in craters and grain, on top of the bumps. Without it the ground is exactly what it was before they existed.</param>
    public MoonGround(MoonShape shape, uint seed, MoonRegolith? regolith = null, bool smoothMeasuredNormals = false, MoonSurveyShading surveyShading = MoonSurveyShading.None, bool surfaceStyle=false)
    {
        _triangles = shape.Triangles;
        _seed = seed;
        _surfaceStyle = surfaceStyle;
        _regolith = regolith;
        _surveyShading=surveyShading;
        var metres = shape.RadiusKm * 1000;
        _corners = [.. shape.Corners.Select(v => (v.Y * metres, v.Z * metres, v.X * metres))];
        for (var i = 0; i < _near.Length; i++) _near[i] = [];
        for (var t = 0; t < _triangles.Length; t += 3)
        {
            var (a, b, c) = Facet(t);
            if (Math.Max(a.U, Math.Max(b.U, c.U)) <= 0) continue; // the far side of the body
            int First(double x, double y, double z) => Math.Max(0, (int)Math.Floor((Math.Min(x, Math.Min(y, z)) + Half) / Bin));
            int Last(double x, double y, double z) => Math.Min(Bins - 1, (int)Math.Floor((Math.Max(x, Math.Max(y, z)) + Half) / Bin));
            for (var r = First(a.N, b.N, c.N); r <= Last(a.N, b.N, c.N); r++)
                for (var q = First(a.E, b.E, c.E); q <= Last(a.E, b.E, c.E); q++)
                    _near[(r * Bins) + q].Add(t);
        }

        var origin = Top(0, 0)?.Up ?? throw new InvalidDataException("the moon has no measured ground at the chosen place");
        for (var i = 0; i < _corners.Length; i++) _corners[i].U -= origin;
        AnchorRadius = origin;
        if (smoothMeasuredNormals || surveyShading!=MoonSurveyShading.None)
        {
            _vertexNormals = BuildVertexNormals();
            _coarseCorrection = SlopeCorrections(Side, Half, 1);
            if (regolith is not null) _fineCorrection = SlopeCorrections(FineSide, FineHalf, 1f / PerMetre);
        }
        for (var r = 0; r < Side; r++)
            for (var q = 0; q < Side; q++)
                _up[(r * Side) + q] = Measured(q - Half, r - Half) is { } up ? up + Bump(q - Half, r - Half) : null;
        if (regolith is null) return;
        for (var r = 0; r < Side; r++)
            for (var q = 0; q < Side; q++)
                _up[(r * Side) + q] += Fade(q - Half, r - Half) * regolith.Relief(q - Half, r - Half);
        _fine = BuildFine(regolith);
    }

    /// <summary>Metres from the body's centre to the chosen place.</summary>
    public double AnchorRadius { get; }

    /// <summary>The measured facet's height at a place in the square, without bumps. Nothing where no facet lies.</summary>
    public float? Measured(double east, double north) => Top(east, north) is { } top ? (float)top.Up : null;

    /// <summary>The number of the measured facet at a place in the square.</summary>
    public int? FacetAt(double east, double north) => Top(east, north)?.Facet;

    /// <summary>The drawn ground's height at a place, to stand on. Nothing outside the walkable square or where a corner has no data.</summary>
    public float? Height(float east, float north)
    {
        if (!(MathF.Abs(east) <= Walkable && MathF.Abs(north) <= Walkable)) return null;
        var (q, r) = ((int)MathF.Floor(east + Half), (int)MathF.Floor(north + Half));
        if (Cell(q, r) is not { } at) return null;
        if (_regolith is not null && InFine(east, north)) return FineHeight(east, north);
        return Between(at, east + Half - q, north + Half - r);
    }

    /// <summary>The height inside a cell, on the two triangles that are drawn, split from south-west to north-east.</summary>
    private static float Between((float SW, float SE, float NW, float NE) at, float x, float y) =>
        x >= y ? at.SW + ((at.SE - at.SW) * x) + ((at.NE - at.SE) * y) : at.SW + ((at.NE - at.NW) * x) + ((at.NW - at.SW) * y);

    /// <summary>The grid, then every measured facet that can face an eye standing in the square, cut away where the grid lies.</summary>
    public void AddTo(List<Vertex> mesh)
    {
        for (var r = 0; r < Side - 1; r++)
        {
            for (var q = 0; q < Side - 1; q++)
            {
                if (Cell(q, r) is null || (_regolith is not null && InFine(q - Half + .5f, r - Half + .5f))) continue;
                Vertex sw = Corner(q, r), se = Corner(q + 1, r), ne = Corner(q + 1, r + 1), nw = Corner(q, r + 1);
                if (_regolith is null) Geometry.AddQuad(mesh, sw, se, ne, nw);
                else { AddBeside(mesh, sw, se, ne); AddBeside(mesh, sw, ne, nw); }
                // A facet's edge can cross the square's side between two grid corners; a short skirt closes the sliver.
                if (r == 0) Skirt(sw, se);
                if (r == Side - 2) Skirt(ne, nw);
                if (q == 0) Skirt(nw, sw);
                if (q == Side - 2) Skirt(se, ne);
            }
        }

        if (_regolith is not null) AddFine(mesh);

        void Skirt(Vertex a, Vertex b) => Geometry.AddQuad(mesh, a, Down(a), Down(b), b);
        static Vertex Down(Vertex v) => v with { Position = v.Position - Vector3.UnitY };

        var piece = new List<(double E, double N, double U)>();
        for (var t = 0; t < _triangles.Length; t += 3)
        {
            var (a, b, c) = Facet(t);
            var (e1, n1, u1) = (b.E - a.E, b.N - a.N, b.U - a.U);
            var (e2, n2, u2) = (c.E - a.E, c.N - a.N, c.U - a.U);
            var (ne, nn, nu) = ((n1 * u2) - (u1 * n2), (u1 * e2) - (e1 * u2), (e1 * n2) - (n1 * e2));
            var length = Math.Sqrt((ne * ne) + (nn * nn) + (nu * nu));
            if (length < 1e-6) continue;
            // The farthest an eye in the square, up to 100 m above or below its middle, can be in front of this facet.
            var front = ((Math.Abs(ne) + Math.Abs(nn)) * Half) + (Math.Abs(nu) * 100) - (ne * a.E) - (nn * a.N) - (nu * a.U);
            if (front <= 0) continue;
            var normal = Geometry.World((float)(ne / length), (float)(nn / length), (float)(nu / length));
            piece.Clear();
            piece.AddRange([a, b, c]);
            var overGrid = nu > 0 && Math.Min(a.E, Math.Min(b.E, c.E)) < Half && Math.Max(a.E, Math.Max(b.E, c.E)) > -Half
                && Math.Min(a.N, Math.Min(b.N, c.N)) < Half && Math.Max(a.N, Math.Max(b.N, c.N)) > -Half;
            if (!overGrid) { Fan(piece); continue; }
            // Keep what lies beyond each side of the square in turn, and go on with the rest.
            foreach (var side in (ReadOnlySpan<(int E, int N)>)[(1, 0), (-1, 0), (0, 1), (0, -1)])
            {
                var outside = Clipped(piece, side, beyond: true);
                Fan(outside);
                // And a skirt on this side of the join too, for where the facet is the higher of the two.
                for (var i = 0; i < outside.Count; i++)
                {
                    var (p, q) = (outside[i], outside[(i + 1) % outside.Count]);
                    if (!OnSide(p) || !OnSide(q)) continue;
                    Fan([p, p with { U = p.U - 1 }, q with { U = q.U - 1 }, q]);
                }
                bool OnSide((double E, double N, double U) at) => Math.Abs((at.E * side.E) + (at.N * side.N) - Half) < 1e-6;
                piece = Clipped(piece, side, beyond: false);
            }

            void Fan(List<(double E, double N, double U)> corners)
            {
                for (var i = 2; i < corners.Count; i++) { Add(corners[0]); Add(corners[i - 1]); Add(corners[i]); }
            }
            void Add((double E, double N, double U) p) => mesh.Add(new(Geometry.World((float)p.E, (float)p.N, (float)p.U), SurfaceNormal(t, p.E, p.N, p.U, normal), _surfaceStyle ? MoonSurfaceStyle.Ground(_seed==402,_seed,(float)p.E,(float)p.N,normal,false) : Regolith));
        }
    }

    private static List<(double E, double N, double U)> Clipped(List<(double E, double N, double U)> corners, (int E, int N) side, bool beyond)
    {
        var kept = new List<(double E, double N, double U)>();
        double Past((double E, double N, double U) p) => ((p.E * side.E) + (p.N * side.N) - Half) * (beyond ? 1 : -1);
        for (var i = 0; i < corners.Count; i++)
        {
            var (p, q) = (corners[i], corners[(i + 1) % corners.Count]);
            var (d, f) = (Past(p), Past(q));
            if (d >= 0) kept.Add(p);
            if ((d > 0 && f < 0) || (d < 0 && f > 0))
            {
                var s = d / (d - f);
                kept.Add((p.E + ((q.E - p.E) * s), p.N + ((q.N - p.N) * s), p.U + ((q.U - p.U) * s)));
            }
        }
        return kept;
    }

    private (float SW, float SE, float NW, float NE)? Cell(int q, int r) =>
        q >= 0 && r >= 0 && q < Side - 1 && r < Side - 1 && _up[(r * Side) + q] is { } sw && _up[(r * Side) + q + 1] is { } se
        && _up[((r + 1) * Side) + q] is { } nw && _up[((r + 1) * Side) + q + 1] is { } ne ? (sw, se, nw, ne) : null;

    private Vertex Corner(int q, int r)
    {
        float Up(int column, int row, float otherwise) =>
            column < 0 || row < 0 || column >= Side || row >= Side ? otherwise : _up[(row * Side) + column] ?? otherwise;
        var up = _up[(r * Side) + q]!.Value;
        float Slope(int dq, int dr)
        {
            var (before, after) = (Up(q - dq, r - dr, float.NaN), Up(q + dq, r + dr, float.NaN));
            return float.IsNaN(before) ? (float.IsNaN(after) ? 0 : after - up) : float.IsNaN(after) ? up - before : (after - before) / 2;
        }
        var (east, north) = (q - Half, r - Half);
        var correction = _coarseCorrection?[(r * Side) + q] ?? default;
        var normal=Vector3.Normalize(Geometry.World(-Slope(1, 0) - correction.X, -Slope(0, 1) - correction.Y, 1));
        return new(Geometry.World(east, north, up), normal, GroundColor(east,north,normal));
    }

    private Vector3 GroundColor(float east,float north,Vector3 normal) => _surfaceStyle
        ? Vector3.Lerp(MoonSurfaceStyle.Ground(_seed==402,_seed,east,north,normal,false),MoonSurfaceStyle.Ground(_seed==402,_seed,east,north,normal,true),Fade(east,north))
        : Regolith * Shade(east,north);

    /// <summary>The soft mottling, synthetic too.</summary>
    private float Shade(float east, float north) =>
        1 + (Fade(east, north) * ((.16f * Noise(east, north, 5.3f, 11, _seed)) + (.12f * Noise(east, north, 1.9f, 12, _seed))));

    private ((double E, double N, double U) A, (double E, double N, double U) B, (double E, double N, double U) C) Facet(int t) =>
        (_corners[_triangles[t]], _corners[_triangles[t + 1]], _corners[_triangles[t + 2]]);

    /// <summary>The highest measured facet over a place in the square.</summary>
    private (double Up, int Facet)? Top(double east, double north)
    {
        if (Math.Abs(east) > Half || Math.Abs(north) > Half) return null;
        int At(double x) => Math.Min(Bins - 1, (int)((x + Half) / Bin));
        (double Up, int Facet)? best = null;
        foreach (var t in _near[(At(north) * Bins) + At(east)])
        {
            var (a, b, c) = Facet(t);
            var area = ((b.N - c.N) * (a.E - c.E)) + ((c.E - b.E) * (a.N - c.N));
            if (Math.Abs(area) < 1e-10) continue;
            var p = (((b.N - c.N) * (east - c.E)) + ((c.E - b.E) * (north - c.N))) / area;
            var q = (((c.N - a.N) * (east - c.E)) + ((a.E - c.E) * (north - c.N))) / area;
            if (p < -1e-8 || q < -1e-8 || p + q > 1 + 1e-8) continue;
            var up = (p * a.U) + (q * b.U) + ((1 - p - q) * c.U);
            if (best is null || up > best.Value.Up) best = (up, t / 3);
        }
        return best;
    }

    private static float Fade(float east, float north)
    {
        var x = Math.Clamp((Half - Math.Max(Math.Abs(east), Math.Abs(north))) / (float)(Half - Walkable), 0, 1);
        return x * x * (3 - (2 * x));
    }

    private float Bump(float east, float north) => Fade(east, north)
        * ((.16f * Noise(east, north, 19, 1, _seed)) + (.07f * Noise(east, north, 7.3f, 2, _seed)) + (.03f * Noise(east, north, 3.1f, 3, _seed)));

    /// <summary>Smooth noise from -1 to 1, the same at the same place every time.</summary>
    internal static float Noise(float east, float north, float size, uint octave, uint seed)
    {
        var (x, y) = (east / size, north / size);
        var (i, j) = ((int)MathF.Floor(x), (int)MathF.Floor(y));
        var (u, v) = (x - i, y - j);
        (u, v) = (u * u * (3 - (2 * u)), v * v * (3 - (2 * v)));
        float Corner(int a, int b)
        {
            var h = (uint)a * 0x9E3779B1u ^ (uint)b * 0x85EBCA77u ^ ((octave * 0xC2B2AE3Du) + seed);
            h = (h ^ (h >> 15)) * 0x2C1B3C6Du;
            h = (h ^ (h >> 12)) * 0x297A2D39u;
            return ((h ^ (h >> 15)) / (float)uint.MaxValue * 2) - 1;
        }
        return float.Lerp(float.Lerp(Corner(i, j), Corner(i + 1, j), u), float.Lerp(Corner(i, j + 1), Corner(i + 1, j + 1), u), v);
    }
}
