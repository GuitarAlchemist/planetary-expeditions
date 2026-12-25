using System.Numerics;
using PlanetaryExpeditions;

/// <summary>The close-up replay's poses, zooms and refusals, on the app's own telescope and rocks. No window or GPU.</summary>
internal static class TelescopeReplayCheck
{
    private const int HighestCobble = 22; // its stable piece ID: 12 slab halves, then the cobbles
    private static readonly Vector3 SyntheticRover = new(-2.2f, Slope(-2.2f, -3.4f)!.Value, 3.4f);

    /// <param name="assets">If given with <paramref name="terrain"/>, the baked robots and the landing tile replace the stand-ins.</param>
    public static void Run(Action<string, bool, string> check, string? assets = null, string? terrain = null)
    {
        Contract(check);
        Poses(check);
        Undisturbed(check);
        Aims(check);
        if (assets is not null && terrain is not null) Measured(check, assets, terrain);
    }

    private static void Contract(Action<string, bool, string> check)
    {
        check("close-up replay is off by default", !TelescopeReplay.Enabled(null) && !TelescopeReplay.Enabled("") && !TelescopeReplay.Enabled("0")
            && TelescopeReplay.Enabled(TelescopeReplay.Preset) && TelescopeReplay.Enabled(TelescopeReplay.RobotsPreset), TelescopeReplay.Preset);
        check("an unknown preset is refused, not ignored", new[] { "1", "closeup", "CLOSEUP-V1" }.All(v => Refused(() => TelescopeReplay.Enabled(v)) is not null), "3 values");
        bool[] valid = [true, true, true, true, false, false];
        Validate(valid);
        check("each wrong context is refused", Enumerable.Range(0, valid.Length).All(i =>
            Refused(() => Validate([.. valid.Select((v, j) => v ^ (i == j))])) is not null), $"{valid.Length} contexts");

        static void Validate(bool[] c) => TelescopeReplay.ValidateContext(c[0], c[1], c[2], c[3], c[4], c[5]);
    }

    private static void Poses(Action<string, bool, string> check)
    {
        var shots = TelescopeReplay.Shots(Slope, SyntheticRover);
        check("three aims at three zooms", shots.Count == 9 && shots.Select(s => s.Name).Distinct().Count() == 9
            && shots.GroupBy(s => s.Expected).All(g => g.Count() == 3) && shots.Select(s => s.Eye).Distinct().Count() == 1, string.Join(" ", shots.Select(s => s.Name)));
        // Records compare their floats exactly, not within a tolerance.
        check("poses and fields of view repeat bit for bit", shots.SequenceEqual(TelescopeReplay.Shots(Slope, SyntheticRover)), "9 shots");

        double[] powers = [12, 12 * Math.Pow(1.25, 8), 1000];
        var tangent = Math.Tan(43 * Math.PI / 360);
        check("zooms are 12x, 71.5x and 1000x", shots.Select((s, i) => s.Power == (float)powers[i % 3]).All(same => same), string.Join(" ", shots.Take(3).Select(s => s.Power)));
        check("each field of view is the true angular projection", shots.Select((s, i) =>
            Math.Abs(s.FieldOfView / (2 * Math.Atan(tangent / powers[i % 3])) - 1) < 1e-6).All(close => close),
            string.Join(" ", shots.Take(3).Select(s => $"{float.RadiansToDegrees(s.FieldOfView):F5} deg")));

        // The live scope, wherever it pointed before, one notch and one uneven frame at a time.
        var live = new TelescopePilot();
        live.Open(shots[0].Eye, shots[0].Eye + shots[4].Direction, float.DegreesToRadians(TelescopeReplay.WideFieldDegrees), Slope);
        live.Aim(300, -120);
        live.Update(.3f);
        live.TryPointAt(AimPoint(shots[1]) - shots[1].Eye);
        float[] frames = [.007f, .033f, .016f, .002f];
        for (var i = 0; i < 400; i++)
        {
            if (i < 8) live.AdjustPower(1);
            live.Update(frames[i % 4]);
        }

        var view = live.Update(0);
        check("the live telescope reaches the same zoom at any frame rate", view.VerticalFov == shots[1].FieldOfView && live.Power == shots[1].Power && view.Eye == shots[1].Eye
            && Angle(live.OpticalDirection, shots[1].Direction) < 1e-6, $"{live.EffectivePower}x");

        var pixel = shots[2].FieldOfView / 720;
        check("the aim stays within half a pixel at 1000x", shots.All(s => Angle(s.Direction, AimPoint(s) - s.Eye) < pixel / 2), $"pixel {pixel:E2} rad");
        check("missing ground is refused", Refused(() => TelescopeReplay.Shots((_, _) => null, SyntheticRover)) is not null
            && Refused(() => TelescopeReplay.Shots((_, n) => n > -8 ? null : 0, SyntheticRover)) is not null, "no station, no aim");
    }

