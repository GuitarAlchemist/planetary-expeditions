package main

import (
	"fmt"
	"math"
	"math/rand/v2"
	"sort"
)

// Stone is an ellipse: centre, half axes A >= B in metres, and the direction of
// the long axis in [0, pi) because 0 and 180 degrees are the same direction.
type Stone struct{ X, Y, A, B, Theta float64 }

// Config is fixed before any held-out result is seen. Distances are in metres.
type Config struct {
	ReliefRadius float64   // neighbourhood for slope and relative height
	Reaches      []float64 // candidate ranges of attraction or repulsion, disc edge to disc edge
	RMax, RBin   float64   // largest distance and bin width of the pair correlation
	MinStones    int       // fewest calibration stones; a ground class needs a tenth of it
	Seeds        int       // draws in each envelope
	Alpha        float64   // rejection level for one statistic in one region
}

// Model is a Gibbs point process. The conditional density of a stone at x is
//
//	exp(Base[class] + Slope*slope + Height*height + LogGamma*neighbours)
//
// and zero if its disc comes closer than Gap to another disc. The disc has
// radius A and encloses the ellipse, so separate discs mean separate stones.
type Model struct {
	Base                         map[uint8]float64 // log stones per square metre
	Slope, Height                float64
	LogGamma, Reach, Gap         float64 // LogGamma > 0 clusters, < 0 spaces out
	SizeMean, SizeHeight, SizeSD float64 // log A = SizeMean + SizeHeight*height + noise
	AMin, AMax                   float64
	RatioMean, RatioSD           float64 // B/A
	Turn, TurnSD                 float64 // of 2*(Theta - uphill direction), wrapped normal
	SlopeRange, HeightRange      [2]float64
	MetresPerSample              float64
	Stones                       int

	// regions is set only by Calibrate, so a judge can check for leakage.
	regions []Region
}

func maxDistance(c Config, aMax float64) float64 {
	return math.Max(math.Max(c.RMax, 2*c.ReliefRadius), c.Reaches[len(c.Reaches)-1]+2*aMax)
}

func clamp(v float64, r [2]float64) float64 { return math.Min(math.Max(v, r[0]), r[1]) }

func gapBetween(a, b Stone) float64 { return math.Hypot(a.X-b.X, a.Y-b.Y) - a.A - b.A }

// marks draws size and orientation for a stone centred on a known cell.
func (m *Model) marks(f *Relief, i int, x, y float64, rng *rand.Rand) Stone {
	mean := m.SizeMean + m.SizeHeight*clamp(f.height[i], m.HeightRange)
	a := math.Exp(mean + m.SizeSD*rng.NormFloat64())
	for k := 0; k < 50 && (a < m.AMin || a > m.AMax); k++ {
		a = math.Exp(mean + m.SizeSD*rng.NormFloat64())
	}
	a = clamp(a, [2]float64{m.AMin, m.AMax})
	q := clamp(m.RatioMean+m.RatioSD*rng.NormFloat64(), [2]float64{.2, 1})
	t := math.Mod(f.aspect[i]+(m.Turn+m.TurnSD*rng.NormFloat64())/2, math.Pi)
	if t < 0 {
		t += math.Pi
	}
	if t >= math.Pi { // rounding of a tiny negative angle
		t = 0
	}
	return Stone{x, y, a, a * q, t}
}

type sampler struct {
	m           *Model
	f           *Relief
	reg         Region
	stones      []Stone
	skipOverlap bool // only the no-overlap-check mutant in the tests sets this
}

// density is the conditional density of s given the other stones, 0 if impossible.
func (sm *sampler) density(s Stone, skip int) float64 {
	i := sm.f.cell(s.X, s.Y)
	if i < 0 || !sm.reg.inside(s.X, s.Y, s.A) {
		return 0
	}
	near := 0.0
	for j, o := range sm.stones {
		if j == skip {
			continue
		}
		d := gapBetween(s, o)
		if d < sm.m.Gap && !sm.skipOverlap {
			return 0
		}
		if d < sm.m.Reach {
			near++
		}
	}
	if !sm.f.discKnown(s.X, s.Y, s.A) {
		return 0
	}
	return sm.m.free(sm.f, i) * math.Exp(sm.m.LogGamma*near)
}

