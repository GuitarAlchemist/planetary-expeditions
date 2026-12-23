// Checks the opt-in real text on the CPU: the installed font, FreeType and the quads it makes. No window, no GPU.
using System.Numerics;
using PlanetaryExpeditions;

string[] labels =
[
    "SYNTHETIC TEST PATCH", "NOT MARS TERRAIN", "JEZERO HIRISE TERRAIN", "POST AT LANDING SITE",
    "COLOR SKY SUN ASSUMED", "DISTANT TERRAIN USGS", "CAMERA NOT REGISTERED",
];
var actions = Enum.GetValues<ExploreAction>();
const int size = 28;

void Check(bool passed, string name)
{
    if (!passed) throw new Exception("FAIL " + name);
    Console.WriteLine("PASS " + name);
}

List<Vertex> Label(string text, int row = 0)
{
    var mesh = new List<Vertex>();
    Geometry.AddLabel(mesh, text, row);
    return mesh;
}

// Off: the block letters, dot for dot.
Environment.SetEnvironmentVariable(RealText.EnabledVariable, null);
Check(RealText.FromEnvironment() is null && RealText.Active is null && Geometry.LabelWriter is null, "off unless asked for");
var blocks = labels.Select(text => Label(text)).ToArray();
Check(labels.Zip(blocks).All(pair => pair.Second.Count == pair.First.Where(c => c != ' ').Sum(c => Geometry.Glyph(c).Count(dot => dot == '1')) * 6),
    "off draws one quad per dot of the block letters");
Check(blocks[3][0].Position == new Vector3(25, 25, 0), "off keeps the label's place");
var blockWheel = ExploreOverlay.Build(1280, 720, actions, selected: 2);
Check(blockWheel.Select(v => v.Color).Distinct().Count() == 3, "off keeps the wheel's three flat colours");

// Asked for, but the font is missing or is not a font: say so and keep the block letters.
Environment.SetEnvironmentVariable(RealText.EnabledVariable, "1");
Environment.SetEnvironmentVariable(RealText.FontVariable, Path.Combine(AppContext.BaseDirectory, "no-such-font.ttf"));
Check(RealText.FromEnvironment() is null && Label(labels[0]).SequenceEqual(blocks[0]), "a missing font falls back to the block letters");
Environment.SetEnvironmentVariable(RealText.FontVariable, typeof(RealText).Assembly.Location);
Check(RealText.FromEnvironment() is null && Label(labels[0]).SequenceEqual(blocks[0]), "a file that is not a font falls back too");
Environment.SetEnvironmentVariable(RealText.FontVariable, null);

if (!File.Exists(RealText.DefaultFont))
{
    Console.Error.WriteLine($"NOT_MEASURED: {RealText.DefaultFont} is not installed, so nothing below was checked.");
    return 3;
}

