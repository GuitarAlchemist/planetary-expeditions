using System.Globalization;
using PlanetaryExpeditions;

/// <summary>The sharp slabs and gravel of sol 709: off unless asked, whole or refused, and never brightened twice.</summary>
internal static class DetailCheck
{
    private const string SharedLight = "PLANETARY_CLEAR_LIGHT";

    public static void Place(string folder, Action<string, bool, string> check)
    {
        var sharp = Path.Combine(folder, MeasuredGround.DetailFolder);
        if (!Directory.Exists(sharp)) { Console.WriteLine("NOT_RUN the detail of sol 709: its folder is not there."); return; }
        var entry = SiteCatalog.All.Single(e => e.Id == "jezero-sol-709");
        var (detail, light) = (Environment.GetEnvironmentVariable(MeasuredGround.DetailVariable), Environment.GetEnvironmentVariable(SharedLight));
        var copy = Directory.CreateTempSubdirectory("planetary-detail-").FullName;
        try
        {
            SiteScene Open(string from, string? asked, string? shared)
            {
                Environment.SetEnvironmentVariable(MeasuredGround.DetailVariable, asked);
                Environment.SetEnvironmentVariable(SharedLight, shared);
                return entry.Load(from);
            }

            float Gain(SiteScene scene) => float.Parse(scene.Bricks!.Glsl.Split("const float SITE_GAIN = ")[1].Split(';')[0], CultureInfo.InvariantCulture);

            var plain = Open(folder, null, null);
            check("sol 709: nothing of the detail unless asked", plain.Measured is { Maps.Count: 0, SkyHue: "", Exposure: 1 }, $"exposure {Gain(plain)}");
            var fine = Open(folder, "1", null);
            check("sol 709: asked, two maps of the photo, over the same relief", fine.Measured is { Maps.Count: 2 } && fine.Near.Length == plain.Near.Length, $"{fine.Measured!.Maps.Sum(m => m.Texels.LongLength) / 1_000_000} MB, exposure {Gain(fine)}");
            var shared = Open(folder, "1", "1");
            check("sol 709: under the shared light it gives up its own exposure, never both", Gain(shared) == Gain(plain) && Gain(fine) > Gain(plain) && shared.Measured!.SkyHue == fine.Measured.SkyHue, $"{Gain(shared)}, against {Gain(fine)} alone");
            check("sol 709: a setting that is neither 0 nor 1 is refused", Refused(() => Open(folder, "yes", null)), "");

            foreach (var file in Directory.EnumerateFiles(folder)) File.Copy(file, Path.Combine(copy, Path.GetFileName(file)));
            check("sol 709: asked without its folder, it is refused, and still opens unasked", Refused(() => Open(copy, "1", null)) && !Refused(() => Open(copy, null, null)), "");
            Directory.CreateDirectory(Path.Combine(copy, MeasuredGround.DetailFolder));
            foreach (var file in Directory.EnumerateFiles(sharp)) File.Copy(file, Path.Combine(copy, MeasuredGround.DetailFolder, Path.GetFileName(file)));
            var taken = new List<string>();
            foreach (var file in Directory.GetFiles(Path.Combine(copy, MeasuredGround.DetailFolder)))
            {
                var good = File.ReadAllBytes(file);
                var bad = (byte[])good.Clone();
                bad[good.Length / 2] ^= 1;
                File.WriteAllBytes(file, bad);
                if (!Refused(() => Open(copy, "1", null))) taken.Add(Path.GetFileName(file));
                if (Refused(() => Open(copy, null, null))) taken.Add(Path.GetFileName(file) + " stops the place unasked");
                File.WriteAllBytes(file, good);
            }

            check("sol 709: one bit changed in any file of the detail refuses it, and only it", taken.Count == 0 && !Refused(() => Open(copy, "1", null)), taken.Count == 0 ? $"{Directory.GetFiles(sharp).Length} files" : string.Join("; ", taken));
        }
        finally
        {
            Environment.SetEnvironmentVariable(MeasuredGround.DetailVariable, detail);
            Environment.SetEnvironmentVariable(SharedLight, light);
            Directory.Delete(copy, true); // the new folder only
        }
    }

    private static bool Refused(Func<SiteScene> open)
    {
        try { _ = open().Near.Length; }
        catch (Exception e) when (e is InvalidDataException or IOException) { return true; }
        return false;
    }
}
