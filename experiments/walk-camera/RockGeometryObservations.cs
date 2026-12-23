using System.Security.Cryptography;
using System.Text.Json;
using PlanetaryExpeditions;

/// <summary>Optional structured observations from the existing CPU rock checks. They never decide a visual PASS.</summary>
internal sealed class RockGeometryObservations
{
    public const string Schema = "planetary.rock-geometry.v1";
    private readonly List<Observation> values = [];
    private readonly HashSet<(string Context, string Metric, string Unit, string Variant)> seen = [];
    private sealed record Observation(string ContextKey, string Axis, string Metric, string Unit, string Variant, double Value);

    public void Add(string context, string metric, string unit, string variant, double value)
    {
        if (string.IsNullOrWhiteSpace(context) || string.IsNullOrWhiteSpace(metric) || string.IsNullOrWhiteSpace(unit) || string.IsNullOrWhiteSpace(variant)
            || !double.IsFinite(value) || value < 0 || unit is not ("fraction" or "ratio" or "count") || (unit == "fraction" && value > 1) || (unit == "count" && Math.Floor(value) != value) || !seen.Add((context, metric, unit, variant)))
            throw new InvalidDataException("Invalid or duplicate rock geometry observation.");
        values.Add(new(context, "rock-geometry", metric, unit, variant, value));
    }

    // The deliberate change (stocky height) is excluded from the layout identity. Position, seed, base radius and height
    // must remain identical for a volume-vs-volume comparison to be meaningful.
    public static string LayoutKey(IEnumerable<PebbleLayout.Pebble> pebbles) => Convert.ToHexString(SHA256.HashData(
        JsonSerializer.SerializeToUtf8Bytes(pebbles.Select(p => new { east=p.Place.X, south=p.Place.Y, p.Seed, p.Radius, p.Height }))));

    public static string CohortKey(IEnumerable<int> seeds) => Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(seeds.Order())));

    internal static void CheckContract(Action<string, bool, string> check)
    {
        var sink = new RockGeometryObservations();
        sink.Add("one", "spread", "fraction", "v1", .25);
        check("rock observation duplicate and corrupt values are refused", Refuses(() => sink.Add("one", "spread", "fraction", "v1", .25))
            && Refuses(() => sink.Add("one", "spread", "fraction", "v2", 1.5)) && Refuses(() => sink.Add("one", "spread", "ratio", "v2", double.NaN)), "duplicate, fraction, NaN");
        var baseLayout = PebbleLayout.Build(out _);
        var stockyLayout = PebbleLayout.Build(out _, stocky: true);
        check("rock observation layout identity ignores only the intentional raised height", LayoutKey(baseLayout) == LayoutKey(stockyLayout)
            && LayoutKey(baseLayout) != LayoutKey(baseLayout.Skip(1)), "base layout equal; missing stone distinct");
        static bool Refuses(Action action) { try { action(); return false; } catch(InvalidDataException) { return true; } }
    }

    public void Save(string path)
    {
        using var stream = new FileStream(path, FileMode.CreateNew, FileAccess.Write);
        JsonSerializer.Serialize(stream, new { schema = Schema, status = "OBSERVED", observations = values }, new JsonSerializerOptions { WriteIndented = true, PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower });
    }
}
