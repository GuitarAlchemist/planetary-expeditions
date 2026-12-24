package main

import (
	"encoding/binary"
	"fmt"
	"math"
	"math/rand"
	"os"
	"path/filepath"
	"testing"
)

// observed makes a fully measured n x n grid from a height function in mm.
func observed(n int, mm float64, f func(x, y float64) float64) Grid {
	z, state := make([]float64, n*n), make([]State, n*n)
	for i := range z {
		z[i], state[i] = f(float64(i%n)*mm, float64(i/n)*mm), Measured
	}
	return NewGrid(n, n, mm, z, state)
}

func slope(x, y float64) float64 { return 0.05*x + 0.03*y }

// Two rocks: a 12 mm square block 9 mm high, and a 24 mm round one 15 mm high.
func rocks(x, y float64) float64 {
	if x >= 80 && x < 92 && y >= 90 && y < 102 {
		return 9
	}
	if d := math.Hypot(x-160, y-150) / 12; d < 1 {
		return 15 * math.Sqrt(1-d*d)
	}
	return 0
}

func scene(x, y float64) float64 { return slope(x, y) + rocks(x, y) }

const element = 31.0 // mm, wider than both rocks

// Stated tolerance: 2 cells on each side, 1 mm on height.
func matches(s Shape, side, height, mm float64) bool {
	return !s.Cut && s.Kind == "compact" && math.Abs(s.Length-side) <= 2*mm &&
		math.Abs(s.Width-side) <= 2*mm && math.Abs(s.Height-height) <= 1
}

// checkTwoRocks is the measurement the scene passes and the noise must fail:
// exactly two shapes, whole, compact, with the right sizes and heights.
func checkTwoRocks(shapes []Shape, mm float64) error {
	if len(shapes) != 2 {
		return fmt.Errorf("%d shapes, want 2", len(shapes))
	}
	a, b := shapes[0], shapes[1]
	if a.Width > b.Width {
		a, b = b, a
	}
	if !matches(a, 12, 9, mm) || !matches(b, 24, 15, mm) {
		return fmt.Errorf("wrong sizes: %+v %+v", a, b)
	}
	return nil
}

func known(t []float64) (n int) {
	for _, v := range t {
		if v == v {
			n++
		}
	}
	return n
}

func TestTwoRocksOnASlope(t *testing.T) {
	for _, c := range []struct {
		n  int
		mm float64
	}{{256, 1}, {128, 2}} {
		g := observed(c.n, c.mm, scene)
		r := g.Radius(element)
		hat := TopHat(g, r, false)
		shapes := Shapes(hat, g.W, g.H, g.MM, 3)
		if err := checkTwoRocks(shapes, c.mm); err != nil {
			t.Error(err)
		}
		// Every place whose two passes fit in the grid is known, and no other.
		if fits := (c.n - 4*r) * (c.n - 4*r); known(hat) != fits {
			t.Errorf("known %d, want %d", known(hat), fits)
		}
		for _, s := range shapes {
			t.Logf("%g mm grid: %.1f x %.1f mm, %.2f mm high, %s; coverage %.1f%% of the grid, 100%% of the places that fit",
				c.mm, s.Length, s.Width, s.Height, s.Kind, 100*float64(known(hat))/float64(len(hat)))
		}
		bare := observed(c.n, c.mm, slope)
		for _, hollow := range []bool{false, true} {
			for _, v := range TopHat(bare, r, hollow) {
				if v > 1e-9 {
					t.Fatalf("bare slope gives relief of %g mm", v)
				}
			}
		}
	}
	// Sieve: the 12 mm block must stay hidden from a 9 mm element.
	g := observed(256, 1, func(x, y float64) float64 {
		if x > 120 {
			return slope(x, y)
		}
		return scene(x, y)
	})
	if s := Shapes(TopHat(g, g.Radius(9), false), g.W, g.H, g.MM, 3); len(s) != 0 {
		t.Errorf("9 mm element reports %+v", s)
	}
	if s := Shapes(TopHat(g, g.Radius(15), false), g.W, g.H, g.MM, 3); len(s) != 1 {
		t.Errorf("15 mm element reports %d shapes", len(s))
	}
}

