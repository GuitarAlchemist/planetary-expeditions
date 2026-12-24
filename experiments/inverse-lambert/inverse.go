package main

import (
	"fmt"
	"math"
)

// Vec is a direction or a scaled normal: x and y across the ground, z up.
type Vec [3]float64

func dot(a, b Vec) float64 { return a[0]*b[0] + a[1]*b[1] + a[2]*b[2] }

func unit(x, y, z float64) Vec {
	n := math.Sqrt(x*x + y*y + z*z)
	return Vec{x / n, y / n, z / n}
}

// Surface is a matte patch with normal normalize(P, Q, 1).
type Surface struct{ Rho, P, Q float64 }

// scaledNormal is rho*n. Brightness is linear in it wherever the light reaches.
func (s Surface) scaledNormal() Vec {
	k := s.Rho / math.Sqrt(1+s.P*s.P+s.Q*s.Q)
	return Vec{k * s.P, k * s.Q, k}
}

// Brightness is rho * max(0, n.l) for a unit light direction.
func (s Surface) Brightness(l Vec) float64 { return math.Max(0, dot(s.scaledNormal(), l)) }

type Verdict string

const (
	Identified     Verdict = "IDENTIFIED"
	Unidentifiable Verdict = "UNIDENTIFIABLE" // several surfaces explain the readings
	Inconsistent   Verdict = "INCONSISTENT"   // no acceptable fit found, not a proof of infeasibility
)

const (
	// MinConditioning is the smallest accepted ratio between the smallest and
	// largest singular value of the lit light matrix. It is a choice, not a
	// law: at 0.02 noise can be amplified about 30 times, so noise of 0.001 gives
	// slope errors near 0.1. Exact data could be solved well below it.
	MinConditioning = 0.02
	darkFloor       = 1e-9 // without noise, anything below is a dark reading
	residualFloor   = 1e-6 // without noise, a good fit is at least this close
	agreeTolerance  = 1e-4 // relative distance allowed between two starts
)

type Result struct {
	Verdict      Verdict
	Reason       string
	Surface      Surface // meaningful only when Identified
	Lit, Rank    int     // readings above the dark floor, and their light rank
	Conditioning float64 // smallest / largest singular value, lit lights only
	Residual     float64 // largest absolute misfit over the lit readings
	Agreeing     int     // starts that reached the best fit
	Spread       float64 // largest relative distance between those starts
}

// starts are deliberately far apart, and none is the reference answer.
var starts = []Surface{{0.5, 0, 0}, {0.1, 1, 1}, {0.9, -1, 1}, {0.3, 1, -1}, {0.7, -1, -1}, {0.05, 3, 0}, {1, 0, -3}}

// Solve recovers the surface, or says why it cannot. sigma is the known
// standard deviation of the noise, 0 for exact readings. An error means the
// input itself is unusable.
func Solve(lights []Vec, y []float64, sigma float64) (Result, error) {
	if err := validate(lights, y, sigma); err != nil {
		return Result{}, err
	}
	// A clamped reading only says m.l <= 0. That is an inequality, so it must
	// not raise the rank; it is checked after the fit instead.
	floor := math.Max(darkFloor, 3*sigma)
	litLights, litY, darkLights := split(lights, y, floor)

	r := Result{Lit: len(litY)}
	r.Rank, r.Conditioning = lightRank(litLights)
	if r.Rank < 3 {
		// Decided before any fit: the residual would be zero here too.
		r.Verdict = Unidentifiable
		r.Reason = fmt.Sprintf("lit lights have rank %d, 3 needed", r.Rank)
		return r, nil
	}

	fits := fitAll(litLights, litY)
	r.Surface, r.Residual, r.Agreeing, r.Spread = compare(fits, litLights, litY)
	switch {
	case !(r.Residual <= math.Max(residualFloor, 4*sigma)):
		r.Verdict, r.Reason = Inconsistent, "no acceptable matte fit found for the lit readings"
	case r.Agreeing < 2 || r.Spread > agreeTolerance:
		r.Verdict, r.Reason = Unidentifiable, "different starts fit equally well with different answers"
	default:
		r.Verdict = Identified
		// The recovered surface has its own error, hence the wider margin.
		margin := floor + math.Max(residualFloor, 4*sigma)
		for _, l := range darkLights {
			if r.Surface.Brightness(l) > margin {
				r.Verdict, r.Reason = Inconsistent, "a dark reading should have been lit (a cast shadow?)"
			}
		}
	}
	return r, nil
}

func validate(lights []Vec, y []float64, sigma float64) error {
	if len(lights) == 0 || len(lights) != len(y) {
		return fmt.Errorf("%d lights for %d readings", len(lights), len(y))
	}
	if !(sigma >= 0) || math.IsInf(sigma, 0) {
		return fmt.Errorf("noise %v is not a finite value >= 0", sigma)
	}
	for i, l := range lights {
		if !(y[i] >= 0) || math.IsInf(y[i], 0) {
			return fmt.Errorf("reading %d is %v, not a finite value >= 0", i, y[i])
		}
		// A longer vector would silently mean a stronger lamp, which the
		// model does not have. This also catches zero, NaN and infinity.
		if n := math.Sqrt(dot(l, l)); !(math.Abs(n-1) <= 1e-6) {
			return fmt.Errorf("light %d has length %v, not 1", i, n)
		}
	}
	return nil
}

