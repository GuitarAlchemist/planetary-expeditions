using System.Numerics;
using static PlanetaryExpeditions.Geometry;

namespace PlanetaryExpeditions;

/// <summary>What is underfoot. Only Measured is a surface a rover camera saw at this scale.</summary>
internal enum ContactKind
{
    Fallback, // the coarse HiRISE triangles outside the sector
    Measured,
    MadeUp, // a small gap closed between seen points
    Unknown, // inside the sector, never seen
    Stone, // measured, but stands up: walked around, not over
    NoGround,
}

/// <summary>Where the sector stands in the scene. East and north are the place of the sector's middle.</summary>
internal readonly record struct SectorPlacement(Vector2 Middle, Vector2 Forward);

/// <summary>
/// A small measured surface set into the ordinary terrain, and the ground contact for both. Contact uses the very
/// triangles that are drawn. What was not seen stays unknown: it is drawn dark and cannot be entered.
/// </summary>
internal sealed class MeasuredSector : IWalkContact
{
    public const float LowEye = 0.30f; // metres above the sector: it is under a metre wide
    private const float LowSpeed = 0.25f; // metres per second
    private const float Cell = 0.001f; // metres, the grid of the domain and stone marks
    private const float Clear = 0.008f; // the lowest surface point stays this far above the coarse ground
    private const float Under = 0.003f; // and the dark plate this far
    private const float RiseWithin = 0.002f; // metres along the way
    private const float SteepestRise = 0.006f; // metres up or down in that much way
    private const float CoarseStep = 0.05f; // metres between two tests on the ordinary terrain
    private const float Narrowest = 1e-6f; // metres: a place's own rounding, 20 m from the landing reference
    private const float EdgeRise = 0.15f; // the sector's cut edge is one step up or down
    private const int Bin = 2; // cells per side of an index bin
    private const int Plate = 4; // cells per side of a plate square
    private static readonly Vector3 Dark = new(0.03f, 0.03f, 0.035f);

    private readonly Vertex[] _surface; // in the sector's own axes: x right, y ahead, z up, as Vertex.Position XYZ
    private readonly bool[] _seen; // per triangle
    private readonly bool[] _domain; // per cell
    private readonly int[] _domainBefore; // cells of the domain before each column, per row
    private readonly bool[] _stone; // per cell
    private readonly int _columns;
    private readonly int _rows;
    private readonly Vector2 _first;
    private readonly Vector2 _middle;
    private readonly SectorPlacement _place;
    private readonly Vector2 _right;
    private Func<float, float, float?> _coarse;
    private readonly int[] _binStart;
    private readonly int[] _binTriangles;
    private readonly float _lift;
    private BeautyTransition? _beauty;
    internal BeautyTransition? Beauty => _beauty;
    internal ReadOnlySpan<Vertex> SourceSurface => _surface;
    internal ReadOnlySpan<bool> SourceSeen => _seen;
    internal ReadOnlySpan<bool> SourceDomain => _domain;
    internal Vector2 SourceFirst => _first;
    internal int SourceColumns => _columns;

    internal void AddBeauty(Func<Vector2,long?> nativePlane, Func<Vector2,Vector2,IEnumerable<NativeBeautyTriangle>> nativeTriangles, bool provenance, bool margin = false)
    {
        if (_beauty is not null) throw new InvalidOperationException("beauty transition already configured");
        _beauty = BeautyTransition.Build(_surface,_seen,_domain,_columns,_rows,_first,_lift,ToScene,ToLocal,_coarse,nativePlane,nativeTriangles,provenance);
        if (margin) AddMargin(nativePlane,nativeTriangles);
    }

