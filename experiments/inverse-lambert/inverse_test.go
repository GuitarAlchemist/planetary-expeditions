package main

import (
	"fmt"
	"math"
	"math/rand"
	"testing"
)

var (
	truth   = Surface{0.40, 0.20, -0.10}
	zenith  = unit(0, 0, 1)
	east    = unit(1, 0, 1)
	north   = unit(0, 1, 1)
	away    = unit(-2, 1, 0.2) // the surface faces away; not coplanar with zenith and east
	heldOut = unit(-1, 1, 2)
	three   = []Vec{zenith, east, north}
)

const exactTolerance = 1e-7 // for parameters and brightness, noise-free

func render(s Surface, lights []Vec) []float64 {
	y := make([]float64, len(lights))
	for i, l := range lights {
		y[i] = s.Brightness(l)
	}
	return y
}

func near(t *testing.T, what string, got, want, tol float64) {
	t.Helper()
	if !(math.Abs(got-want) <= tol) {
		t.Errorf("%s = %.12f, want %.12f within %g", what, got, want, tol)
	}
}

func mustSolve(t *testing.T, lights []Vec, y []float64, sigma float64) Result {
	t.Helper()
	r, err := Solve(lights, y, sigma)
	if err != nil {
		t.Fatal(err)
	}
	return r
}

// closedForm is the independent check, valid only for the lights in three. It
// uses plain arithmetic and nothing from the solver.
func closedForm(y0, y1, y2 float64) (rho, p, q float64) {
	mx, my, mz := math.Sqrt2*y1-y0, math.Sqrt2*y2-y0, y0
	return math.Sqrt(mx*mx + my*my + mz*mz), mx / mz, my / mz
}

// The brief's numbers, recomputed here by hand-written arithmetic.
func TestReferenceNumbers(t *testing.T) {
	k := 0.40 / math.Sqrt(0.20*0.20+0.10*0.10+1)
	for _, c := range []struct {
		name              string
		brief, hand, code float64
	}{
		{"zenith", 0.390360029, k, truth.Brightness(zenith)},
		{"(1,0,1)", 0.331231468, k * 1.2 / math.Sqrt(2), truth.Brightness(east)},
		{"(0,1,1)", 0.248423601, k * 0.9 / math.Sqrt(2), truth.Brightness(north)},
		{"held-out", 0.270918485, k * 1.7 / math.Sqrt(6), truth.Brightness(heldOut)},
		{"held-out, flat", 0.318727629, k * 2 / math.Sqrt(6), Surface{Rho: k}.Brightness(heldOut)},
		{"flat excess %", 17.65, 100 * (2/1.7 - 1), 100 * (Surface{Rho: k}.Brightness(heldOut)/truth.Brightness(heldOut) - 1)},
	} {
		tol := 1e-9
		if c.brief > 1 {
			tol = 0.005 // the brief gives two decimals
		}
		near(t, c.name+" by hand", c.hand, c.brief, tol)
		near(t, c.name+" by code", c.code, c.hand, 1e-13)
		t.Logf("%-15s brief %.9f  recomputed %.12f", c.name, c.brief, c.hand)
	}
}

func TestRecoversReference(t *testing.T) {
	y := render(truth, three)
	r := mustSolve(t, three, y, 0)
	if r.Verdict != Identified {
		t.Fatalf("%+v", r)
	}
	rho, p, q := closedForm(y[0], y[1], y[2])
	near(t, "rho", r.Surface.Rho, truth.Rho, exactTolerance)
	near(t, "p", r.Surface.P, truth.P, exactTolerance)
	near(t, "q", r.Surface.Q, truth.Q, exactTolerance)
	near(t, "closed-form distance", distance(r.Surface, Surface{rho, p, q}), 0, exactTolerance)

	want := truth.Brightness(heldOut)
	near(t, "held-out", r.Surface.Brightness(heldOut), want, exactTolerance)
	flat := Surface{Rho: y[0]}
	near(t, "flat under the zenith light", flat.Brightness(zenith), y[0], 1e-15)
	excess := flat.Brightness(heldOut)/want - 1
	if excess < 0.17 {
		t.Errorf("flat explanation is only %.2f %% off, it should fail", 100*excess)
	}
	t.Logf("recovered %+v, conditioning %.4f", r.Surface, r.Conditioning)
	t.Logf("held-out %.9f, truth %.9f, flat %.9f (%+.2f %%)", r.Surface.Brightness(heldOut), want, flat.Brightness(heldOut), 100*excess)
}

