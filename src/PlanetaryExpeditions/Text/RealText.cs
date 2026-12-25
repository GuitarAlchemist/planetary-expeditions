using System.Numerics;
using System.Text;

namespace PlanetaryExpeditions;

/// <summary>A glyph and its pen position in whole pixels from the start of the text.</summary>
internal readonly record struct PlacedGlyph(TextGlyph Glyph, int X);

/// <summary>A text placed glyph by glyph. Width is in pixels; Missing counts the characters the font lacks.</summary>
internal sealed record TextLayout(PlacedGlyph[] Glyphs, int Width, int Missing);

/// <summary>
/// Prototype, off unless PLANETARY_REAL_TEXT=1: draws the scene labels and the Explore wheel's words with an installed
/// font instead of the hand-drawn 5 x 5 letters. The renderer has no alpha-blended text pipeline, so the glyphs'
/// coverage becomes one-pixel-high quads for the label path it already has. Over a panel of known colour the edges
/// are mixed with that colour; over the scene they are cut at half coverage, so those labels are not antialiased.
/// </summary>
internal sealed class RealText : IDisposable
{
    public const string EnabledVariable = "PLANETARY_REAL_TEXT";
    public const string LanguageVariable = "PLANETARY_TEXT_LANG"; // en (default) or fr
    public const string FontVariable = "PLANETARY_TEXT_FONT"; // a font file; Segoe UI from Windows by default

    public const int GlyphLimit = 256;
    public const int LayoutLimit = 64;

    // The block letters' place, row pitch, height and colour (see Geometry.AddLabel). Segoe UI capitals are 0.7 em.
    private const int LabelMargin = 25;
    private const int LabelRowPitch = 32;
    private const int LabelCapHeight = 20;
    private const int LabelSize = 28;
    private const int WheelSize = 15;
    private const int PanelLevels = 4;
    private static readonly Vector3 LabelColor = new(1f, 0.85f, 0.2f);

    // English is the source text and the key. A text without a French entry stays as it is.
    private static readonly Dictionary<string, string> French = new(StringComparer.Ordinal)
    {
        ["SYNTHETIC TEST PATCH"] = "TERRAIN D'ESSAI SYNTHÉTIQUE",
        ["NOT MARS TERRAIN"] = "PAS LE SOL DE MARS",
        ["JEZERO HIRISE TERRAIN"] = "TERRAIN HIRISE DE JEZERO",
        ["POST AT LANDING SITE"] = "POTEAU AU SITE D'ATTERRISSAGE",
        ["COLOR SKY SUN ASSUMED"] = "COULEUR, CIEL, SOLEIL SUPPOSÉS",
        ["DISTANT TERRAIN USGS"] = "TERRAIN LOINTAIN USGS",
        ["CAMERA NOT REGISTERED"] = "CAMÉRA NON RECALÉE",
        ["VIEW"] = "VUE",
        ["SELECT"] = "CHOISIR",
        ["WALK"] = "MARCHER",
        ["ORBIT"] = "ORBITE",
        ["SCOPE"] = "TÉLESCOPE",
        ["DEIMOS"] = "DÉIMOS",
        ["Deimos"] = "Déimos",
        ["SWEEP"] = "BALAYAGE",
    };

    private readonly FreeTypeFont font;
    private readonly object gate = new(); // terrain loading and the frame thread share one FreeType face
    private bool disposed;
    private readonly bool french;
    private readonly BoundedCache<(Rune Character, int Size), TextGlyph> glyphs = new(GlyphLimit);
    private readonly BoundedCache<(string Text, int Size), TextLayout> layouts = new(LayoutLimit);

    private RealText(FreeTypeFont font, bool french)
    {
        this.font = font;
        this.french = french;
    }

    /// <summary>The text in use, or nothing: then every caller draws its block letters.</summary>
    public static RealText? Active { get; private set; }