    private static void Undisturbed(Action<string, bool, string> check)
    {
        var stage = new Stage("check", Geometry.World(1, -9, Slope(1, -9)!.Value + 2), Geometry.World(-3, 2, 1), 100, Vector3.Zero, 10, _ => new([]), Slope);
        var (plain, disturbed) = (Walk(false), Walk(true));
        check("the player's walk and telescope are the same with a replay in between", plain == disturbed, $"{plain.Eye} {plain.Zoomed.VerticalFov:R}");
        check("closing the player's telescope restores the exact walking view", disturbed.Closed == new TelescopePilot.View(disturbed.Eye, disturbed.Target, stage.FieldOfView), "same bits");
        var fresh = new TelescopePilot();
        fresh.Open(stage.Eye, stage.Target, stage.FieldOfView, Slope);
        check("a telescope still opens at its own 12x", fresh.Power == TelescopePilot.InitialPower && fresh.EffectivePower == 1, $"{fresh.Power}x");

        (Vector3 Eye, Vector3 Target, TelescopePilot.View Zoomed, TelescopePilot.View Closed) Walk(bool replay)
        {
            var camera = new WalkCamera(stage);
            for (var i = 0; i < 30; i++) camera.Walk(1, 0, 1 / 60f);
            var scope = new TelescopePilot();
            scope.Open(camera.Eye, camera.Target, stage.FieldOfView, camera.Ground);
            scope.AdjustPower(3);
            scope.Update(1 / 60f);
            if (replay) TelescopeReplay.Shots(Slope, SyntheticRover);
            var zoomed = scope.Update(1 / 60f);
            return (camera.Eye, camera.Target, zoomed, scope.Close());
        }
    }

    private static void Aims(Action<string, bool, string> check)
    {
        var shots = TelescopeReplay.Shots(Slope, SyntheticRover);
        var ground = Ground();
        var chassis = new List<Vertex>(); // a box the size of the rover's body, not its shape
        Geometry.AddBlock(chassis, SyntheticRover.X, -SyntheticRover.Z, SyntheticRover.Y + .9f, new(1.4f, .6f, 1.8f), 0, Vector3.One);
        CheckRocks(check, "synthetic slope", shots, ground, Slope, [.. chassis]);

        var bare = Refused(() => TelescopeReplay.Verify(shots, ground, ground.Length, chassis.ToArray()));
        check("without its rocks the rock aim is refused", bare?.Contains("rock") == true, bare ?? "accepted");
        var full = Rocky(ground, Slope, 0, PebbleShapes.Look.Single, false, []);
        var absent = Refused(() => TelescopeReplay.Verify(shots, full, ground.Length, []));
        check("without the rover its aim is refused", absent?.Contains("rover") == true, absent ?? "accepted");
        var blocked = full.ToList();
        Geometry.AddBlock(blocked, 2.2f, -9.65f, Slope(2.2f, -9.65f)!.Value, new(.8f, 2, .8f), 0, Vector3.One);
        var hidden = Refused(() => TelescopeReplay.Verify(shots, blocked.ToArray(), ground.Length, chassis.ToArray()));
        check("a stone in front of the terrain aim is refused", hidden?.Contains("terrain") == true, hidden ?? "accepted");
    }

