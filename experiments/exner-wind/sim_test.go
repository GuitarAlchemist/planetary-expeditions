package main

import (
	"fmt"
	"math"
	"math/rand"
	"os"
	"path/filepath"
	"slices"
	"testing"
)

// Rounding only: about 2000 steps on about 1000 cells.
const massTolerance = 1e-12

var testLaw = Law{K: 0.01, Threshold: 1, Cover: 0.1, SlopeGain: 1, Porosity: 0.4}

// A stepper is the real update or a mutant that must be caught.
type stepper func(s *Sim, dt float64) error

func correct(s *Sim, dt float64) error { return s.Step(dt) }

func must(t *testing.T, err error) {
	t.Helper()
	if err != nil {
		t.Fatal(err)
	}
}

// rough has steep bed, bare cells, nearly bare cells and thick cells.
func rough(nx, ny int) (bed, h []float64) {
	r := rand.New(rand.NewSource(7))
	bed, h = make([]float64, nx*ny), make([]float64, nx*ny)
	for c := range bed {
		bed[c] = 2 * r.Float64()
		h[c] = []float64{0, 1e-9, 0.05 * r.Float64(), r.Float64()}[r.Intn(4)]
	}
	return bed, h
}

func heap(nx, ny int, x, y, top, radius float64) (bed, h []float64) {
	bed, h = make([]float64, nx*ny), make([]float64, nx*ny)
	for c := range h {
		dx, dy := float64(c%nx)+0.5-x, float64(c/nx)+0.5-y
		h[c] = math.Max(0, top*(1-(dx*dx+dy*dy)/(radius*radius)))
	}
	return bed, h
}

func furthest(a, b []float64) float64 {
	worst := 0.0
	for c := range a {
		worst = math.Max(worst, math.Abs(a[c]-b[c]))
	}
	return worst
}

// checkBudget runs rough ground at the largest allowed step and checks mass,
// depth and bed after every step.
func checkBudget(step stepper, border Border) (string, error) {
	bed, h := rough(37, 29)
	s, err := NewSim(37, 29, 1, bed, h, 3, -2, border, testLaw)
	if err != nil {
		return "", err
	}
	start, worst, lowest := s.GrainVolume(), 0.0, math.Inf(1)
	for n := 0; n < 2000; n++ {
		if err := step(s, s.MaxStep()); err != nil {
			return "", err
		}
		lowest = math.Min(lowest, slices.Min(s.H))
		if !(lowest >= 0) {
			return "", fmt.Errorf("negative depth %.3g at step %d", lowest, n+1)
		}
		worst = math.Max(worst, math.Abs(s.GrainVolume()+s.Crossed-start)/start)
		if !(worst <= massTolerance) {
			return "", fmt.Errorf("mass error %.3g at step %d", worst, n+1)
		}
		if !slices.Equal(s.Bed, bed) {
			return "", fmt.Errorf("bed changed at step %d", n+1)
		}
	}
	return fmt.Sprintf("worst relative mass error %.2g, lowest depth %.2g, outflow cut %d times, left the grid %.1f%%",
		worst, lowest, s.Limited, 100*s.Crossed/start), nil
}

// checkDrift compares a thin heap on a flat bed with the exact answer. Below
// full cover and without the slope term the flux is c*(1-porosity)*h, so the
// centre of mass must move at c = capacity / (Cover*(1-porosity)).
func checkDrift(step stepper) (string, error) {
	bed, h := heap(80, 60, 20, 40, 0.08, 8)
	law := testLaw
	law.SlopeGain = 0
	s, err := NewSim(80, 60, 1, bed, h, 3, -1, Closed, law)
	if err != nil {
		return "", err
	}
	x0, y0 := s.Centre()
	cx, cy := s.capacity()
	dt, steps := s.MaxStep()/2, 50
	for n := 0; n < steps; n++ {
		if err := step(s, dt); err != nil {
			return "", err
		}
	}
	x, y := s.Centre()
	scale := float64(steps) * dt / (law.Cover * (1 - law.Porosity))
	wantX, wantY := cx*scale, cy*scale
	report := fmt.Sprintf("moved (%.6f, %.6f), exact (%.6f, %.6f)", x-x0, y-y0, wantX, wantY)
	if math.Hypot(x-x0-wantX, y-y0-wantY) > 1e-9 {
		return "", fmt.Errorf("wrong drift: %s", report)
	}
	return report, nil
}

