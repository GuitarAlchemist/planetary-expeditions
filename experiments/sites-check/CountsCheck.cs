using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using PlanetaryExpeditions;

/// <summary>What a description says of its files, against the files: right data under a wrong count are refused, whichever count it is.</summary>
internal static class CountsCheck
{
    public static void Places(string root, Action<string, bool, string> check)
    {
        foreach (var known in SitePins.All.Where(f => f.Value.Any(file => file.Name == "stones.f32") && f.Value.Any(file => file.Name == "stone-shapes.f32") && f.Value.Any(file => file.Name == SitePins.SiteFile)).Select(f => f.Key).Order(StringComparer.Ordinal))
        {
            using var held = SitePins.Open(Path.Combine(root, known), known);
            var right = held.Bytes(SitePins.SiteFile);
            var tile = JsonNode.Parse(right)!["tileSha256"]!.GetValue<string>();
            var site = SiteBricks.Load(held, right, tile);
            var drawn = new Dictionary<string, int> { ["stones.f32"] = site.Stones.Length / 3, ["stone-shapes.f32"] = site.Stones.Length / 3, ["dunes.f32"] = site.Dunes.Length / 3, ["ledges.f32"] = site.Ledges.Length / 3 };
            var accepted = new List<string>();
            var tried = 0;
            foreach (var (name, count) in drawn.Where(d => d.Value > 0))
            {
                foreach (var wrong in new int?[] { count + 1, name is "dunes.f32" or "ledges.f32" ? drawn["stones.f32"] : count - 1, null })
                {
                    var forged = JsonNode.Parse(right)!;
                    forged["files"]![name]!["triangles"] = wrong;
                    tried++;
                    try { SiteBricks.Load(held, Encoding.UTF8.GetBytes(forged.ToJsonString()), tile); }
                    catch (InvalidDataException e) when (e.Message.Contains(name)) { continue; }

                    accepted.Add($"{name} said to make {wrong?.ToString() ?? "nothing"}");
                }
            }

            check($"{known}: the same files under a wrong count are refused, and the count that is wrong is named", tried > 0 && accepted.Count == 0, accepted.Count > 0 ? string.Join("; ", accepted) : $"{tried} counts; {string.Join(", ", drawn.Where(d => d.Value > 0).Select(d => $"{d.Key} {d.Value}"))}");
        }
    }
}