// One case could pass by luck, so compare with the closed form on many.
func TestMatchesClosedFormOnRandomSurfaces(t *testing.T) {
	rng, tried, worst := rand.New(rand.NewSource(1)), 0, 0.0
	for i := 0; i < 2000; i++ {
		s := Surface{0.05 + 0.9*rng.Float64(), 3*rng.Float64() - 1.5, 3*rng.Float64() - 1.5}
		y := render(s, three)
		if math.Min(y[1], y[2]) < 1e-3 {
			continue // clamped: the closed form does not apply
		}
		tried++
		r := mustSolve(t, three, y, 0)
		if r.Verdict != Identified {
			t.Fatalf("%+v gave %+v", s, r)
		}
		rho, p, q := closedForm(y[0], y[1], y[2])
		worst = math.Max(worst, distance(r.Surface, Surface{rho, p, q}))
	}
	near(t, "worst distance", worst, 0, 1e-6)
	t.Logf("%d surfaces, worst relative distance to the closed form %.1e", tried, worst)
}

func TestStarts(t *testing.T) {
	r := mustSolve(t, three, render(truth, three), 0)
	if r.Agreeing != len(starts) || r.Spread > exactTolerance {
		t.Errorf("%d of %d starts agree, spread %g", r.Agreeing, len(starts), r.Spread)
	}
	t.Logf("three lights: %d of %d starts agree, spread %.1e", r.Agreeing, len(starts), r.Spread)

	// Without the rank gate, a repeated light is fitted perfectly by every
	// start, each with its own answer.
	same := []Vec{zenith, zenith, zenith}
	y := render(truth, same)
	_, residual, agreeing, spread := compare(fitAll(same, y), same, y)
	if residual > 1e-7 || agreeing < 2 || spread < 0.5 {
		t.Errorf("repeated light: residual %g, %d starts, spread %g", residual, agreeing, spread)
	}
	t.Logf("repeated light, no gate: residual %.1e, %d starts fit, spread %.2f", residual, agreeing, spread)
}

type solver func([]Vec, []float64, float64) (Result, error)

// checkRefusals returns the first underdetermined case that the solver does
// not refuse. The real solver and the mutants go through the same check.
func checkRefusals(solve solver) error {
	for _, c := range []struct {
		name   string
		lights []Vec
		rank   int
	}{
		{"one light", []Vec{zenith}, 1},
		{"same light twice", []Vec{zenith, zenith}, 1},
		{"same light three times", []Vec{east, east, east}, 1},
		{"two lights", []Vec{zenith, east}, 2},
		{"two lights, one repeated", []Vec{zenith, east, east}, 2},
		{"three coplanar lights", []Vec{zenith, east, unit(-1, 0, 2)}, 2},
		{"two lit and one facing away", []Vec{zenith, east, away}, 2},
		{"only facing away", []Vec{away}, 0},
	} {
		r, err := solve(c.lights, render(truth, c.lights), 0)
		if err != nil {
			return fmt.Errorf("%s: %w", c.name, err)
		}
		if r.Verdict != Unidentifiable || r.Rank != c.rank {
			return fmt.Errorf("%s: %s with rank %d, want %s with rank %d", c.name, r.Verdict, r.Rank, Unidentifiable, c.rank)
		}
	}
	return nil
}

func TestRefusesUnderdetermined(t *testing.T) {
	if err := checkRefusals(Solve); err != nil {
		t.Error(err)
	}
}

// residualMutant trusts a zero residual, so a repeated Sun looks like success.
func residualMutant(lights []Vec, y []float64, sigma float64) (Result, error) {
	lit, litY, _ := split(lights, y, darkFloor)
	r := Result{Verdict: Unidentifiable, Lit: len(lit)}
	r.Rank, r.Conditioning = lightRank(lit)
	if len(lit) >= 2 { // it even refuses a single light, to be a fair mutant
		r.Surface, r.Residual, r.Agreeing, r.Spread = compare(fitAll(lit, litY), lit, litY)
		if r.Residual < residualFloor {
			r.Verdict = Identified
		}
	}
	return r, nil
}

// darkMutant counts clamped readings as constraints on the rank.
func darkMutant(lights []Vec, y []float64, sigma float64) (Result, error) {
	r, err := Solve(lights, y, sigma)
	if rank, _ := lightRank(lights); rank == 3 {
		r.Verdict = Identified
	}
	return r, err
}

