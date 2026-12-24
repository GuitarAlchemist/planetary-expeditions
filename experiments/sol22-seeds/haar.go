package main

import "math"

// haar is one 2-D orthonormal transform down to a single mean. Each level holds
// left-right, top-bottom and diagonal details; level 0 is the finest.
func haar(h []float64, n int) (base float64, levels [][3][]float64) {
	for ; n > 1; n /= 2 {
		m := n / 2
		next := make([]float64, m*m)
		var d [3][]float64
		for k := range d {
			d[k] = make([]float64, m*m)
		}
		for i := range next {
			y, x := 2*(i/m), 2*(i%m)
			a, b, c, e := h[y*n+x], h[y*n+x+1], h[(y+1)*n+x], h[(y+1)*n+x+1]
			next[i] = (a + b + c + e) / 2
			d[0][i], d[1][i], d[2][i] = (a-b+c-e)/2, (a+b-c-e)/2, (a-b-c+e)/2
		}
		h, levels = next, append(levels, d)
	}
	return h[0], levels
}

func unhaar(base float64, levels [][3][]float64) []float64 {
	h, m := []float64{base}, 1
	for l := len(levels) - 1; l >= 0; l-- {
		d, n := levels[l], 2*m
		up := make([]float64, n*n)
		for i, s := range h {
			y, x := 2*(i/m), 2*(i%m)
			p, q, r := d[0][i], d[1][i], d[2][i]
			up[y*n+x], up[y*n+x+1] = (s+p+q+r)/2, (s-p+q-r)/2
			up[(y+1)*n+x], up[(y+1)*n+x+1] = (s+p-q-r)/2, (s-p-q+r)/2
		}
		h, m = up, n
	}
	return h
}

// Bands holds mean squared height per cell, m^2, for each level. Added over all
// levels and directions it gives the mean squared height of the window.
type Bands struct {
	Across []float64 `json:"left_right_m2"` // image-column direction; physical tangent scale is unmeasured
	Upward []float64 `json:"top_bottom_m2"` // image-row direction; physical tangent scale is unmeasured
	Mixed  []float64 `json:"diagonal_m2"`
}

func bands(h []float64) (b Bands) {
	n := int(math.Round(math.Sqrt(float64(len(h)))))
	_, levels := haar(h, n)
	for _, l := range levels {
		var e [3]float64
		for k := range e {
			for _, v := range l[k] {
				e[k] += v * v / float64(len(h))
			}
		}
		b.Across, b.Upward, b.Mixed = append(b.Across, e[0]), append(b.Upward, e[1]), append(b.Mixed, e[2])
	}
	return
}

func rms(h []float64) float64 {
	s := 0.0
	for _, v := range h {
		s += v * v
	}
	return math.Sqrt(s / float64(len(h)))
}
