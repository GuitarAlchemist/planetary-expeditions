using System.Numerics;

namespace PlanetaryExpeditions;

/// <summary>A row of the menu, as it reads now.</summary>
/// <param name="Note">Under the name: what one may do there, or why it cannot be opened.</param>
internal readonly record struct SiteRow(string Name, string Note, bool Enabled, bool Here);

/// <summary>The list of places over the picture. It knows rows and a selection; it opens nothing by itself.</summary>
internal sealed class SiteMenu
{
    private const int TallestRow = 46, ShortestRow = 34, Margin = 22, TitleHeight = 48, FootHeight = 74;
    private static readonly Vector3 Panel = new(.020f, .018f, .016f), Chosen = new(.16f, .115f, .055f), Gilt = new(.86f, .70f, .42f);
    private static readonly Vector3 Ink = new(.97f, .94f, .87f), Quiet = new(.55f, .50f, .43f), Off = new(.24f, .22f, .20f);

    public bool Open { get; private set; }

    public int Selected { get; private set; }

    public void Show(int selected) => (Open, Selected) = (true, selected);

    public void Close() => Open = false;

    /// <summary>The next row that can be opened, that way. It stays when there is no other.</summary>
    public void Step(int way, IReadOnlyList<SiteRow> rows)
    {
        for (var i = 1; i <= rows.Count; i++)
        {
            var at = (((Selected + (i * way)) % rows.Count) + rows.Count) % rows.Count;
            if (!rows[at].Enabled) continue;
            Selected = at;
            return;
        }
    }

    public void Point(int row) => Selected = row;

    // Twelve rows stand at full height on a picture 720 pixels high; more of them draw closer together.
    private static int RowHeight((int Width, int Height) size, int rows) => Math.Clamp((size.Height - 8 - TitleHeight - FootHeight) / Math.Max(rows, 1), ShortestRow, TallestRow);

    public static HudRect Frame((int Width, int Height) size, int rows)
    {
        var (width, height) = (Math.Min(620, size.Width - 20), TitleHeight + (rows * RowHeight(size, rows)) + FootHeight);
        return new((size.Width - width) / 2, Math.Max(4, (size.Height - height) / 2), width, height);
    }

    /// <summary>The row under a place of the picture, or -1.</summary>
    public static int RowAt((int Width, int Height) size, int rows, Vector2 pixel)
    {
        var frame = Frame(size, rows);
        var row = (int)MathF.Floor((pixel.Y - frame.Y - TitleHeight) / RowHeight(size, rows));
        return frame.Contains(pixel) && pixel.Y >= frame.Y + TitleHeight && row < rows ? row : -1;
    }

    /// <summary>Words first: at the same depth the first triangle drawn stays.</summary>
    public Vertex[] Build((int Width, int Height) size, IReadOnlyList<SiteRow> rows, string title, string status, string keys, RealText text)
    {
        var mesh = new List<Vertex>();
        var frame = Frame(size, rows.Count);
        var left = frame.X + Margin;
        var tall = RowHeight(size, rows.Count);
        Say(title, left, frame.Y + (TitleHeight / 2), Gilt, Panel, 20);
        for (var i = 0; i < rows.Count; i++)
        {
            var (row, y) = (rows[i], frame.Y + TitleHeight + (i * tall));
            var behind = i == Selected ? Chosen : Panel;
            Say($"{i + 1}", left, y + (tall / 3), row.Enabled ? Gilt : Off, behind, 17);
            Say(row.Name, left + 28, y + (tall / 3), row.Enabled ? Ink : Off, behind, 17);
            Say(row.Note, left + 28, y + tall - 12, row.Here ? Gilt : Quiet, behind, 13);
        }

        var foot = frame.Y + TitleHeight + (rows.Count * tall);
        Say(status, left, foot + 24, Gilt, Panel, 14);
        Say(keys, left, foot + 50, Quiet, Panel, 13);
        if (Selected >= 0 && Selected < rows.Count) Box(frame.X + 6, frame.Y + TitleHeight + (Selected * tall), frame.Width - 12, tall, Chosen);
        Box(frame.X, frame.Y, frame.Width, frame.Height, Panel);
        Box(frame.X - 2, frame.Y - 2, frame.Width + 4, frame.Height + 4, Gilt * .5f);
        return [.. mesh];

        void Say(string words, int x, int y, Vector3 color, Vector3 behind, int height)
        {
            if (words.Length == 0) return;
            var room = frame.X + frame.Width - 10 - x;
            while (height > 8 && text.WheelWord(words, height).Width > room) height--;
            text.AddWheelWord(mesh, words, new(x + (text.WheelWord(words, height).Width / 2f), y), color, behind, height);
        }

        void Box(int x, int y, int width, int height, Vector3 color)
        {
            Vertex Corner(int dx, int dy) => new(new(x + dx, y + dy, 0), Vector3.Zero, color);
            Geometry.AddQuad(mesh, Corner(0, 0), Corner(width, 0), Corner(width, height), Corner(0, height));
        }
    }
}