    private static void Measured(Action<string, bool, string> check, string assets, string terrain)
    {
        var tile = TerrainTile.Load(terrain);
        var stage = tile.GroundLevelStage();
        var robots = new RobotPilot(assets, stage);
        var rover = robots.RoverMesh();
        var shots = TelescopeReplay.Shots(stage.Ground!, robots.CinemaAnchor!.Value);
        CheckRocks(check, "landing tile", shots, stage.BuildMesh(new(0, 0)).Vertices.AsSpan()[..tile.GroundVertices].ToArray(), stage.Ground!, rover);
        var extended = TelescopeReplay.Shots(stage.Ground!, robots.CinemaAnchor.Value, robots.IngenuityAnchor!.Value);
        check("the nine original shots retain their exact poses", extended.Take(9).SequenceEqual(shots) && extended.Count==11, "9 unchanged, 2 appended");
        check("solar positions repeat across variants", extended.SequenceEqual(TelescopeReplay.Shots(stage.Ground!, robots.CinemaAnchor.Value, robots.IngenuityAnchor!.Value)), "11 shots");
        var ground=stage.BuildMesh(new(0,0)).Vertices.AsSpan()[..tile.GroundVertices].ToArray();
        var mesh=Rocky(ground,stage.Ground!,5,PebbleShapes.Look.Families,false,[]);
        var helicopter=robots.HelicopterMesh();
        var material=robots.MaterialHelicopterMesh(assets);
        var oldHits=TelescopeReplay.Verify(shots,mesh,ground.Length,rover);
        var actual=TelescopeReplay.Verify(extended,mesh,ground.Length,rover,helicopter,material);
        check("original nine scene targets and distances are unchanged", actual.Take(9).SequenceEqual(oldHits), "same first-hit triangle and distance");
        var solar=actual.Skip(9).ToArray();
        check("both new centre rays hit the original solar material", solar.All(h=>h.Surface==TelescopeReplay.Surface.SolarPanel && material[h.Vertex].Color.Z==7) &&
            solar[0]==solar[1], $"solar triangle vertex {solar[0].Vertex}, range {solar[0].Distance:F3} m");
        var absent=Refused(()=>TelescopeReplay.Verify(extended.Skip(9).ToArray(),mesh,ground.Length,rover));
        check("solar evidence cannot be claimed with an absent helicopter", absent?.Contains("SolarPanel")==true, absent??"accepted");
        var noMaterial=Refused(()=>TelescopeReplay.Verify(extended.Skip(9).ToArray(),mesh,ground.Length,rover,helicopter));
        check("solar evidence cannot be claimed from flat colour alone", noMaterial?.Contains("SolarPanel")==true, noMaterial??"accepted");
        foreach (var (shot,hit) in extended.Skip(9).Zip(actual.Skip(9)))
        {
            var share=SolarShare(shot,mesh,ground.Length,rover,helicopter,material);
            Console.WriteLine(FormattableString.Invariant($"SOLAR AIM {shot.Name}: {hit.Distance:F3} m at {shot.Power:F3}x; {share:P0} of 25 sampled rays hit original solar material"));
            if(shot.Power>70) check("high zoom predominantly shows source solar material",share>=.6f,$"{share:P0}");
        }
    }

    // Every rock and pebble style the launch settings can choose: an aim must not depend on the geometry it compares.
    private static void CheckRocks(Action<string, bool, string> check, string where, List<TelescopeReplay.Shot> shots, Vertex[] ground, Func<float, float, float?> height, Vertex[] rover)
    {
        var count = 0;
        for (var style = 0; style < 6; style++)
        {
            foreach (var look in Enum.GetValues<PebbleShapes.Look>())
            {
                foreach (var stocky in new[] { false, true })
                {
                    var pieces = new List<ClusteredRocks.RockPieceRange>();
                    var mesh = Rocky(ground, height, style, look, stocky, pieces);
                    var hits = TelescopeReplay.Verify(shots, mesh, ground.Length, rover);
                    var cobble = pieces.Single(p => p.Id == HighestCobble);
                    if (hits.Take(3).Any(h => h.Vertex < cobble.FirstVertex || h.Vertex >= cobble.FirstVertex + cobble.VertexCount))
                        throw new InvalidOperationException($"Style {style} {look}: the rock aim is not on the highest cobble.");
                    count++;
                    if (style > 0 || look != PebbleShapes.Look.Families || stocky) continue;
                    foreach (var (shot, hit) in shots.Zip(hits))
                        Console.WriteLine(FormattableString.Invariant(
                            $"AIM {where} {shot.Name}: {hit.Surface} at {hit.Distance:F2} m, picture {2000 * hit.Distance * MathF.Tan(shot.FieldOfView / 2):F1} mm high, {Share(shot, mesh, ground.Length, rover):P0} of it {shot.Expected}"));
                }
            }
        }

        check($"{where}: every aim shows its own surface, the rock aim always the same cobble", count == 24, $"{count} rock and pebble styles");
    }