    internal void AddMargin(Func<Vector2,long?> nativePlane, Func<Vector2,Vector2,IEnumerable<NativeBeautyTriangle>> nativeTriangles)
    {
        if (_beauty is null || _beauty.Margin is not null) throw new InvalidOperationException("margin needs an existing unmodified beauty berm");
        _beauty.Margin=BeautyMargin.Build(_beauty,_surface,_domain,_columns,_rows,_first,ToScene,ToLocal,_coarse,nativePlane,nativeTriangles);
    }

    /// <param name="surface">Triangles in the sector's axes, in metres.</param>
    /// <param name="blocks">Cells that belong to the sector. Holes they enclose belong to it too, as unknown.</param>
    /// <param name="coarse">The terrain's drawn triangles, by east and north.</param>
    public MeasuredSector(Vertex[] surface, bool[] seen, bool[] blocks, bool[] stone, int columns, int rows, Vector2 first, SectorPlacement place, Func<float, float, float?> coarse)
    {
        if (surface.Length != seen.Length * 3 || blocks.Length != columns * rows || stone.Length != blocks.Length || MathF.Abs(place.Forward.Length() - 1) > 1e-5f)
        {
            throw new InvalidDataException("the sector's parts do not fit together");
        }

        (_surface, _seen, _stone, _columns, _rows, _first, _place, _coarse) = (surface, seen, stone, columns, rows, first, place, coarse);
        _middle = first + (new Vector2(columns, rows) * Cell / 2);
        _right = new(place.Forward.Y, -place.Forward.X);
        _domain = Enclosed(blocks, columns, rows);
        _domainBefore = new int[(columns + 1) * rows];
        for (var i = 0; i < _domain.Length; i++)
        {
            var at = (i / columns * (columns + 1)) + (i % columns);
            _domainBefore[at + 1] = _domainBefore[at] + (_domain[i] ? 1 : 0);
        }

        (_binStart, _binTriangles) = Index();
        // Lifted straight up, never tilted, until the coarse ground shows nowhere through the seen surface.
        var lift = float.MinValue;
        foreach (var vertex in surface)
        {
            var at = ToScene(new(vertex.Position.X, vertex.Position.Y));
            var ground = coarse(at.X, at.Y) ?? throw new InvalidDataException("the sector does not lie wholly on the terrain");
            lift = MathF.Max(lift, ground - vertex.Position.Z);
        }

        _lift = lift + Clear;
    }

    /// <summary>
    /// The stage once a neighbor tile has joined the ground around the sector. Its mesh and its contact stay: the
    /// joined tile has the same ground under the sector and is drawn on its own.
    /// </summary>
    public Stage Extend(Stage joined, Stage own, Func<float, float, float?> drawnGround)
    {
        _coarse = drawnGround;
        return joined with { BuildMesh = own.BuildMesh, Ground = Ground, Contact = this };
    }

    public Vector2 Middle => _place.Middle;

    public Vector2 Size => new Vector2(_columns, _rows) * Cell;

    private float Radius => Size.Length() / 2;

    public float Lift => _lift;

    public ContactCounts Counts { get; private set; } = new();

    public Vector2 ToLocal(Vector2 scene) => _middle + new Vector2(Vector2.Dot(scene - _place.Middle, _right), Vector2.Dot(scene - _place.Middle, _place.Forward));

    public Vector2 ToScene(Vector2 local) => _place.Middle + (_right * (local.X - _middle.X)) + (_place.Forward * (local.Y - _middle.Y));

    /// <summary>What lies at a place, and how high: the highest drawn triangle there.</summary>
    public (ContactKind Kind, float Height) At(Vector2 scene) => At(scene, ToLocal(scene));

    private (ContactKind Kind, float Height) At(Vector2 scene, Vector2 local)
    {
        if (CellAt(local) is not { } cell || !_domain[cell])
        {
            return _coarse(scene.X, scene.Y) is { } ground ? (ContactKind.Fallback, ground) : (ContactKind.NoGround, 0);
        }

        return Highest(local) is not { } top ? (ContactKind.Unknown, 0)
            : (_stone[cell] ? ContactKind.Stone : top.Seen ? ContactKind.Measured : ContactKind.MadeUp, top.Height + _lift);
    }

