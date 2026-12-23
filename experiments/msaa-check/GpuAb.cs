using System.Diagnostics;
using System.Globalization;
using System.Security.Cryptography;
using System.Text.Json.Nodes;

namespace PlanetaryExpeditions.MsaaCheck;

/// <summary>
/// The measurement for whoever owns the GPU: the build before this change, this one off and this one with two samples,
/// on the app's fixed 30-frame walk among the Sol 4 rocks. Pictures and times come from separate runs, one at a time.
/// Exit 0: every check passed. 1: one failed. 2: something could not be measured.
/// </summary>
internal static class GpuAb
{
    private const string Usage = "ab --baseline <exe of ce67128> --app <exe of this branch> --assets <robot assets> --terrain <tiles> --out <new folder> [--sizes 1280x720,2560x1440] [--factor 3] [--seconds 9] [--pictures-only] [--plan]";
    private const int Frames = 30;
    private const int WarmupFrames = 120;
    private const int FewestFrames = 200;
    private static readonly int[][] StillFrames = [[0, 1, 2], [27, 28, 29]]; // the walk stands still at both ends

    private sealed record Setup(string Name, string Exe, bool Msaa);

    private sealed record Options(string Baseline, string App, string Assets, string Terrain, string Out, (int Width, int Height)[] Sizes, int Factor, int Seconds, bool Plan, bool PicturesOnly);

    public static int Run(string[] args)
    {
        Options options;
        try
        {
            options = Parse(args);
        }
        catch (Exception e) when (e is ArgumentException or FormatException or OverflowException)
        {
            Console.Error.WriteLine($"{e.Message}\nUsage: {Usage}");
            return 2;
        }

        Setup[] setups = [new("old", options.Baseline, false), new("off", options.App, false), new("on", options.App, true)];
        int[] timedOrder = [0, 1, 2, 2, 1, 0]; // there and back, so that a slow drift falls on all three
        if (options.Plan)
        {
            foreach (var (width, height) in options.Sizes)
            {
                foreach (var setup in setups) Console.WriteLine($"PLAN {width}x{height} pictures {setup.Name}: MSAA {(setup.Msaa ? 2 : 1)}, {Frames} frames, {setup.Exe}");
                Console.WriteLine($"PLAN {width}x{height} reference: {width * options.Factor}x{height * options.Factor}, MSAA 1, {options.App}");
                if (!options.PicturesOnly) Console.WriteLine($"PLAN {width}x{height} times: {string.Join(' ', timedOrder.Select(i => setups[i].Name))}, {options.Seconds} s each");
            }

            return 0;
        }

        try
        {
            return Measure(options, setups, timedOrder);
        }
        catch (Exception e) when (e is IOException or InvalidDataException or UnauthorizedAccessException or System.ComponentModel.Win32Exception)
        {
            Console.Error.WriteLine($"NOT_MEASURED: {e.Message}");
            return 2;
        }
    }

