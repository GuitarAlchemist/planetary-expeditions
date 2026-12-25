package main

import (
	"encoding/json"
	"errors"
	"fmt"
	"math"
	"os"
	"sort"
)

// A narrow, derived transition is not additional measured terrain. Its two
// boundaries are exactly the original drawn native edges, with all source
// breakpoints retained. It must be the SAME triangle mesh for collision and rendering.
type StripRow struct{ North, InnerElevation, OuterElevation float64 }
type Strip struct {
	InnerEast, OuterEast float64
	Rows                 []StripRow
	MaxGrade             float64
}
type TransitionReceipt struct {
	Schema, SourceSHA256, NearLandingSHA256, NearSouthSHA256, Status, Interpretation string
	Strip                                                                            Strip
	RouteName                                                                        string
	SampleCount, NearSamples, ModeledSamples, RegionalSamples                        int
	PreflightMaxGrade, MaxBoundaryResidualM, MaxHeightStepM                          float64

	RouteDistanceM float64
	RouteEN        []Point
	NearExpanded   int

	StartClearanceM float64 `json:"StartClearanceM,omitempty"`
}

func nearHeight(a, b Grid, p Point) (float64, bool) {
	if h, ok := a.height(p, false); ok {
		return h, true
	}
	return b.height(p, false)
}
func addUnique(values []float64, v float64) []float64 {
	for _, x := range values {
		if math.Abs(x-v) < 1e-8 {
			return values
		}
	}
	return append(values, v)
}
func (s Strip) cell(i int) (float64, bool) {
	if i < 0 || i+1 >= len(s.Rows) {
		return 0, false
	}
	a, b := s.Rows[i], s.Rows[i+1]
	dx, dy := s.InnerEast-s.OuterEast, b.North-a.North
	if dx <= 0 || dy <= 0 {
		return 0, false
	}
	return math.Max(math.Hypot((a.InnerElevation-a.OuterElevation)/dx, (b.InnerElevation-a.InnerElevation)/dy), math.Hypot((b.InnerElevation-b.OuterElevation)/dx, (b.OuterElevation-a.OuterElevation)/dy)), true
}
func (s Strip) section(p Point) (i int, x, y float64, ok bool) {
	if len(s.Rows) < 2 || p.E < s.OuterEast || p.E > s.InnerEast || p.N < s.Rows[0].North || p.N > s.Rows[len(s.Rows)-1].North {
		return
	}
	i = sort.Search(len(s.Rows), func(i int) bool { return s.Rows[i].North > p.N }) - 1
	if i == len(s.Rows)-1 {
		i--
	}
	if i < 0 {
		return
	}
	a, b := s.Rows[i], s.Rows[i+1]
	x = (p.E - s.OuterEast) / (s.InnerEast - s.OuterEast)
	y = (p.N - a.North) / (b.North - a.North)
	return i, x, y, true
}
func (s Strip) height(p Point) (float64, bool) {
	i, x, y, ok := s.section(p)
	if !ok {
		return 0, false
	}
	a, b := s.Rows[i], s.Rows[i+1]
	if x >= y {
		return a.OuterElevation + (a.InnerElevation-a.OuterElevation)*x + (b.InnerElevation-a.InnerElevation)*y, true
	}
	return a.OuterElevation + (b.InnerElevation-b.OuterElevation)*x + (b.OuterElevation-a.OuterElevation)*y, true
}

// Use west edge of joined native HiRISE and the second native CTX post line
// to its west. North bounds align to native CTX rows (contain full route crossing
// plus margin) and all breakpoints on both edges are retained in the stitch.
func westStrip(ctx, a, b Grid, crossN float64, halfSpan float64, threshold float64) (Strip, error) {
	if !finite(crossN) || !finite(halfSpan) || halfSpan <= 0 || !finite(threshold) || threshold < 0 || len(ctx.VisualOnly) != 0 || len(a.VisualOnly) != 0 || len(b.VisualOnly) != 0 {
		return Strip{}, errors.New("invalid or visual-only source")
	}
	inner := a.LocalFrame.FirstPixelEast
	c, _ := ctx.local(Point{inner, crossN})
	outerCol := int(math.Floor(c)) - 1
	outer := ctx.post(outerCol, 0).E
	if outerCol < 0 || outerCol >= ctx.Columns-1 || outer >= inner || inner-outer > 3*ctx.LocalFrame.EastPerColumn {
		return Strip{}, errors.New("unbounded west strip")
	}
	_, rn := ctx.local(Point{outer, crossN + halfSpan})
	_, rs := ctx.local(Point{outer, crossN - halfSpan})
	rMin, rMax := int(math.Floor(rn)), int(math.Ceil(rs))
	if rMin < 0 || rMax >= ctx.Rows || rMax-rMin > 100 {
		return Strip{}, errors.New("out-of-bounds strip span")
	}
	minN, maxN := ctx.post(outerCol, rMax).N, ctx.post(outerCol, rMin).N
	ns := []float64{minN, maxN}
	for r := rMin; r <= rMax; r++ {
		ns = addUnique(ns, ctx.post(outerCol, r).N)
	}
	for _, g := range []Grid{a, b} {
		for r := 0; r < g.Rows; r++ {
			p := g.post(0, r)
			if p.N > minN && p.N < maxN {
				ns = addUnique(ns, p.N)
			}
		}
	}
	sort.Float64s(ns)
	s := Strip{InnerEast: inner, OuterEast: outer}
	for _, n := range ns {
		inside, ok := nearHeight(a, b, Point{inner, n})
		outside, ok2 := ctx.height(Point{outer, n}, false)
		if !ok || !ok2 {
			return Strip{}, errors.New("unknown native boundary; no modeled extrapolation")
		}
		s.Rows = append(s.Rows, StripRow{n, inside, outside})
	}
	for i := 0; i < len(s.Rows)-1; i++ {
		v, ok := s.cell(i)
		if !ok || !finite(v) || v > threshold {
			return Strip{}, fmt.Errorf("modeled triangle exceeds grade ceiling: %.6f", v)
		}
		s.MaxGrade = math.Max(v, s.MaxGrade)
	}
	return s, nil
}

