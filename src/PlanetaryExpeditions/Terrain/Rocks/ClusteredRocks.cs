using System.Numerics;

namespace PlanetaryExpeditions;

// Photo-inspired layout, not a map of surveyed boulders. All sizes are metres.
internal static class ClusteredRocks
{
    private const float Burial = 0.09f;
    private const float CrackGap = 0.038f;
    private const int Seed = 812;
    private const int GravelSeed = 4704;
    private const string WeatheringVariable = "PLANETARY_WEATHERED_ROCKS";
    private static readonly bool Weathering = Environment.GetEnvironmentVariable(WeatheringVariable) == "1";
    private static readonly Vector3 LocalDust = new(0.42f,0.22f,0.13f);
    private const float PaleStoneDustMix = 0.44f;
    private const float DarkStoneDustMix = 0.26f;
    private const float GravelMaximumHeight = 0.023f;
    // PLANETARY_ROCK_PATCH=sol4 only. Heights are fractions of each non-slab piece's listed height.
    private const float AngularTaper = 0.80f;
    private const float AngularShoulder = 0.36f;
    private const float AngularTop = 0.74f;
    private const float AngularTopSlope = 0.50f;
    private static readonly Vector2 Origin = new(4.990911f, -5.155246f);
    private static readonly Vector2 Forward = Vector2.Normalize(new(-0.7453494f,-0.6664091f));
    private static readonly Vector2 Across = new(Forward.Y,-Forward.X);
    private static readonly Vector3 SlabColor = new(0.40f,0.28f,0.20f);
    private static readonly Vector3 CobblesColor = new(0.23f,0.168f,0.118f);

    private readonly record struct Piece(float Ahead, float Side, float Width, float Depth, float Height, bool Slab, float Angle);
    private static readonly Piece[] Cobbles =
    [
        new(7.0f,-1.96f,.24f,.18f,.11f,false,0.1f), new(7.45f,-1.80f,.39f,.32f,.18f,false,2f),
        new(7.55f,-1.54f,.15f,.12f,.065f,false,2.2f), new(7.72f,-1.90f,.13f,.11f,.07f,false,1f),
        new(8.50f,-2.20f,.22f,.17f,.09f,false,3f), new(8.37f,.85f,.32f,.24f,.12f,false,.5f),
        new(8.51f,1.08f,.17f,.14f,.07f,false,.64f), new(8.68f,1.22f,.14f,.11f,.045f,false,.7f),
        new(9.90f,2.40f,.20f,.17f,.11f,false,1.51f), new(10.11f,2.50f,.38f,.31f,.23f,false,2.2f),
        new(10.3f,2.68f,.28f,.19f,.135f,false,.11f), new(10.61f,2.63f,.12f,.10f,.06f,false,.67f),
        new(12.7f,-2.6f,.26f,.20f,.10f,false,.95f), new(12.9f,-2.49f,.21f,.19f,.09f,false,1.35f),
        new(13.1f,-2.80f,.15f,.12f,.055f,false,2.44f), new(15.6f,1.1f,.36f,.26f,.17f,false,.29f),
        new(15.9f,1.4f,.24f,.17f,.075f,false,2.1f), new(16.04f,1.18f,.155f,.13f,.06f,false,.8f),
        new(18.6f,5.9f,.35f,.25f,.18f,false,.2f), new(19.1f,6.12f,.20f,.17f,.09f,false,1.1f),
        new(20.2f,-4.1f,.33f,.25f,.16f,false,.3f), new(23.3f,2.7f,.35f,.31f,.18f,false,.92f),
        new(24.2f,3.05f,.24f,.19f,.11f,false,.1f), new(27.1f,-6.28f,.27f,.22f,.14f,false,.45f),
    ];
    private static readonly Piece[] Slabs =
    [
        new(7.65f,-.72f,1.14f,.66f,.068f,true,.24f), new(9.5f,1.80f,.88f,.50f,.075f,true,-.62f),
        new(12.2f,-2.1f,1.08f,.60f,.09f,true,.22f), new(15.7f,.58f,.76f,.42f,.055f,true,-.24f),
        new(20.4f,-3.54f,1.15f,.69f,.083f,true,-.42f), new(24.0f,2.05f,.92f,.51f,.065f,true,.25f),
    ];
    private readonly record struct GravelPatch(float Ahead, float Side, float Length, float Width, int Attempts);
    private static readonly GravelPatch[] GravelPatches =
    [
        new(7.4f,-1.35f,2.7f,1.4f,31), new(8.5f,1.32f,3.6f,1.5f,34),
        new(10.9f,2.55f,4.4f,1.6f,40), new(12.1f,-2.6f,4.4f,2.7f,34),
        new(15.6f,0.60f,5.0f,2.3f,41), new(18.3f,-3.6f,5.5f,2.9f,35),
        new(21.8f,3.40f,6.3f,3.1f,45),
        // Light, irregular background peppering; it leaves the gaps between patches readable.
        new(15.2f,0f,19.0f,13.5f,60),
    ];

