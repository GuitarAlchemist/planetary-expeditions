using System.Numerics;

namespace PlanetaryExpeditions;

/// <summary>The dark and the title as triangles. Sizes follow the height of the picture, so that they read the same from a sofa in 720p and in 4K.</summary>
internal static class CircuitWords
{
    private static readonly Vector3 Ink = new(.95f, .91f, .83f), Gilt = new(.78f, .55f, .26f), Black = Vector3.Zero;

    public static Vertex[] Build((int Width, int Height) size, float dark, CircuitTitle? title, RealText text)
    {
        var mesh = new List<Vertex>();
        var (width, height) = size;
        if (title is { Opacity: > .003f } t && !t.Centred)
        {
            // First what lies behind the words: a soft shade from the foot of the picture, no box.
            Shade(0, height * 70 / 100, width, height, 0, .62f * t.Opacity);
        }

        if (dark > .003f) Shade(0, 0, width, height, dark, dark);
        if (title is { Opacity: > .003f } words)
        {
            // Name: a fifteenth of the height. The line: a thirtieth.
            var (name, line) = (Fit(words.Name, height / 15), Fit(words.Line, height / 31));
            var x = words.Centred ? width / 2 : width * 6 / 100;
            var y = words.Centred ? (height / 2) - (name * 2 / 5) : height - (height * 15 / 100);
            var rule = Math.Max(2, height / 360);
            Say(words.Name, x, y, name, Ink);
            var under = y + (name * 7 / 10);
            var from = words.Centred ? (width / 2) - (height / 14) : x;
            Bar(from, under, height / 7, rule, words.Opacity);
            Say(words.Line, x, under + (line * 13 / 10), line, Ink * .82f);

            void Say(string what, int at, int middle, int tall, Vector3 color)
            {
                var centre = new Vector2(words.Centred ? at : at + (text.Layout(what, tall).Width / 2f), middle);
                var away = Math.Max(1, tall / 22);
                Add(what, centre + new Vector2(away), Black, tall, .75f);
                Add(what, centre, color, tall, 1);
            }

            void Add(string what, Vector2 centre, Vector3 color, int tall, float share)
            {
                var start = mesh.Count;
                text.AddHudWord(mesh, what, centre, color, tall);
                for (var i = start; i < mesh.Count; i++) mesh[i] = mesh[i] with { Position = mesh[i].Position with { Z = mesh[i].Position.Z * share * words.Opacity } };
            }
        }

        return [.. mesh];

        int Fit(string what, int tall)
        {
            tall = Math.Min(tall, 128);
            while (tall > 10 && text.Layout(what, tall).Width > width * 88 / 100) tall--;
            return tall;
        }

        void Shade(int left, int top, int right, int bottom, float above, float below) => Geometry.AddQuad(mesh, At(left, top, above, Black), At(right, top, above, Black), At(right, bottom, below, Black), At(left, bottom, below, Black));
        void Bar(int left, int top, int wide, int tall, float opacity) => Geometry.AddQuad(mesh, At(left, top, opacity, Gilt), At(left + wide, top, opacity, Gilt), At(left + wide, top + tall, opacity, Gilt), At(left, top + tall, opacity, Gilt));
        static Vertex At(int x, int y, float opacity, Vector3 color) => new(new(x, y, opacity), Vector3.Zero, color);
    }
}