func TestMassDepthAndBed(t *testing.T) {
	for name, border := range map[string]Border{"closed": Closed, "periodic": Periodic, "open": Open} {
		report, err := checkBudget(correct, border)
		if err != nil {
			t.Fatalf("%s: %v", name, err)
		}
		t.Logf("%s: %s", name, report)
	}
}

func TestThinHeapDriftsAtTheExactSpeed(t *testing.T) {
	report, err := checkDrift(correct)
	if err != nil {
		t.Fatal(err)
	}
	t.Log(report)
}

func TestThickHeapDriftMatchesTheFlux(t *testing.T) {
	bed, h := heap(80, 40, 20, 20, 1.5, 9)
	s, err := NewSim(80, 40, 1, bed, h, 3, 0, Closed, testLaw)
	must(t, err)
	x0, y0 := s.Centre()
	dt, carried := s.MaxStep(), 0.0
	for n := 0; n < 40; n++ {
		if err := s.Step(dt); err != nil {
			t.Fatal(err)
		}
		for _, q := range s.QX {
			carried += q * dt * s.Cell * s.Cell
		}
	}
	farFromBorder(t, s)
	x, y := s.Centre()
	want := carried / s.GrainVolume()
	if x-x0 < 1 || math.Abs(x-x0-want) > 1e-9 || math.Abs(y-y0) > 1e-9 {
		t.Fatalf("moved (%v, %v), flux says %v", x-x0, y-y0, want)
	}
	t.Logf("moved %.6f cells downwind, flux says %.6f, sideways %.1g", x-x0, want, y-y0)
}

func TestNoWindOrWeakWindMovesNothing(t *testing.T) {
	bed, h := rough(20, 15)                               // steep everywhere
	for _, u := range [][2]float64{{0, 0}, {0.6, -0.6}} { // the second is below the threshold
		for _, border := range []Border{Closed, Periodic, Open} {
			s, err := NewSim(20, 15, 1, bed, h, u[0], u[1], border, testLaw)
			must(t, err)
			for n := 0; n < 100; n++ {
				if err := s.Step(1000); err != nil {
					t.Fatal(err)
				}
			}
			for _, q := range append(s.QX, s.QY...) {
				if q != 0 {
					t.Fatalf("wind %v gives flux %v", u, q)
				}
			}
			if !slices.Equal(s.H, h) || !slices.Equal(s.Bed, bed) {
				t.Fatalf("wind %v changed the field", u)
			}
		}
	}
}

func TestReversedWindOnFlatSandReversesTheFlux(t *testing.T) {
	flat, h := make([]float64, 48), slices.Repeat([]float64{0.07}, 48)
	bed, uneven := rough(8, 6)
	for _, ground := range []struct {
		bed, h []float64
		flat   bool
	}{{flat, h, true}, {bed, uneven, false}} {
		a, err := NewSim(8, 6, 1, ground.bed, ground.h, 3, 2, Periodic, testLaw)
		must(t, err)
		b, err := NewSim(8, 6, 1, ground.bed, ground.h, -3, -2, Periodic, testLaw)
		must(t, err)
		a.flux()
		b.flux()
		worst := 0.0
		for f := range a.QX {
			worst = math.Max(worst, math.Abs(a.QX[f]+b.QX[f]))
		}
		for f := range a.QY {
			worst = math.Max(worst, math.Abs(a.QY[f]+b.QY[f]))
		}
		if ground.flat && (worst != 0 || a.QX[0] <= 0 || a.QY[0] <= 0) {
			t.Fatalf("flat sand: q(u)+q(-u) reaches %v", worst)
		}
		// On uneven ground the other cell supplies the sand and uphill becomes
		// downhill, so the two fluxes must differ. Mirror symmetry is tested below.
		if !ground.flat && worst == 0 {
			t.Fatal("uneven ground: the flux ignores the surface")
		}
		t.Logf("flat=%v: largest |q(u)+q(-u)| = %.3g", ground.flat, worst)
	}
}