    private static readonly Vector2[] LeftOutline =
        [new(-.48f,-.30f),new(-.36f,-.50f),new(.03f,-.44f),new(-.09f,.06f),new(.07f,.45f),new(-.30f,.49f),new(-.50f,.20f)];
    private static readonly Vector2[] RightOutline =
        [new(.03f,-.44f),new(.36f,-.44f),new(.50f,-.21f),new(.47f,.28f),new(.32f,.50f),new(.07f,.45f),new(-.09f,.06f)];

    private static readonly Vector2[] ChipOutline =
        [new(-.44f,-.24f),new(.05f,-.48f),new(.44f,-.19f),new(.35f,.40f),new(-.19f,.48f),new(-.50f,.09f)];

    private const string SlabProfileVariable = "PLANETARY_SLAB_PROFILES";
    private const string FractalSlabVariable = "PLANETARY_FRACTAL_SLABS";
    private const string FractalSeedVariable = "PLANETARY_FRACTAL_SEED";
    private const int DefaultFractalSeed = 704051;
    internal static int FractalSeed=>int.TryParse(Environment.GetEnvironmentVariable(FractalSeedVariable),System.Globalization.CultureInfo.InvariantCulture,out int value)?value:DefaultFractalSeed;
    internal static int GravelLayoutSeed=>int.TryParse(Environment.GetEnvironmentVariable("PLANETARY_GRAVEL_LAYOUT_SEED"),System.Globalization.CultureInfo.InvariantCulture,out int value)?value:321173;
    private static readonly bool FractalSlabs = Environment.GetEnvironmentVariable(FractalSlabVariable) == "1";
    private static readonly bool UseSlabProfiles = Environment.GetEnvironmentVariable(SlabProfileVariable) == "1";
    private enum SlabKind { Paver, Diagonal, BrokenFlake }
    private readonly record struct SlabProfile(Vector2[] Left, Vector2[] Right);

    // Seven vertices per half in all three silhouettes. Keep the random draw budget identical so
    // changing a slab outline never moves, recolors, or reshapes the other rocks or the gravel.
    private static readonly SlabProfile Paver = new(LeftOutline, RightOutline);
    private static readonly SlabProfile Diagonal = new(
        [new(-.46f,-.31f),new(-.37f,-.48f),new(-.23f,-.49f),new(.06f,-.07f),new(.29f,.37f),new(-.26f,.48f),new(-.44f,.22f)],
        [new(-.23f,-.49f),new(.28f,-.43f),new(.48f,-.24f),new(.45f,.17f),new(.29f,.37f),new(.06f,-.07f),new(-.10f,-.28f)]);
    private static readonly SlabProfile BrokenFlake = new(
        [new(-.46f,-.30f),new(-.30f,-.44f),new(.21f,-.38f),new(.04f,-.17f),new(.08f,.06f),new(-.26f,.33f),new(-.46f,.19f)],
        [new(.21f,-.38f),new(.46f,-.18f),new(.39f,.28f),new(.02f,.41f),new(-.26f,.33f),new(.08f,.06f),new(.04f,-.17f)]);

    /// <summary>The six half slabs, for pebble-sized plates.</summary>
    internal static readonly Vector2[][] SlabHalves =
        [Paver.Left, Paver.Right, Diagonal.Left, Diagonal.Right, BrokenFlake.Left, BrokenFlake.Right];

    private static readonly SlabKind[] SlabSequence =
        [SlabKind.Diagonal, SlabKind.Paver, SlabKind.BrokenFlake, SlabKind.Diagonal, SlabKind.BrokenFlake, SlabKind.Paver];

    private static SlabProfile ProfileFor(int index, bool sol4) => !(UseSlabProfiles || sol4) ? Paver : SlabSequence[index] switch
    {
        SlabKind.Diagonal => Diagonal,
        SlabKind.BrokenFlake => BrokenFlake,
        _ => Paver
    };