    /// <summary>Ground for things that only ask for a height, such as a hop. Unknown places have none.</summary>
    public float? Ground(float east, float north) => At(new(east, north)) is { Kind: not (ContactKind.Unknown or ContactKind.NoGround) } at ? at.Height : null;

    /// <summary>
    /// Whether the feet, taken as a point, can go straight from one place to another. The way is cut where it crosses a
    /// cell line or a drawn triangle's edge, and every piece longer than a micrometre is tested.
    /// Places are rounded to about that much too. How steep it is, is judged within one move only.
    /// </summary>
    public bool TryMove(Vector2 from, Vector2 to)
    {
        var (blocked, counts) = Sweep(from, to);
        Counts = blocked is { } kind ? Counts.Refuse(kind) : Counts.Add(counts);
        return blocked is null;
    }

    /// <summary>The same test without counting, for planning a route.</summary>
    public ContactBlock? Blocks(Vector2 from, Vector2 to) => Sweep(from, to).Blocked;

    public float Speed(Vector2 at) => float.Lerp(LowSpeed, 3, Away(at));

    public float? EyeAt(Vector2 at) => Ground(at.X, at.Y) is { } ground ? ground + float.Lerp(LowEye, 2, Away(at)) : null;

    /// <summary>
    /// 0 at the sector, 1 from 2.5 m away: the eye comes down and the pace slows on the way in, and back on the way
    /// out. The shadow map narrows with it, since one that covers 120 m cannot show the shadow of a pebble.
    /// </summary>
    public float Away(Vector2 at)
    {
        var out_ = Vector2.Max(Vector2.Abs(ToLocal(at) - _middle) - (new Vector2(_columns, _rows) * Cell / 2), Vector2.Zero).Length();
        var t = Math.Clamp((out_ - 0.15f) / 2.35f, 0, 1);
        return t * t * (3 - (2 * t));
    }

    /// <summary>The surface, the dark plate under it and its cut edge, in the scene.</summary>
    public Vertex[] BuildMesh(bool beauty = false)
    {
        var mesh = new List<Vertex>(_surface.Length + (_columns * _rows / 2));
        var transition = beauty ? _beauty : null;
        var suppressed = 0;
        foreach (var vertex in _surface)
        {
            var (at, across) = (ToScene(new(vertex.Position.X, vertex.Position.Y)), (_right * vertex.Normal.X) + (_place.Forward * vertex.Normal.Y));
            mesh.Add(new(World(at.X, at.Y, vertex.Position.Z + _lift), World(across.X, across.Y, vertex.Normal.Z), vertex.Color));
        }

        bool Inside(int column, int row) => column >= 0 && row >= 0 && column < _columns && row < _rows && _domain[(row * _columns) + column];
        for (var row = 0; row < _rows; row += Plate)
        {
            for (var column = 0; column < _columns; column += Plate)
            {
                if (!Inside(column, row))
                {
                    continue;
                }

                Vector2 Local(int c, int r) => _first + (new Vector2(column + (c * Plate), row + (r * Plate)) * Cell);
                Vertex Low(int c, int r, Vector3 normal)
                {
                    var at = ToScene(Local(c, r));
                    return new(World(at.X, at.Y, (_coarse(at.X, at.Y) ?? 0) + Under), normal, Dark);
                }

                AddQuad(mesh, Low(0, 1, Vector3.UnitY), Low(1, 1, Vector3.UnitY), Low(1, 0, Vector3.UnitY), Low(0, 0, Vector3.UnitY));
                Edge(Inside(column, row - 1), (0, 0), (1, 0), new(0, -1));
                Edge(Inside(column, row + Plate), (1, 1), (0, 1), new(0, 1));
                Edge(Inside(column - 1, row), (0, 1), (0, 0), new(-1, 0));
                Edge(Inside(column + Plate, row), (1, 0), (1, 1), new(1, 0));
                void Edge(bool joined, (int C, int R) a, (int C, int R) b, Vector2 outward)
                {
                    // Up to the surface just inside the edge. Where that was not seen, there is no edge to show.
                    if (joined || Highest(Local(a.C, a.R) - (outward * Cell)) is not { } topA || Highest(Local(b.C, b.R) - (outward * Cell)) is not { } topB)
                    {
                        return;
                    }

                    if (transition?.SupportsSkirt((Local(a.C,a.R)+Local(b.C,b.R))/2,outward) == true)
                    {
                        suppressed++;
                        return;
                    }
                    var across = (_right * outward.X) + (_place.Forward * outward.Y);
                    var normal = World(across.X, across.Y, 0);
                    var (lowA, lowB) = (Low(a.C, a.R, normal), Low(b.C, b.R, normal));
                    AddQuad(mesh, lowA with { Position = lowA.Position with { Y = topA.Height + _lift } }, lowB with { Position = lowB.Position with { Y = topB.Height + _lift } }, lowB, lowA);
                }
            }
        }

        if (transition is not null)
        {
            mesh.AddRange(transition.Mesh);
            if (transition.Margin is { } m) Console.WriteLine($"BEAUTY MARGIN: {m.FaceCount} hypothetical faces, {m.DomainCells}/{m.EligibleDomainCells} UNKNOWN rim cells, {m.ExteriorCells} bridge cells, {m.EnclosedCells} enclosed untouched, {m.RejectedCells} refused, grade {m.Grade:F5}; contact unchanged");
            Console.WriteLine($"BEAUTY VISUAL ONLY: {transition.FaceCount} hypothetical exterior faces, {suppressed} exterior skirt quads omitted, contact unchanged");
        }
        return [.. mesh];
    }

