using System.Diagnostics;
using System.Runtime.CompilerServices;
using Brutal.VulkanApi;

namespace PlanetaryExpeditions.MsaaCheck;

/// <summary>What can be known about PLANETARY_MSAA without a window or a GPU.</summary>
internal static class CpuChecks
{
    private const VkSampleCountFlags One = VkSampleCountFlags._1Bit, Two = VkSampleCountFlags._2Bit, Four = VkSampleCountFlags._4Bit;
    private const VkFormat Color = VkFormat.B8G8R8A8SRGB, Depth = VkFormat.D32SFloat;

    internal static string Root { get; } = Path.GetFullPath(Path.Combine(Path.GetDirectoryName(ThisFile())!, "..", ".."));

    public static int Run()
    {
        Options();
        Support();
        PassWhenOff();
        PassWhenOn();
        Pipelines();
        App();
        Edges();
        Times();
        return 0;
    }

    private static void Options()
    {
        Check(new[] { null, "", "off", "1" }.All(v => SceneMultisampling.Parse(v) == One), "unset, empty, off and 1 leave it off");
        Check(SceneMultisampling.Parse("2") == Two, "2 asks for two samples");
        foreach (var bad in new[] { "0", "3", "4", "8", "-2", "+2", "02", " 2", "2 ", "2x", "2.0", "on", "true", "OFF", "٢" })
            Check(Refused(() => SceneMultisampling.Parse(bad))?.Contains($"PLANETARY_MSAA='{bad}'", StringComparison.Ordinal) == true, $"'{bad}' is refused by name");
    }

    private static void Support()
    {
        const VkSampleCountFlags able = One | Two | Four;
        Check(SceneMultisampling.Refusal(Two, able, able, able, able) is null, "a GPU with all four supports is accepted");
        Check(SceneMultisampling.Refusal(One, default, default, default, default) is null, "off asks nothing of the GPU");
        (string Missing, string? Said)[] cases =
        [
            ("colour framebuffers", SceneMultisampling.Refusal(Two, One | Four, able, able, able)),
            ("depth framebuffers", SceneMultisampling.Refusal(Two, able, One | Four, able, able)),
            ("the window's colour format", SceneMultisampling.Refusal(Two, able, able, One, able)),
            ("the depth format", SceneMultisampling.Refusal(Two, able, able, able, default)),
        ];
        foreach (var (missing, said) in cases)
            Check(said?.EndsWith($"for {missing}", StringComparison.Ordinal) == true, $"a GPU without {missing} at 2 samples is refused: {said}");
    }

    // The pass as ce67128 wrote it, field by field.
    private static void PassWhenOff()
    {
        VkAttachmentDescription[] before =
        [
            new() { Format = Color, Samples = One, LoadOp = VkAttachmentLoadOp.Clear, StoreOp = VkAttachmentStoreOp.Store, StencilLoadOp = VkAttachmentLoadOp.DontCare, StencilStoreOp = VkAttachmentStoreOp.DontCare, InitialLayout = VkImageLayout.Undefined, FinalLayout = VkImageLayout.PresentSrcKHR },
            new() { Format = Depth, Samples = One, LoadOp = VkAttachmentLoadOp.Clear, StoreOp = VkAttachmentStoreOp.DontCare, StencilLoadOp = VkAttachmentLoadOp.DontCare, StencilStoreOp = VkAttachmentStoreOp.DontCare, InitialLayout = VkImageLayout.Undefined, FinalLayout = VkImageLayout.DepthStencilAttachmentOptimal },
        ];
        Check(Bytes(SceneMultisampling.Attachments(Color, Depth, One)).SequenceEqual(Bytes(before)), "off: the same two attachments, byte for byte");
        var waits = new VkSubpassDependency
        {
            SrcSubpass = VK.SUBPASS_EXTERNAL,
            DstSubpass = 0,
            SrcStageMask = VkPipelineStageFlags.ColorAttachmentOutputBit | VkPipelineStageFlags.LateFragmentTestsBit,
            DstStageMask = VkPipelineStageFlags.ColorAttachmentOutputBit | VkPipelineStageFlags.EarlyFragmentTestsBit,
            DstAccessMask = VkAccessFlags.ColorAttachmentWriteBit | VkAccessFlags.DepthStencilAttachmentWriteBit,
        };
        Check(Bytes([SceneMultisampling.Dependency(One)]).SequenceEqual(Bytes([waits])), "off: the same dependency, byte for byte");
    }