func TestMutantsAreCaught(t *testing.T) {
	// Narrow check first: the mutant really does accept the repeated Sun.
	same := []Vec{zenith, zenith}
	if r, _ := residualMutant(same, render(truth, same), 0); r.Verdict != Identified {
		t.Fatalf("the residual mutant is not a mutant: %+v", r)
	}
	for name, m := range map[string]solver{"residual": residualMutant, "dark": darkMutant} {
		err := checkRefusals(m)
		if err == nil {
			t.Errorf("%s mutant passes the refusal check", name)
		}
		t.Logf("%s mutant fails with: %v", name, err)
	}
}

func TestFacingAway(t *testing.T) {
	// Two lit lights and a dark one: these two surfaces give the same three
	// readings, so refusing is the only right answer.
	lights := []Vec{zenith, east, away}
	if rank, _ := lightRank(lights); rank != 3 {
		t.Fatalf("rank %d: the three lights must be independent, or this test is empty", rank)
	}
	m := truth.scaledNormal()
	other := Surface{m[2] * math.Sqrt(1+truth.P*truth.P+0.5*0.5), truth.P, -0.5}
	a, b := render(truth, lights), render(other, lights)
	for i := range a {
		near(t, "twin reading", b[i], a[i], 1e-15)
	}
	if a[2] != 0 {
		t.Fatalf("the light facing away gives %v", a[2])
	}
	t.Logf("same readings %.6f from %+v and %+v", a, truth, other)

	// Three lit lights and a dark one: solved, and the zero must not be used
	// as if it were an exact n.l = 0.
	four := append(append([]Vec{}, three...), away)
	y := render(truth, four)
	r := mustSolve(t, four, y, 0)
	if r.Verdict != Identified || r.Lit != 3 {
		t.Fatalf("%+v", r)
	}
	near(t, "distance", distance(r.Surface, truth), 0, exactTolerance)
	naive := fit(four, y, starts[0])
	if distance(naive, truth) < 1e-3 {
		t.Error("using the clamped zero as an equation should bias the answer")
	}
	t.Logf("clamped zero used as an equation would give %+v", naive)

	// A zero where the surface must be lit is a contradiction, not a success.
	y = append(render(truth, three), 0)
	r = mustSolve(t, append(append([]Vec{}, three...), heldOut), y, 0)
	if r.Verdict != Inconsistent {
		t.Errorf("shadowed reading gave %+v", r)
	}
}

func TestInconsistentReadings(t *testing.T) {
	five := append(append([]Vec{}, three...), heldOut, unit(1, 1, 3))
	y := render(truth, five)
	y[3] *= 1.05
	if r := mustSolve(t, five, y, 0); r.Verdict != Inconsistent {
		t.Errorf("a 5 %% wrong reading gave %+v", r)
	}
	// An overhang has no slopes p, q: its normal points below the horizon.
	side := []Vec{unit(1, 0, 0), unit(1, 1, 0), unit(1, 0, 1)}
	m := Vec{0.4, 0, -0.1}
	r := mustSolve(t, side, []float64{dot(m, side[0]), dot(m, side[1]), dot(m, side[2])}, 0)
	if r.Verdict == Identified {
		t.Errorf("an overhang gave %+v", r)
	}
	t.Logf("overhang: %s, %s", r.Verdict, r.Reason)
}

// gaussian adds clipped noise; brightness cannot be negative.
func gaussian(y []float64, sigma float64, seed int64) []float64 {
	rng, out := rand.New(rand.NewSource(seed)), make([]float64, len(y))
	for i := range y {
		out[i] = math.Max(0, y[i]+sigma*rng.NormFloat64())
	}
	return out
}