func TestRidgeBlockAndHollow(t *testing.T) {
	// A ridge 6 x 70 mm at 30 degrees, a 13 mm block and a 13 mm hollow.
	g := observed(256, 1, func(x, y float64) float64 {
		s, c := math.Sincos(math.Pi / 6)
		u, v := (x-128)*c+(y-90)*s, -(x-128)*s+(y-90)*c
		in := func(cx, cy float64) bool { return math.Abs(x-cx) <= 6.5 && math.Abs(y-cy) <= 6.5 }
		h := slope(x, y)
		if (math.Abs(u) <= 35 && math.Abs(v) <= 3) || in(90, 160) {
			h += 8
		} else if in(160, 160) {
			h -= 8
		}
		return h
	})
	kinds := map[string]int{}
	for _, s := range Shapes(TopHat(g, g.Radius(element), false), 256, 256, 1, 3) {
		kinds[s.Kind]++
		ridge := s.Kind == "long" && math.Abs(s.Length-70) <= 2 && math.Abs(s.Width-6) <= 2 && math.Abs(s.Height-8) <= 1
		if !ridge && !matches(s, 13, 8, 1) {
			t.Errorf("wrong sizes: %+v", s)
		}
		t.Logf("up: %.1f x %.1f mm, %.1f high, %s", s.Length, s.Width, s.Height, s.Kind)
	}
	if kinds["long"] != 1 || kinds["compact"] != 1 || len(kinds) != 2 {
		t.Errorf("standing up: %v", kinds)
	}
	h := Shapes(TopHat(g, g.Radius(element), true), 256, 256, 1, 3)
	if len(h) != 1 || !matches(h[0], 13, 8, 1) {
		t.Errorf("hollows: %+v", h)
	}
}

// operator lets the same checks run on the real code and on broken copies.
type operator func(g Grid, r int, hollow bool) []float64

func filled(g Grid, v float64) Grid {
	z := append([]float64(nil), g.Z...)
	for i := range z {
		if z[i] != z[i] {
			z[i] = v
		}
	}
	g.Z = z
	return g
}

// Broken on purpose: missing heights become 0 and count as measured.
func fillZero(g Grid, r int, hollow bool) []float64 { return TopHat(filled(g, 0), r, hollow) }

// Broken on purpose: the mask covers the first pass only (r, not 2r).
func onePass(g Grid, r int, hollow bool) []float64 {
	out, first := fillZero(g, r, hollow), erode(g.Z, g.W, g.H, r)
	for i := range out {
		if first[i] != first[i] {
			out[i] = math.NaN()
		}
	}
	return out
}

// checkCounterexample: 5x5 element, a strip 5 wide (x = 0..4), only (4,0) missing.
// If (4,0) belongs to the strip the element fits and the top-hat at (0,0) is 0;
// if not, the strip is 4 wide there and the top-hat is 10. So it is UNKNOWN.
func checkCounterexample(op operator, hollow bool) error {
	const n, origin = 13, 6
	g := observed(n, 1, func(x, y float64) float64 {
		if in := x >= origin && x <= origin+4; in != hollow {
			return 10
		}
		return 0
	})
	at := origin*n + origin
	if v := op(g, 2, hollow)[at]; v != 0 {
		return fmt.Errorf("fully measured gives %g, want 0", v)
	}
	inside := g.Z[at+4]
	g.Z[at+4] = math.NaN()
	if a, b := TopHat(filled(g, inside), 2, hollow)[at], TopHat(filled(g, 10-inside), 2, hollow)[at]; a != 0 || b != 10 {
		return fmt.Errorf("the two fills give %g and %g, want 0 and 10", a, b)
	}
	if v := op(g, 2, hollow)[at]; v == v {
		return fmt.Errorf("got %g, want UNKNOWN", v)
	}
	return nil
}

// checkSupport: on random ground, a result is known exactly when every height
// within 2r is measured, and a known result never moves whatever is missing.
func checkSupport(op operator) error {
	rng := rand.New(rand.NewSource(1))
	for trial := 0; trial < 60; trial++ {
		const n = 21
		r, hollow := 1+trial%2, trial%4 < 2
		z, state := make([]float64, n*n), make([]State, n*n)
		for i := range z {
			z[i], state[i] = rng.Float64()*20, Measured
			if rng.Float64() < 0.02 {
				state[i] = State(2 * rng.Intn(2)) // Unknown or MadeUp
			}
		}
		g := NewGrid(n, n, 1, z, state)
		got, low, high := op(g, r, hollow), TopHat(filled(g, -1e6), r, hollow), TopHat(filled(g, 1e6), r, hollow)
		for i, v := range got {
			x, y, all := i%n, i/n, true
			for dy := -2 * r; dy <= 2*r; dy++ {
				for dx := -2 * r; dx <= 2*r; dx++ {
					nx, ny := x+dx, y+dy
					all = all && nx >= 0 && ny >= 0 && nx < n && ny < n && state[ny*n+nx] == Measured
				}
			}
			if (v == v) != all {
				return fmt.Errorf("trial %d (%d,%d): known=%v, both passes measured=%v", trial, x, y, v == v, all)
			}
			if all && (v != low[i] || v != high[i]) {
				return fmt.Errorf("trial %d (%d,%d): %g moves to %g or %g", trial, x, y, v, low[i], high[i])
			}
		}
		if c := Certain(g, r, hollow); c < known(got) {
			return fmt.Errorf("trial %d: %d certain places but %d known", trial, c, known(got))
		}
	}
	return nil
}