    /// <summary>
    /// The ordinary mesh with the sector in it. Things the scene makes up may not lie on the sector: one that covers any
    /// of it, seen from above, is left out whole. A thing is all the triangles that hang together by shared corners.
    /// </summary>
    /// <param name="groundVertices">How many of the first vertices are the ground itself, which always stays.</param>
    public StageMesh AddTo(StageMesh ordinary, int groundVertices, Vertex[] sector, IEnumerable<Vertex> labels, bool paintExterior = false)
    {
        if (ordinary.Lod is not null)
        {
            throw new InvalidDataException("the measured sector cannot be drawn with finer pebble levels");
        }

        var all = ordinary.Vertices;
        var reaching = new List<int>();
        for (var i = groundVertices; i < all.Length; i += 3)
        {
            if (IsThing(i) && Covers(Own(all[i]), Own(all[i + 1]), Own(all[i + 2])))
            {
                reaching.Add(i);
            }
        }

        var mesh = new List<Vertex>(all.Length + sector.Length);
        if (reaching.Count == 0)
        {
            mesh.AddRange(all);
        }
        else
        {
            var (corners, parent) = (new Dictionary<Vector3, int>(), new List<int>());
            int Root(int at)
            {
                while (parent[at] != at)
                {
                    at = parent[at] = parent[parent[at]];
                }

                return at;
            }

            int Corner(Vertex v)
            {
                if (!corners.TryGetValue(v.Position, out var at))
                {
                    corners.Add(v.Position, at = parent.Count);
                    parent.Add(at);
                }

                return Root(at);
            }

            for (var i = groundVertices; i < all.Length; i += 3)
            {
                if (IsThing(i))
                {
                    parent[Corner(all[i + 1])] = Corner(all[i]);
                    parent[Corner(all[i + 2])] = Corner(all[i]);
                }
            }

            var gone = reaching.Select(i => Corner(all[i])).ToHashSet();
            for (var i = 0; i < all.Length; i += 3)
            {
                if (i < groundVertices || !IsThing(i) || !gone.Contains(Corner(all[i])))
                {
                    mesh.AddRange([all[i], all[i + 1], all[i + 2]]);
                }
            }

            Console.WriteLine($"SECTOR {gone.Count} things made up by the scene reach the sector");
        }

        Console.WriteLine($"SECTOR {sector.Length / 3} triangles; {(all.Length - mesh.Count) / 3} triangles of made-up things left out there");
        // The ordinary local-soil shader uses one contiguous prefix. Only the explicit hypothetical
        // exterior may join it, never the observed/inferred triangles, unknown plate, or provenance view.
        // Verify the actual suffix before moving it: a mistaken mesh or diagnostic colour fails closed.
        if (paintExterior)
        {
            if (_beauty is not { Provenance: false })
                throw new InvalidDataException("only the material-mode hypothetical exterior can receive local soil");
            var exterior = _beauty.Mesh;
            if (sector.Length < exterior.Length || !sector.AsSpan(sector.Length-exterior.Length).SequenceEqual(exterior))
                throw new InvalidDataException("the sector mesh does not end in the hypothetical exterior");
            mesh.AddRange(exterior);
            Console.WriteLine($"BEAUTY LOCAL SOIL: {exterior.Length/3} hypothetical faces in the ordinary material range, source and UNKNOWN unpainted");
            return new([.. mesh, .. sector.AsSpan(0,sector.Length-exterior.Length), .. labels], painted: mesh.Count);
        }
        return new([.. mesh, .. sector, .. labels], painted: mesh.Count);

        bool IsThing(int i) => all[i].Normal != Vector3.Zero; // labels have none
        Vector2 Own(Vertex v) => ToLocal(new(v.Position.X, -v.Position.Z));
    }