    private static void PassWhenOn()
    {
        var on = SceneMultisampling.Attachments(Color, Depth, Two);
        Check(on.Length == 3 && on[0].Samples == Two && on[1].Samples == Two && on[2].Samples == One, "on: colour and depth have two samples, the window's image one");
        Check(on[0].Format == Color && on[1].Format == Depth && on[2].Format == Color, "on: the average keeps the colour format");
        Check(on[0].LoadOp == VkAttachmentLoadOp.Clear && on[1].LoadOp == VkAttachmentLoadOp.Clear && on[2].LoadOp == VkAttachmentLoadOp.DontCare, "on: two clears, as many as the frame gives");
        Check(on[0].StoreOp == VkAttachmentStoreOp.DontCare && on[1].StoreOp == VkAttachmentStoreOp.DontCare && on[2].StoreOp == VkAttachmentStoreOp.Store, "on: only the average is kept");
        Check(on[2].FinalLayout == VkImageLayout.PresentSrcKHR && on[0].FinalLayout == VkImageLayout.ColorAttachmentOptimal, "on: the average is ready to present and capture");
        var waits = SceneMultisampling.Dependency(Two);
        const VkAccessFlags writes = VkAccessFlags.ColorAttachmentWriteBit | VkAccessFlags.DepthStencilAttachmentWriteBit;
        Check((waits.SrcAccessMask & writes) == writes && (waits.DstAccessMask & writes) == writes, "on: a frame waits for the last one's colour and depth writes");
    }