    // sol4 turns on the existing weathering, slab profiles, fractal slabs and gravel hierarchy together,
    // and gives cobbles and chips a low, flat, leaning fracture face.
    /// <summary>Stable IDs for the fixed large-rock layout, independent of vertex-buffer offsets.
    /// Zero means unassigned; gravel and relief pebbles are not covered by this layout contract.</summary>
    internal readonly record struct RockPieceRange(int Id, int FirstVertex, int VertexCount);

    internal enum CapStyle { Legacy, MatchedFan, NonRadial }

    public static void AddTo(List<Vertex> mesh, Func<float,float,float?> ground, bool sol4 = false,
        List<RockPieceRange>? pieceRanges = null, bool fracturedFaces = false, CapStyle capStyle = CapStyle.Legacy, bool weatheredSides = false, bool naturalFlanks = false, bool cobbleFacets = false)
    {
        if (cobbleFacets && !naturalFlanks) throw new ArgumentException("Cobble facets require natural flanks.");
        if (naturalFlanks && (!sol4 || capStyle != CapStyle.Legacy || fracturedFaces || weatheredSides))
            throw new ArgumentException("Natural flanks are a separate Sol4 geometry experiment.");
        if (weatheredSides && capStyle != CapStyle.NonRadial)
            throw new ArgumentException("Weathered sides require the non-radial Sol4 cap.");
        if (capStyle != CapStyle.Legacy && (!sol4 || fracturedFaces))
            throw new ArgumentException("Choose exactly one experimental Sol4 cap style.");
        var start = mesh.Count;
        var random = new Random(Seed);
        int count = 0;
        for (int i = 0; i < Slabs.Length; i++)
        {
            var slab = Slabs[i];
            var profile = ProfileFor(i, sol4);
            if(!(FractalSlabs || sol4))
            {
                var first = mesh.Count;
                if (AddPiece(mesh, slab, profile.Left, new(-CrackGap/2,0), ground, random))
                {
                    count++;
                    Record(2*i+1, first, mesh.Count-first);
                }
                first = mesh.Count;
                if (AddPiece(mesh, slab, profile.Right, new(CrackGap/2,0), ground, random))
                {
                    count++;
                    Record(2*i+2, first, mesh.Count-first);
                }
                continue;
            }

            // Keep the legacy random stream advancing exactly as the unmodified variant does.
            // The fractal experiment has its own per-piece seed and cannot change the surrounding cobbles.
            var legacy = new List<Vertex>();
            AddPiece(legacy, slab, profile.Left, new(-CrackGap/2,0), ground, random, sol4: sol4);
            AddPiece(legacy, slab, profile.Right, new(CrackGap/2,0), ground, random, sol4: sol4);

            int seed = FractalSeed;
            var left = FractalSlabOutline.Build(profile.Left, FractalSlabOutline.PieceSeed(seed, i, 0));
            var right = FractalSlabOutline.Build(profile.Right, FractalSlabOutline.PieceSeed(seed, i, 1));
            var shape = new List<Vertex>();
            bool leftBuilt = AddPiece(shape, slab, left, new(-CrackGap/2,0), ground,
                new Random(FractalSlabOutline.PieceSeed(seed, i, 2)), true, true, sol4, fracturedFaces, capStyle, weatheredSides, naturalFlanks);
            var leftCount = shape.Count;
            bool rightBuilt = AddPiece(shape, slab, right, new(CrackGap/2,0), ground,
                new Random(FractalSlabOutline.PieceSeed(seed, i, 3)), true, true, sol4, fracturedFaces, capStyle, weatheredSides, naturalFlanks);
            if(!leftBuilt || !rightBuilt)
                throw new InvalidDataException("Fractal slab patch contains a point outside sampled ground.");
            Record(2*i+1, mesh.Count, leftCount);
            Record(2*i+2, mesh.Count+leftCount, shape.Count-leftCount);
            mesh.AddRange(shape);
            count += 2;
        }
        for (var cobbleIndex = 0; cobbleIndex < Cobbles.Length; cobbleIndex++)
        {
            var cobble = Cobbles[cobbleIndex];
            var ring = new Vector2[7];
            for (int i=0;i<ring.Length;i++)
            {
                var t=(i+0.26f*random.NextSingle())*MathF.Tau/ring.Length;
                var radius=.39f+.11f*random.NextSingle();
                ring[i]=new(MathF.Cos(t)*radius, MathF.Sin(t)*radius);
            }
            if(sol4)
            {
                // Two corners fall onto their chords: long straight fracture edges, same vertex and draw count.
                ring[1]=Vector2.Lerp(ring[0],ring[2],.5f);
                ring[4]=Vector2.Lerp(ring[3],ring[5],.5f);
            }
            var first = mesh.Count;
            if(AddPiece(mesh,cobble,ring,Vector2.Zero,ground,random,sol4: sol4, fracturedFaces: fracturedFaces, capStyle: capStyle, naturalFlanks: naturalFlanks, cobbleFacets: cobbleFacets))
            {
                count++;
                Record(2*Slabs.Length+cobbleIndex+1, first, mesh.Count-first);
            }
        }
        var gravelCount=Weathering||sol4?AddGravel(mesh,ground,sol4):0;
        Console.WriteLine($"ROCK PATCH {(sol4?"SOL4":"CLUSTERED")}: {count} larger pieces, {gravelCount} surface chips, {(mesh.Count-start)/3} triangles");

        void Record(int id, int first, int length) => pieceRanges?.Add(new(id, first, length));
    }