    // Whether a triangle, seen from above, lies over any cell of the sector: its span in each row of cells is exact.
    private bool Covers(Vector2 a, Vector2 b, Vector2 c)
    {
        var (low, high) = (MathF.Min(a.Y, MathF.Min(b.Y, c.Y)) - _first.Y, MathF.Max(a.Y, MathF.Max(b.Y, c.Y)) - _first.Y);
        for (var row = Math.Max(0, (int)MathF.Floor(low / Cell)); row < _rows && row * Cell <= high; row++)
        {
            var (bottom, top) = (_first.Y + (row * Cell), _first.Y + ((row + 1) * Cell));
            var (left, right) = (float.MaxValue, float.MinValue);
            Side(a, b);
            Side(b, c);
            Side(c, a);
            var (from, to) = ((left - _first.X) / Cell, (right - _first.X) / Cell);
            if (left <= right && to >= 0 && from < _columns
                && _domainBefore[(row * (_columns + 1)) + Math.Min(_columns, (int)to + 1)] > _domainBefore[(row * (_columns + 1)) + (int)MathF.Max(0, from)])
            {
                return true;
            }

            void Side(Vector2 p, Vector2 q)
            {
                if (MathF.Max(p.Y, q.Y) < bottom || MathF.Min(p.Y, q.Y) > top)
                {
                    return;
                }

                float X(float y) => p.Y == q.Y ? p.X : float.Lerp(p.X, q.X, (Math.Clamp(y, MathF.Min(p.Y, q.Y), MathF.Max(p.Y, q.Y)) - p.Y) / (q.Y - p.Y));
                var (x1, x2) = p.Y == q.Y ? (p.X, q.X) : (X(bottom), X(top));
                (left, right) = (MathF.Min(left, MathF.Min(x1, x2)), MathF.Max(right, MathF.Max(x1, x2)));
            }
        }

        return false;
    }