// free is the density on a cell with no neighbour.
func (m *Model) free(f *Relief, i int) float64 {
	return math.Exp(m.Base[f.class[i]] + m.Slope*clamp(f.slope[i], m.SlopeRange) +
		m.Height*clamp(f.height[i], m.HeightRange))
}

func (sm *sampler) propose(rng *rand.Rand) (Stone, bool) {
	x := sm.reg.X0 + rng.Float64()*(sm.reg.X1-sm.reg.X0)
	y := sm.reg.Y0 + rng.Float64()*(sm.reg.Y1-sm.reg.Y0)
	i := sm.f.cell(x, y)
	if i < 0 {
		return Stone{}, false
	}
	return sm.m.marks(sm.f, i, x, y, rng), true
}

func (sm *sampler) remove(i int) {
	last := len(sm.stones) - 1
	sm.stones[i] = sm.stones[last]
	sm.stones = sm.stones[:last]
}

// run draws from the model with a fixed amount of work, so it always ends.
// count 0 lets the model decide how many stones; otherwise count is a request
// and fewer stones come back when they do not fit.
func (sm *sampler) run(count int, rng *rand.Rand) {
	expected, top := 0.0, 0.0
	cell := sm.f.g.MetresPerSample * sm.f.g.MetresPerSample
	sm.f.each(sm.reg, func(i int) {
		d := sm.m.free(sm.f, i)
		expected += d * cell
		top = math.Max(top, d)
	})
	if count > 0 {
		for try := 0; try < 300*count && len(sm.stones) < count; try++ {
			if s, ok := sm.propose(rng); ok && rng.Float64()*top < sm.density(s, -1) {
				sm.stones = append(sm.stones, s)
			}
		}
		for k := 0; k < 30*len(sm.stones); k++ { // moves keep the count
			i := rng.IntN(len(sm.stones))
			if s, ok := sm.propose(rng); ok && rng.Float64()*sm.density(sm.stones[i], i) < sm.density(s, i) {
				sm.stones[i] = s
			}
		}
		return
	}
	// Birth and death steps. The marks are drawn from the model itself, so they
	// cancel in both acceptance ratios.
	area := sm.reg.area()
	for k := 0; k < 60*int(expected+10); k++ {
		n := float64(len(sm.stones))
		if rng.IntN(2) == 0 {
			if s, ok := sm.propose(rng); ok && rng.Float64()*(n+1) < sm.density(s, -1)*area {
				sm.stones = append(sm.stones, s)
			}
		} else if n > 0 {
			i := rng.IntN(len(sm.stones))
			if rng.Float64()*sm.density(sm.stones[i], i)*area < n {
				sm.remove(i)
			}
		}
	}
}

// supports abstains where the calibration cannot speak for this ground.
func (m *Model) supports(f *Relief, reg Region) error {
	if q := f.g.MetresPerSample / m.MetresPerSample; q < .8 || q > 1.25 {
		return Unknown{fmt.Sprintf("ground at %g m per sample, calibration at %g", f.g.MetresPerSample, m.MetresPerSample)}
	}
	cells, outside, bad := 0, 0, uint8(0)
	f.each(reg, func(i int) {
		cells++
		if _, ok := m.Base[f.class[i]]; !ok {
			bad = f.class[i]
		}
		if f.slope[i] != clamp(f.slope[i], m.SlopeRange) || f.height[i] != clamp(f.height[i], m.HeightRange) {
			outside++
		}
	})
	switch {
	case cells == 0:
		return Unknown{"no known ground in the region"}
	case bad != 0:
		return Unknown{fmt.Sprintf("ground class %d was not calibrated", bad)}
	case outside*20 > cells:
		return Unknown{fmt.Sprintf("%d of %d cells have relief outside the calibrated range", outside, cells)}
	}
	return nil
}

// Result is a set of hypothetical stones. Short says how many requested stones did not fit.
type Result struct {
	Stones []Stone
	Short  int
}

// Generate places hypothetical stones. The same seed gives the same stones.
func Generate(m *Model, f *Relief, reg Region, count int, seed uint64) (Result, error) {
	if err := m.supports(f, reg); err != nil {
		return Result{}, err
	}
	if count < 0 {
		return Result{}, Unknown{"negative stone count"}
	}
	sm := &sampler{m: m, f: f, reg: reg}
	sm.run(count, rand.New(rand.NewPCG(seed, 1)))
	if err := validate(f, reg, sm.stones, m.Gap); err != nil {
		return Result{}, err
	}
	return Result{sm.stones, max(0, count-len(sm.stones))}, nil
}