func TestNearThreshold(t *testing.T) {
	// The third light leaves the plane of the first two as lift grows.
	lights := func(lift float64) []Vec { return []Vec{zenith, east, unit(-1, lift, 2)} }
	const sigma, seeds = 1e-3, 500
	for _, lift := range []float64{0, 0.001, 0.01, 0.03, 0.05, 0.1, 0.3, 1} {
		l := lights(lift)
		y := render(truth, l)
		r := mustSolve(t, l, y, 0)
		if want := r.Conditioning >= MinConditioning; (r.Verdict == Identified) != want {
			t.Errorf("lift %g: conditioning %g but %s", lift, r.Conditioning, r.Verdict)
		}
		// The fit is forced here, to show what the gate protects from.
		sum := 0.0
		for seed := int64(0); seed < seeds; seed++ {
			d := fit(l, gaussian(y, sigma, seed), starts[0]).Q - truth.Q
			sum += d * d
		}
		t.Logf("lift %-5g conditioning %.5f %-14s ungated: exact q error %.1e, RMS q error at 0.001 noise %.3f",
			lift, r.Conditioning, r.Verdict, math.Abs(fit(l, y, starts[0]).Q-truth.Q), math.Sqrt(sum/seeds))
	}
	// Find the crossing and look 1 % either side of it.
	lo, hi := 0.0, 1.0
	for i := 0; i < 60; i++ {
		mid := (lo + hi) / 2
		if _, c := lightRank(lights(mid)); c < MinConditioning {
			lo = mid
		} else {
			hi = mid
		}
	}
	below, above := lights(lo*0.99), lights(hi*1.01)
	if r := mustSolve(t, below, render(truth, below), 0); r.Verdict != Unidentifiable {
		t.Errorf("just below: %+v", r)
	}
	r := mustSolve(t, above, render(truth, above), 0)
	if r.Verdict != Identified {
		t.Errorf("just above: %+v", r)
	}
	near(t, "distance just above", distance(r.Surface, truth), 0, 1e-5)
	t.Logf("the verdict changes at lift %.5f", hi)
}

func TestNoiseGrowth(t *testing.T) {
	const seeds = 2000
	y := render(truth, three)
	// Linear theory, from the lights alone: RMS |error of rho*n| per unit noise.
	theory := 0.0
	for _, s := range singularValues(three) {
		theory += 1 / (s * s)
	}
	theory = math.Sqrt(theory)
	for _, sigma := range []float64{1e-4, 1e-3, 3e-3, 1e-2} {
		var rho, p, q, held, m float64
		for seed := int64(0); seed < seeds; seed++ {
			r := mustSolve(t, three, gaussian(y, sigma, seed), sigma)
			if r.Verdict != Identified {
				t.Fatalf("noise %g seed %d: %+v", sigma, seed, r)
			}
			s := r.Surface
			rho += (s.Rho - truth.Rho) * (s.Rho - truth.Rho)
			p += (s.P - truth.P) * (s.P - truth.P)
			q += (s.Q - truth.Q) * (s.Q - truth.Q)
			d := s.Brightness(heldOut) - truth.Brightness(heldOut)
			held += d * d
			a, b := s.scaledNormal(), truth.scaledNormal()
			e := Vec{a[0] - b[0], a[1] - b[1], a[2] - b[2]}
			m += dot(e, e)
		}
		rms := func(sum float64) float64 { return math.Sqrt(sum / seeds) }
		near(t, fmt.Sprintf("noise %g: gain over theory", sigma), rms(m)/sigma/theory, 1, 0.05)
		t.Logf("noise %.4f: RMS error rho %.5f  p %.5f  q %.5f  held-out %.5f  rho*n gain %.3f (theory %.3f)",
			sigma, rms(rho), rms(p), rms(q), rms(held), rms(m)/sigma, theory)
	}
}

func TestBadInputIsRefused(t *testing.T) {
	good, nan, inf := render(truth, three), math.NaN(), math.Inf(1)
	for name, c := range map[string]struct {
		lights []Vec
		y      []float64
		sigma  float64
	}{
		"empty":            {nil, nil, 0},
		"mismatch":         {three, good[:2], 0},
		"negative reading": {three, []float64{0.3, -0.1, 0.2}, 0},
		"NaN reading":      {three, []float64{0.3, nan, 0.2}, 0},
		"infinite reading": {three, []float64{0.3, inf, 0.2}, 0},
		"zero light":       {[]Vec{zenith, east, {}}, good, 0},
		"NaN light":        {[]Vec{zenith, east, {nan, 0, 1}}, good, 0},
		"infinite light":   {[]Vec{zenith, east, {inf, 0, 1}}, good, 0},
		"light not unit":   {[]Vec{zenith, east, {0, 1, 1}}, good, 0},
		"negative noise":   {three, good, -1},
		"NaN noise":        {three, good, nan},
	} {
		if r, err := Solve(c.lights, c.y, c.sigma); err == nil {
			t.Errorf("%s accepted: %+v", name, r)
		} else {
			t.Logf("%-17s %v", name, err)
		}
	}
}