    private (ContactBlock? Blocked, ContactCounts Counts) Sweep(Vector2 from, Vector2 to)
    {
        var (start, end) = (ToLocal(from), ToLocal(to));
        var length = Vector2.Distance(start, end);
        var cuts = Cuts(start, end, length);
        (ContactKind Kind, float Height) Here(double along) => At(Vector2.Lerp(from, to, (float)along), Vector2.Lerp(start, end, (float)along));
        static ContactBlock? Block(ContactKind kind) => kind switch
        {
            ContactKind.Unknown => ContactBlock.Unknown,
            ContactKind.Stone => ContactBlock.Stone,
            ContactKind.NoGround => ContactBlock.NoGround,
            _ => null,
        };

        var (before, counts) = (At(from, start), new ContactCounts());
        // After a view set from outside, the feet may start on a blocked place. They may leave it.
        var leaving = Block(before.Kind) is not null;
        var recent = new List<(double Along, float Height)>();
        if (before.Kind is ContactKind.Measured or ContactKind.MadeUp)
        {
            recent.Add((0, before.Height));
        }

        for (var i = 1; i < cuts.Count; i++)
        {
            var (a, b) = (cuts[i - 1], cuts[i]);
            if ((b - a) * length < Narrowest && cuts.Count > 2)
            {
                continue;
            }

            // Between two cuts the same triangles and the same cell are underfoot, so its middle speaks for the piece.
            var here = Here((a + b) / 2);
            if (Block(here.Kind) is { } block)
            {
                if (leaving && b * length <= RiseWithin)
                {
                    continue;
                }

                return (block, counts);
            }

            var inset = (b - a) / 100;
            float Near(double along) => Here(along) is var there && there.Kind == here.Kind ? there.Height : here.Height;
            var (first, last) = (Near(a + inset), Near(b - inset));
            var edge = !leaving && (before.Kind == ContactKind.Fallback) != (here.Kind == ContactKind.Fallback);
            if (edge && MathF.Abs(first - before.Height) > EdgeRise)
            {
                return (ContactBlock.Steep, counts);
            }

            if (edge || leaving || here.Kind == ContactKind.Fallback)
            {
                recent.Clear(); // the sector's cut edge is one step, and the ordinary terrain has no limit
            }

            if (here.Kind != ContactKind.Fallback)
            {
                foreach (var (along, height) in ((double, float)[])[(a * length, first), (b * length, last)])
                {
                    recent.RemoveAll(r => along - r.Along > RiseWithin);
                    if (recent.Exists(r => MathF.Abs(height - r.Height) > SteepestRise))
                    {
                        return (ContactBlock.Steep, counts);
                    }

                    recent.Add((along, height));
                }
            }

            counts = counts.Step(here.Kind, edge);
            (before, leaving) = ((here.Kind, last), false);
        }

        // The next move starts from the very end, which can lie on a line: it counts as a place of its own.
        var stop = At(to, end);
        if (Block(stop.Kind) is { } refusal)
        {
            return (refusal, counts);
        }

        if (!leaving && (before.Kind == ContactKind.Fallback) != (stop.Kind == ContactKind.Fallback))
        {
            if (MathF.Abs(stop.Height - before.Height) > EdgeRise)
            {
                return (ContactBlock.Steep, counts);
            }

            counts = counts.Step(stop.Kind, true);
        }

        return (null, counts);
    }

