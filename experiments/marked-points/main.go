// Command marked-points places hypothetical stones on ground and judges the
// placement on regions the calibration never saw. See README.md.
package main

import (
	"encoding/binary"
	"encoding/json"
	"errors"
	"flag"
	"fmt"
	"math"
	"math/rand/v2"
	"os"
	"path/filepath"
)

// syntheticConfig and the regions below were fixed before the first held-out result.
var syntheticConfig = Config{ReliefRadius: .4, Reaches: []float64{.05, .075, .1, .125, .15, .2},
	RMax: 1, RBin: .05, MinStones: 100, Seeds: 399,
	Alpha: .05 / (2 * 7)} // 5 % shared by 2 regions x 7 statistics

var calibrationRegions = []Region{{0, 0, 5.5, 12}, {5.5, 0, 11, 12}}
var heldOutRegions = []Region{{12.5, 0, 20, 5.4}, {12.5, 6.6, 20, 12}}

// syntheticTruth is the known process behind the synthetic stones.
func syntheticTruth() *Model {
	return &Model{Base: map[uint8]float64{1: math.Log(5), 2: math.Log(2)}, Slope: 4, Height: 30,
		LogGamma: math.Log(1.6), Reach: .1, Gap: .02, SizeMean: math.Log(.07), SizeHeight: 6, SizeSD: .3,
		AMin: .03, AMax: .2, RatioMean: .7, RatioSD: .1, Turn: math.Pi / 2, TurnSD: .9,
		SlopeRange: [2]float64{0, 9}, HeightRange: [2]float64{-9, 9}, MetresPerSample: .025}
}

// syntheticGround is a sum of waves, 20 x 12 m, with two classes and UNKNOWN holes.
func syntheticGround(seed uint64) *Ground {
	g := &Ground{Cols: 800, Rows: 480, MetresPerSample: .025}
	rng := rand.New(rand.NewPCG(seed, 5))
	var wave [24][4]float64
	for i := range wave {
		length, turn := 1.2+4*rng.Float64(), 2*math.Pi*rng.Float64()
		k := 2 * math.Pi / length
		wave[i] = [4]float64{k * math.Cos(turn), k * math.Sin(turn), 2 * math.Pi * rng.Float64(), .008 * length}
	}
	for r := 0; r < g.Rows; r++ {
		for c := 0; c < g.Cols; c++ {
			x, y, z := (float64(c)+.5)*g.MetresPerSample, (float64(r)+.5)*g.MetresPerSample, 0.0
			for _, w := range wave {
				z += w[3] * math.Sin(w[0]*x+w[1]*y+w[2])
			}
			class := uint8(1)
			if math.Sin(x*1.3+1)+math.Sin(y*1.7) > .5 {
				class = 2
			}
			if math.Hypot(math.Mod(x, 5)-2.5, math.Mod(y, 4)-1.2) < .35 {
				class, z = 0, math.NaN()
			}
			g.Z, g.Class = append(g.Z, z), append(g.Class, class)
		}
	}
	return g
}

func syntheticStones(f *Relief, seed uint64) []Stone {
	g := f.g
	sm := &sampler{m: syntheticTruth(), f: f,
		reg: Region{0, 0, float64(g.Cols) * g.MetresPerSample, float64(g.Rows) * g.MetresPerSample}}
	sm.run(0, rand.New(rand.NewPCG(seed, 6)))
	return sm.stones
}