// Turning or mirroring the whole world must turn or mirror the result.
func TestMirrorAndQuarterTurn(t *testing.T) {
	const nx, ny = 23, 17 // not square, so mixed-up axes show
	bed, h := rough(nx, ny)
	for _, move := range []struct {
		name   string
		mx, my int
		cell   func(i, j int) int
		wind   func(x, y float64) (float64, float64)
	}{
		{"mirror x", nx, ny, func(i, j int) int { return j*nx + nx - 1 - i }, func(x, y float64) (float64, float64) { return -x, y }},
		{"mirror y", nx, ny, func(i, j int) int { return (ny-1-j)*nx + i }, func(x, y float64) (float64, float64) { return x, -y }},
		{"quarter turn", ny, nx, func(i, j int) int { return i*ny + ny - 1 - j }, func(x, y float64) (float64, float64) { return -y, x }},
	} {
		apply := func(a []float64) []float64 {
			out := make([]float64, len(a))
			for c, v := range a {
				out[move.cell(c%nx, c/nx)] = v
			}
			return out
		}
		worst := 0.0
		for _, border := range []Border{Closed, Periodic, Open} {
			for _, u := range [][2]float64{{3, 0}, {0, 3}, {2, 2}, {-3, 1}} {
				a, err := NewSim(nx, ny, 1, bed, h, u[0], u[1], border, testLaw)
				must(t, err)
				ux, uy := move.wind(u[0], u[1])
				b, err := NewSim(move.mx, move.my, 1, apply(bed), apply(h), ux, uy, border, testLaw)
				must(t, err)
				for n := 0; n < 200; n++ {
					if err := a.Step(a.MaxStep()); err != nil {
						t.Fatal(err)
					}
					if err := b.Step(b.MaxStep()); err != nil {
						t.Fatal(err)
					}
				}
				if furthest(a.H, h) < 1e-3 {
					t.Fatalf("%s: wind %v moved nothing", move.name, u)
				}
				worst = math.Max(worst, furthest(apply(a.H), b.H))
			}
		}
		if worst > 1e-12 {
			t.Fatalf("%s: results differ by %v", move.name, worst)
		}
		t.Logf("%s: largest difference %.2g", move.name, worst)
	}
}

func TestDiagonalWindMovesTheHeapDiagonally(t *testing.T) {
	bed, h := heap(50, 50, 15, 15, 1, 7)
	s, err := NewSim(50, 50, 1, bed, h, 2, 2, Closed, testLaw)
	must(t, err)
	x0, y0 := s.Centre()
	for n := 0; n < 40; n++ {
		if err := s.Step(s.MaxStep()); err != nil {
			t.Fatal(err)
		}
	}
	farFromBorder(t, s)
	x, y := s.Centre()
	if x-x0 < 1 || math.Abs((x-x0)-(y-y0)) > 1e-9 {
		t.Fatalf("moved (%v, %v)", x-x0, y-y0)
	}
	t.Logf("moved (%.4f, %.4f)", x-x0, y-y0)
}

func unlimited(s *Sim, dt float64) error { // no outflow limit
	s.flux()
	s.apply(dt)
	return nil
}

func clamped(s *Sim, dt float64) error { // hides the debt instead of limiting
	unlimited(s, dt)
	for c := range s.H {
		s.H[c] = math.Max(0, s.H[c])
	}
	return nil
}

func smoothing(s *Sim, _ float64) error { // plain diffusion: conserves mass, knows no wind
	s.faces(func(q *float64, a, b int, _ bool) {
		*q = 0
		if a >= 0 && b >= 0 {
			*q = 0.2 * (s.H[a] - s.H[b])
		}
	})
	s.apply((1 - s.Law.Porosity) * s.Cell)
	return nil
}

func TestMutantsAreCaught(t *testing.T) {
	// Smoothing keeps mass and depth in order: only the drift test tells it apart.
	if _, err := checkBudget(smoothing, Closed); err != nil {
		t.Fatalf("smoothing should pass the mass and depth check: %v", err)
	}
	_, drift := checkDrift(smoothing)
	_, negative := checkBudget(unlimited, Closed)
	_, mass := checkBudget(clamped, Closed)
	for name, err := range map[string]error{"smoothing": drift, "no outflow limit": negative, "max(0, h) clamp": mass} {
		if err == nil {
			t.Errorf("mutant %q was not caught", name)
		} else {
			t.Logf("mutant %q caught: %v", name, err)
		}
	}
}