using (var text = RealText.FromEnvironment() ?? throw new Exception("FAIL the installed font does not open"))
{
    int Width(string s, int at = size) => text.Layout(s, at).Width;
    TextGlyph One(string s, int at = size) => text.Layout(s, at).Glyphs.Single().Glyph;

    Check(text.Translate(labels[0]) == labels[0], "English by default");
    Check(Width("IIII") * 2 < Width("WWWW"), "letters have their own widths");
    Check(One("E").Coverage.Any(c => c is > 0 and < 255), "the coverage has soft edges");

    var (plain, accented) = (One("E"), One("É"));
    Check(plain.Index != 0 && accented.Index != 0 && plain.Index != accented.Index, "E and É are two glyphs");
    Check(accented.Top > plain.Top && accented.Rows > plain.Rows, "É stands taller than E");
    Check(One("E\u0301") == accented, "E with a combining accent is É");

    Check(One(" ") is { Index: not 0, Rows: 0, Advance: > 0 }, "a space draws nothing and takes room");
    Check(Width("A B") > Width("AB") && Width("A  B") > Width("A B"), "each space widens the text");

    var digits = "0123456789".Select(d => One(d.ToString())).ToArray();
    Check(digits.All(d => d.Index != 0 && d.Rows > 0) && digits.Select(d => d.Index).Distinct().Count() == 10, "ten different digits");
    Check(digits.Select(d => d.Advance).Distinct().Count() == 1, "digits line up in columns");

    if (text.HasKerning)
    {
        const int large = 64; // FreeType scales kerning down at small sizes
        string[] pairs = ["AV", "To", "Va", "LT"];
        Check(pairs.Any(p => Width(p, large) < (One(p[..1], large).Advance + One(p[1..], large).Advance) / 64), "a kerned pair is tighter than its two letters");
    }
    else
    {
        Console.WriteLine("NOT_MEASURED: kerning, this font has no 'kern' table.");
    }

    var unknown = text.Layout("A中", size); // a Chinese character Segoe UI does not have
    Check(unknown.Missing == 1 && unknown.Glyphs[1].Glyph is { Index: 0, Rows: > 0, Advance: > 0 }, "a missing character is counted and drawn as the font's missing glyph");
    Check(text.Layout("AÉ 09", size).Missing == 0, "characters the font has are not counted as missing");

    var first = text.Layout("TERRAIN", size);
    var before = text.Rasterized;
    Check(ReferenceEquals(first, text.Layout("TERRAIN", size)), "the same text is laid out once");
    text.Layout("RETRAIN", size);
    Check(text.Rasterized == before, "another text with the same letters draws no glyph again");
    for (var i = 0; i < 2000; i++)
    {
        text.Layout($"{i}", 10 + (i % 40));
    }

    Check(text.CachedLayouts == RealText.LayoutLimit && text.CachedGlyphs == RealText.GlyphLimit, "both caches stop at their limit");
    Check(text.Layout("TERRAIN", size).Width == first.Width, "a forgotten text comes back the same");
    var names = new[] { "TERRAIN", "WIDE", "ÉTÉ", "A B", "0123456789" };
    var widths = names.Select(n => text.Layout(n, size).Width).ToArray();
    var matches = new bool[256];
    Parallel.For(0, matches.Length, i =>
    {
        var at = i % names.Length;
        var mesh = new List<Vertex>();
        text.AddLabel(mesh, names[at], 0);
        matches[i] = mesh.Count > 0 && text.Layout(names[at], size).Width == widths[at];
    });
    Check(matches.All(x => x), "parallel label and layout calls keep the same glyph widths");
    CheckScene(text, "English");
}

Check(RealText.Active is null && Label(labels[0]).SequenceEqual(blocks[0]), "closing it brings the block letters back");
Check(ExploreOverlay.Build(1280, 720, actions, selected: 2).SequenceEqual(blockWheel), "and the block wheel");

Environment.SetEnvironmentVariable(RealText.LanguageVariable, "fr");
using (var text = RealText.FromEnvironment() ?? throw new Exception("FAIL the font does not open twice"))
{
    Check(labels.Append("SELECT").All(l => text.Translate(l) != l), "every label has a French text");
    Check(text.Translate("CAMERA NOT REGISTERED") == "CAMÉRA NON RECALÉE", "French keeps its accents");
    CheckScene(text, "French");
}

return 0;

// The labels and the wheel as the app builds them.
void CheckScene(RealText text, string language)
{
    var meshes = labels.Select(l => Label(l)).ToArray();
    Check(meshes.All(m => m.Count > 0 && m.Count % 6 == 0 && m.All(v => v.Normal == Vector3.Zero)), $"{language}: labels are whole quads on the label path");
    Check(meshes.All(m => m.All(v => v.Position == new Vector3(MathF.Round(v.Position.X), MathF.Round(v.Position.Y), 0))), $"{language}: labels lie on whole pixels");
    Check(meshes.All(m => m.Min(v => v.Position.X) >= 0 && m.Min(v => v.Position.Y) >= 0 && m.Max(v => v.Position.X) <= 540), $"{language}: labels fit the smallest window, 540 px wide");
    Check(meshes.Max(m => m.Max(v => v.Position.Y)) - meshes.Min(m => m.Min(v => v.Position.Y)) <= 32, $"{language}: rows 32 px apart do not touch");
    Check(labels.All(l => text.Layout(text.Translate(l), size).Missing == 0), $"{language}: the font has every label character");

    Check(actions.All(a => text.WheelWord(a.ToString().ToUpperInvariant()).Width <= 84) && text.WheelWord("SELECT").Width <= 76, $"{language}: words fit the wheel's boxes");
    var wheel = ExploreOverlay.Build(1280, 720, actions, selected: 2);
    Console.WriteLine($"TEXT MESH {language}: label vertices {meshes.Sum(m => m.Count)} vs {blocks.Sum(m => m.Count)} legacy; wheel vertices {wheel.Length} vs {blockWheel.Length} legacy");
    Check(wheel.Length % 6 == 0 && wheel.Select(v => v.Color).Distinct().Count() > 3, $"{language}: wheel letters have mixed edge colours");
}
