package main

import (
	"bytes"
	"encoding/binary"
	"errors"
	"math"
	"math/rand/v2"
	"sort"
	"strings"
	"sync"
	"testing"
)

// scene is shared by the tests. Ground 1 was seen while the code was written;
// ground 2 was first judged after the last change to the model and thresholds.
var scene = sync.OnceValue(func() (s struct {
	f      *Relief
	stones []Stone
	m      *Model
	err    error
}) {
	if s.f, s.err = newRelief(syntheticGround(2), syntheticConfig.ReliefRadius); s.err == nil {
		s.stones = syntheticStones(s.f, 2)
		s.m, s.err = Calibrate(s.f, s.stones, calibrationRegions, syntheticConfig)
	}
	return s
})

func get(t *testing.T) (*Relief, []Stone, *Model) {
	t.Helper()
	s := scene()
	if s.err != nil {
		t.Fatal(s.err)
	}
	return s.f, s.stones, s.m
}

func wantUnknown(t *testing.T, name string, err error) {
	t.Helper()
	var u Unknown
	if !errors.As(err, &u) || u.Reason == "" {
		t.Errorf("%s: got %v, want UNKNOWN with a reason", name, err)
	} else {
		t.Logf("%s: %v", name, err)
	}
}

// The tolerances were set from the expected sampling error before the first run.
func TestCalibrationRecoversKnownProcess(t *testing.T) {
	_, _, m := get(t)
	truth := syntheticTruth()
	for _, c := range []struct {
		name                 string
		got, want, tolerance float64
	}{
		{"log density, class 1", m.Base[1], truth.Base[1], .35},
		{"log density, class 2", m.Base[2], truth.Base[2], .35},
		{"slope", m.Slope, truth.Slope, 1.5},
		{"height", m.Height, truth.Height, 9},
		{"log gamma", m.LogGamma, truth.LogGamma, .25},
		{"reach", m.Reach, truth.Reach, .026},
		{"gap", m.Gap, truth.Gap, .01},
		{"log size", m.SizeMean, truth.SizeMean, .05},
		{"size against height", m.SizeHeight, truth.SizeHeight, 3},
		{"size spread", m.SizeSD, truth.SizeSD, .04},
		{"axis ratio", m.RatioMean, truth.RatioMean, .02},
		{"orientation", m.Turn, truth.Turn, .15},
		{"orientation spread", m.TurnSD, truth.TurnSD, .1},
	} {
		t.Logf("%-22s got %7.3f want %7.3f +- %.3f", c.name, c.got, c.want, c.tolerance)
		if !(math.Abs(c.got-c.want) <= c.tolerance) {
			t.Errorf("%s is outside its tolerance", c.name)
		}
	}
}

func TestHeldOut(t *testing.T) {
	f, stones, m := get(t)
	for _, reg := range heldOutRegions {
		rep, err := Judge(m, f, stones, reg, syntheticConfig)
		if err != nil {
			t.Fatal(err)
		}
		t.Logf("\n%v", rep)
		if !rep.Passes() {
			t.Error("the model is rejected")
		}
		if len(rep.Rejected(func(r Row) float64 { return r.Poisson })) == 0 {
			t.Error("no spatial statistic rejects Poisson placement")
		}
		if len(rep.Rejected(func(r Row) float64 { return r.Shuffle })) == 0 {
			t.Error("no spatial statistic rejects shuffled placement")
		}
	}
}

// Everything about a stone but its place must survive the shuffle, bit for bit.
func TestShuffleKeepsOnePointStatistics(t *testing.T) {
	f, stones, m := get(t)
	reg := heldOutRegions[0]
	var obs []Stone
	for _, s := range stones {
		if reg.inside(s.X, s.Y, s.A) {
			obs = append(obs, s)
		}
	}
	w := newWindow(f, reg, syntheticConfig, m)
	key := func(st []Stone) []Stone {
		k := append([]Stone(nil), st...)
		for i := range k {
			k[i].X, k[i].Y = 0, 0
		}
		sort.Slice(k, func(a, b int) bool { return k[a].A < k[b].A })
		return k
	}
	want := w.curves(obs)
	for seed := uint64(0); seed < 20; seed++ {
		got, ok := w.shuffle(obs, rand.New(rand.NewPCG(seed, 4)))
		if !ok {
			t.Fatal("shuffle failed")
		}
		if err := validate(f, reg, got, 0); err != nil {
			t.Fatal(err)
		}
		a, b, moved := key(obs), key(got), false
		if len(a) != len(b) {
			t.Fatal("the shuffle changed the count")
		}
		for i := range a {
			if a[i] != b[i] {
				t.Fatal("the shuffle changed a size or an orientation")
			}
		}
		for s, c := range w.curves(got) {
			for i := range c {
				same := math.Abs(c[i]-want[s][i]) < 1e-12
				if !statNames[s].spatial && !same {
					t.Fatalf("one-point statistic %q changed", statNames[s].name)
				}
				moved = moved || !same
			}
		}
		if !moved {
			t.Fatal("the shuffle did not change any spatial statistic")
		}
	}
}

func TestSeeds(t *testing.T) {
	f, _, m := get(t)
	raw := func(seed uint64, count int) []byte {
		r, err := Generate(m, f, heldOutRegions[0], count, seed)
		if err != nil {
			t.Fatal(err)
		}
		var b bytes.Buffer
		if err := binary.Write(&b, binary.LittleEndian, r.Stones); err != nil {
			t.Fatal(err)
		}
		return b.Bytes()
	}
	for _, count := range []int{0, 50} {
		if !bytes.Equal(raw(7, count), raw(7, count)) {
			t.Error("same seed, different bytes")
		}
		if bytes.Equal(raw(7, count), raw(8, count)) {
			t.Error("different seeds, same bytes")
		}
	}
}

