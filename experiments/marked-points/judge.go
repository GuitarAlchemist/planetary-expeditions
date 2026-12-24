package main

import (
	"fmt"
	"math"
	"math/rand/v2"
	"runtime"
	"sort"
	"sync"
)

// Row holds one statistic: how extreme the observed stones are among the draws
// of the model and of each baseline. A small p means the draws do not look like them.
type Row struct {
	Stat                    string
	Spatial                 bool
	Model, Poisson, Shuffle float64
}

type Report struct {
	Observed      int
	ExpectedCount float64 // mean over the model draws, also used by the Poisson baseline
	Rows          []Row
	Alpha         float64
}

// Passes is true if the model is not rejected on any statistic.
func (r Report) Passes() bool {
	for _, w := range r.Rows {
		if w.Model <= r.Alpha {
			return false
		}
	}
	return true
}

// Rejected lists the spatial statistics that tell a column apart from the observed stones.
func (r Report) Rejected(column func(Row) float64) (names []string) {
	for _, w := range r.Rows {
		if w.Spatial && column(w) <= r.Alpha {
			names = append(names, w.Stat)
		}
	}
	return names
}

type window struct {
	f     *Relief
	reg   Region
	cfg   Config
	m     *Model
	share []float64 // chance that two uniform points of the window fall in each distance bin
}

// newWindow measures the known part of the region against itself shifted by every
// lag (its set covariance, averaged over directions). Dividing by it corrects the
// pair correlation for edges and for UNKNOWN holes (translation-type correction).
func newWindow(f *Relief, reg Region, cfg Config, m *Model) *window {
	w := &window{f, reg, cfg, m, make([]float64, int(math.Round(cfg.RMax/cfg.RBin)))}
	known := make([]bool, len(f.class))
	area := 0.0
	f.each(reg, func(i int) { known[i] = true; area++ })
	step := f.g.MetresPerSample
	k := int(cfg.RMax / step)
	for dr := -k; dr <= k; dr++ {
		for dc := -k; dc <= k; dc++ {
			both := 0.0
			for r := max(0, -dr); r < min(f.g.Rows, f.g.Rows-dr); r++ {
				for c := max(0, -dc); c < min(f.g.Cols, f.g.Cols-dc); c++ {
					i := r*f.g.Cols + c
					if known[i] && known[i+dr*f.g.Cols+dc] {
						both++
					}
				}
			}
			// Spread the lag cell over 8 x 8 points so narrow bins get a fair share.
			for q := 0; q < 64; q++ {
				d := step * math.Hypot(float64(dc)+(float64(q%8)-3.5)/8, float64(dr)+(float64(q/8)-3.5)/8)
				if b := int(d / cfg.RBin); b < len(w.share) {
					w.share[b] += both / 64 / (area * area)
				}
			}
		}
	}
	return w
}

var statNames = []struct {
	name    string
	spatial bool
}{{"count", false}, {"size", false}, {"orientation", false},
	{"pair correlation", true}, {"nearest neighbour", true}, {"relief at stones", true}, {"marks against relief", true}}

// curves returns one vector per entry of statNames.
func (w *window) curves(st []Stone) [][]float64 {
	n := math.Max(1, float64(len(st)))
	size, turn := make([]float64, 10), make([]float64, 8)
	pair, near := make([]float64, len(w.share)), make([]float64, 12)
	var slope, height, sizeH, along, meanU float64
	for _, s := range st {
		meanU += math.Log(s.A) / n
	}
	for i, s := range st {
		for k := range size { // cumulative, evenly spaced in log size
			q := (float64(k) + .5) / float64(len(size))
			size[k] += indicator(math.Log(s.A) <= math.Log(w.m.AMin)*(1-q)+math.Log(w.m.AMax)*q) / n
		}
		turn[int(s.Theta/math.Pi*8)%8] += 1 / n
		nearest := math.Inf(1)
		for j, o := range st {
			if j == i {
				continue
			}
			d := math.Hypot(s.X-o.X, s.Y-o.Y)
			nearest = math.Min(nearest, d)
			if b := int(d / w.cfg.RBin); b < len(pair) && w.share[b] > 0 {
				pair[b] += 1 / (n * math.Max(1, n-1) * w.share[b])
			}
		}
		for k := range near { // cumulative up to half of RMax
			near[k] += indicator(nearest <= w.cfg.RMax/2*float64(k+1)/float64(len(near))) / n
		}
		c := w.f.cell(s.X, s.Y)
		slope, height = slope+w.f.slope[c]/n, height+w.f.height[c]/n
		sizeH += (math.Log(s.A) - meanU) * w.f.height[c] / n
		along += math.Cos(2*(s.Theta-w.f.aspect[c])-w.m.Turn) / n
	}
	return [][]float64{{float64(len(st))}, size, turn, pair, near, {slope, height}, {sizeH, along}}
}

// envelope returns, per statistic, the rank p-value of the observed curve among
// the draws. Each curve is reduced to its largest standardised deviation, with
// the mean and spread taken over draws and observation alike, so that all of
// them are treated the same way.
func envelope(observed [][]float64, draws [][][]float64) []float64 {
	p := make([]float64, len(observed))
	for s := range observed {
		all := [][]float64{observed[s]}
		for _, d := range draws {
			all = append(all, d[s])
		}
		worst := make([]float64, len(all))
		for b := range observed[s] {
			mean, sq := 0.0, 0.0
			for _, c := range all {
				mean += c[b] / float64(len(all))
			}
			for _, c := range all {
				sq += (c[b] - mean) * (c[b] - mean) / float64(len(all))
			}
			if sd := math.Sqrt(sq); sd > 1e-12 {
				for k, c := range all {
					worst[k] = math.Max(worst[k], math.Abs(c[b]-mean)/sd)
				}
			}
		}
		for _, v := range worst {
			p[s] += indicator(v >= worst[0]) / float64(len(all))
		}
	}
	return p
}

