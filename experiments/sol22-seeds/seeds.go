package main

import (
	"math"
	"math/rand/v2"
)

const (
	seedCount      = 6
	minCalibration = 12 // the same support floors as the Sol 3 seed bank
	minHoldout     = 8
	controlDraws   = 200
)

// feature describes a patch by the logarithm of its band energies.
func feature(h []float64) (f []float64) {
	b := bands(h)
	for l := range b.Across {
		f = append(f, math.Log(math.Max(b.Across[l], 1e-16)), math.Log(math.Max(b.Upward[l], 1e-16)))
	}
	return
}

// Scaler centres and scales features with calibration windows only.
type Scaler struct{ Mid, Width []float64 }

func fitScaler(cal []Window) (s Scaler) {
	for k := range feature(cal[0].H) {
		var v []float64
		for _, w := range cal {
			v = append(v, feature(w.H)[k])
		}
		s.Mid = append(s.Mid, quantile(v, .5))
		s.Width = append(s.Width, math.Max(quantile(v, .75)-quantile(v, .25), .25))
	}
	return
}

func (s Scaler) apply(h []float64) []float64 {
	f := feature(h)
	for k := range f {
		f[k] = (f[k] - s.Mid[k]) / s.Width[k]
	}
	return f
}

func (s Scaler) all(ws []Window) (z [][]float64) {
	for _, w := range ws {
		z = append(z, s.apply(w.H))
	}
	return
}

func apart(a, b []float64) float64 {
	s := 0.0
	for k := range a {
		s += (a[k] - b[k]) * (a[k] - b[k])
	}
	return math.Sqrt(s)
}

// pick starts from the most typical calibration window, then keeps adding the
// one farthest from those already chosen: the Sol 3 rule.
func pick(z [][]float64, count int) (chosen []int) {
	zero := make([]float64, len(z[0]))
	first := 0
	for i := range z {
		if apart(z[i], zero) < apart(z[first], zero) {
			first = i
		}
	}
	for chosen = []int{first}; len(chosen) < min(count, len(z)); {
		best, far := -1, 0.0
		for i := range z {
			d := math.Inf(1)
			for _, j := range chosen {
				d = min(d, apart(z[i], z[j]))
			}
			if d > far {
				best, far = i, d
			}
		}
		if best < 0 {
			break // only copies are left
		}
		chosen = append(chosen, best)
	}
	return
}

// energyDistance is 0 when two sets have the same distribution.
func energyDistance(a, b [][]float64) float64 {
	mean := func(p, q [][]float64) float64 {
		s := 0.0
		for _, x := range p {
			for _, y := range q {
				s += apart(x, y)
			}
		}
		return s / float64(len(p)*len(q))
	}
	return 2*mean(a, b) - mean(a, a) - mean(b, b)
}

func take(z [][]float64, index []int) (out [][]float64) {
	for _, i := range index {
		out = append(out, z[i])
	}
	return
}

type Check struct {
	Status        string     `json:"status"`
	Seeds         float64    `json:"energy_distance_seed_set"`
	Single        float64    `json:"energy_distance_most_typical_window_alone"`
	SinglesBetter int        `json:"single_calibration_windows_that_beat_the_set"`
	SinglesTried  int        `json:"single_calibration_windows_tried"`
	Random        [3]float64 `json:"energy_distance_random_sets_p05_p50_p95"`
	Shuffled      [3]float64 `json:"energy_distance_shuffled_cells_p05_p50_p95"`
}

// check compares the finished seeds with the holdout. The set wins if it beats the typical single window and the median of its own shuffled cells,
// which keep every height but lose the layout.
func check(cal, held []Window, seeds []int, s Scaler) Check {
	z, target := s.all(cal), s.all(held)
	c := Check{Status: "SET_DOES_NOT_BEAT_SINGLE", Seeds: energyDistance(take(z, seeds), target), Single: energyDistance(take(z, seeds[:1]), target), SinglesTried: len(z)}
	for i := range z {
		if energyDistance(z[i:i+1], target) < c.Seeds {
			c.SinglesBetter++
		}
	}
	rng := rand.New(rand.NewPCG(22, 3))
	var random, shuffled []float64
	for range controlDraws {
		random = append(random, energyDistance(take(z, rng.Perm(len(z))[:len(seeds)]), target))
		var mixed [][]float64
		for _, i := range seeds {
			h := make([]float64, len(cal[i].H))
			for k, j := range rng.Perm(len(h)) {
				h[k] = cal[i].H[j]
			}
			mixed = append(mixed, s.apply(h))
		}
		shuffled = append(shuffled, energyDistance(mixed, target))
	}
	for k, q := range []float64{.05, .5, .95} {
		c.Random[k], c.Shuffled[k] = quantile(random, q), quantile(shuffled, q)
	}
	if c.Seeds < c.Single && c.Seeds < c.Shuffled[1] {
		c.Status = "SET_BEATS_SINGLE_AND_SHUFFLED"
	}
	return c
}