// readMask reads the local 1 mm mask. Each group of touching raised cells
// becomes one ellipse with the same second moments. "Raised" is a shape rule,
// not mapped geology.
func readMask(path string) (*Ground, []Stone, error) {
	b, err := os.ReadFile(path)
	if err != nil {
		return nil, nil, err
	}
	if len(b) < 8 {
		return nil, nil, errors.New("mask is too short")
	}
	g := &Ground{Cols: int(int32(binary.LittleEndian.Uint32(b))), Rows: int(int32(binary.LittleEndian.Uint32(b[4:]))), MetresPerSample: .001}
	// Use the byte count to bound multiplication before allocating the grid.
	if g.Cols < 2 || g.Rows < 2 || (len(b)-8)%14 != 0 || g.Cols > (len(b)-8)/14/g.Rows || g.Cols*g.Rows != (len(b)-8)/14 {
		return nil, nil, fmt.Errorf("mask size does not match %d x %d cells", g.Cols, g.Rows)
	}
	n := g.Cols * g.Rows
	if err := checkMaskMetric(b, g.Cols, g.Rows); err != nil {
		return nil, nil, err
	}
	g.Z, g.Class = make([]float64, n), make([]uint8, n)
	raised := make([]bool, n)
	for i := range g.Z {
		c := b[8+14*i:]
		g.Z[i] = float64(math.Float32frombits(binary.LittleEndian.Uint32(c[8:])))
		if c[12] != 0 && c[13] == 1 && !math.IsNaN(g.Z[i]) && !math.IsInf(g.Z[i], 0) {
			g.Class[i] = 1
		}
		raised[i] = c[12] == 2 && g.Class[i] != 0
	}
	var stones []Stone
	for start := range raised {
		if !raised[start] {
			continue
		}
		raised[start] = false
		todo := []int{start}
		for k := 0; k < len(todo); k++ {
			i := todo[k]
			c := i % g.Cols
			for _, j := range []int{i - 1, i + 1, i - g.Cols, i + g.Cols} {
				if j >= 0 && j < n && (j/g.Cols == i/g.Cols || j%g.Cols == c) && raised[j] {
					raised[j] = false
					todo = append(todo, j)
				}
			}
		}
		if len(todo) < 25 { // under about 5 mm: noise, not a stone
			continue
		}
		var mx, my, xx, yy, xy float64
		q := float64(len(todo))
		for _, i := range todo {
			mx, my = mx+(float64(i%g.Cols)+.5)/q, my+(float64(i/g.Cols)+.5)/q
		}
		for _, i := range todo {
			dx, dy := float64(i%g.Cols)+.5-mx, float64(i/g.Cols)+.5-my
			xx, yy, xy = xx+dx*dx/q, yy+dy*dy/q, xy+dx*dy/q
		}
		mid, half := (xx+yy)/2, math.Hypot((xx-yy)/2, xy)
		t := math.Mod(math.Atan2(2*xy, xx-yy)/2+math.Pi, math.Pi)
		stones = append(stones, Stone{mx * .001, my * .001, 2 * math.Sqrt(mid+half) * .001, 2 * math.Sqrt(math.Max(0, mid-half)) * .001, t})
	}
	return g, stones, nil
}

// Measurements in metres and circular exclusion areas assume a finite,
// regular orthogonal 1 mm grid. Verify that assumption, not just edge lengths.
func checkMaskMetric(b []byte, w, h int) error {
	const tolMM = .01
	type point struct{ x, y float64 }
	at := func(i int) point {
		p := b[8+14*i:]
		return point{1000 * float64(math.Float32frombits(binary.LittleEndian.Uint32(p))), 1000 * float64(math.Float32frombits(binary.LittleEndian.Uint32(p[4:])))}
	}
	finite := func(p point) bool {
		return !math.IsNaN(p.x) && !math.IsNaN(p.y) && !math.IsInf(p.x, 0) && !math.IsInf(p.y, 0)
	}
	edge := func(i, j int) point { a, b := at(i), at(j); return point{b.x - a.x, b.y - a.y} }
	dx, dy := edge(0, 1), edge(0, w)
	if !finite(at(0)) || !finite(at(1)) || !finite(at(w)) ||
		math.Abs(math.Hypot(dx.x, dx.y)-1) > tolMM || math.Abs(math.Hypot(dy.x, dy.y)-1) > tolMM ||
		math.Abs(dx.x*dy.x+dx.y*dy.y) > tolMM {
		return errors.New("mask basis is not finite, orthogonal and 1 mm")
	}
	for i := 0; i < w*h; i++ {
		if !finite(at(i)) {
			return fmt.Errorf("mask cell %d has a nonfinite coordinate", i)
		}
		for _, j := range []int{i + 1, i + w} {
			if j >= w*h || (j == i+1 && j%w == 0) {
				continue
			}
			actual, expected := edge(i, j), dx
			if j == i+w {
				expected = dy
			}
			if !finite(at(j)) || math.Hypot(actual.x-expected.x, actual.y-expected.y) > tolMM {
				return fmt.Errorf("mask cells %d and %d do not follow the grid basis", i, j)
			}
		}
	}
	return nil
}