// validate is the independent check for impossible placements.
func validate(f *Relief, reg Region, stones []Stone, gap float64) error {
	if !(gap >= 0) || math.IsInf(gap, 0) {
		return fmt.Errorf("invalid minimum gap %g", gap)
	}
	for i, s := range stones {
		for _, v := range []float64{s.X, s.Y, s.A, s.B, s.Theta} {
			if math.IsNaN(v) || math.IsInf(v, 0) {
				return fmt.Errorf("stone %d has a nonfinite mark", i)
			}
		}
		if !(s.A >= s.B && s.B > 0 && s.Theta >= 0 && s.Theta < math.Pi) {
			return fmt.Errorf("stone %d has invalid axes or orientation", i)
		}
		if !reg.inside(s.X, s.Y, s.A) || !f.discKnown(s.X, s.Y, s.A) {
			return fmt.Errorf("stone %d leaves the region or touches UNKNOWN ground", i)
		}
		for j := range stones[:i] {
			o := stones[j]
			if math.Hypot(s.X-o.X, s.Y-o.Y)-s.A-o.A < gap {
				return fmt.Errorf("stones %d and %d overlap or violate the minimum gap", j, i)
			}
		}
	}
	return nil
}

// Calibrate fits the model on the given regions only.
func Calibrate(f *Relief, all []Stone, regions []Region, cfg Config) (*Model, error) {
	return calibrate(f, all, regions, cfg, true)
}