func TestNoImpossiblePlacement(t *testing.T) {
	f, _, m := get(t)
	for seed := uint64(0); seed < 40; seed++ {
		reg := heldOutRegions[seed%2]
		r, err := Generate(m, f, reg, 0, seed)
		if err != nil || len(r.Stones) == 0 {
			t.Fatal(err, len(r.Stones))
		}
		if err := validate(f, reg, r.Stones, m.Gap); err != nil {
			t.Fatal(err)
		}
	}
	small := Region{13, 0, 15, 2}
	r, err := Generate(m, f, small, 10, 1)
	if err != nil || len(r.Stones) != 10 || r.Short != 0 {
		t.Fatalf("10 stones should fit: %d placed, %d short, %v", len(r.Stones), r.Short, err)
	}
	r, err = Generate(m, f, small, 2000, 1)
	if err != nil || r.Short == 0 || r.Short+len(r.Stones) != 2000 {
		t.Fatalf("2000 stones cannot fit: %d placed, %d short, %v", len(r.Stones), r.Short, err)
	}
	t.Logf("2000 requested on 4 square metres: %d placed, %d reported short", len(r.Stones), r.Short)
	if err := validate(f, small, r.Stones, m.Gap); err != nil {
		t.Fatal(err)
	}
}

func TestAbstains(t *testing.T) {
	f, stones, m := get(t)
	cfg := syntheticConfig
	for _, scale := range []float64{0, math.NaN(), -1, math.Inf(1)} {
		g := *f.g
		g.MetresPerSample = scale
		_, err := newRelief(&g, cfg.ReliefRadius)
		wantUnknown(t, "no scale", err)
	}
	_, err := Calibrate(f, stones[:60], calibrationRegions, cfg)
	wantUnknown(t, "few stones", err)

	tiny := append([]Stone(nil), stones...)
	for i := range tiny {
		tiny[i].A, tiny[i].B = tiny[i].A/10, tiny[i].B/10
	}
	_, err = Calibrate(f, tiny, calibrationRegions, cfg)
	wantUnknown(t, "stones too small", err)

	far := cfg
	far.RMax = 3
	_, err = Calibrate(f, stones, calibrationRegions, far)
	wantUnknown(t, "distance too large", err)

	big := append([]Stone(nil), stones...)
	for i := range big {
		big[i].A *= 2
	}
	_, err = Judge(m, f, big, heldOutRegions[0], cfg)
	wantUnknown(t, "held-out sizes", err)

	coarse := *f.g
	coarse.MetresPerSample *= 2
	fc, err := newRelief(&coarse, cfg.ReliefRadius)
	if err != nil {
		t.Fatal(err)
	}
	_, err = Generate(m, fc, heldOutRegions[0], 0, 1)
	wantUnknown(t, "other scale", err)

	other := *f.g
	other.Class = append([]uint8(nil), f.g.Class...)
	for i := range other.Class {
		other.Class[i] *= 3
	}
	fo, err := newRelief(&other, cfg.ReliefRadius)
	if err != nil {
		t.Fatal(err)
	}
	_, err = Generate(m, fo, heldOutRegions[0], 0, 1)
	wantUnknown(t, "unseen class", err)
}

// The three mutants below are broken on purpose. Each test passes only if the
// checks catch the mutant.

func TestMutantWithoutOverlapCheckIsCaught(t *testing.T) {
	f, _, m := get(t)
	for seed := uint64(0); seed < 10; seed++ {
		sm := &sampler{m: m, f: f, reg: heldOutRegions[0], skipOverlap: true}
		sm.run(0, rand.New(rand.NewPCG(seed, 1)))
		err := validate(f, heldOutRegions[0], sm.stones, m.Gap)
		if err == nil || !strings.Contains(err.Error(), "overlap") {
			t.Fatalf("seed %d: mutant not caught: %v", seed, err)
		}
		if seed == 0 {
			t.Log("caught:", err)
		}
	}
}

func TestMutantIgnoringReliefIsCaught(t *testing.T) {
	f, stones, _ := get(t)
	m, err := calibrate(f, stones, calibrationRegions, syntheticConfig, false)
	if err != nil {
		t.Fatal(err)
	}
	for _, reg := range heldOutRegions {
		rep, err := Judge(m, f, stones, reg, syntheticConfig)
		if err != nil {
			t.Fatal(err)
		}
		caught := rep.Rejected(func(r Row) float64 { return r.Model })
		t.Logf("rejected on %v\n%v", caught, rep)
		if len(caught) == 0 {
			t.Error("mutant not caught")
		}
	}
}

func TestMutantCalibratedOnHeldOutIsRefused(t *testing.T) {
	f, stones, _ := get(t)
	held := heldOutRegions[0]
	near := Region{6, 0, 12, 12} // does not overlap, but the gap is too narrow
	for _, regions := range [][]Region{{held}, {calibrationRegions[0], held}, {near}} {
		m, err := Calibrate(f, stones, regions, syntheticConfig)
		if err != nil {
			t.Fatal(err)
		}
		_, err = Judge(m, f, stones, held, syntheticConfig)
		if err == nil || !strings.Contains(err.Error(), "leakage") {
			t.Errorf("leak not refused: %v", err)
		} else {
			t.Log(err)
		}
	}
}