    /// <summary>The optional near pebbles: sol4's surface chips at the places PebbleLayout gives.</summary>
    /// <param name="firstVertices">If given, gets the index of each pebble's first vertex.</param>
    /// <param name="finer">If given, gets the finer levels of each block, numbered as if they followed each other in one mesh.</param>
    public static void AddReliefPebbles(List<Vertex> mesh, Func<float,float,float?> ground, PebbleShapes.Look look, List<int>? firstVertices = null, bool stocky = false,
        (List<Vertex> Mesh, List<LodStone> Stones)? finer = null)
    {
        var start = mesh.Count;
        var pebbles = PebbleLayout.Build(out _, stocky);
        foreach (var pebble in pebbles)
        {
            var random = new Random(pebble.Seed);
            var offset = new Vector2(pebble.Place.X, -pebble.Place.Y) - Origin; // z points south
            var width = 2f * pebble.Radius;
            var piece = new Piece(Vector2.Dot(offset,Forward), Vector2.Dot(offset,Across), width,
                width*(.72f+.28f*random.NextSingle()), pebble.Tall, false, MathF.Tau*random.NextSingle());
            var first = mesh.Count;
            firstVertices?.Add(first);
            AddPiece(mesh, piece, ChipOutline, Vector2.Zero, ground, random, sol4: true);
            // The painted pebbles' own recipe (stoneColor in local-soil.glsl), so the two kinds match side by side.
            var tone = random.NextSingle();
            var grey = new Vector3(Vector3.Dot(LocalDust, new(.2126f,.7152f,.0722f)));
            var color = Vector3.Lerp(grey, LocalDust, .35f+.45f*tone)*(.62f+.55f*tone);
            if (look != PebbleShapes.Look.Single)
            {
                // Built after the single shape: the same draws give the same tone, and its peak is the height to keep.
                var peak = mesh.Skip(first).Max(v => v.Position.Y);
                mesh.RemoveRange(first, mesh.Count-first);
                var shape = PebbleShapes.Make(pebble);
                AddShaped(mesh, piece, shape, peak, ground);
                if (finer is { } fine && pebble.Raise > 1)
                {
                    var ranges = new VertexRange[PebbleLod.Levels];
                    for (var level = 1; level <= ranges.Length; level++)
                    {
                        var from = fine.Mesh.Count;
                        AddShaped(fine.Mesh, piece, shape, peak, ground, PebbleLod.Refine(shape, pebble.Seed, level));
                        for (var i = from; i < fine.Mesh.Count; i++)
                            fine.Mesh[i] = fine.Mesh[i] with { Color = color };
                        ranges[level-1] = new(from, fine.Mesh.Count-from);
                    }

                    var place = mesh.Skip(first).Aggregate(Vector3.Zero, (sum, v) => sum + v.Position)/(mesh.Count-first);
                    fine.Stones.Add(new(place, width, new(first, mesh.Count-first), [.. ranges]));
                }
            }

            for (var i = first; i < mesh.Count; i++)
                mesh[i] = mesh[i] with { Color = color };
        }
        Console.WriteLine($"RELIEF PEBBLES: {pebbles.Count} invented pebbles, {(mesh.Count-start)/3} triangles, {look} shapes, {pebbles.Count(p => p.Raise > 1)} raised into blocks; HiRISE geometry unchanged.");
    }