    private static Vertex[] Rocky(Vertex[] ground, Func<float, float, float?> height, int style, PebbleShapes.Look look, bool stocky, List<ClusteredRocks.RockPieceRange> pieces)
    {
        var mesh = ground.ToList();
        ClusteredRocks.AddTo(mesh, height, sol4: true, pieceRanges: pieces, fracturedFaces: style == 1,
            capStyle: style switch { 2 => ClusteredRocks.CapStyle.MatchedFan, 3 => ClusteredRocks.CapStyle.NonRadial, _ => ClusteredRocks.CapStyle.Legacy },
            naturalFlanks: style >= 4, cobbleFacets: style == 5);
        ClusteredRocks.AddReliefPebbles(mesh, height, look, stocky: stocky);
        return [.. mesh];
    }

    // The part of a 16:9 picture that shows the wanted surface, on a 9 by 9 grid.
    private static float Share(TelescopeReplay.Shot shot, Vertex[] mesh, int ground, Vertex[] rover)
    {
        var right = Vector3.Normalize(Vector3.Cross(shot.Direction, Vector3.UnitY));
        var up = Vector3.Cross(right, shot.Direction);
        var half = MathF.Tan(shot.FieldOfView / 2);
        return Enumerable.Range(0, 81).Count(i => TelescopeReplay.FirstHit(shot.Eye,
            Vector3.Normalize(shot.Direction + (right * half * (16 / 9f) * (i % 9 - 4) / 4) + (up * half * (i / 9 - 4) / 4)), mesh, ground, rover)?.Surface == shot.Expected) / 81f;
    }

    private static float SolarShare(TelescopeReplay.Shot shot, Vertex[] mesh, int ground, Vertex[] rover, Vertex[] helicopter, Vertex[] material)
    {
        var right=Vector3.Normalize(Vector3.Cross(shot.Direction,Vector3.UnitY));
        var up=Vector3.Cross(right,shot.Direction);
        var half=MathF.Tan(shot.FieldOfView/2);
        return Enumerable.Range(0,25).Count(i=>TelescopeReplay.FirstHit(shot.Eye,
            Vector3.Normalize(shot.Direction+(right*half*(16/9f)*(i%5-2)/2)+(up*half*(i/5-2)/2)),
            mesh,ground,rover,helicopter,material)?.Surface==TelescopeReplay.Surface.SolarPanel)/25f;
    }
    private static Vertex[] Ground()
    {
        var mesh = new List<Vertex>();
        for (var east = -20; east < 20; east++)
            for (var north = -25; north < 15; north++)
                Geometry.AddQuad(mesh, At(east, north), At(east + 1, north), At(east + 1, north + 1), At(east, north + 1));
        return [.. mesh];

        static Vertex At(float east, float north) => new(Geometry.World(east, north, Slope(east, north)!.Value), Vector3.UnitY, PebbleLayout.GroundColor);
    }

    private static float? Slope(float east, float north) => (.05f * east) - (.03f * north);

    // Worked out again here from the numbers of the layout, apart from the replay's own.
    private static Vector3 AimPoint(TelescopeReplay.Shot shot) => shot.Expected switch
    {
        TelescopeReplay.Surface.Stone => Geometry.World(-4.212f, -10.03f, Slope(-4.212f, -10.03f)!.Value + .1f),
        TelescopeReplay.Surface.Ground => Geometry.World(3.5f, -7.5f, Slope(3.5f, -7.5f)!.Value),
        _ => SyntheticRover + new Vector3(0, .95f, 0),
    };

    // From the cross product: near zero an arc cosine loses half its digits.
    private static double Angle(Vector3 a, Vector3 b)
    {
        var (x, y, z) = (((double)a.Y * b.Z) - ((double)a.Z * b.Y), ((double)a.Z * b.X) - ((double)a.X * b.Z), ((double)a.X * b.Y) - ((double)a.Y * b.X));
        return Math.Atan2(Math.Sqrt((x * x) + (y * y) + (z * z)), ((double)a.X * b.X) + ((double)a.Y * b.Y) + ((double)a.Z * b.Z));
    }

    private static string? Refused(Action action)
    {
        try { action(); }
        catch (InvalidDataException e) { return e.Message; }
        return null;
    }
}