func TestBadInputIsRefused(t *testing.T) {
	nan := math.NaN()
	type input struct {
		cell, ux float64
		bed, h   []float64
		law      Law
	}
	for name, spoil := range map[string]func(*input){
		"NaN depth":          func(in *input) { in.h[1] = nan },
		"infinite depth":     func(in *input) { in.h[1] = math.Inf(1) },
		"negative depth":     func(in *input) { in.h[1] = -1e-9 },
		"unknown bed height": func(in *input) { in.bed[2] = nan },
		"zero cell":          func(in *input) { in.cell = 0 },
		"NaN cell":           func(in *input) { in.cell = nan },
		"NaN wind":           func(in *input) { in.ux = nan },
		"overflowing wind":   func(in *input) { in.ux = 1e200 },
		"porosity one":       func(in *input) { in.law.Porosity = 1 },
		"zero cover depth":   func(in *input) { in.law.Cover = 0 },
		"short grid":         func(in *input) { in.h = in.h[:3] },
	} {
		in := input{1, 3, make([]float64, 4), []float64{1, 1, 1, 1}, testLaw}
		spoil(&in)
		if _, err := NewSim(2, 2, in.cell, in.bed, in.h, in.ux, 0, Closed, in.law); err == nil {
			t.Errorf("%s was accepted", name)
		}
	}
	s, err := NewSim(2, 2, 1, make([]float64, 4), []float64{1, 1, 1, 1}, 3, 0, Closed, testLaw)
	must(t, err)
	for _, dt := range []float64{0, -1, nan, math.Inf(1), math.Nextafter(s.MaxStep(), math.Inf(1))} {
		if s.Step(dt) == nil {
			t.Errorf("time step %v was accepted", dt)
		}
	}
	if !slices.Equal(s.H, []float64{1, 1, 1, 1}) {
		t.Error("a refused step changed the field")
	}
	if err := s.Step(s.MaxStep()); err != nil {
		t.Errorf("the largest step was refused: %v", err)
	}
}

// farFromBorder makes sure a heap test measured drift, not sand piled on a wall.
func farFromBorder(t *testing.T, s *Sim) {
	t.Helper()
	edge, sum := 0.0, 0.0
	for c, h := range s.H {
		sum += h
		if i, j := c%s.NX, c/s.NX; i == 0 || j == 0 || i == s.NX-1 || j == s.NY-1 {
			edge += h
		}
	}
	if edge > 1e-3*sum {
		t.Fatalf("%.2g of the sand is against the border", edge/sum)
	}
}

func TestExtremeFiniteInputDoesNotCorruptStep(t *testing.T) {
	law := testLaw
	law.SlopeGain = 0
	s, err := NewSim(2, 1, 1, []float64{-1e308, 1e308}, []float64{.1, .1}, 3, 0, Closed, law)
	if err != nil {
		return
	} // explicit rejection at construction is acceptable
	h, qx, qy := slices.Clone(s.H), slices.Clone(s.QX), slices.Clone(s.QY)
	crossed, limited := s.Crossed, s.Limited
	if err := s.Step(s.MaxStep()); err == nil {
		t.Fatal("overflowing face accepted")
	}
	if !slices.Equal(h, s.H) || !slices.Equal(qx, s.QX) || !slices.Equal(qy, s.QY) || crossed != s.Crossed || limited != s.Limited {
		t.Fatal("invalid step partially mutated state")
	}
}

func TestFinalStepNaNMutantIsCaught(t *testing.T) {
	n := 0
	inject := func(s *Sim, dt float64) error {
		if err := s.Step(dt); err != nil {
			return err
		}
		n++
		if n == 2000 {
			s.H[0] = math.NaN()
		}
		return nil
	}
	if _, err := checkBudget(inject, Closed); err == nil {
		t.Fatal("last-step NaN escaped budget checks")
	}
}

func TestDemoPreservesExistingPicture(t *testing.T) {
	p := filepath.Join(t.TempDir(), "existing.png")
	must(t, os.WriteFile(p, []byte("sentinel"), 0600))
	if err := demo(p); err == nil {
		t.Fatal("existing picture accepted")
	}
	b, err := os.ReadFile(p)
	must(t, err)
	if string(b) != "sentinel" {
		t.Fatal("existing output corrupted")
	}
}