    private static void AddShaped(List<Vertex> mesh, Piece piece, PebbleShapes.Shape shape, float peak, Func<float,float,float?> ground, PebbleLod.Detail? detail = null)
    {
        var center = Origin+piece.Ahead*Forward+piece.Side*Across;
        var turn = Matrix3x2.CreateRotation(piece.Angle);
        var count = shape.Outline.Length;
        var middle = PebbleShapes.Middle(shape.Outline);
        var top = new (Vector2 Place, float Ground, float Fraction)[count+1];
        for (var i = 0; i < count; i++)
            top[i] = At(Vector2.Lerp(middle, shape.Outline[i], shape.Taper), shape.Top[i]);
        top[count] = At(shape.Crown, shape.CrownTop);
        // Exactly as high as the single shape: the highest point touches its peak, none passes it.
        var height = top.Min(t => (peak-t.Ground)/t.Fraction);
        if (detail is not null)
        {
            // The finer stone keeps the ordinary one's middle, crown and height.
            count = detail.Outline.Length;
            top = [.. detail.Outline.Select((p, i) => At(Vector2.Lerp(middle, p, shape.Taper), detail.Top[i])), top[^1]];
        }

        var outline = detail?.Outline ?? shape.Outline;
        var burial = piece.Height<=GravelMaximumHeight ? piece.Height*1.1f : Burial;
        var bottom = new Vector3[count];
        var shoulder = new Vector3[count];
        for (var i = 0; i < count; i++)
        {
            var edge = At(outline[i], 0);
            var rim = At(Vector2.Lerp(outline[i], middle, .04f), 0);
            bottom[i] = Geometry.World(edge.Place.X, edge.Place.Y, edge.Ground-burial);
            shoulder[i] = Geometry.World(rim.Place.X, rim.Place.Y, rim.Ground+height*(detail?.Shoulder[i] ?? shape.Shoulder));
        }

        var cap = top.Select(t => Geometry.World(t.Place.X, t.Place.Y, t.Ground+height*t.Fraction)).ToArray();
        var flat = detail?.Outline.Select(p =>
        {
            var place = Vector2.Lerp(Vector2.Lerp(middle, p, shape.Taper), shape.Crown, PebbleLod.Detail.Flat);
            var t = At(place, float.Lerp(shape.Level+Vector2.Dot(p-middle, shape.Lean), shape.CrownTop, PebbleLod.Detail.Flat));
            return Geometry.World(t.Place.X, t.Place.Y, t.Ground+height*t.Fraction);
        }).ToArray() ?? [];
        for (var i = 0; i < count; i++)
        {
            var j = (i+1)%count;
            Face(bottom[i], bottom[j], shoulder[j]);
            Face(bottom[i], shoulder[j], shoulder[i]);
            Face(shoulder[i], shoulder[j], cap[j]);
            Face(shoulder[i], cap[j], cap[i]);
            if (detail is not { Dented: true })
            {
                Face(cap[i], cap[j], cap[count]);
                continue;
            }

            Face(cap[i], cap[j], flat[j]);
            Face(cap[i], flat[j], flat[i]);
            Face(flat[i], flat[j], cap[count]);
        }

        (Vector2 Place, float Ground, float Fraction) At(Vector2 point, float fraction)
        {
            var place = center+Vector2.Transform(point*new Vector2(piece.Width,piece.Depth), turn);
            return (place, ground(place.X, place.Y) ?? throw new InvalidDataException("A pebble lies outside the ground."), fraction);
        }

        // The outline runs counterclockwise seen from above, so every face turns the same way: outwards.
        void Face(Vector3 a, Vector3 b, Vector3 c)
        {
            var normal = Vector3.Normalize(Vector3.Cross(b-a, c-a));
            mesh.Add(new(a,normal,default)); mesh.Add(new(b,normal,default)); mesh.Add(new(c,normal,default));
        }
    }