// poisson ignores relief and other stones: a Poisson number of uniform centres
// on known ground, marks from the model. Overlaps are allowed.
func (w *window) poisson(mean float64, rng *rand.Rand) []Stone {
	n := 0
	for t := rng.ExpFloat64(); t < mean; t += rng.ExpFloat64() {
		n++
	}
	sm := &sampler{m: w.m, f: w.f, reg: w.reg}
	for try := 0; try < 100*n && len(sm.stones) < n; try++ {
		if s, ok := sm.propose(rng); ok {
			sm.stones = append(sm.stones, s)
		}
	}
	return sm.stones
}

// shuffle keeps every stone with its size and orientation and only moves it, to
// a uniform place that is legal: no overlap, no UNKNOWN ground. That is harder
// to tell apart than a shuffle that allows overlaps. Large stones go first
// because they are the hardest to fit.
func (w *window) shuffle(st []Stone, rng *rand.Rand) ([]Stone, bool) {
	out := append([]Stone(nil), st...)
	sort.SliceStable(out, func(a, b int) bool { return out[a].A > out[b].A })
	for i := range out {
		placed := false
		for try := 0; try < 2000 && !placed; try++ {
			out[i].X = w.reg.X0 + rng.Float64()*(w.reg.X1-w.reg.X0)
			out[i].Y = w.reg.Y0 + rng.Float64()*(w.reg.Y1-w.reg.Y0)
			placed = w.reg.inside(out[i].X, out[i].Y, out[i].A) && w.f.discKnown(out[i].X, out[i].Y, out[i].A)
			for j := 0; j < i && placed; j++ {
				placed = gapBetween(out[i], out[j]) >= 0
			}
		}
		if !placed {
			return nil, false
		}
	}
	return out, true
}

// draw runs one generator over the fixed seeds, in parallel, and returns the
// curves and the mean count. The result does not depend on the scheduling.
func (w *window) draw(generate func(seed uint64) ([]Stone, error)) ([][][]float64, float64, error) {
	n := w.cfg.Seeds
	out, counts, errs := make([][][]float64, n), make([]int, n), make([]error, n)
	var wg sync.WaitGroup
	slots := make(chan struct{}, runtime.NumCPU())
	for k := range out {
		wg.Add(1)
		go func() {
			defer wg.Done()
			slots <- struct{}{}
			defer func() { <-slots }()
			st, err := generate(uint64(k) + 1000) // fixed seeds 1000, 1001, ...
			out[k], counts[k], errs[k] = w.curves(st), len(st), err
		}()
	}
	wg.Wait()
	total := 0
	for k, c := range counts {
		if errs[k] != nil {
			return nil, 0, errs[k]
		}
		total += c
	}
	return out, float64(total) / float64(n), nil
}

// Judge compares the model and both baselines with observed stones in a region
// the calibration never saw. It refuses if the regions are too close.
func Judge(m *Model, f *Relief, all []Stone, reg Region, cfg Config) (Report, error) {
	need := maxDistance(cfg, m.AMax)
	if len(m.regions) == 0 {
		return Report{}, Unknown{"the model does not say where it was calibrated"}
	}
	for _, r := range m.regions {
		if d := r.distance(reg); d < need {
			return Report{}, fmt.Errorf("REFUSED, leakage: calibration ground is %.2f m from the held-out region, %.2f m needed", d, need)
		}
	}
	if err := m.supports(f, reg); err != nil {
		return Report{}, err
	}
	var obs []Stone
	for _, s := range all {
		if reg.inside(s.X, s.Y, s.A) && f.cell(s.X, s.Y) >= 0 {
			if s.A < m.AMin/1.5 || s.A > m.AMax*1.5 {
				return Report{}, Unknown{fmt.Sprintf("a held-out stone of half length %.3f m is outside the calibrated sizes", s.A)}
			}
			obs = append(obs, s)
		}
	}
	if len(obs) < 30 {
		return Report{}, Unknown{fmt.Sprintf("%d held-out stones, at least 30 needed", len(obs))}
	}
	w := newWindow(f, reg, cfg, m)
	model, mean, err := w.draw(func(seed uint64) ([]Stone, error) {
		r, err := Generate(m, f, reg, 0, seed)
		if err == nil {
			err = validate(f, reg, r.Stones)
		}
		return r.Stones, err
	})
	if err != nil {
		return Report{}, err
	}
	pois, _, _ := w.draw(func(seed uint64) ([]Stone, error) {
		return w.poisson(mean, rand.New(rand.NewPCG(seed, 3))), nil
	})
	shuf, _, err := w.draw(func(seed uint64) ([]Stone, error) {
		st, ok := w.shuffle(obs, rand.New(rand.NewPCG(seed, 4)))
		if !ok {
			return nil, Unknown{"the shuffled baseline cannot place every stone"}
		}
		return st, nil
	})
	if err != nil {
		return Report{}, err
	}
	o := w.curves(obs)
	a, b, c := envelope(o, model), envelope(o, pois), envelope(o, shuf)
	rep := Report{Observed: len(obs), ExpectedCount: mean, Alpha: cfg.Alpha}
	for i, s := range statNames {
		rep.Rows = append(rep.Rows, Row{s.name, s.spatial, a[i], b[i], c[i]})
	}
	return rep, nil
}
