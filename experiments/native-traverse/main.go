package main

import (
	"container/heap"
	"crypto/sha256"
	"encoding/binary"
	"encoding/json"
	"errors"
	"fmt"
	"math"
	"os"
	"path/filepath"
	"strconv"
	"strings"
)

// The local copy of the original USGS source, NOT the blended distant-render cache.
const ctxSHA = "16a1aa66c3f48c1bca252795827db7b417876217aff0f5e1aff18027fab2327b"
const ctxProduct = "JEZ_ctx_B_soc_008_DTM_MOLAtopography_DeltaGeoid_20m_Eqc_latTs0_lon0"
const hiriseProduct = "JEZ_hirise_soc_006_DTM_MOLAtopography_DeltaGeoid_1m_Eqc_latTs0_lon0_blend40"
const marsRadius = 3396190.0
const maxGrade = .28 // conservative experiment parameter, not a measured vehicle/walker limit
const maxExpanded = 400000

var le = binary.LittleEndian

type Point struct{ E, N float64 }
type Anchor struct{ LatitudeDeg, LongitudeDegEast, ElevationMeters float64 }
type Frame struct{ FirstPixelEast, FirstPixelNorth, EastPerColumn, NorthPerRow float64 }
type Source struct {
	ProductId, DOI, SHA256 string
	FirstColumn, FirstRow  int
}
type Description struct {
	Columns, Rows int
	NoData        float32
	SHA256        string
	Source        Source
	Anchor        Anchor
	LocalFrame    Frame
	VisualOnly    json.RawMessage `json:"visualOnly,omitempty"`
}
type Grid struct {
	Description
	Values []float32
}
type Cell struct{ C, R int }

func finite(x float64) bool       { return !math.IsNaN(x) && !math.IsInf(x, 0) }
func digest(b []byte) string      { return fmt.Sprintf("%x", sha256.Sum256(b)) }
func distance(a, b Point) float64 { return math.Hypot(a.E-b.E, a.N-b.N) }
func (a Anchor) local(lat, lon float64) Point {
	return Point{math.Remainder(lon-a.LongitudeDegEast, 360) * math.Pi / 180 * marsRadius * math.Cos(a.LatitudeDeg*math.Pi/180), (lat - a.LatitudeDeg) * math.Pi / 180 * marsRadius}
}
func (g Grid) at(c, r int) (float64, bool) {
	if c < 0 || r < 0 || c >= g.Columns || r >= g.Rows {
		return 0, false
	}
	a := g.Values[r*g.Columns+c]
	return float64(a), a != g.NoData && finite(float64(a))
}
func (g Grid) post(c, r int) Point {
	f := g.LocalFrame
	return Point{f.FirstPixelEast + float64(c)*f.EastPerColumn, f.FirstPixelNorth + float64(r)*f.NorthPerRow}
}
func (g Grid) center(c Cell) Point {
	p := g.post(c.C, c.R)
	return Point{p.E + g.LocalFrame.EastPerColumn/2, p.N + g.LocalFrame.NorthPerRow/2}
}
func (g Grid) local(p Point) (float64, float64) {
	f := g.LocalFrame
	return (p.E - f.FirstPixelEast) / f.EastPerColumn, (p.N - f.FirstPixelNorth) / f.NorthPerRow
}
func (g Grid) cell(p Point) Cell {
	x, y := g.local(p)
	c, r := int(math.Floor(x)), int(math.Floor(y))
	if math.Abs(x-float64(g.Columns-1)) < 1e-8 {
		c = g.Columns - 2
	}
	if math.Abs(y-float64(g.Rows-1)) < 1e-8 {
		r = g.Rows - 2
	}
	return Cell{c, r}
}