    private static int AddGravel(List<Vertex> mesh, Func<float,float,float?> ground, bool sol4)
    {
        var random=new Random(GravelSeed);
        var hierarchical=sol4 || Environment.GetEnvironmentVariable("PLANETARY_GRAVEL_HIERARCHY") == "1";
        var legacyMesh=hierarchical ? new List<Vertex>() : mesh;
        var chips=new List<HierarchicalGravel.Chip>();
        var occupied=new List<(Vector2 Point,float Radius)>();
        foreach(var p in Slabs.Concat(Cobbles))
            occupied.Add((new(p.Ahead,p.Side),0.56f*MathF.Max(p.Width,p.Depth)));
        var fixedObstacles=occupied.ToArray();
        // sol4 leaves the light background peppering where it fell, so the ground between clumps is not bare.
        var scattered=new List<(Vector2 Point,float Radius)>();
        var count=0;
        foreach(var patch in GravelPatches)
        for(int i=0;i<patch.Attempts;i++)
        {
            var t=MathF.Tau*random.NextSingle();
            var r=MathF.Sqrt(random.NextSingle());
            var point=new Vector2(patch.Ahead+0.5f*patch.Length*r*MathF.Cos(t),
                                  patch.Side+0.5f*patch.Width*r*MathF.Sin(t));
            var width=0.027f+0.133f*MathF.Pow(random.NextSingle(),2.2f);
            if(occupied.Any(o=>Vector2.DistanceSquared(o.Point,point)<MathF.Pow(o.Radius+0.65f*width,2)))continue;
            var chip=new Piece(point.X,point.Y,width,width*(.54f+.40f*random.NextSingle()),
                MathF.Min(GravelMaximumHeight,width*(.14f+.16f*random.NextSingle())),false,MathF.Tau*random.NextSingle());
            var firstVertex=legacyMesh.Count;
            if(AddPiece(legacyMesh,chip,ChipOutline,Vector2.Zero,ground,random,sol4: sol4))
            {
                occupied.Add((point,0.55f*width));
                if(sol4 && patch==GravelPatches[^1])
                {
                    mesh.AddRange(legacyMesh.GetRange(firstVertex,legacyMesh.Count-firstVertex));
                    scattered.Add((point,0.55f*width));
                }
                else if(hierarchical) chips.Add(new(point,0.55f*width,firstVertex,legacyMesh.Count-firstVertex));
                count++;
            }
        }
        if(hierarchical)
        {
            var worldSeed = GravelLayoutSeed;
            HierarchicalGravel.Place(mesh,legacyMesh,chips,[.. fixedObstacles, .. scattered],Origin,Forward,Across,ground,worldSeed);
        }
        return count;
    }

    private static Vector2[] WeatheredOutline(Vector2[] outline, Random random)
    {
        var center=Vector2.Zero;
        foreach(var vertex in outline) center+=vertex;
        center/=outline.Length;
        var chipped=new Vector2[outline.Length*2];
        for(int i=0;i<outline.Length;i++)
        {
            var a=outline[i];var b=outline[(i+1)%outline.Length];
            var notch=Vector2.Lerp(a,b,.28f+.44f*random.NextSingle());
            chipped[2*i]=Vector2.Lerp(a,center,0.018f+0.058f*random.NextSingle());
            chipped[2*i+1]=Vector2.Lerp(notch,center,.025f+.13f*random.NextSingle());
        }
        return chipped;
    }