// calibrate can leave relief out of the density; only a mutant test asks for that.
func calibrate(f *Relief, all []Stone, regions []Region, cfg Config, useRelief bool) (*Model, error) {
	m := &Model{Base: map[uint8]float64{}, MetresPerSample: f.g.MetresPerSample, AMin: math.Inf(1),
		regions: append([]Region(nil), regions...)}
	groups := make([][]Stone, len(regions))
	perClass, area := map[uint8]int{}, 0.0
	astray := 0
	var cells []int
	var flat []Stone
	for k, r := range regions {
		area += r.area()
		for _, s := range all {
			if !r.inside(s.X, s.Y, 0) {
				continue
			}
			i := f.cell(s.X, s.Y)
			if i < 0 {
				astray++
				m.Stones++
				continue
			}
			groups[k] = append(groups[k], s)
			flat, cells = append(flat, s), append(cells, i)
			perClass[f.class[i]]++
			m.AMin, m.AMax = math.Min(m.AMin, s.A), math.Max(m.AMax, s.A)
		}
	}
	m.Stones += len(flat)
	if m.Stones < cfg.MinStones || m.Stones < 10 {
		return nil, Unknown{fmt.Sprintf("%d calibration stones, at least %d needed", m.Stones, cfg.MinStones)}
	}
	if astray > 0 {
		return nil, Unknown{fmt.Sprintf("%d calibration stones lie on UNKNOWN ground", astray)}
	}
	if m.AMin < f.g.MetresPerSample {
		return nil, Unknown{"the smallest stones are under two samples wide"}
	}
	for _, r := range regions {
		if side := math.Min(r.X1-r.X0, r.Y1-r.Y0); side < 4*maxDistance(cfg, m.AMax) {
			return nil, Unknown{fmt.Sprintf("a calibration region is %.2f m wide, under four times the largest distance used", side)}
		}
	}

	// Marks: least squares for log size, axial mean for the orientation.
	n := float64(m.Stones)
	var su, sh, suh, shh, sq, sqq, co, si float64
	for k, s := range flat {
		u, h, q, t := math.Log(s.A), f.height[cells[k]], s.B/s.A, 2*(s.Theta-f.aspect[cells[k]])
		su, sh, suh, shh = su+u, sh+h, suh+u*h, shh+h*h
		sq, sqq, co, si = sq+q, sqq+q*q, co+math.Cos(t), si+math.Sin(t)
	}
	if v := shh - sh*sh/n; v > 0 {
		m.SizeHeight = (suh - su*sh/n) / v
	}
	m.SizeMean = (su - m.SizeHeight*sh) / n
	for k, s := range flat {
		e := math.Log(s.A) - m.SizeMean - m.SizeHeight*f.height[cells[k]]
		m.SizeSD += e * e / (n - 2)
	}
	m.SizeSD = math.Sqrt(m.SizeSD)
	m.RatioMean = sq / n
	m.RatioSD = math.Sqrt(math.Max(0, sqq/n-m.RatioMean*m.RatioMean))
	m.Turn, m.TurnSD = math.Atan2(si, co), math.Sqrt(-2*math.Log(math.Hypot(si, co)/n))

	// The relief range is that of the ground, not only of the stones on it.
	m.SlopeRange = [2]float64{math.Inf(1), math.Inf(-1)}
	m.HeightRange = m.SlopeRange
	classes := map[uint8]bool{}
	for _, r := range regions {
		f.each(r, func(i int) {
			classes[f.class[i]] = true
			m.SlopeRange = [2]float64{math.Min(m.SlopeRange[0], f.slope[i]), math.Max(m.SlopeRange[1], f.slope[i])}
			m.HeightRange = [2]float64{math.Min(m.HeightRange[0], f.height[i]), math.Max(m.HeightRange[1], f.height[i])}
		})
	}
	var order []uint8 // classes with too few stones stay out: the model abstains there
	for c := range classes {
		if perClass[c]*10 >= cfg.MinStones {
			order = append(order, c)
		}
	}
	sort.Slice(order, func(a, b int) bool { return order[a] < order[b] })
	if len(order) == 0 {
		return nil, Unknown{"no ground class has enough stones"}
	}

	// The smallest gap seen is above the true limit; the second one says by how much.
	g1, g2 := math.Inf(1), math.Inf(1)
	for _, g := range groups {
		for i := range g {
			for j := 0; j < i; j++ {
				if d := gapBetween(g[i], g[j]); d < g1 {
					g1, g2 = d, g1
				} else if d < g2 {
					g2 = d
				}
			}
		}
	}
	if g1 < 0 {
		return nil, Unknown{"calibration stones overlap as discs, so discs are the wrong shape for them"}
	}
	m.Gap = math.Max(0, 2*g1-g2)

	// Density: logistic regression of real stones against dummy points whose
	// density is known. Its odds are the conditional density above. Points near
	// a region edge are left out because their neighbours outside are not seen.
	reachMax := cfg.Reaches[len(cfg.Reaches)-1]
	rho := 10 * n / area
	rng := rand.New(rand.NewPCG(20261224, 2)) // fixed: calibration is deterministic
	type point struct {
		cell int
		size float64 // log size against the first estimate, in standard deviations
		real bool
		gaps []float64
	}
	var pts []point
	for k, r := range regions {
		add := func(s Stone, self int) {
			i := f.cell(s.X, s.Y)
			if i < 0 || !r.inside(s.X, s.Y, reachMax+2*m.AMax) || perClass[f.class[i]]*10 < cfg.MinStones {
				return
			}
			p := point{cell: i, real: self >= 0,
				size: (math.Log(s.A) - m.SizeMean - m.SizeHeight*f.height[i]) / m.SizeSD}
			for j, o := range groups[k] {
				if j == self {
					continue
				}
				d := gapBetween(s, o)
				if d < m.Gap {
					return // impossible place: density 0 tells nothing about the rest
				}
				if d < reachMax {
					p.gaps = append(p.gaps, d)
				}
			}
			if self < 0 && !f.discKnown(s.X, s.Y, s.A) {
				return
			}
			pts = append(pts, p)
		}
		for j, s := range groups[k] {
			add(s, j)
		}
		for d := 0; d < int(rho*r.area()); d++ {
			x, y := r.X0+rng.Float64()*(r.X1-r.X0), r.Y0+rng.Float64()*(r.Y1-r.Y0)
			if i := f.cell(x, y); i >= 0 {
				add(m.marks(f, i, x, y, rng), -1)
			}
		}
	}
	var tilt []float64
	best := math.Inf(-1)
	for _, reach := range cfg.Reaches {
		X, y := make([][]float64, len(pts)), make([]bool, len(pts))
		for k, p := range pts {
			row := make([]float64, 0, len(order)+6)
			for _, c := range order {
				row = append(row, indicator(f.class[p.cell] == c))
			}
			near := 0.0
			for _, d := range p.gaps {
				near += indicator(d < reach)
			}
			row = append(row, near)
			if useRelief {
				row = append(row, f.slope[p.cell], f.height[p.cell])
			}
			row = append(row, p.size, p.size*f.height[p.cell], p.size*p.size)
			X[k], y[k] = row, p.real
		}
		b, like, ok := logistic(X, y, -math.Log(rho), len(order))
		if !ok || like <= best {
			continue
		}
		best, m.Reach = like, reach
		tilt = b[len(b)-3:]
		for k, c := range order {
			m.Base[c] = b[k]
		}
		m.LogGamma = b[len(order)]
		if useRelief {
			m.Slope, m.Height = b[len(order)+1], b[len(order)+2]
		}
	}
	if math.IsInf(best, -1) {
		return nil, Unknown{"the density fit did not converge"}
	}
	// Large stones find room less often, so the sizes seen are not the sizes drawn.
	// The size terms of the fit measure that: they tilt the first normal estimate
	// into another normal, whose changed total goes back into the density.
	precision := 1 - 2*tilt[2]
	if !(precision > 0) {
		return nil, Unknown{"the size fit has no finite spread"}
	}
	for c := range m.Base {
		m.Base[c] += tilt[0]*tilt[0]/(2*precision) - math.Log(precision)/2
	}
	if useRelief {
		m.Height += tilt[0] * tilt[1] / precision
	}
	m.SizeMean += m.SizeSD * tilt[0] / precision
	m.SizeHeight += m.SizeSD * tilt[1] / precision
	m.SizeSD /= math.Sqrt(precision)
	return m, nil
}

