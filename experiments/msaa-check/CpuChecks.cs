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
        VulkanVersion();
        Options();
        Support();
        PassWhenOff();
        PassWhenOn();
        HdrChecks();
        ClearLightChecks();
        Pipelines();
        App();
        Edges();
        Times();
        VisualModes();
        return 0;
    }

    private static void VulkanVersion()
    {
        const int loader14=VulkanApiPolicy.Version14|341,device14=VulkanApiPolicy.Version14|351;
        const int loader13=VulkanApiPolicy.Version13|280;
        var latest=VulkanApiPolicy.Select(loader14,null);
        Check(latest.Requested==VulkanApiPolicy.Version14&&latest.LoaderText=="1.4.341"&&VulkanApiPolicy.Effective(latest,device14).ToString()=="1.4.0","Vulkan 1.4 loader and RTX device patches report separately from requested core level");
        Check(VulkanApiPolicy.Select(loader13,"1.4").Requested==VulkanApiPolicy.Version13,"Vulkan 1.3 loader falls back without requesting unsupported 1.4");
        Check(VulkanApiPolicy.Select(loader14,"1.3").Requested==VulkanApiPolicy.Version13,"Vulkan 1.3 explicit replay baseline");
        Check(VulkanApiPolicy.Select(null,null).Requested==VulkanApiPolicy.Version13&&VulkanApiPolicy.Select(null,null).Loader is null,"unknown loader query preserves old request without claiming 1.4");
        Check(VulkanApiPolicy.Effective(latest,loader13).ToString()=="1.3.0","1.4 instance does not claim 1.4 on 1.3 physical device");
        Check(VulkanApiPolicy.Select((1<<22)|(5<<12),"auto").Requested==VulkanApiPolicy.Version14,"future loader is capped to audited 1.4 request");
        Check(Refused(()=>VulkanApiPolicy.Select(loader14,"latest"))?.Contains(VulkanApiPolicy.Variable)==true,"unknown Vulkan preference refused by name");
        bool older=false;try{VulkanApiPolicy.Select((1<<22)|(2<<12),null);}catch(NotSupportedException){older=true;}
        Check(older,"reported pre-1.3 loader refused, not silently overstated");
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

    private static void HdrChecks()
    {
        Check(!HdrComposite.Parse(null,Two)&&!HdrComposite.Parse("off",Two)&&HdrComposite.Parse("1",One),"HDR opt-in only; OFF retains MSAA options");
        Check(Refused(()=>HdrComposite.Parse("1",Two)) is not null&&Refused(()=>HdrComposite.Parse("true",One)) is not null,"HDR refuses MSAA2 and arbitrary flag before GPU");
        Check(Refused(()=>{HdrComposite.CheckExtent(3841,2160);return false;}) is not null,"HDR allocation extent bounded");
        HdrComposite.CheckExtent(3840,2160);
        var attachment=HdrComposite.Attachments(Depth);
        Check(attachment.Length==2&&attachment[0].Format==VkFormat.R16G16B16A16SFloat&&attachment[0].Samples==One&&
            attachment[0].StoreOp==VkAttachmentStoreOp.Store&&attachment[0].FinalLayout==VkImageLayout.ShaderReadOnlyOptimal&&
            attachment[1].Format==Depth&&attachment[1].Samples==One&&HdrComposite.ColorUsage.HasFlag(VkImageUsageFlags.SampledBit)&&HdrComposite.RequiredFeatures.HasFlag(VkFormatFeatureFlags.ColorAttachmentBlendBit),"HDR real 16F texture stored for composite; one sample and private depth");
        var deps=HdrComposite.Dependencies();
        Check(deps.Length==2&&deps[1].SrcAccessMask.HasFlag(VkAccessFlags.ColorAttachmentWriteBit)&&deps[1].DstAccessMask.HasFlag(VkAccessFlags.ShaderReadBit)&&
            deps[1].DstStageMask.HasFlag(VkPipelineStageFlags.FragmentShaderBit),"HDR publish color writes before fragment sampling");
        var a=new Vertex(System.Numerics.Vector3.Zero,System.Numerics.Vector3.UnitY,System.Numerics.Vector3.One);
        var b=a with{Position=System.Numerics.Vector3.UnitX};var c=a with{Position=System.Numerics.Vector3.UnitZ};
        var labels=new[]{a with{Normal=System.Numerics.Vector3.Zero},b with{Normal=System.Numerics.Vector3.Zero},c with{Normal=System.Numerics.Vector3.Zero}};
        var stage=StageMesh.WithFiner([a,b,c,..labels],[a,b,c],[new LodStone(System.Numerics.Vector3.Zero,1,new(0,3),[new(0,3)])]);
        var result=HdrComposite.SeparateLabels(stage);
        Check(result.World.Vertices.Length==stage.Vertices.Length&&result.World.Lod==stage.Lod&&result.Labels.SequenceEqual(labels)&&
            result.World.Vertices.Take(3).SequenceEqual(stage.Vertices.Take(3))&&result.World.Vertices.Skip(6).SequenceEqual(stage.Vertices.Skip(6))&&
            result.World.Vertices.Skip(3).Take(3).All(v=>v.Position==System.Numerics.Vector3.Zero&&v.Normal!=System.Numerics.Vector3.Zero),
            "HDR labels moved unchanged to native LDR overlay, world and LOD ranges unchanged");
        var painted=new StageMesh([a,b,c,..labels],painted:3);
        Check(HdrComposite.SeparateLabels(painted).World.Painted==3,"HDR label split preserves material-painted range");
        var worldOnly=new StageMesh([a,b,c]);
        Check(ReferenceEquals(HdrComposite.SeparateLabels(worldOnly).World,worldOnly),"HDR no label split allocation for geometry-only mesh");
        // Existing renderer source seam (actual command-order contract, not
        // a claim that the driver has executed it): both modes share DrawFrame.
        var renderer=File.ReadAllText(Path.Combine(Root,"src","PlanetaryExpeditions","VulkanRenderer.cs"));
        var hdr=File.ReadAllText(Path.Combine(Root,"src","PlanetaryExpeditions","Rendering","VulkanRenderer.HdrComposite.cs"));
        Check(renderer.IndexOf("DrawDustDevil(cb,push);",StringComparison.Ordinal)<renderer.IndexOf("BeginHdrDisplay(cb,slot,imageIndex,push);",StringComparison.Ordinal)&&
            renderer.IndexOf("BeginHdrDisplay(cb,slot,imageIndex,push);",StringComparison.Ordinal)<renderer.IndexOf("if(LocationMapOpen) DrawMarsHud(cb)",StringComparison.Ordinal)&&
            renderer.Contains("Framebuffer = hdrEnabled?hdrTargets[slot].Framebuffer:framebuffers[imageIndex]")&&
            hdr.Contains("cb.BindDescriptorSets(VkPipelineBindPoint.Graphics,hdrCompositeLayout,0,[hdrTargets[slot].Descriptor],[])")&&
            hdr.IndexOf("cb.EndRenderPass();",StringComparison.Ordinal)<hdr.IndexOf("cb.BeginRenderPass(",StringComparison.Ordinal)&&
            hdr.Contains("cb.BindPipeline(VkPipelineBindPoint.Graphics,hdrHudPipeline)"),"HDR world ends before sampling its own fence-slot image, then native HUD");
    }
    private static void ClearLightChecks()
    {
        foreach (var samples in new[] { One, Two })
        {
            Check(!HdrComposite.Parse(null, null, samples) && !HdrComposite.Parse("0", "off", samples), "clear light is off when it is not asked for");
            Check(HdrComposite.Parse(null, "1", samples) && HdrComposite.Parse("off", "1.8", samples), "clear light goes through the floating picture, with one sample or two");
        }
        Check(HdrComposite.Parse("1", null, One) && Refused(() => HdrComposite.Parse("1", null, Two)) is not null, "without it, the composite keeps its own rule on samples");
        Check(Refused(() => HdrComposite.Parse("1", "1", One)) is not null, "clear light and composite together are refused: each has its curve");
        Check(HdrComposite.ParseClear("1") == HdrComposite.ClearLight && HdrComposite.ParseClear("4") == 4, "clear light values");
        foreach (var wrong in new[] { "true", "-2", ".5", "4.1", "NaN", "2,6", " 2" }) Check(Refused(() => HdrComposite.ParseClear(wrong) > 0) is not null, $"clear light refuses '{wrong}'");
        Check(HdrComposite.ClearDefine(0) == "" && HdrComposite.ClearDefine(3.6f) == "#define CLEAR_LIGHT\n", "the shader hears of it only when it is on");
        var (eye, earth) = (HdrComposite.Exposure(3.6f, float.PositiveInfinity, false), HdrComposite.Exposure(3.6f, float.PositiveInfinity, true));
        Check(eye is { X: 3.6f, Y: 3.6f, Z: 3.6f } && HdrComposite.Exposure(3.6f, 1.8f, false).X == 1.8f && HdrComposite.Exposure(1.5f, 1.8f, false).X == 1.5f, "as the eye sees: one gain for the three colours, held where a place asks");
        Check(earth.X < earth.Y && earth.Y < earth.Z && Math.Abs((earth.X * .2126f * .67f) + (earth.Y * .7152f * .39f) + (earth.Z * .0722f * .25f) - (3.6f * ((.2126f * .67f) + (.7152f * .39f) + (.0722f * .25f)))) < .05f, "white-balanced: less red, more blue, a tan ground as clear as before");
        var pass = HdrComposite.Attachments(Depth, Two);
        Check(pass.Length == 3 && pass[0].Samples == Two && pass[1].Samples == Two && pass[2].Samples == One && pass[0].Format == HdrComposite.Format && pass[2].Format == HdrComposite.Format &&
            pass[0].StoreOp == VkAttachmentStoreOp.DontCare && pass[2].StoreOp == VkAttachmentStoreOp.Store &&
            pass[2].FinalLayout == VkImageLayout.ShaderReadOnlyOptimal && pass[0].FinalLayout == VkImageLayout.ColorAttachmentOptimal, "two samples: only their average is kept, and it is what the curve reads");
        Check(new[] { "jezero-arrivee", "jezero-delta", "jezero-sol-709", "" }.All(p => float.IsPositiveInfinity(PlaceExposure.AtMost(p))), "a place that says nothing takes the whole exposure");
        Check(new[] { "viking1", "viking2", "pathfinder", "spirit", "opportunity-eagle", "victoria", "phoenix", "insight", "gale-namib", "valles-candor", "hellas-rubans", "olympus-pangboche", "argyre-galle" }
            .All(p => PlaceExposure.AtMost(p) is > 1 and < HdrComposite.ClearLight), "the others are held under it, and still come out clearer than with the setting off");
    }

    private static void Pipelines()
    {
        Check(SceneMultisampling.PipelineSamples(drawsColor: true, Two) == Two && SceneMultisampling.PipelineSamples(drawsColor: true, One) == One, "a colour pipeline has its pass's samples");
        Check(SceneMultisampling.PipelineSamples(drawsColor: false, Two) == One, "the shadow map keeps one sample");
        // Ground, sky, clouds, moons, robots and wireframe use the same scene pipeline factory.
        // The explicit --temporal-near-witness command owns its independent offscreen, 1x MRT.
        var appRoot = Path.Combine(Root, "src", "PlanetaryExpeditions");
        var witnessPath = Path.Combine(appRoot, "Rendering", "NearInputGpuWitness.cs");
        var sourcePaths = Directory.GetFiles(appRoot, "*.cs", SearchOption.AllDirectories)
            .Where(f => !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.Ordinal)).ToArray();
        var sources = sourcePaths.Where(f => f != witnessPath).Select(File.ReadAllText).ToArray();
        int Uses(string text) => sources.Sum(s => s.Split(text).Length - 1);
        Check(Uses("CreateGraphicsPipelines(") == 1 && Uses("new VkPipelineMultisampleStateCreateInfo") == 1 && Uses("SceneMultisampling.PipelineSamples(") == 1, "one place makes every scene pipeline, and it asks this rule");
        var witness = File.ReadAllText(witnessPath);
        Check(witness.Split("CreateGraphicsPipelines(").Length == 2
            && witness.Split("Samples=VkSampleCountFlags._1Bit").Length == 4
            && witness.Contains("RasterizationSamples=VkSampleCountFlags._1Bit", StringComparison.Ordinal)
            && Uses("NearInputGpuWitness.Run(") == 1
            && File.ReadAllText(Path.Combine(appRoot, "Program.cs")).Contains("if (args.Length == 2 && args[0] == \"--temporal-near-witness\")", StringComparison.Ordinal),
            "only the explicitly invoked offscreen diagnostic has its own 1x image, attachment and pipeline samples");
        Check(Uses("layout, shadowPass,") == 3 && Uses("layout, shadowPass, shadowModule, fragment: null)") == 1 && Uses("layout, shadowPass, shadow.Value, fragment:null, instancePose:true)") == 1 && Uses("layout, shadowPass, shadow, fragment: null)") == 1 && Uses("fragment: null)") == 2 && Uses("fragment:null, instancePose:true)") == 1, "only terrain, turning wheels and instanced flight depth pipelines use the single-sample shadow pass");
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

    private static void VisualModes()
    {
        var full = new RasterVisualQuality(cloudsLoaded:true,dustLoaded:true,startingShadows:true,multisampled:true);
        var startup=full.Current;
        Check(startup==new RasterVisualState(RasterMode.Configured,new(true,true,true)),
            "visual mode starts with exactly loaded weather and configured shadows");
        Check(full.Next(false)==new RasterVisualState(RasterMode.Lean,new(false,false,true)),
            "lean hides optional weather before touching shadows");
        Check(full.Next(false)==new RasterVisualState(RasterMode.Fast,new(false,false,false)),
            "fast also suppresses cast shadows");
        Check(full.Next(false)==startup && full.Multisampled,
            "quality cycle restores the configured flags and cannot change MSAA");
        Check(full.Describe(false).Contains("MSAA 2x (launch setting)") &&
            full.Describe(false).Contains("Raster") && !full.Describe(false).Contains("RTX"),
            "status reports actual fixed MSAA and does not claim ray tracing");
        Check(full.Next(true).Mode==RasterMode.Fast,
            "on an airless moon skip lean since clouds and dust never render there");
        Check(full.Describe(true).Contains("clouds off | dust off | shadows off"),
            "moon display reports no weather effects");
        Check(full.Next(true)==startup && full.Next(false).Mode==RasterMode.Lean,
            "returning to configured on the moon restores Jezero's configured weather");
        Check(full.SetShadows(false).Mode==RasterMode.Custom && !full.Current.Effects.Shadows,
            "F4 shadow override is labelled custom");
        Check(full.SetShadows(true).Mode==RasterMode.Lean,
            "undo F4 restores the selected preset");
        var bare=new RasterVisualQuality(false,false,true,false);
        Check(bare.Next(false).Mode==RasterMode.Fast && bare.Next(false).Mode==RasterMode.Configured,
            "without loaded weather skip a cosmetic mode with no effect");
        var minimum=new RasterVisualQuality(false,false,false,false);
        var only=minimum.Current;
        Check(minimum.Next(false)==only && minimum.Current.Mode==RasterMode.Configured &&
            minimum.Describe(false).Contains("MSAA off"),
            "without any loaded feature or initial shadows there is only one real preset");
        var noStartShadows=new RasterVisualQuality(true,false,false,true);
        Check(noStartShadows.Next(false).Mode==RasterMode.Lean &&
            noStartShadows.Next(false)==new RasterVisualState(RasterMode.Configured,new(true,false,false)),
            "cycling never enables initially disabled shadows or absent dust");
        // Exhaust all 32 capability/place combinations, with six transitions each.
        int cases=0;
        bool valid=true;
        foreach (var clouds in new[]{false,true})
        foreach (var dust in new[]{false,true})
        foreach (var shadows in new[]{false,true})
        foreach (var aa in new[]{false,true})
        foreach (var moon in new[]{false,true})
        {
            var q=new RasterVisualQuality(clouds,dust,shadows,aa);
            for (int i=0;i<6;i++)
            {
                var next=q.Next(moon);
                cases++;
                valid &= (clouds || !next.Effects.Clouds) && (dust || !next.Effects.Dust)
                    && (shadows || !next.Effects.Shadows) && q.Multisampled==aa;
            }
        }
        Check(valid && cases==192,"192 transitions never enable an unconfigured feature or change MSAA");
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