    private static bool AddPiece(List<Vertex> mesh, Piece piece, Vector2[] outline, Vector2 crackOffset,
                                 Func<float,float,float?> ground, Random random, bool outlineAlreadyDetailed = false, bool fracturedCap = false,
                                 bool sol4 = false, bool fracturedFaces = false, CapStyle capStyle = CapStyle.Legacy, bool weatheredSides = false, bool naturalFlanks = false, bool cobbleFacets = false)
    {
        var weathered=Weathering || sol4;
        var angular=sol4 && !piece.Slab;
        // The lean comes from the piece's place, not from the shared random stream.
        var leanAngle=7.3f*piece.Ahead+3.1f*piece.Side;
        var lean=AngularTopSlope*new Vector2(MathF.Cos(leanAngle),MathF.Sin(leanAngle));
        if(weathered && piece.Slab && !outlineAlreadyDetailed) outline=WeatheredOutline(outline,random);
        var center=Origin+piece.Ahead*Forward+piece.Side*Across;
        var turn=Matrix3x2.CreateRotation(piece.Angle);
        var bottom=new Vector3[outline.Length];
        var shoulder=new Vector3[outline.Length];
        var cap=new Vector3[outline.Length];
        var foot = naturalFlanks ? new Vector3[outline.Length] : null;
        var localCenter=Vector2.Zero;
        foreach(var vertex in outline) localCenter+=vertex;
        localCenter/=outline.Length;
        var centerEn=ToEn(localCenter);
        if(ground(centerEn.X,centerEn.Y) is not {} centerHeight) return false;
        var rockColor=(piece.Slab?SlabColor:CobblesColor)*(0.88f+0.26f*random.NextSingle());
        if(weathered)
            rockColor=Vector3.Lerp(rockColor,LocalDust,piece.Slab?PaleStoneDustMix:DarkStoneDustMix);
        var taper=piece.Slab?.93f:angular?AngularTaper:.62f;
        for(int i=0;i<outline.Length;i++)
        {
            // Erosion follows coherent bands around the slab, not independent random corners.
            // The buried outline stays fixed; the shoulder and upper ring recede by bounded amounts.
            var rimInset = .04f;
            var crownTaper = taper;
            var shoulderFraction = piece.Slab?.72f:angular?AngularShoulder:.50f;
            if (weatheredSides && piece.Slab)
            {
                var p = outline[i]-localCenter;
                var band = .5f+.5f*MathF.Sin(7.1f*p.X+5.3f*p.Y+leanAngle);
                rimInset = .10f+.08f*band;
                crownTaper = .70f+.12f*band;
                shoulderFraction = .45f+.17f*band;
            }
            if (naturalFlanks)
            {
                // Independent bands and profile families; no additional shared random draws.
                var p = outline[i]-localCenter;
                var band = .5f+.5f*MathF.Sin(7.1f*p.X+5.3f*p.Y+leanAngle);
                var family = .5f+.5f*MathF.Sin(leanAngle);
                rimInset = piece.Slab ? .23f+.12f*band : .19f+.13f*band;
                crownTaper = piece.Slab ? .48f+.13f*family+.06f*band : .35f+.17f*family+.07f*band;
                shoulderFraction = piece.Slab ? .25f+.10f*band : .24f+.12f*band;
                if (cobbleFacets)
                {
                    var theta = MathF.Atan2(p.Y,p.X)-leanAngle;
                    var flank = .5f+.5f*MathF.Cos(theta);
                    var notch = .5f+.5f*MathF.Sin(2f*theta+.7f);
                    // Opposite flanks recede differently, with a coherent broad fracture plane.
                    // Each crown remains inside its own shoulder on the same ray.
                    rimInset = .12f + .18f*flank + .07f*notch;
                    crownTaper = (1f-rimInset)*(.56f+.29f*(1f-flank));
                    shoulderFraction = .18f+.28f*notch;
                }
            }
            var edge=ToEn(outline[i]); var rim=ToEn(Vector2.Lerp(outline[i],localCenter,rimInset));
            var crown=ToEn(Vector2.Lerp(localCenter,outline[i],crownTaper));
            if(ground(edge.X,edge.Y) is not {} low||ground(rim.X,rim.Y) is not {} mid||ground(crown.X,crown.Y) is not {} high) return false;
            var burial=weathered && piece.Height<=GravelMaximumHeight?piece.Height*1.1f:Burial;
            bottom[i]=Geometry.World(edge.X,edge.Y,low-burial);
            if (foot is not null)
                foot[i] = Geometry.World(edge.X,edge.Y,low);
            shoulder[i]=Geometry.World(rim.X,rim.Y,mid+piece.Height*shoulderFraction);
            var roughness=fracturedCap ? FractalSlabOutline.CapHeightFraction(outline[i]) : .81f+.19f*random.NextSingle();
            // Linear in the outline's own coordinates, so the whole top is one tilted face.
            if(angular) roughness=AngularTop+Vector2.Dot(outline[i]-localCenter,lean);
            if (naturalFlanks)
            {
                var p = outline[i]-localCenter;
                // Neither a level tabletop nor random spikes: a coherent tilted and fractured ridge.
                roughness = .77f + .24f*Vector2.Dot(p,lean) +
                    .09f*MathF.Sin(9f*p.X+4f*p.Y+leanAngle);
                if (cobbleFacets)
                {
                    var axis = Vector2.Normalize(lean);
                    var across = new Vector2(-axis.Y,axis.X);
                    // A broad sloping shoulder and secondary fracture; no central pyramid apex.
                    roughness = .85f + .36f*Vector2.Dot(p,axis) -
                        .17f*MathF.Abs(Vector2.Dot(p,across));
                }
            }
            cap[i]=Geometry.World(crown.X,crown.Y,high+piece.Height*roughness);
        }
        var capCenter=Geometry.World(centerEn.X,centerEn.Y,centerHeight+piece.Height*(angular?AngularTop:.94f));
        // The experimental cap has an interior ring with coherent recessed bands.
        // Its outer perimeter, side faces, highest point and random colour draws stay unchanged.
        // Only fixed Sol4 pieces opt in: never alter the chip or pebble streams.
        Vector3[]? fractureRing = null;
        if (sol4 && fracturedFaces)
        {
            fractureRing = new Vector3[cap.Length];
            var axis = Vector2.Normalize(new Vector2(MathF.Cos(leanAngle), MathF.Sin(leanAngle)));
            for (var i = 0; i < cap.Length; i++)
            {
                var position = Vector3.Lerp(capCenter, cap[i], .58f);
                var along = Vector2.Dot(outline[i]-localCenter, axis);
                var band = 1f-MathF.Abs(MathF.Sin(8.5f*along+leanAngle));
                var recession = .22f*piece.Height*band*band;
                position.Y -= recession;
                fractureRing[i] = position;
            }
        }
        var volumeCenter=Geometry.World(centerEn.X,centerEn.Y,centerHeight);
        for(int i=0;i<outline.Length;i++)
        {
            int j=(i+1)%outline.Length;
            var shade=rockColor*(.91f+.17f*random.NextSingle());
            if(angular) shade=rockColor; // no per-wedge stripes across a flat face; lighting separates the facets
            if (foot is not null)
            {
                Face(bottom[i],bottom[j],foot[j],shade);
                Face(bottom[i],foot[j],foot[i],shade);
                Face(foot[i],foot[j],shoulder[j],shade);
                Face(foot[i],shoulder[j],shoulder[i],shade);
            }
            else
            {
                Face(bottom[i],bottom[j],shoulder[j],shade);
                Face(bottom[i],shoulder[j],shoulder[i],shade);
            }
            Face(shoulder[i],shoulder[j],cap[j],shade);
            Face(shoulder[i],cap[j],cap[i],shade);
            if (capStyle != CapStyle.Legacy || cobbleFacets) continue;
            if (fractureRing is { } ring)
            {
                Face(cap[i],cap[j],ring[j],shade*1.10f);
                Face(cap[i],ring[j],ring[i],shade*1.10f);
                Face(ring[i],ring[j],capCenter,shade*1.10f);
            }
            else Face(cap[i],cap[j],capCenter,shade*1.10f);
        }
        if (cobbleFacets)
        {
            foreach (var triangle in RockCapTriangulation.Build(cap))
                Face(cap[triangle.A],cap[triangle.B],cap[triangle.C],rockColor*1.10f);
        }
        else if (capStyle != CapStyle.Legacy) BuildMatchedCap();
        return true;

        // Both comparison styles use the same cap material. Legacy draws and colours remain intact.
        // Non-radial triangulation avoids forcing every crack through a shared centre vertex.
        void BuildMatchedCap()
        {
            var color = rockColor*1.10f;
            if (capStyle == CapStyle.MatchedFan)
            {
                for (var i=0; i<cap.Length; i++) Face(cap[i],cap[(i+1)%cap.Length],capCenter,color);
                return;
            }
            foreach (var triangle in RockCapTriangulation.Build(cap))
            {
                var a=cap[triangle.A]; var b=cap[triangle.B]; var c=cap[triangle.C];
                // Only sizeable triangles get shallow local recesses. Small boundary ears stay intact.
                var area = Math.Abs(RockCapTriangulation.Cross(a,b,c))*.5;
                if (area <= .015f*piece.Width*piece.Depth)
                {
                    Face(a,b,c,color);
                    continue;
                }
                var dip = (a+b+c)/3;
                var band = .5f+.5f*MathF.Sin(35f*dip.X+19f*dip.Z+leanAngle);
                dip.Y -= .16f*piece.Height*(.35f+.65f*band);
                Face(a,b,dip,color); Face(b,c,dip,color); Face(c,a,dip,color);
            }
        }
        Vector2 ToEn(Vector2 point) => center+Vector2.Transform(point*new Vector2(piece.Width,piece.Depth)+crackOffset,turn);
        void Face(Vector3 a, Vector3 b, Vector3 c, Vector3 color)
        {
            var normal=Vector3.Normalize(Vector3.Cross(b-a,c-a));
            if(Vector3.Dot(normal,(a+b+c)/3-volumeCenter)<0) normal=-normal;
            mesh.Add(new(a,normal,color));mesh.Add(new(b,normal,color));mesh.Add(new(c,normal,color));
        }
    }
}