    private static int Measure(Options options, Setup[] setups, int[] timedOrder)
    {
        if (Directory.Exists(options.Out) && Directory.EnumerateFileSystemEntries(options.Out).Any()) throw new IOException($"use a new, empty folder: {options.Out}");
        RequireDifferentBuilds(options.Baseline, options.App);
        Directory.CreateDirectory(options.Out);
        using var report = new StreamWriter(Path.Combine(options.Out, "report.txt")) { AutoFlush = true };
        bool failed = false, missing = false;
        void Say(FormattableString line)
        {
            var text = line.ToString(CultureInfo.InvariantCulture);
            Console.WriteLine(text);
            report.WriteLine(text);
        }
        void Check(bool passed, FormattableString what)
        {
            failed |= !passed;
            Say($"{(passed ? "PASS" : "FAIL")} {what.ToString(CultureInfo.InvariantCulture)}");
        }

        foreach (var setup in setups.Take(2)) Say($"BUILD {setup.Name} {Hash(Path.ChangeExtension(setup.Exe, ".dll"))} {setup.Exe}");
        foreach (var size in options.Sizes)
        {
            var id = $"{size.Width}x{size.Height}";
            var folders = setups.ToDictionary(s => s.Name, s => Capture(options, s, size, $"{id}-{s.Name}"));
            var wrong = folders.Values.Select(Size).FirstOrDefault(drawn => drawn != size);
            if (wrong != default)
            {
                missing = true;
                Say($"NOT_MEASURED {id}: the window came out at {wrong.Width}x{wrong.Height}");
                continue;
            }

            // The walk's log holds every camera and sun: equal logs mean equal conditions, whatever the pixels do.
            Check(folders.Values.Select(f => Hash(Path.Combine(f, "shadow-walk.csv"))).Distinct().Count() == 1, $"{id} the three runs took the same steps");
            foreach (var (name, folder) in folders)
                Check(StillFrames.All(group => group.Select(i => Hash(Frame(folder, i))).Distinct().Count() == 1), $"{id} {name}: frames taken standing still are identical");
            var same = Enumerable.Range(0, Frames).Count(i => Hash(Frame(folders["old"], i)) == Hash(Frame(folders["off"], i)));
            Check(same == Frames, $"{id} off draws the old build's pictures: {same}/{Frames} identical");

            var large = Capture(options, setups[1], (size.Width * options.Factor, size.Height * options.Factor), $"{id}-reference");
            var drawnLarge = Size(large);
            if (drawnLarge != (size.Width * options.Factor, size.Height * options.Factor))
            {
                missing = true;
                Say($"NOT_MEASURED {id} aliasing: the larger window came out at {drawnLarge.Width}x{drawnLarge.Height}; try a smaller --factor");
            }
            else if (Hash(Path.Combine(large, "shadow-walk.csv")) != Hash(Path.Combine(folders["off"], "shadow-walk.csv")))
            {
                missing = true;
                Say($"NOT_MEASURED {id} aliasing: the larger run took other steps");
            }
            else
            {
                Aliasing(id, folders["off"], folders["on"], large);
            }

            if (!options.PicturesOnly) Times(id, size);
            else Say($"NOT_MEASURED {id} timing omitted by --pictures-only");
        }

        Say($"VERDICT {(failed ? "FAIL" : missing ? "NOT_MEASURED in part" : "PASS")}. Fixed-scene timings are reported, not judged; edge error is spatial, not temporal.");
        return failed ? 1 : missing ? 2 : 0;

        void Aliasing(string id, string off, string on, string large)
        {
            var scores = CapturedWalkScore.Measure(off, on, large);
            CapturedWalkScore.Write(Path.Combine(options.Out, $"{id}-edges.csv"), scores);
            var closer = scores.Count(s => s.On.AtEdges < s.Off.AtEdges);
            Say($"EDGES {id} mean error in levels: {scores.Average(s => s.Off.AtEdges):F2} off, {scores.Average(s => s.On.AtEdges):F2} on; elsewhere {scores.Average(s => s.Off.Elsewhere):F2} off, {scores.Average(s => s.On.Elsewhere):F2} on; {scores.Average(s => s.Off.Edges):F0} edge pixels a frame");
            Check(closer == Frames, $"{id} edges are closer to the {options.Factor}x{options.Factor} average with MSAA: {closer}/{Frames} frames");
        }

        void Times(string id, (int Width, int Height) size)
        {
            var all = setups.ToDictionary(s => s.Name, _ => new List<double[]>());
            for (var run = 0; run < timedOrder.Length; run++)
            {
                var setup = setups[timedOrder[run]];
                var name = $"{id}-time{run + 1}-{setup.Name}";
                var csv = Path.Combine(options.Out, name + ".csv");
                Launch(options, setup, size, name, captures: null, csv);
                var rows = ReadTimes(csv);
                all[setup.Name].AddRange(rows);
                Say($"TIME {id} run {run + 1} {setup.Name,-3} {Describe(rows)}");
            }

            foreach (var setup in setups) Say($"TIME {id} together {setup.Name,-3} {Describe(all[setup.Name])}");
        }
    }