func TestSupportOfBothPasses(t *testing.T) {
	checks := map[string]func(operator) error{
		"counterexample, standing up": func(op operator) error { return checkCounterexample(op, false) },
		"counterexample, hollow":      func(op operator) error { return checkCounterexample(op, true) },
		"support":                     checkSupport,
	}
	for name, check := range checks {
		if err := check(TopHat); err != nil {
			t.Errorf("%s: %v", name, err)
		}
		for mutant, op := range map[string]operator{"one-pass mask": onePass, "fill with zero": fillZero} {
			if err := check(op); err == nil {
				t.Errorf("%s: mutant %q passes and must not", name, mutant)
			} else {
				t.Logf("%s: mutant %q fails as it must: %v", name, mutant, err)
			}
		}
	}
}

func TestMadeUpHeightsAreNeverUsed(t *testing.T) {
	// A made-up rock must not appear, and must leave UNKNOWN around it.
	build := func(rock float64) Grid {
		g := observed(64, 1, slope)
		z, state := g.Z, make([]State, len(g.Z))
		for i := range state {
			state[i] = Measured
			if x, y := i%64, i/64; x >= 30 && x < 36 && y >= 30 && y < 36 {
				z[i], state[i] = rock, MadeUp
			}
		}
		return NewGrid(64, 64, 1, z, state)
	}
	a, b := TopHat(build(500), 4, false), TopHat(build(-500), 4, false)
	for i := range a {
		if math.Float64bits(a[i]) != math.Float64bits(b[i]) && (a[i] == a[i] || b[i] == b[i]) {
			t.Fatal("a made-up height changed a result")
		}
	}
	if want := 48*48 - 22*22; known(a) != want { // 6 + 2*8 cells wide
		t.Errorf("known %d, want %d", known(a), want)
	}
	// A measured rock beside a gap is cut: its size must not be reported as whole.
	g := observed(64, 1, func(x, y float64) float64 {
		if x >= 28 && x < 34 && y >= 28 && y < 34 {
			return 9
		}
		return 0
	})
	g.Z[30*64+41] = math.NaN() // 8 cells from x=33
	for _, s := range Shapes(TopHat(g, 4, false), 64, 64, 1, 3) {
		if !s.Cut || s.Kind != "unknown" {
			t.Errorf("cut rock reported as %+v", s)
		}
	}
}

func TestReadMaskUsesObservedHeightsOnly(t *testing.T) {
	const w, h = 3, 2
	build := func(step float32) []byte {
		data := binary.LittleEndian.AppendUint32(nil, w)
		data = binary.LittleEndian.AppendUint32(data, h)
		for i := 0; i < w*h; i++ {
			for _, v := range []float32{float32(i%w) * step, float32(i/w) * step, 0.25} {
				data = binary.LittleEndian.AppendUint32(data, math.Float32bits(v))
			}
			data = append(data, 1, byte(i%2)) // cells 1, 3 and 5 observed
		}
		return data
	}
	g, err := readMask(build(0.001))
	if err != nil {
		t.Fatal(err)
	}
	for i, v := range g.Z {
		if (i%2 == 1) != (v == 250) || (i%2 == 0) != (v != v) {
			t.Errorf("cell %d is %g mm", i, v)
		}
	}
	if _, err := readMask(build(0.002)); err == nil {
		t.Error("a 2 mm grid was accepted as 1 mm")
	}
}

func TestReadMaskRejectsInvalidMetricGrid(t *testing.T) {
	build := func(shear bool, nan bool) []byte {
		const w, h = 3, 3
		data := binary.LittleEndian.AppendUint32(nil, w)
		data = binary.LittleEndian.AppendUint32(data, h)
		for i := 0; i < w*h; i++ {
			x, y := float32(i%w)*.001, float32(i/w)*.001
			if shear {
				x += float32(i/w) * .0006
				y *= .8
			}
			if nan && i == 4 {
				x = float32(math.NaN())
			}
			for _, v := range []float32{x, y, .25} {
				data = binary.LittleEndian.AppendUint32(data, math.Float32bits(v))
			}
			data = append(data, 1, 1)
		}
		return data
	}
	if _, err := readMask(build(false, false)); err != nil {
		t.Fatal(err)
	}
	if _, err := readMask(build(true, false)); err == nil {
		t.Error("nonorthogonal equal-length grid accepted")
	}
	if _, err := readMask(build(false, true)); err == nil {
		t.Error("nonfinite coordinate accepted")
	}
}

func TestWriteNewFilePreservesExistingInput(t *testing.T) {
	path := filepath.Join(t.TempDir(), "mask.bin")
	if err := os.WriteFile(path, []byte("original"), 0600); err != nil {
		t.Fatal(err)
	}
	if err := writeNewFile(path, []byte("overwritten")); err == nil {
		t.Fatal("existing file accepted")
	}
	got, err := os.ReadFile(path)
	if err != nil || string(got) != "original" {
		t.Fatalf("input changed: %q %v", got, err)
	}
	fresh := filepath.Join(filepath.Dir(path), "result.json")
	if err := writeNewFile(fresh, []byte("result")); err != nil {
		t.Fatal(err)
	}
	got, err = os.ReadFile(fresh)
	if err != nil || string(got) != "result" {
		t.Fatalf("fresh result: %q %v", got, err)
	}
}