    /// <summary>
    /// Where along a way, from 0 to 1, something else can come underfoot: at each line between cells, at each edge of a
    /// triangle that lies on the way, and every 50 mm for the ordinary terrain.
    /// </summary>
    private List<double> Cuts(Vector2 start, Vector2 end, float length)
    {
        var cuts = new List<double> { 0, 1 };
        void Add(double at)
        {
            if (at is > 0 and < 1)
            {
                cuts.Add(at);
            }
        }

        Lines(start.X, end.X, _first.X, _columns);
        Lines(start.Y, end.Y, _first.Y, _rows);
        void Lines(double from, double to, double first, int count)
        {
            var (low, high) = ((Math.Min(from, to) - first) / Cell, (Math.Max(from, to) - first) / Cell);
            for (var i = (int)Math.Clamp(Math.Floor(low), 0, count); i <= Math.Clamp(high, -1, count); i++)
            {
                Add((first + (i * (double)Cell) - from) / (to - from));
            }
        }

        cuts.Sort();
        var (pieces, seen, last) = (cuts.ToArray(), new HashSet<int>(), -1);
        for (var i = 1; i < pieces.Length; i++)
        {
            var bin = BinAt(Vector2.Lerp(start, end, (float)((pieces[i - 1] + pieces[i]) / 2)));
            if (bin < 0 || bin == last)
            {
                continue;
            }

            last = bin;
            for (var k = _binStart[bin]; k < _binStart[bin + 1]; k++)
            {
                if (seen.Add(_binTriangles[k]))
                {
                    var t = 3 * _binTriangles[k];
                    Edge(_surface[t].Position, _surface[t + 1].Position);
                    Edge(_surface[t + 1].Position, _surface[t + 2].Position);
                    Edge(_surface[t + 2].Position, _surface[t].Position);
                }
            }
        }

        void Edge(Vector3 p, Vector3 q)
        {
            var (wayX, wayY, sideX, sideY) = ((double)end.X - start.X, (double)end.Y - start.Y, (double)q.X - p.X, (double)q.Y - p.Y);
            var (toX, toY, across) = ((double)p.X - start.X, (double)p.Y - start.Y, (wayX * sideY) - (wayY * sideX));
            if (across != 0 && ((toX * wayY) - (toY * wayX)) / across is >= -1e-3 and <= 1.001)
            {
                Add(((toX * sideY) - (toY * sideX)) / across);
            }
        }

        for (var along = CoarseStep; along < length; along += CoarseStep)
        {
            Add(along / length);
        }

        cuts.Sort();
        return cuts;
    }

    private int? CellAt(Vector2 local)
    {
        var (column, row) = ((int)MathF.Floor((local.X - _first.X) / Cell), (int)MathF.Floor((local.Y - _first.Y) / Cell));
        return column < 0 || row < 0 || column >= _columns || row >= _rows ? null : (row * _columns) + column;
    }

    // The cells marked, and every unmarked one that cannot be reached from the grid's border.
    private static bool[] Enclosed(bool[] marks, int columns, int rows)
    {
        var outside = new bool[marks.Length];
        var next = new Stack<int>();
        void Visit(int column, int row)
        {
            if (column >= 0 && row >= 0 && column < columns && row < rows && !marks[(row * columns) + column] && !outside[(row * columns) + column])
            {
                outside[(row * columns) + column] = true;
                next.Push((row * columns) + column);
            }
        }

        for (var i = 0; i < columns; i++) { Visit(i, 0); Visit(i, rows - 1); }
        for (var i = 0; i < rows; i++) { Visit(0, i); Visit(columns - 1, i); }
        while (next.TryPop(out var cell))
        {
            var (column, row) = (cell % columns, cell / columns);
            Visit(column - 1, row); Visit(column + 1, row); Visit(column, row - 1); Visit(column, row + 1);
        }

        return [.. outside.Select(o => !o)];
    }

    // Triangles by the bins their outline's box touches: first counted, then filled in.
    private (int[] Start, int[] Triangles) Index()
    {
        var (across, down) = ((_columns / Bin) + 1, (_rows / Bin) + 1);
        var start = new int[(across * down) + 1];
        void Each(Action<int, int> visit)
        {
            for (var t = 0; t < _seen.Length; t++)
            {
                var (a, b, c) = (_surface[3 * t].Position, _surface[(3 * t) + 1].Position, _surface[(3 * t) + 2].Position);
                var (low, high) = (Vector3.Min(a, Vector3.Min(b, c)), Vector3.Max(a, Vector3.Max(b, c)));
                for (var r = Row(low.Y); r <= Row(high.Y); r++)
                {
                    for (var k = Column(low.X); k <= Column(high.X); k++)
                    {
                        visit((r * across) + k, t);
                    }
                }
            }
        }

        int Column(float x) => Math.Clamp((int)MathF.Floor((x - _first.X) / (Bin * Cell)), 0, across - 1);
        int Row(float y) => Math.Clamp((int)MathF.Floor((y - _first.Y) / (Bin * Cell)), 0, down - 1);
        Each((bin, _) => start[bin + 1]++);
        for (var i = 1; i < start.Length; i++)
        {
            start[i] += start[i - 1];
        }

        var (triangles, filled) = (new int[start[^1]], start.ToArray());
        Each((bin, t) => triangles[filled[bin]++] = t);
        return (start, triangles);
    }