    /// <summary>One run's rows after the warm-up: shadow, picture and total, in milliseconds. A gap in the frames refuses the file.</summary>
    internal static List<double[]> ReadTimes(string csv)
    {
        var lines = File.ReadAllLines(csv);
        if (lines.Length == 0 || lines[0] != "frame_id,shadow_ms,picture_ms,gpu_ms") throw new InvalidDataException($"{csv}: unknown columns");
        var rows = new List<double[]>();
        for (var i = 1; i < lines.Length; i++)
        {
            var cells = lines[i].Split(',');
            var values = new double[3];
            if (cells.Length != 4 || cells[0] != (i - 1).ToString(CultureInfo.InvariantCulture)
                || !Enumerable.Range(0, 3).All(k => double.TryParse(cells[k + 1], NumberStyles.Float, CultureInfo.InvariantCulture, out values[k]) && double.IsFinite(values[k]) && values[k] >= 0))
                throw new InvalidDataException($"{csv}: bad row {i}");
            if (Math.Abs(values[0] + values[1] - values[2]) > 0.000003) throw new InvalidDataException($"{csv}: inconsistent total at row {i}");
            if (i > WarmupFrames) rows.Add(values);
        }

        if (rows.Count < FewestFrames) throw new InvalidDataException($"{csv}: only {rows.Count} frames after the warm-up");
        if (Enumerable.Range(0, 3).Any(k => rows.All(r => r[k] == 0))) throw new InvalidDataException($"{csv}: empty timing series");
        return rows;
    }

    internal static double At(IEnumerable<double> values, double part)
    {
        var sorted = values.Order().ToArray();
        return sorted[(int)Math.Floor((sorted.Length - 1) * part)];
    }

    private static string Describe(List<double[]> rows) => string.Create(CultureInfo.InvariantCulture, $"{rows.Count,5} frames") + string.Concat(
        new[] { "shadow", "picture", "total" }.Select((name, k) => string.Create(CultureInfo.InvariantCulture, $" | {name} p50 {At(rows.Select(r => r[k]), .5):F3} p95 {At(rows.Select(r => r[k]), .95):F3} ms")));

    private static string Capture(Options options, Setup setup, (int Width, int Height) size, string name)
    {
        var folder = Path.Combine(options.Out, name);
        Directory.CreateDirectory(folder);
        Launch(options, setup, size, name, folder, times: null);
        var drawn = Enumerable.Range(0, Frames).Count(i => File.Exists(Frame(folder, i)));
        return drawn == Frames ? folder : throw new InvalidDataException($"{name}: {drawn} of {Frames} pictures; see {name}.log");
    }

    private static void Launch(Options options, Setup setup, (int Width, int Height) size, string name, string? captures, string? times)
    {
        if (Process.GetProcessesByName("PlanetaryExpeditions").Length > 0) throw new InvalidDataException("the app is already running: the GPU must be free");
        var scenes = Path.Combine(CpuChecks.Root, "experiments", "jezero-pilot", "scenes");
        var view = JsonNode.Parse(File.ReadAllText(Path.Combine(scenes, "sol4-foreground-view.json")))!;
        view["pixel_dimensions"] = new JsonArray(size.Width * 2, size.Height * 2); // the app opens the window at half this size
        var viewPath = Path.Combine(options.Out, name + "-view.json");
        File.WriteAllText(viewPath, view.ToJsonString());

        var start = new ProcessStartInfo(setup.Exe) { RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false };
        string[] arguments =
        [
            Path.Combine(scenes, "sol46-illustration.json"), "--terrain", Path.Combine(options.Terrain, "jezero-landing.json"),
            "--neighbor", Path.Combine(options.Terrain, "jezero-landing-south.json"), "--distant", Path.Combine(options.Terrain, "jezero-ctx-distant.json"),
            "--view", viewPath, "--hidden", "--seconds", (captures is null ? options.Seconds : 300).ToString(CultureInfo.InvariantCulture),
            .. captures is null ? Array.Empty<string>() : ["--capture-dir", captures],
        ];
        foreach (var argument in arguments) start.ArgumentList.Add(argument);

        // Nothing the caller had set may differ between runs.
        foreach (var key in start.Environment.Keys.Where(k => k.StartsWith("PLANETARY_", StringComparison.OrdinalIgnoreCase)).ToArray()) start.Environment.Remove(key);
        var set = new Dictionary<string, string>
        {
            ["PLANETARY_ROBOT_ASSETS"] = options.Assets, ["PLANETARY_ROBOT_VIEW"] = "terrain-walk", ["PLANETARY_ROBOT_HUD"] = "0", // no labels: they keep their size in pixels
            ["PLANETARY_LOCAL_SOIL"] = "1", ["PLANETARY_SKY_STUDY"] = "1", ["PLANETARY_FOREGROUND_ROCKS"] = "1", ["PLANETARY_ROCK_PATCH"] = "sol4",
        };
        if (setup.Msaa) set["PLANETARY_MSAA"] = "2";
        if (captures is not null) set["PLANETARY_SHADOW_WALK"] = "1";
        if (times is not null) set["PLANETARY_GPU_TIMES"] = times;
        foreach (var (key, value) in set) start.Environment[key] = value;

        using var app = Process.Start(start)!;
        var (said, errors) = (app.StandardOutput.ReadToEndAsync(), app.StandardError.ReadToEndAsync());
        if (!app.WaitForExit(TimeSpan.FromMinutes(6)))
        {
            app.Kill();
            throw new InvalidDataException($"{name}: the app did not finish");
        }

        File.WriteAllText(Path.Combine(options.Out, name + ".log"), said.Result + errors.Result);
        if (app.ExitCode != 0) throw new InvalidDataException($"{name}: exit {app.ExitCode}; see {name}.log");
        if (setup.Msaa != said.Result.Contains("MSAA on: 2 samples", StringComparison.Ordinal)) throw new InvalidDataException($"{name}: the app did not say what was asked of it");
    }