// Four native corner posts must exist, exactly matching the renderer's complete-cell rule.
func (g Grid) corners(c Cell) (a, b, d, e float64, ok bool) {
	var u, v, w, z bool
	a, u = g.at(c.C, c.R)
	b, v = g.at(c.C+1, c.R)
	d, w = g.at(c.C+1, c.R+1)
	e, z = g.at(c.C, c.R+1)
	ok = u && v && w && z
	return
}
func (g Grid) grade(c Cell) (float64, bool) {
	a, b, d, e, ok := g.corners(c)
	if !ok {
		return 0, false
	}
	dx, dy := g.LocalFrame.EastPerColumn, g.LocalFrame.NorthPerRow
	// The two drawn triangles use a->b->d and a->d->e, not bilinear interpolation.
	return math.Max(math.Hypot((b-a)/dx, (d-b)/dy), math.Hypot((d-e)/dx, (e-a)/dy)), true
}
func (g Grid) height(p Point, bilinear bool) (float64, bool) {
	x, y := g.local(p)
	c := g.cell(p)
	a, b, d, e, ok := g.corners(c)
	if !ok {
		return 0, false
	}
	x -= float64(c.C)
	y -= float64(c.R)
	if x < -1e-8 || x > 1+1e-8 || y < -1e-8 || y > 1+1e-8 {
		return 0, false
	}
	if bilinear {
		return (1-y)*((1-x)*a+x*b) + y*((1-x)*e+x*d), true
	}
	if x >= y {
		return a + (b-a)*x + (d-b)*y, true
	}
	return a + (d-e)*x + (e-a)*y, true
}

// Pinned TIFF: verify SHA before interpreting specialized uncompressed native float32 layout.
// No distant-cache values are read. Georeference derives from TIFF tags and anchor.
func loadCTX(path string, anchor Anchor) (Grid, error) {
	b, err := os.ReadFile(path)
	if err != nil {
		return Grid{}, err
	}
	if digest(b) != ctxSHA {
		return Grid{}, errors.New("raw native CTX TIFF SHA mismatch (visual-only cache not accepted)")
	}
	if len(b) < 8 || string(b[:4]) != "II*\x00" {
		return Grid{}, errors.New("invalid TIFF")
	}
	type tag struct {
		kind  uint16
		n     uint32
		bytes []byte
	}
	d := int(le.Uint32(b[4:]))
	if d+2 > len(b) {
		return Grid{}, errors.New("invalid IFD")
	}
	n := int(le.Uint16(b[d:]))
	tags := map[uint16]tag{}
	for i := 0; i < n; i++ {
		at := d + 2 + 12*i
		if at+12 > len(b) {
			return Grid{}, errors.New("bad IFD entry")
		}
		p := b[at : at+12]
		id, k, c := le.Uint16(p), le.Uint16(p[2:]), le.Uint32(p[4:])
		size := map[uint16]uint64{2: 1, 3: 2, 4: 4, 12: 8}[k] * uint64(c)
		if size == 0 || size > uint64(len(b)) {
			return Grid{}, errors.New("unsupported TIFF field")
		}
		start := uint64(at + 8)
		if size > 4 {
			start = uint64(le.Uint32(p[8:]))
		}
		if start+size > uint64(len(b)) {
			return Grid{}, errors.New("bad TIFF field range")
		}
		tags[id] = tag{k, c, b[start : start+size]}
	}
	number := func(id uint16, index int) float64 {
		t := tags[id]
		if index < 0 || index >= int(t.n) {
			return math.NaN()
		}
		switch t.kind {
		case 3:
			return float64(le.Uint16(t.bytes[index*2:]))
		case 4:
			return float64(le.Uint32(t.bytes[index*4:]))
		case 12:
			return math.Float64frombits(le.Uint64(t.bytes[index*8:]))
		}
		return math.NaN()
	}
	cols, rows := int(number(256, 0)), int(number(257, 0))
	if cols != 1596 || rows != 1512 || number(258, 0) != 32 || number(259, 0) != 1 || number(277, 0) != 1 || number(278, 0) != 1 || number(339, 0) != 3 || number(33550, 0) != 20 || number(33550, 1) != 20 || number(33922, 0) != 0 || number(33922, 1) != 0 {
		return Grid{}, errors.New("unexpected native CTX TIFF layout")
	}
	key := func(id uint16) float64 {
		for i := 4; i+3 < int(tags[34735].n); i += 4 {
			if number(34735, i) == float64(id) {
				switch number(34735, i+1) {
				case 0:
					return number(34735, i+3)
				case 34736:
					return number(34736, int(number(34735, i+3)))
				}
			}
		}
		return math.NaN()
	}
	if key(2057) != marsRadius || key(2058) != marsRadius || key(1025) != 1 || key(3075) != 17 {
		return Grid{}, errors.New("unexpected spherical pixel-is-area CRS")
	}
	for _, v := range []uint16{3078, 3082, 3083, 3088, 3089} {
		if key(v) != 0 {
			return Grid{}, errors.New("unexpected CRS offset")
		}
	}
	nd, err := strconv.ParseFloat(strings.TrimRight(string(tags[42113].bytes), "\x00 "), 32)
	if err != nil {
		return Grid{}, err
	}
	k := math.Cos(anchor.LatitudeDeg * math.Pi / 180)
	arc := marsRadius * math.Pi / 180
	frame := Frame{(number(33922, 3) + 10 - anchor.LongitudeDegEast*arc) * k, number(33922, 4) - 10 - anchor.LatitudeDeg*arc, 20 * k, -20}
	if int(tags[273].n) != rows || int(tags[279].n) != rows {
		return Grid{}, errors.New("invalid strip count")
	}
	values := make([]float32, cols*rows)
	for r := 0; r < rows; r++ {
		off, count := int(number(273, r)), int(number(279, r))
		if off < 0 || count != 4*cols || off+count > len(b) {
			return Grid{}, errors.New("invalid native strip")
		}
		for c := 0; c < cols; c++ {
			values[r*cols+c] = math.Float32frombits(le.Uint32(b[off+4*c:]))
		}
	}
	return Grid{Description{Columns: cols, Rows: rows, NoData: float32(nd), SHA256: ctxSHA, Source: Source{ProductId: ctxProduct, DOI: "10.5066/P906QQT8", SHA256: ctxSHA}, Anchor: anchor, LocalFrame: frame}, values}, nil
}
func loadHiRISE(path, expected string) (Grid, error) {
	var d Description
	raw, err := os.ReadFile(path)
	if err != nil {
		return Grid{}, err
	}
	if err = json.Unmarshal(raw, &d); err != nil {
		return Grid{}, err
	}
	if len(d.VisualOnly) != 0 || d.Source.ProductId != hiriseProduct || d.Columns != 512 || d.Rows != 512 || d.SHA256 != expected || math.Abs(d.LocalFrame.EastPerColumn-math.Cos(d.Anchor.LatitudeDeg*math.Pi/180)) > 1e-6 || math.Abs(d.LocalFrame.NorthPerRow+1) > 1e-6 {
		return Grid{}, errors.New("expected pinned native HiRISE tile; no visual-only cache")
	}
	b, err := os.ReadFile(strings.TrimSuffix(path, filepath.Ext(path)) + ".f32")
	if err != nil {
		return Grid{}, err
	}
	if digest(b) != expected || len(b) != 4*d.Columns*d.Rows {
		return Grid{}, errors.New("HiRISE sample checksum/dimensions changed")
	}
	values := make([]float32, d.Columns*d.Rows)
	for i := range values {
		values[i] = math.Float32frombits(le.Uint32(b[i*4:]))
	}
	return Grid{d, values}, nil
}

