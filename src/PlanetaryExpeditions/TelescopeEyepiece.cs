using System.Numerics;

namespace PlanetaryExpeditions;

/// <summary>Optical marks baked as screen-space geometry. The glass is clear, not a colored post-process.</summary>
internal static class TelescopeEyepiece
{
    internal const float RadiusFraction = .46f;
    internal const float CentralMarkFraction = .31f;
    private const int BezelFacets = 192;

    private static readonly Vector3 Housing = new(.009f, .011f, .013f);
    private static readonly Vector3 OxidizedBrass = new(.057f, .036f, .018f);
    private static readonly Vector3 Engraving = new(.42f, .247f, .105f);
    private static readonly Vector3 PaleAmber = new(.85f, .59f, .32f);
    private static readonly Vector3 ReticleKeyline = new(.04f, .026f, .013f);
    private static readonly Vector3 DarkMetal = new(.023f, .027f, .030f);
    private static readonly Vector3 LitMetal = new(.13f, .091f, .049f);

    internal static Vertex[] Make(int width, int height)
    {
        var screen = new Vector2(width, height);
        var center = screen * .5f;
        var radius = RadiusFraction * Math.Min(width, height);
        var scale = Math.Clamp(radius / 330f, .45f, 1.4f);
        float Px(float v) => v * scale;

        var output = new List<Vertex>();
        Vector2 Point(float angle, float distance) =>
            center + new Vector2(MathF.Cos(angle), MathF.Sin(angle)) * distance;

        void Triangle(Vector2 a, Vector2 b, Vector2 c, Vector3 color)
        {
            output.Add(new(new Vector3(a, 0), Vector3.Zero, color));
            output.Add(new(new Vector3(b, 0), Vector3.Zero, color));
            output.Add(new(new Vector3(c, 0), Vector3.Zero, color));
        }

        void Quad(Vector2 a, Vector2 b, Vector2 c, Vector2 d, Vector3 color)
        {
            Triangle(a, b, c, color);
            Triangle(a, c, d, color);
        }

        Vector2 Edge(float angle)
        {
            var d = new Vector2(MathF.Cos(angle), MathF.Sin(angle));
            var t = MathF.Min(center.X / MathF.Abs(d.X), center.Y / MathF.Abs(d.Y));
            return Vector2.Clamp(center + d * t, Vector2.Zero, screen);
        }

        void Line(Vector2 a, Vector2 b, float pixels, Vector3 color)
        {
            var d = Vector2.Normalize(b - a);
            var n = new Vector2(-d.Y, d.X) * Math.Max(.6f, Px(pixels) * .5f);
            Quad(a + n, b + n, b - n, a - n, color);
        }

        void Band(float a, float b, float inner, float outer, Vector3 color) =>
            Quad(Point(a, inner), Point(a, outer), Point(b, outer), Point(b, inner), color);

        void Cut(float a, float pad, float inner, float outer, Vector3 color)
        {
            for (int i = 0; i < 4; i++)
                Band(a + i * pad / 4f, a + (i + 1) * pad / 4f, inner, outer, color);
        }

        // Zero-depth geometry follows a strict Less test. Draw engraving before the surrounding metal.
        foreach (var dir in new[] { Vector2.UnitX, -Vector2.UnitX, Vector2.UnitY, -Vector2.UnitY })
        {
            var side = new Vector2(-dir.Y, dir.X);
            var inner = center + dir * Px(13);
            var outer = center + dir * (radius * CentralMarkFraction - Px(2));
            for (int i = 1; i <= 4; i++)
            {
                var t = center + dir * radius * (.064f * i);
                var mark = Px(i == 4 ? 5 : 3);
                Line(t - side * mark, t + side * mark, i == 4 ? 1.6f : 1.2f, PaleAmber);
            }
            Line(inner, outer, 1.5f, PaleAmber);
            Line(inner, outer, 3.9f, ReticleKeyline);
        }

        // Short reference indexes sit near the cardinal directions, not over the focus point.
        for (int i = 0; i < 72; i++)
        {
            var a = i * MathF.Tau / 72;
            bool cardinal = i % 18 == 0;
            if (i % 18 is 1 or 17) continue;
            var length = Px(cardinal ? 15 : i % 6 == 0 ? 10 : 5);
            Line(Point(a, radius - Px(7)), Point(a, radius - Px(7) - length),
                cardinal ? 2.4f : 1.2f, cardinal ? PaleAmber : Engraving);
        }

        // Four sets of precision marks etched into the narrow brass face.
        for (int quarter = 0; quarter < 4; quarter++)
        {
            var a = (quarter + .5f) * MathF.PI / 2;
            Cut(a - .11f, .22f, radius + Px(7), radius + Px(8.1f), Engraving);
            for (int i = -2; i <= 2; i++)
            {
                var tick = a + i * .036f;
                Line(Point(tick, radius + Px(11)), Point(tick, radius + Px(i == 0 ? 17 : 14)),
                    i == 0 ? 2.1f : 1.2f, i == 0 ? PaleAmber : Engraving);
            }
            var splitter = quarter * MathF.PI / 2;
            Line(Point(splitter, radius + Px(3)), Point(splitter, radius + Px(22)), 1.5f, Housing);
        }

        // Explicit corners make the outer housing close cleanly against the entire viewport.
        var corners = new[] {Vector2.Zero, new Vector2(width, 0), screen, new Vector2(0, height)};
        var angles = Enumerable.Range(0, BezelFacets).Select(i => i * MathF.Tau / BezelFacets)
            .Concat(corners.Select(c => (MathF.Atan2(c.Y - center.Y, c.X - center.X) + MathF.Tau) % MathF.Tau))
            .Order().ToArray();
        for (int i = 0; i < angles.Length; i++)
        {
            var a = angles[i];
            var b = i + 1 == angles.Length ? angles[0] + MathF.Tau : angles[i + 1];
            var milled = .5f + .5f * MathF.Cos(a + .58f);
            var metal = Vector3.Lerp(DarkMetal, LitMetal, milled * .68f);
            var lip = Vector3.Lerp(OxidizedBrass, Engraving, milled * .38f);

            Band(a, b, radius, radius + Px(1.6f), lip);
            Band(a, b, radius + Px(1.6f), radius + Px(5), ReticleKeyline);
            Band(a, b, radius + Px(5), radius + Px(17), metal);
            Band(a, b, radius + Px(17), radius + Px(19), DarkMetal);
            Band(a, b, radius + Px(19), radius + Px(20.4f), lip * .68f);
            // Using the original aperture as the cover's inner edge preserves its exact field.
            Quad(Point(a, radius), Edge(a), Edge(b), Point(b, radius), Housing);
        }
        return [..output];
    }
}