    private static Options Parse(string[] args)
    {
        var values = new Dictionary<string, string>();
        var plan = false;
        var picturesOnly = false;
        for (var i = 0; i < args.Length; i++)
        {
            if (args[i] == "--plan") plan = true;
            else if (args[i] == "--pictures-only") picturesOnly = true;
            else if (args[i] is "--baseline" or "--app" or "--assets" or "--terrain" or "--out" or "--sizes" or "--factor" or "--seconds" && i + 1 < args.Length) values[args[i]] = args[++i];
            else throw new ArgumentException($"Unknown or incomplete option {args[i]}");
        }

        string Required(string name) => values.TryGetValue(name, out var value) ? Path.GetFullPath(value) : throw new ArgumentException($"{name} is missing");
        int Number(string name, int otherwise, int least, int most)
        {
            var number = values.TryGetValue(name, out var text) ? int.Parse(text, NumberStyles.None, CultureInfo.InvariantCulture) : otherwise;
            return number >= least && number <= most ? number : throw new ArgumentException($"{name} must be {least} to {most}");
        }

        var sizes = (values.GetValueOrDefault("--sizes") ?? "1280x720,2560x1440").Split(',').Select(size =>
        {
            var parts = size.Split('x').Select(p => int.Parse(p, NumberStyles.None, CultureInfo.InvariantCulture)).ToArray();
            return parts is [>= 540 and <= 7680, >= 200 and <= 4320] ? (parts[0], parts[1]) : throw new ArgumentException($"Unusable size {size}");
        }).ToArray();
        return new(Required("--baseline"), Required("--app"), Required("--assets"), Required("--terrain"), Required("--out"), sizes, Number("--factor", 3, 2, 8), Number("--seconds", 9, 6, 120), plan, picturesOnly);
    }

    private static string Frame(string folder, int index) => Path.Combine(folder, $"walk-{index:D3}.png");

    private static (int Width, int Height) Size(string folder)
    {
        var first = Picture.Load(Frame(folder, 0));
        return (first.Width, first.Height);
    }

    internal static void RequireDifferentBuilds(string baseline, string app)
    {
        if (string.Equals(Path.GetFullPath(baseline), Path.GetFullPath(app), StringComparison.OrdinalIgnoreCase)
            || Hash(Path.ChangeExtension(baseline, ".dll")) == Hash(Path.ChangeExtension(app, ".dll")))
            throw new InvalidDataException("A/B requires two different application builds, not the same path or DLL hash.");
    }

    private static string Hash(string path) => Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path)));
}