// Cell-center A* with grade ceiling applied to both native triangles, not just center elevations.
// Diagonal neighbors require both side cells too. Therefore every route edge belongs to certified cells,
// including the exact shared post at a corner. Neither an outside nor a NoData cell is filled/bridged.
type entry struct {
	cell  Cell
	g, f  float64
	order int
}
type queue []entry

func (q queue) Len() int { return len(q) }
func (q queue) Less(i, j int) bool {
	if q[i].f == q[j].f {
		return q[i].order < q[j].order
	}
	return q[i].f < q[j].f
}
func (q queue) Swap(i, j int) { q[i], q[j] = q[j], q[i] }
func (q *queue) Push(x any)   { *q = append(*q, x.(entry)) }
func (q *queue) Pop() any     { old := *q; x := old[len(old)-1]; *q = old[:len(old)-1]; return x }

var moves = []Cell{{1, 0}, {0, 1}, {-1, 0}, {0, -1}, {1, 1}, {-1, 1}, {-1, -1}, {1, -1}}

func path(g Grid, start, end Point, threshold float64, limit int) ([]Cell, int, string) {
	if !finite(threshold) || threshold < 0 || limit < 1 || !finite(start.E) || !finite(start.N) || !finite(end.E) || !finite(end.N) {
		return nil, 0, "invalid input"
	}
	s, t := g.cell(start), g.cell(end)
	cache := map[Cell]bool{}
	admit := func(c Cell) bool {
		if ok, seen := cache[c]; seen {
			return ok
		}
		s, ok := g.grade(c)
		ok = ok && s <= threshold
		cache[c] = ok
		return ok
	}
	if !admit(s) || !admit(t) {
		return nil, 0, "unsupported or steep start/goal cell"
	}
	prev := map[Cell]Cell{}
	cost := map[Cell]float64{s: 0}
	q := &queue{{s, 0, distance(g.center(s), g.center(t)), 0}}
	heap.Init(q)
	var expanded, order int
	for q.Len() > 0 {
		p := heap.Pop(q).(entry)
		if best := cost[p.cell]; best != p.g {
			continue
		}
		if p.cell == t {
			route := []Cell{t}
			for route[len(route)-1] != s {
				route = append(route, prev[route[len(route)-1]])
			}
			for i, j := 0, len(route)-1; i < j; i, j = i+1, j-1 {
				route[i], route[j] = route[j], route[i]
			}
			return route, expanded, ""
		}
		expanded++
		if expanded >= limit {
			return nil, expanded, "search limit (no conclusion)"
		}
		for _, m := range moves {
			c := Cell{p.cell.C + m.C, p.cell.R + m.R}
			if !admit(c) {
				continue
			}
			if m.C != 0 && m.R != 0 && (!admit(Cell{c.C, p.cell.R}) || !admit(Cell{p.cell.C, c.R})) {
				continue
			}
			next := p.g + distance(g.center(p.cell), g.center(c))
			if old, found := cost[c]; found && next >= old {
				continue
			}
			cost[c] = next
			prev[c] = p.cell
			order++
			heap.Push(q, entry{c, next, next + distance(g.center(c), g.center(t)), order})
		}
	}
	return nil, expanded, "no admissible route"
}