    private static void Pipelines()
    {
        Check(SceneMultisampling.PipelineSamples(drawsColor: true, Two) == Two && SceneMultisampling.PipelineSamples(drawsColor: true, One) == One, "a colour pipeline has its pass's samples");
        Check(SceneMultisampling.PipelineSamples(drawsColor: false, Two) == One, "the shadow map keeps one sample");
        // Ground, sky, clouds, moons, robots and wireframe must all go through the one method that asks the rule above.
        var sources = Directory.GetFiles(Path.Combine(Root, "src", "PlanetaryExpeditions"), "*.cs", SearchOption.AllDirectories)
            .Where(f => !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.Ordinal)).Select(File.ReadAllText).ToArray();
        int Uses(string text) => sources.Sum(s => s.Split(text).Length - 1);
        Check(Uses("CreateGraphicsPipelines(") == 1 && Uses("new VkPipelineMultisampleStateCreateInfo") == 1 && Uses("SceneMultisampling.PipelineSamples(") == 1, "one place makes every pipeline, and it asks this rule");
        Check(Uses("layout, shadowPass,") == 1 && Uses("layout, shadowPass, shadowModule, fragment: null)") == 1 && Uses("fragment: null)") == 1, "only the shadow map's pipeline uses the shadow pass");
    }

    // The app itself, with a scene that does not exist: whatever happens, it stops before any window or GPU.
    private static void App()
    {
        var configuration = new DirectoryInfo(AppContext.BaseDirectory).Parent!.Name;
        var exe = Path.Combine(Root, "src", "PlanetaryExpeditions", "bin", configuration, "net11.0", OperatingSystem.IsWindows() ? "PlanetaryExpeditions.exe" : "PlanetaryExpeditions");
        if (!File.Exists(exe)) throw new FileNotFoundException("Build the app first", exe);
        const string noScene = "no-such-scene.json";
        foreach (var (value, stopsAt) in new (string?, string)[] { ("4", "PLANETARY_MSAA='4'"), ("two", "PLANETARY_MSAA='two'"), ("2", noScene), ("1", noScene), (null, noScene) })
        {
            var start = new ProcessStartInfo(exe, noScene) { RedirectStandardError = true, RedirectStandardOutput = true, UseShellExecute = false };
            start.Environment.Remove(SceneMultisampling.Variable);
            if (value is not null) start.Environment[SceneMultisampling.Variable] = value;
            using var app = Process.Start(start)!;
            var (said, errors) = (app.StandardOutput.ReadToEndAsync(), app.StandardError.ReadToEndAsync());
            if (!app.WaitForExit(30_000))
            {
                app.Kill();
                throw new InvalidOperationException("The app did not stop on a missing scene");
            }

            Check(app.ExitCode == 2 && errors.Result.Contains(stopsAt, StringComparison.Ordinal) && !said.Result.Contains("GPU type", StringComparison.Ordinal), $"the app with PLANETARY_MSAA={value ?? "(unset)"} exits 2: {errors.Result.Trim()}");
        }
    }

    // A slanted edge drawn with one sample, two samples and 4 x 4 pixels for each one.
    private static void Edges()
    {
        const int size = 64, factor = 4;
        static byte Tone(double x, double y) => y > (0.37 * x) + 11.3 ? (byte)205 : (byte)38;
        static Picture Draw(int side, Func<int, int, byte> tone)
        {
            var rgb = new byte[side * side * 3];
            for (var i = 0; i < side * side; i++) rgb.AsSpan(i * 3, 3).Fill(tone(i % side, i / side));
            return new(side, side, rgb);
        }

        var large = Draw(size * factor, (x, y) => Tone((x + .5) / factor, (y + .5) / factor));
        var one = Draw(size, (x, y) => Tone(x + .5, y + .5));
        var two = Draw(size, (x, y) => EdgeError.Average(Tone(x + .25, y + .25), Tone(x + .75, y + .75))); // Vulkan's standard places
        var (single, multi) = (EdgeError.Of(one, large), EdgeError.Of(two, large));
        Check(single.Edges > size && multi.Edges == single.Edges, "the larger picture alone says which pixels hold an edge");
        Check(multi.AtEdges < single.AtEdges * .8, $"two samples bring a slanted edge closer: {single.AtEdges:F1} to {multi.AtEdges:F1} levels");
        Check(single.Elsewhere < .01 && multi.Elsewhere < .01, "and nothing else moves");

        var blurred = Draw(size, (x, y) => (byte)Enumerable.Range(-2, 5).Average(d => one.Rgb[((Math.Clamp(y + d, 0, size - 1) * size) + x) * 3]));
        Check(EdgeError.Of(blurred, large).Elsewhere > 1, "a blur shows up away from the edges");
        Check(Refused(() => EdgeError.Of(one, Draw(size + 1, (_, _) => 0))) is not null && Refused(() => EdgeError.Of(one, one)) is not null, "a reference of another shape or no larger is refused");

        var path = Path.Combine(Path.GetTempPath(), $"planetary-msaa-{Guid.NewGuid():N}.png");
        try
        {
            var bgra = new byte[size * size * 4];
            for (var i = 0; i < size * size; i++) (bgra[i * 4], bgra[(i * 4) + 1], bgra[(i * 4) + 2]) = ((byte)i, two.Rgb[i * 3], (byte)(i >> 4));
            Png.Save(path, bgra, size, size);
            var read = Picture.Load(path);
            Check((read.Width, read.Height) == (size, size) && Enumerable.Range(0, size * size).All(i => (read.Rgb[i * 3], read.Rgb[(i * 3) + 1], read.Rgb[(i * 3) + 2]) == (bgra[(i * 4) + 2], bgra[(i * 4) + 1], bgra[i * 4])), "the app's captures are read back exactly");
            var png = File.ReadAllBytes(path);
            File.WriteAllBytes(path, png[..^12]);
            Check(Refused(() => Picture.Load(path)) is not null, "a complete pixel stream without IEND is refused");
            var corrupt = (byte[])png.Clone(); corrupt[^1] ^= 1;
            File.WriteAllBytes(path, corrupt);
            Check(Refused(() => Picture.Load(path)) is not null, "a CRC mutation is refused");
            File.WriteAllBytes(path, png[..60]);
            Check(Refused(() => Picture.Load(path)) is not null, "a capture cut short is refused");
        }
        finally
        {
            File.Delete(path);
        }
    }

    private static void Times()
    {
        var path = Path.Combine(Path.GetTempPath(), $"planetary-msaa-{Guid.NewGuid():N}.csv");
        string[] Rows(int count) => ["frame_id,shadow_ms,picture_ms,gpu_ms", .. Enumerable.Range(0, count).Select(i => $"{i},0.25,{(i < 120 ? 9 : 1)}.5,{(i < 120 ? 9 : 1)}.75")];
        try
        {
            File.WriteAllLines(path, Rows(400));
            var rows = GpuAb.ReadTimes(path);
            Check(rows.Count == 280 && GpuAb.At(rows.Select(r => r[1]), .95) == 1.5, "the first 120 frames are left out of the times");
            File.WriteAllLines(path, Rows(300));
            Check(Refused(() => GpuAb.ReadTimes(path)) is not null, "too few frames are refused");
            File.WriteAllLines(path, Rows(400).Where((_, i) => i != 200));
            Check(Refused(() => GpuAb.ReadTimes(path)) is not null, "a missing frame is refused");
            File.WriteAllLines(path, Rows(400).Select((line, i) => i==250 ? "249,0.25,1.5,99" : line));
            Check(Refused(() => GpuAb.ReadTimes(path)) is not null, "an inconsistent elapsed total is refused");
            File.WriteAllLines(path, ["frame_id,shadow_ms,picture_ms,gpu_ms", .. Enumerable.Range(0,400).Select(i => $"{i},0,0,0")]);
            Check(Refused(() => GpuAb.ReadTimes(path)) is not null, "an all-zero timing series is refused");
            Check(Refused(() => {GpuAb.RequireDifferentBuilds(path,path); return 0;}) is not null, "A/B comparing a binary with itself is refused");
            Check(Refused(() => CapturedWalkScore.Measure(path,path,path)) is not null, "offline score refuses reused capture folders");
        }
        finally
        {
            File.Delete(path);
        }
    }

    private static byte[] Bytes<T>(T[] values) where T : unmanaged => System.Runtime.InteropServices.MemoryMarshal.AsBytes(values.AsSpan()).ToArray();

    private static string? Refused(Func<object> action)
    {
        try
        {
            action();
            return null;
        }
        catch (Exception e) when (e is InvalidDataException or EndOfStreamException)
        {
            return e.Message;
        }
    }

    private static string ThisFile([CallerFilePath] string path = "") => path;

    private static void Check(bool passed, string name)
    {
        if (!passed) throw new InvalidOperationException("FAIL " + name);
        Console.WriteLine("PASS " + name);
    }
}