func indicator(b bool) float64 {
	if b {
		return 1
	}
	return 0
}

// logistic fits log odds = offset + X*b with Newton steps and returns the log
// likelihood. The first classes columns are class indicators; they start at the
// level that gives the odds of real to dummy points, one to ten. A step that
// lowers the likelihood is halved, because a plain Newton step can overshoot.
func logistic(X [][]float64, y []bool, offset float64, classes int) (b []float64, like float64, ok bool) {
	p := len(X[0])
	b = make([]float64, p)
	for i := 0; i < classes; i++ {
		b[i] = -offset - math.Log(10)
	}
	odds := func(x, b []float64) float64 {
		eta := offset
		for i := range x {
			eta += x[i] * b[i]
		}
		return eta
	}
	likelihood := func(b []float64) float64 {
		sum := 0.0
		for k, x := range X {
			eta := odds(x, b)
			sum += indicator(y[k])*eta - math.Max(eta, 0) - math.Log1p(math.Exp(-math.Abs(eta)))
		}
		return sum
	}
	like = likelihood(b)
	for step := 0; step < 50; step++ {
		A := make([][]float64, p) // Hessian with the gradient as last column
		for i := range A {
			A[i] = make([]float64, p+1)
		}
		for k, x := range X {
			mu := 1 / (1 + math.Exp(-odds(x, b)))
			e := indicator(y[k]) - mu
			for i := range x {
				A[i][p] += x[i] * e
				for j := range x {
					A[i][j] += x[i] * x[j] * mu * (1 - mu)
				}
			}
		}
		d, solved := solve(A)
		if !solved {
			return nil, 0, false
		}
		size, next, value := 0.0, make([]float64, p), 0.0
		for half := 0; half < 30; half++ {
			size = 0
			for i := range b {
				next[i] = b[i] + d[i]
				size = math.Max(size, math.Abs(d[i]))
				d[i] /= 2
			}
			if value = likelihood(next); value >= like-1e-9 {
				break
			}
		}
		if !(value >= like-1e-9) {
			return nil, 0, false
		}
		b, like = next, value
		if size < 1e-6 {
			return b, like, true
		}
	}
	return nil, 0, false
}

// solve is Gaussian elimination with row pivoting on an augmented matrix.
func solve(A [][]float64) ([]float64, bool) {
	n := len(A)
	for c := 0; c < n; c++ {
		p := c
		for r := c; r < n; r++ {
			if math.Abs(A[r][c]) > math.Abs(A[p][c]) {
				p = r
			}
		}
		A[c], A[p] = A[p], A[c]
		if math.Abs(A[c][c]) < 1e-12 {
			return nil, false
		}
		for r := 0; r < n; r++ {
			if r != c {
				q := A[r][c] / A[c][c]
				for k := c; k <= n; k++ {
					A[r][k] -= q * A[c][k]
				}
			}
		}
	}
	x := make([]float64, n)
	for i := range x {
		x[i] = A[i][n] / A[i][i]
	}
	return x, true
}