    private int BinAt(Vector2 local)
    {
        var (column, row) = ((int)MathF.Floor((local.X - _first.X) / (Bin * Cell)), (int)MathF.Floor((local.Y - _first.Y) / (Bin * Cell)));
        return column < 0 || row < 0 || column > _columns / Bin || row > _rows / Bin ? -1 : (row * ((_columns / Bin) + 1)) + column;
    }

    private (float Height, bool Seen)? Highest(Vector2 local)
    {
        var bin = BinAt(local);
        if (bin < 0)
        {
            return null;
        }

        (float Height, bool Seen)? best = null;
        for (var i = _binStart[bin]; i < _binStart[bin + 1]; i++)
        {
            var t = _binTriangles[i];
            var (a, b, c) = (_surface[3 * t].Position, _surface[(3 * t) + 1].Position, _surface[(3 * t) + 2].Position);
            var (ab, ac, p) = (new Vector2(b.X - a.X, b.Y - a.Y), new Vector2(c.X - a.X, c.Y - a.Y), local - new Vector2(a.X, a.Y));
            var area = (ab.X * ac.Y) - (ab.Y * ac.X);
            var (s, q) = (((p.X * ac.Y) - (p.Y * ac.X)) / area, ((ab.X * p.Y) - (ab.Y * p.X)) / area);
            const float slack = 1e-4f; // a place on a shared edge belongs to both triangles, not to neither
            if (s >= -slack && q >= -slack && s + q <= 1 + slack && a.Z + (s * (b.Z - a.Z)) + (q * (c.Z - a.Z)) is var height && !(height <= best?.Height))
            {
                best = (height, _seen[t]);
            }
        }

        return best;
    }
}

internal enum ContactBlock { Unknown, Stone, Steep, NoGround }

/// <summary>Contact tests that let the feet through, by what they stood on, and moves refused, by reason.</summary>
internal sealed record ContactCounts(long Measured = 0, long MadeUp = 0, long Fallback = 0, long Edges = 0, long RefusedUnknown = 0, long RefusedStone = 0, long RefusedSteep = 0, long RefusedNoGround = 0)
{
    public ContactCounts Step(ContactKind kind, bool edge) => (kind switch
    {
        ContactKind.Measured => this with { Measured = Measured + 1 },
        ContactKind.MadeUp => this with { MadeUp = MadeUp + 1 },
        _ => this with { Fallback = Fallback + 1 },
    }) with { Edges = Edges + (edge ? 1 : 0) };

    public ContactCounts Add(ContactCounts o) => this with { Measured = Measured + o.Measured, MadeUp = MadeUp + o.MadeUp, Fallback = Fallback + o.Fallback, Edges = Edges + o.Edges };

    public ContactCounts Refuse(ContactBlock block) => block switch
    {
        ContactBlock.Unknown => this with { RefusedUnknown = RefusedUnknown + 1 },
        ContactBlock.Stone => this with { RefusedStone = RefusedStone + 1 },
        ContactBlock.Steep => this with { RefusedSteep = RefusedSteep + 1 },
        _ => this with { RefusedNoGround = RefusedNoGround + 1 },
    };
}