func split(lights []Vec, y []float64, floor float64) (lit []Vec, litY []float64, dark []Vec) {
	for i, l := range lights {
		if y[i] > floor {
			lit, litY = append(lit, l), append(litY, y[i])
		} else {
			dark = append(dark, l)
		}
	}
	return
}

// lightRank counts singular values above MinConditioning times the largest,
// and returns smallest / largest. They are the square roots of the
// eigenvalues of the 3x3 matrix sum(l l^T).
func lightRank(lights []Vec) (rank int, conditioning float64) {
	s := singularValues(lights)
	lo, hi := math.Min(s[0], math.Min(s[1], s[2])), math.Max(s[0], math.Max(s[1], s[2]))
	if hi == 0 {
		return 0, 0
	}
	for _, v := range s {
		if v >= MinConditioning*hi {
			rank++
		}
	}
	return rank, lo / hi
}

func singularValues(lights []Vec) (s Vec) {
	var a [3][3]float64
	for _, l := range lights {
		for i := range a {
			for j := range a {
				a[i][j] += l[i] * l[j]
			}
		}
	}
	// Jacobi rotations; a 3x3 matrix settles in far fewer than 12 sweeps.
	for sweep := 0; sweep < 12; sweep++ {
		for _, e := range [][2]int{{0, 1}, {0, 2}, {1, 2}} {
			i, j := e[0], e[1]
			if a[i][j] == 0 {
				continue
			}
			sin, cos := math.Sincos(0.5 * math.Atan2(2*a[i][j], a[j][j]-a[i][i]))
			for k := range a {
				a[k][i], a[k][j] = cos*a[k][i]-sin*a[k][j], sin*a[k][i]+cos*a[k][j]
			}
			for k := range a {
				a[i][k], a[j][k] = cos*a[i][k]-sin*a[j][k], sin*a[i][k]+cos*a[j][k]
			}
		}
	}
	for i := range s {
		s[i] = math.Sqrt(math.Max(0, a[i][i]))
	}
	return s
}

func fitAll(lights []Vec, y []float64) []Surface {
	fits := make([]Surface, len(starts))
	for i, s := range starts {
		fits[i] = fit(lights, y, s)
	}
	return fits
}

// fit is a damped least-squares descent (Levenberg-Marquardt) from one start,
// on lit readings only, so the clamp never flattens the slope it follows. It
// steps in log(rho) to keep rho positive.
func fit(lights []Vec, y []float64, s Surface) Surface {
	damping, cost := 1e-2, squaredError(lights, y, s)
	for iter := 0; iter < 300 && damping < 1e12; iter++ {
		var a [3]Vec // J^T J
		var g Vec    // J^T residual
		n2 := 1 + s.P*s.P + s.Q*s.Q
		k := s.Rho / math.Sqrt(n2)
		for i, l := range lights {
			b := dot(s.scaledNormal(), l)
			j := Vec{b, k*l[0] - b*s.P/n2, k*l[1] - b*s.Q/n2}
			for r := range a {
				g[r] += j[r] * (b - y[i])
				for c := range a {
					a[r][c] += j[r] * j[c]
				}
			}
		}
		for r := range a {
			a[r][r] += damping
		}
		d := solve3(a, g)
		next := Surface{s.Rho * math.Exp(-d[0]), s.P - d[1], s.Q - d[2]}
		if c := squaredError(lights, y, next); c < cost {
			s, cost = next, c
			damping = math.Max(damping/10, 1e-10)
		} else {
			damping *= 10
		}
	}
	return s
}

func squaredError(lights []Vec, y []float64, s Surface) (sum float64) {
	m := s.scaledNormal()
	for i, l := range lights {
		d := dot(m, l) - y[i]
		sum += d * d
	}
	return sum
}

// solve3 is Cramer's rule for a symmetric matrix.
func solve3(a [3]Vec, b Vec) Vec {
	cross := func(u, v Vec) Vec {
		return Vec{u[1]*v[2] - u[2]*v[1], u[2]*v[0] - u[0]*v[2], u[0]*v[1] - u[1]*v[0]}
	}
	c0, c1, c2 := cross(a[1], a[2]), cross(a[2], a[0]), cross(a[0], a[1])
	det := dot(a[0], c0)
	return Vec{dot(b, c0) / det, dot(b, c1) / det, dot(b, c2) / det}
}

// compare keeps the starts that fit as well as the best one and measures how
// far apart their answers are.
func compare(fits []Surface, lights []Vec, y []float64) (best Surface, residual float64, agreeing int, spread float64) {
	worst := func(s Surface) (w float64) {
		m := s.scaledNormal()
		for i, l := range lights {
			w = math.Max(w, math.Abs(dot(m, l)-y[i]))
		}
		return w
	}
	best, residual = fits[0], worst(fits[0])
	for _, s := range fits[1:] {
		if w := worst(s); w < residual {
			best, residual = s, w
		}
	}
	for _, s := range fits {
		if worst(s) <= residual+1e-7 {
			agreeing++
			spread = math.Max(spread, distance(s, best))
		}
	}
	return
}

// distance is the largest parameter difference, relative once above 1.
func distance(a, b Surface) float64 {
	rel := func(x, y float64) float64 { return math.Abs(x-y) / (1 + math.Abs(y)) }
	return math.Max(rel(a.Rho, b.Rho), math.Max(rel(a.P, b.P), rel(a.Q, b.Q)))
}
