using System.Numerics;

namespace PlanetaryExpeditions;

internal static class ExploreOverlay
{
    public static Vertex[] Build(int width, int height, IReadOnlyList<ExploreAction> actions, int selected)
    {
        var mesh = new List<Vertex>();
        var center = new Vector2(width * .5f, height * .5f);
        var radius = MathF.Min(134, MathF.Min(width, height) * .34f);
        var panel = new Vector3(.024f, .034f, .049f);
        var ink = new Vector3(.85f, .90f, .98f);
        var amber = new Vector3(1, .53f, .14f);
        // Text writes at the same screen depth as the panel; emit it first so the panel fills only untouched pixels.
        for (int i = 0; i < actions.Count; i++)
        {
            var pos = center + radius * ExploreWheel.Spoke(i, actions.Count);
            Word(pos, actions[i].ToString().ToUpperInvariant(), i == selected ? panel : ink, i == selected ? amber : panel);
            Box(pos - new Vector2(44, 13), 88, 26, i == selected ? amber : panel);
        }
        Word(center, "SELECT", ink, panel);
        Box(center - new Vector2(40, 13), 80, 26, panel);
        return [..mesh];

        void Box(Vector2 p, float w, float h, Vector3 color)
        {
            Vertex V(float x,float y) => new(new Vector3(p + new Vector2(x,y),0), Vector3.Zero,color);
            Geometry.AddQuad(mesh,V(0,0),V(w,0),V(w,h),V(0,h));
        }

        void Word(Vector2 p, string text, Vector3 color, Vector3 behind)
        {
            if (RealText.Active is { } real)
            {
                real.AddWheelWord(mesh, text, p, color, behind);
                return;
            }

            const int pixel = 2;
            p -= new Vector2((text.Length * 6 - 1) * pixel / 2f, 5);
            for (int i = 0; i < text.Length; i++)
            for (int dot = 0; dot < 25; dot++)
                if (Glyph(text[i])[dot] == '1')
                    Box(p + new Vector2((i*6+dot%5)*pixel,dot/5*pixel),pixel,pixel,color);
        }
    }

    private static string Glyph(char c) => c switch
    {
        'B' => "1111010001111101000111110",
        'F' => "1111110000111101000010000",
        'W' => "1000110001101011101110001",
        _ => Geometry.Glyph(c),
    };
}