type Waypoint struct {
	Name, Provenance    string
	Latitude, Longitude float64
	NativePost          *Cell `json:",omitempty"`
}
type Pose struct{ East, North, Elevation float64 }
type Seam struct{ East, North, CTXElevation, HiRISETriangleElevation, HiRISEBilinearElevation, DeltaToTriangle, DeltaToCurrentGround float64 }
type Route struct {
	Name, Provenance, Status, Reason                                                                              string
	Latitude, Longitude, DirectDistanceM, PathDistanceM, NetElevationM, MaxGrade, SecondsAt1_4MPS, SecondsAt30MPS float64
	Expanded                                                                                                      int
	Nodes                                                                                                         []Pose `json:",omitempty"`
	Seam                                                                                                          *Seam  `json:",omitempty"`

	StartClearanceM float64 `json:"StartClearanceM,omitempty"`
}

func maximumBound(g Grid) (float64, float64, float64, float64) {
	a, b := g.post(0, 0), g.post(g.Columns-1, g.Rows-1)
	return a.E, b.E, b.N, a.N
}
func inside(p Point, minE, maxE, minN, maxN float64) bool {
	return p.E >= minE-1e-8 && p.E <= maxE+1e-8 && p.N >= minN-1e-8 && p.N <= maxN+1e-8
}
func seam(pts []Point, ctx, h1, h2 Grid) *Seam {
	minE, maxE, _, maxN := maximumBound(h1)
	_, _, minN, _ := maximumBound(h2)
	for i := 1; i < len(pts); i++ {
		a, b := pts[i-1], pts[i]
		if !inside(a, minE, maxE, minN, maxN) || inside(b, minE, maxE, minN, maxN) {
			continue
		}
		lo, hi := 0.0, 1.0
		for k := 0; k < 60; k++ {
			t := (lo + hi) / 2
			p := Point{a.E + (b.E-a.E)*t, a.N + (b.N-a.N)*t}
			if inside(p, minE, maxE, minN, maxN) {
				lo = t
			} else {
				hi = t
			}
		}
		p := Point{math.Max(minE, math.Min(maxE, a.E+(b.E-a.E)*lo)), math.Max(minN, math.Min(maxN, a.N+(b.N-a.N)*lo))}
		v, ok := ctx.height(p, false)
		if !ok {
			return nil
		}
		for _, g := range []Grid{h1, h2} {
			native, ok := g.height(p, false)
			current, ok2 := g.height(p, true)
			if ok && ok2 {
				return &Seam{p.E, p.N, v, native, current, v - native, v - current}
			}
		}
		return nil
	}
	return nil
}
func assess(ctx, h1, h2 Grid, w Waypoint) Route { return assessFrom(ctx, h1, h2, w, Point{}, 0) }
func assessFrom(ctx, h1, h2 Grid, w Waypoint, start Point, startClearance float64) Route {
	end := ctx.Anchor.local(w.Latitude, w.Longitude)
	if w.NativePost != nil {
		end = ctx.post(w.NativePost.C, w.NativePost.R)
	}
	result := Route{Name: w.Name, StartClearanceM: startClearance, Provenance: w.Provenance, Latitude: w.Latitude, Longitude: w.Longitude, DirectDistanceM: distance(start, end), Status: "HOLD", Reason: ""}
	cells, expanded, why := path(ctx, start, end, maxGrade, maxExpanded)
	result.Expanded = expanded
	if why != "" {
		result.Reason = why
		return result
	}
	pts := []Point{start}
	for _, c := range cells {
		pts = append(pts, ctx.center(c))
		v, _ := ctx.grade(c)
		result.MaxGrade = math.Max(result.MaxGrade, v)
	}
	pts = append(pts, end)
	for i, p := range pts {
		z, ok := ctx.height(p, false)
		if !ok {
			result.Reason = "native point unsupported"
			return result
		}
		result.Nodes = append(result.Nodes, Pose{p.E, p.N, z})
		if i > 0 {
			result.PathDistanceM += distance(pts[i-1], p)
		}
	}
	// Exact per-edge geometry comes from complete-cell/grade checks in A*. The numeric replay
	// is independent of the queue: sample every <=1m, reject any unexpected missing/steep cell.
	for i := 1; i < len(pts); i++ {
		a, b := pts[i-1], pts[i]
		n := int(math.Ceil(distance(a, b)))
		if n == 0 {
			continue
		}
		for j := 0; j <= n; j++ {
			t := float64(j) / float64(n)
			p := Point{a.E + (b.E-a.E)*t, a.N + (b.N-a.N)*t}
			grade, ok := ctx.grade(ctx.cell(p))
			if !ok || grade > maxGrade+1e-9 {
				result.Reason = "independent route replay rejected support/grade"
				return result
			}
			result.MaxGrade = math.Max(result.MaxGrade, grade)
		}
	}
	result.NetElevationM = result.Nodes[len(result.Nodes)-1].Elevation - result.Nodes[0].Elevation
	result.SecondsAt1_4MPS = result.PathDistanceM / 1.4
	result.SecondsAt30MPS = result.PathDistanceM / 30
	result.Seam = seam(pts, ctx, h1, h2)
	result.Status = "REGIONAL_CPU_ROUTE"
	result.Reason = "Native CTX-only corridor supported; mixed-resolution HiRISE-to-CTX transition and rendering NOT_MEASURED (no teleport, no live enablement)."
	return result
}