    public static string DefaultFont => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Fonts), "segoeui.ttf");

    public bool HasKerning => font.HasKerning;
    public int CachedGlyphs { get { lock (gate) return glyphs.Count; } }
    public int CachedLayouts { get { lock (gate) return layouts.Count; } }
    public int Rasterized { get { lock (gate) return glyphs.Made; } }

    /// <summary>Starts the text if it is asked for. Without a usable font it says why and leaves the block letters.</summary>
    public static RealText? FromEnvironment()
    {
        if (Environment.GetEnvironmentVariable(EnabledVariable) != "1")
        {
            return null;
        }

        var path = Environment.GetEnvironmentVariable(FontVariable) is { Length: > 0 } chosen ? chosen : DefaultFont;
        var language = Environment.GetEnvironmentVariable(LanguageVariable);
        try
        {
            var text = Open(path, string.Equals(language, "fr", StringComparison.OrdinalIgnoreCase));
            Console.WriteLine($"REAL TEXT prototype on: {path}, {(text.french ? "French" : "English")}, kerning {(text.HasKerning ? "on" : "not in this font")}.");
            return text;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidDataException or ArgumentException
            or DllNotFoundException or EntryPointNotFoundException or BadImageFormatException)
        {
            Console.WriteLine($"REAL TEXT unavailable ({e.Message}); block letters are used instead.");
            return null;
        }
    }

    /// <summary>Opens a font file and makes it the one in use until it is disposed.</summary>
    public static RealText Open(string fontPath, bool french)
    {
        if (Active is not null)
        {
            throw new InvalidOperationException("Real text is already on");
        }

        var font = new FreeTypeFont(fontPath);
        try
        {
            var text = new RealText(font, french);
            text.Layout("H", LabelSize); // a font that cannot draw is refused here, not in the middle of a scene
            Active = text;
            Geometry.LabelWriter = text.AddLabel;
            return text;
        }
        catch
        {
            font.Dispose();
            throw;
        }
    }

    internal bool IsFrench => french;
    public string Translate(string english) => french && French.TryGetValue(english, out var translated) ? translated : english;

    /// <summary>Places a text as it is, without translating it. Combined accents become single characters first.</summary>
    public TextLayout Layout(string text, int size)
    {
        if (text.Length > 512 || size is < 1 or > 128) throw new ArgumentOutOfRangeException(nameof(text), "Text layout must be bounded.");
        lock (gate)
        {
            ObjectDisposedException.ThrowIf(disposed, this);
            return layouts.Get((text.Normalize(), size), Place);
        }
    }

    /// <summary>The scene label on one row, where the block letters would be.</summary>
    public void AddLabel(List<Vertex> mesh, string english, int row) =>
        Add(mesh, Layout(Translate(english), LabelSize), LabelMargin, LabelMargin + (row * LabelRowPitch) + LabelCapHeight, LabelColor, behind: null);

    /// <summary>The layout of a word on the Explore wheel, sized by the radial layout.</summary>
    public TextLayout WheelWord(string english, int size = WheelSize) => Layout(Translate(english), size);

    /// <summary>A word centred on the wheel. Behind is the sector or centre colour.</summary>
    public void AddWheelWord(List<Vertex> mesh, string english, Vector2 center, Vector3 color, Vector3 behind, int size = WheelSize)
    {
        var word = WheelWord(english, size);
        int capHeight;
        lock (gate) { ObjectDisposedException.ThrowIf(disposed, this); capHeight = glyphs.Get((new Rune('H'), size), Rasterize).Top; }
        Add(mesh, word, (int)MathF.Round(center.X - (word.Width / 2f)), (int)MathF.Round(center.Y + (capHeight / 2f)), color, behind);
    }

    public void Dispose()
    {
        lock (gate)
        {
            if (disposed) return;
            disposed = true;
            if (ReferenceEquals(Active, this))
            {
                Active = null;
                Geometry.LabelWriter = null;
            }
            font.Dispose();
        }
    }

    private TextGlyph Rasterize((Rune Character, int Size) key) => font.Rasterize(key.Character, key.Size);

    private TextLayout Place((string Text, int Size) key)
    {
        var placed = new List<PlacedGlyph>();
        var missing = new List<string>();
        var pen = 0; // in 1/64 pixel
        var previous = 0u;
        foreach (var character in key.Text.EnumerateRunes())
        {
            var glyph = glyphs.Get((character, key.Size), Rasterize);
            if (glyph.Index == 0)
            {
                missing.Add($"U+{character.Value:X4}");
            }

            pen += font.Kerning(previous, glyph.Index, key.Size);
            placed.Add(new PlacedGlyph(glyph, (pen + 32) >> 6));
            pen += glyph.Advance;
            previous = glyph.Index;
        }

        if (missing.Count > 0)
        {
            Console.WriteLine($"REAL TEXT: the font has no {string.Join(", ", missing)} for \"{key.Text}\"; its missing-glyph shape is drawn.");
        }

        return new TextLayout([.. placed], (pen + 63) >> 6, missing.Count);
    }

    // Native framebuffer glyph coverage for the dedicated premultiplied HUD pass.
    // Position.Z carries opacity only for this pass; the shared terrain vertex shader ignores label depth.
    internal void AddHudWord(List<Vertex> mesh,string english,Vector2 centre,Vector3 color,int size)
    {
        var word=WheelWord(english,size);
        int capHeight;
        lock(gate){ObjectDisposedException.ThrowIf(disposed,this);capHeight=glyphs.Get((new Rune('H'),size),Rasterize).Top;}
        Add(mesh,word,(int)MathF.Round(centre.X-word.Width/2f),(int)MathF.Round(centre.Y+capHeight/2f),color,null,true);
    }
    /// <summary>Turns each row's stretches of equal coverage into quads one pixel high.</summary>
    private static void Add(List<Vertex> mesh, TextLayout layout, int left, int baseline, Vector3 color, Vector3? behind,bool coverageAlpha=false)
    {
        var levels = coverageAlpha ? 16 : behind is null ? 1 : PanelLevels;
        foreach (var (glyph, at) in layout.Glyphs)
        {
            for (var row = 0; row < glyph.Rows; row++)
            {
                var line = row * glyph.Width;
                int Level(int pixel) => ((glyph.Coverage[line + pixel] * levels) + 127) / 255;
                var y = baseline - glyph.Top + row;
                var column = 0;
                while (column < glyph.Width)
                {
                    var start = column;
                    var level = Level(start);
                    while (column < glyph.Width && Level(column) == level)
                    {
                        column++;
                    }

                    if (level == 0)
                    {
                        continue;
                    }

                    var ink = behind is { } back ? Vector3.Lerp(back, color, level / (float)levels) : color;
                    var x = left + at + glyph.Left;
                    Vertex Corner(int dx, int dy) => new(new Vector3(x + dx, y + dy, coverageAlpha ? level/(float)levels : 0), Vector3.Zero, ink);
                    Geometry.AddQuad(mesh, Corner(start, 0), Corner(column, 0), Corner(column, 1), Corner(start, 1));
                }
            }
        }
    }
}

/// <summary>Remembers up to a fixed number of values. When full it forgets the one made first.</summary>
internal sealed class BoundedCache<TKey, TValue>(int limit)
    where TKey : notnull
{
    private readonly Dictionary<TKey, TValue> values = new();
    private readonly Queue<TKey> order = new();

    public int Count => values.Count;

    /// <summary>How many values were made since the start, including forgotten ones.</summary>
    public int Made { get; private set; }

    public TValue Get(TKey key, Func<TKey, TValue> make)
    {
        if (values.TryGetValue(key, out var known))
        {
            return known;
        }

        var made = make(key);
        if (values.Count == limit)
        {
            values.Remove(order.Dequeue());
        }

        values.Add(key, made);
        order.Enqueue(key);
        Made++;
        return made;
    }
}