func realPatch(path string) error {
	g, stones, err := readMask(path)
	if err != nil {
		return err
	}
	w, h := float64(g.Cols)*.001, float64(g.Rows)*.001
	fmt.Printf("measured patch %.3f x %.3f m, %d raised places of 25 cells or more (a shape rule, not mapped geology)\n", w, h, len(stones))
	cfg := Config{ReliefRadius: .02, Reaches: []float64{.005, .01, .02}, RMax: .05, RBin: .005, MinStones: 100, Seeds: 399, Alpha: .05 / 7}
	f, err := newRelief(g, cfg.ReliefRadius)
	if err == nil {
		// Half of the patch, so that the other half stays held out.
		_, err = Calibrate(f, stones, []Region{{0, 0, w, h / 2}}, cfg)
	}
	if err != nil {
		fmt.Println(err)
		return nil
	}
	fmt.Println("calibrated on half of the patch; not judged")
	return nil
}

func run() error {
	mask := flag.String("mask", "", "local mask.bin of a measured patch, instead of the synthetic ground")
	out := flag.String("out", "", "folder for the generated stones and the report (keep it under artifacts/)")
	seed := flag.Uint64("seed", 1, "seed of the generated stones")
	ground := flag.Uint64("ground", 2, "seed of the synthetic ground and of its known process")
	flag.Parse()
	if *mask != "" {
		return realPatch(*mask)
	}
	f, err := newRelief(syntheticGround(*ground), syntheticConfig.ReliefRadius)
	if err != nil {
		return err
	}
	stones := syntheticStones(f, *ground)
	m, err := Calibrate(f, stones, calibrationRegions, syntheticConfig)
	if err != nil {
		return err
	}
	if *out != "" {
		if err := prepareResultDirectory(*out); err != nil {
			return err
		}
	}
	fmt.Printf("synthetic ground, known process; calibrated on %d stones\n", m.Stones)
	for k, reg := range heldOutRegions {
		rep, err := Judge(m, f, stones, reg, syntheticConfig)
		if err != nil {
			return err
		}
		fmt.Print(rep)
		if *out == "" {
			continue
		}
		res, err := Generate(m, f, reg, 0, *seed)
		if err != nil {
			return err
		}
		b, err := json.MarshalIndent(map[string]any{"status": "hypothetical", "ground": "synthetic", "groundSeed": *ground, "seed": *seed,
			"region": reg, "stones": res.Stones, "judgement": rep}, "", " ")
		if err != nil {
			return err
		}
		if err := writeNewResult(filepath.Join(*out, fmt.Sprintf("heldout-%d.json", k+1)), b); err != nil {
			return err
		}
	}
	return nil
}

// Never reuse a run directory or overwrite an earlier receipt.
func prepareResultDirectory(path string) error {
	if err := os.MkdirAll(filepath.Dir(path), 0o755); err != nil {
		return err
	}
	return os.Mkdir(path, 0o755)
}

func writeNewResult(path string, data []byte) error {
	f, err := os.OpenFile(path, os.O_WRONLY|os.O_CREATE|os.O_EXCL, 0o644)
	if err != nil {
		return err
	}
	_, err = f.Write(data)
	closeErr := f.Close()
	if err != nil {
		return err
	}
	return closeErr
}

func (r Report) String() string {
	s := fmt.Sprintf("held-out: %d stones, model expects %.1f; rejected at p <= %.4f\n%-22s %8s %8s %8s\n",
		r.Observed, r.ExpectedCount, r.Alpha, "p-value", "model", "poisson", "shuffled")
	for _, w := range r.Rows {
		s += fmt.Sprintf("%-22s %8.4f %8.4f %8.4f\n", w.Stat, w.Model, w.Poisson, w.Shuffle)
	}
	return s
}

func main() {
	if err := run(); err != nil {
		fmt.Fprintln(os.Stderr, err)
		os.Exit(1)
	}
}