type Receipt struct {
	Schema, SourceSHA256, HiRISELandingSHA256, HiRISESouthSHA256, Interpretation string
	Anchor                                                                       Anchor
	NativeFrame                                                                  Frame
	GradeCeiling                                                                 float64
	MaxExpanded                                                                  int
	Routes                                                                       []Route
}

func run(args []string) error {
	backdrop := len(args) > 0 && args[0] == "--backdrop"
	if backdrop {
		args = args[1:]
	}
	sol91 := len(args) > 0 && args[0] == "--sol91"
	if sol91 {
		args = args[1:]
	}
	if len(args) < 4 || len(args) > 6 {
		return errors.New("usage: native-traverse [--sol91] RAW_CTX.tif LANDING.json SOUTH.json OUT.json [TRANSITION.json [BUNDLE_DIR]]")
	}
	h1, err := loadHiRISE(args[1], "5f0dbb0b69272fb482cb68a54cd9743de28f421cd0fb0512789e1e9f9b8c6802")
	if err != nil {
		return err
	}
	h2, err := loadHiRISE(args[2], "6eb969234c0fcbc21429d058ea73ffa33c938daa40f79ecef630b7980cc9dbef")
	if err != nil {
		return err
	}
	if h1.Anchor != h2.Anchor || h1.Anchor != (Anchor{18.4447, 77.4508, -2569.8335}) || h1.Source.FirstColumn != 13250 || h2.Source.FirstColumn != 13250 || h1.Source.FirstRow != 13057 || h2.Source.FirstRow != 13568 || distance(h1.post(0, 0), Point{-243.07960138455172, 256.4865918738095}) > 1e-6 || distance(h1.post(0, 511), h2.post(0, 0)) > 1e-6 {
		return errors.New("near tiles do not share the expected geographic seam")
	}
	for c := 0; c < h1.Columns; c++ {
		a, ok := h1.at(c, 511)
		b, ok2 := h2.at(c, 0)
		if !ok || !ok2 || a != b {
			return errors.New("near shared native row mismatch")
		}
	}
	ctx, err := loadCTX(args[0], h1.Anchor)
	if err != nil {
		return err
	}
	if backdrop {
		if len(args) != 4 {
			return errors.New("usage: --backdrop RAW_CTX.tif LANDING.json SOUTH.json NEW_DIR")
		}
		return saveNativeBackdrop(args[3], ctx)
	}
	w := []Waypoint{{"NASA Sol 434 waypoint (western fan)", "scenes/mars/jezero/control-points.json; NASA M20 waypoint, not historical traverse", 18.45410468, 77.40851169, nil}, {"Neretva Vallis Sol 1155 camera site vicinity", "existing Neretva pilot receipt/site52 drive2644; not stereo registration", 18.490711126, 77.313596989, nil}, {"Provisional southwest ridge pad", "experiments/ridge-stop/receipt.json; row1210 col399; not user's registered mountain", 18.312757138257833, 77.29526159204, &Cell{399, 1210}}}
	out := Receipt{"planetary.native-regional-traverse.v1", ctxSHA, h1.SHA256, h2.SHA256, "Native triangle support only at 20m CTX survey resolution. Route is simulated, not historical rover route or safety proof. 30m/s is an accelerated virtual sightseeing camera, not walking speed or physical Ingenuity.", ctx.Anchor, ctx.LocalFrame, maxGrade, maxExpanded, nil}
	if sol91 {
		w = w[:1]
	}
	for _, goal := range w {
		r := assess(ctx, h1, h2, goal)
		if sol91 {
			r = assessFrom(ctx, h1, h2, goal, ctx.Anchor.local(18.44388017, 77.45220705), 2)
		}
		out.Routes = append(out.Routes, r)
		fmt.Printf("%s: %s, %.1fm direct / %.1fm route, cells=%d, maxGrade=%.4f, %s\n", r.Name, r.Status, r.DirectDistanceM, r.PathDistanceM, len(r.Nodes), r.MaxGrade, r.Reason)
		if r.Seam != nil {
			fmt.Printf("  near/far boundary delta %+0.3fm (current bilinear), %+0.3fm (triangle)\n", r.Seam.DeltaToCurrentGround, r.Seam.DeltaToTriangle)
		}
	}
	if len(args) >= 5 {
		if err := saveTransition(args[4], ctx, h1, h2, out.Routes[0]); err != nil {
			return err
		}
	}
	if len(args) == 6 {
		if err := saveBundle(args[5], ctx, h1, h2, out.Routes[0]); err != nil {
			return err
		}
	}
	raw, err := json.MarshalIndent(out, "", "  ")
	if err != nil {
		return err
	}
	f, err := os.OpenFile(args[3], os.O_WRONLY|os.O_CREATE|os.O_EXCL, 0600)
	if err != nil {
		return err
	}
	defer f.Close()
	_, err = f.Write(append(raw, '\n'))
	return err
}
func main() {
	if err := run(os.Args[1:]); err != nil {
		fmt.Fprintln(os.Stderr, err)
		os.Exit(1)
	}
}