// Regional surface is only admitted west of the outer edge and inside the
// strip's north span where it connects; elsewhere, native near can remain
// available but unsupported side portals are refused. This is a corridor
// proof, not an assertion of a stitched entire regional world.
func modelHeight(s Strip, ctx, a, b Grid, p Point) (float64, string, bool) {
	if p.E >= s.InnerEast {
		z, ok := nearHeight(a, b, p)
		return z, "native-near", ok
	}
	if p.E <= s.OuterEast {
		z, ok := ctx.height(p, false)
		return z, "native-ctx", ok
	}
	z, ok := s.height(p)
	return z, "modeled-strip", ok
}

// Replan the near portion using the actual finer native grid rather than
// blindly replaying a coarser CTX path over HiRISE. The joined grid repeats
// no shared row and preserves every native post. The exact west seam point
// becomes the near goal; all regional route nodes west of it are preserved.
func replanNear(a, b Grid, r Route) ([]Point, int, error) {
	if a.Columns != b.Columns || a.Rows != b.Rows || a.Anchor != b.Anchor || distance(a.post(0, a.Rows-1), b.post(0, 0)) > 1e-6 {
		return nil, 0, errors.New("unjoined near grids")
	}
	values := append([]float32(nil), a.Values...)
	for c := 0; c < a.Columns; c++ {
		x, ok := a.at(c, a.Rows-1)
		y, ok2 := b.at(c, 0)
		if !ok || !ok2 || x != y {
			return nil, 0, errors.New("unjoined near posts")
		}
	}
	values = append(values, b.Values[b.Columns:]...)
	joined := Grid{a.Description, values}
	joined.Rows = a.Rows + b.Rows - 1
	start := Point{r.Nodes[0].East, r.Nodes[0].North}
	end := Point{r.Seam.East, r.Seam.North}
	cells, expanded, why := path(joined, start, end, maxGrade, maxExpanded)
	if why != "" {
		return nil, expanded, fmt.Errorf("native HiRISE approach: %s", why)
	}
	pts := []Point{start}
	for _, c := range cells {
		pts = append(pts, joined.center(c))
	}
	pts = append(pts, end)
	crossing := false
	for i := 1; i < len(r.Nodes); i++ {
		p := Point{r.Nodes[i].East, r.Nodes[i].North}
		if p.E < end.E {
			crossing = true
		}
		if crossing {
			pts = append(pts, p)
		}
	}
	if !crossing {
		return nil, expanded, errors.New("no west crossing")
	}
	return pts, expanded, nil
}
func auditTransition(ctx, a, b Grid, r Route) (TransitionReceipt, error) {
	if r.Status != "REGIONAL_CPU_ROUTE" || r.Seam == nil || len(r.Nodes) < 2 {
		return TransitionReceipt{}, errors.New("no regional route seam")
	}
	s, err := westStrip(ctx, a, b, r.Seam.North, 40, maxGrade)
	if err != nil {
		return TransitionReceipt{}, err
	}
	out := TransitionReceipt{Schema: "planetary.native-west-transition.v1", SourceSHA256: ctxSHA, NearLandingSHA256: a.SHA256, NearSouthSHA256: b.SHA256, RouteName: r.Name, StartClearanceM: r.StartClearanceM, Strip: s, Status: "MODELED_C0_ROUTE_CPU", Interpretation: "Two native triangle surfaces meet in a modeled strip; only strip interiors interpolated. Rendering/collision integration NOT_MEASURED. 30m/s is accelerated virtual sightseeing, not simulated rover physics."}
	// Midpoint AND endpoints on every strip edge segment: since every native
	// breakpoint is represented, the difference is piecewise linear and these
	// checks certify C0 across the entire seam, not just at the crossing.
	for i := 0; i < len(s.Rows)-1; i++ {
		lo, hi := s.Rows[i].North, s.Rows[i+1].North
		for _, n := range []float64{lo, (lo + hi) / 2, hi} {
			for _, edge := range []float64{s.InnerEast, s.OuterEast} {
				p := Point{edge, n}
				z, ok := s.height(p)
				var q float64
				var ok2 bool
				if edge == s.InnerEast {
					q, ok2 = nearHeight(a, b, p)
				} else {
					q, ok2 = ctx.height(p, false)
				}
				if !ok || !ok2 {
					return TransitionReceipt{}, errors.New("unknown seam midpoint")
				}
				out.MaxBoundaryResidualM = math.Max(out.MaxBoundaryResidualM, math.Abs(z-q))
			}
		}
	}
	if out.MaxBoundaryResidualM > 1e-7 {
		return TransitionReceipt{}, errors.New("C0 boundary residual")
	}
	// Numerically replay FULL route at <=0.5m. Native and modeled ground are
	// independently selected per point. Grade preflight rejects unsupported,
	// too-steep native near cells and any side exit within the strip.
	path, expanded, err := replanNear(a, b, r)
	if err != nil {
		return TransitionReceipt{}, err
	}
	out.RouteEN = path
	out.NearExpanded = expanded
	for i := 1; i < len(path); i++ {
		out.RouteDistanceM += distance(path[i-1], path[i])
	}
	var prevZ float64
	var prev Point
	hasPrev := false
	for i := 1; i < len(path); i++ {
		left, right := path[i-1], path[i]
		a0, b0 := left, right
		n := int(math.Ceil(distance(a0, b0) / .5))
		if n == 0 {
			continue
		}
		for j := 0; j <= n; j++ {
			t := float64(j) / float64(n)
			p := Point{a0.E + (b0.E-a0.E)*t, a0.N + (b0.N-a0.N)*t}
			z, mode, ok := modelHeight(s, ctx, a, b, p)
			if !ok {
				return TransitionReceipt{}, fmt.Errorf("unsupported path at %.3f/%.3f, %s", p.E, p.N, mode)
			}
			var g float64
			switch mode {
			case "native-near":
				out.NearSamples++
				var k bool
				g, k = a.grade(a.cell(p))
				if !k {
					g, k = b.grade(b.cell(p))
				}
				if !k {
					return TransitionReceipt{}, errors.New("unknown near grade")
				}
			case "native-ctx":
				out.RegionalSamples++
				g, _ = ctx.grade(ctx.cell(p))
			case "modeled-strip":
				out.ModeledSamples++
				idx, _, _, _ := s.section(p)
				g, _ = s.cell(idx)
			}
			if g > maxGrade+1e-8 {
				return TransitionReceipt{}, fmt.Errorf("route grade exceeds ceiling %.6f, %s", g, mode)
			}
			out.PreflightMaxGrade = math.Max(g, out.PreflightMaxGrade)
			if hasPrev {
				d := distance(prev, p)
				if d > 1e-8 {
					step := math.Abs(z - prevZ)
					out.MaxHeightStepM = math.Max(out.MaxHeightStepM, step)
					if step/d > maxGrade+1e-6 {
						return TransitionReceipt{}, fmt.Errorf("height discontinuity %.6f m on %.6f m", step, d)
					}
				}
			}
			hasPrev = true
			prev, prevZ = p, z
			out.SampleCount++
		}
	}
	if out.NearSamples == 0 || out.ModeledSamples == 0 || out.RegionalSamples == 0 {
		return TransitionReceipt{}, errors.New("route did not traverse all three surfaces")
	}
	return out, nil
}
func saveTransition(path string, ctx, a, b Grid, r Route) error {
	out, err := auditTransition(ctx, a, b, r)
	if err != nil {
		return err
	}
	raw, err := json.MarshalIndent(out, "", "  ")
	if err != nil {
		return err
	}
	f, err := os.OpenFile(path, os.O_CREATE|os.O_EXCL|os.O_WRONLY, 0600)
	if err != nil {
		return err
	}
	defer f.Close()
	if _, err = f.Write(append(raw, '\n')); err != nil {
		return err
	}
	fmt.Printf("TRANSITION %s: width=%.3fm, rows=%d, max grade %.4f, max boundary residue %.12fm, replay %d samples (%d near/%d modeled/%d CTX), max height step %.4fm\n", out.Status, out.Strip.InnerEast-out.Strip.OuterEast, len(out.Strip.Rows), out.PreflightMaxGrade, out.MaxBoundaryResidualM, out.SampleCount, out.NearSamples, out.ModeledSamples, out.RegionalSamples, out.MaxHeightStepM)
	return nil
}
