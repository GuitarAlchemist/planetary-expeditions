package main

import "math"

// Unknown is an abstention: the question cannot be answered from this input.
type Unknown struct{ Reason string }

func (u Unknown) Error() string { return "UNKNOWN: " + u.Reason }

// Ground is a height grid. Class 0 means UNKNOWN ground, where nothing may be placed.
type Ground struct {
	Cols, Rows      int
	MetresPerSample float64
	Z               []float64
	Class           []uint8
}

// Region is a rectangle in metres, in the frame of the ground.
type Region struct{ X0, Y0, X1, Y1 float64 }

func (r Region) area() float64 { return (r.X1 - r.X0) * (r.Y1 - r.Y0) }

// inside says whether a disc of radius a lies wholly in the region (a may be 0).
func (r Region) inside(x, y, a float64) bool {
	return x-a >= r.X0 && x+a < r.X1 && y-a >= r.Y0 && y+a < r.Y1
}

// distance is the shortest distance between two regions, 0 if they touch or overlap.
func (r Region) distance(o Region) float64 {
	dx := math.Max(0, math.Max(o.X0-r.X1, r.X0-o.X1))
	dy := math.Max(0, math.Max(o.Y0-r.Y1, r.Y0-o.Y1))
	return math.Hypot(dx, dy)
}

// Relief holds what the density and the marks may depend on. A cell without
// enough known neighbours to measure relief is treated as UNKNOWN ground.
type Relief struct {
	g                     *Ground
	slope, height, aspect []float64
	class                 []uint8
}

func newRelief(g *Ground, radius float64) (*Relief, error) {
	m := g.MetresPerSample
	if !(m > 0) || math.IsInf(m, 0) {
		return nil, Unknown{"metres per sample is missing"}
	}
	n := g.Cols * g.Rows
	if n == 0 || len(g.Z) != n || len(g.Class) != n {
		return nil, Unknown{"the ground grid is empty or its arrays do not match its size"}
	}
	w := int(math.Round(radius / m))
	if w < 2 {
		return nil, Unknown{"the ground samples are too coarse for the relief radius"}
	}
	known := func(c, r int) bool {
		if c < 0 || r < 0 || c >= g.Cols || r >= g.Rows {
			return false
		}
		i := r*g.Cols + c
		return g.Class[i] != 0 && !math.IsNaN(g.Z[i]) && !math.IsInf(g.Z[i], 0)
	}
	// Summed areas over known cells give the mean height of the surroundings.
	W := g.Cols + 1
	sum, cnt := make([]float64, W*(g.Rows+1)), make([]float64, W*(g.Rows+1))
	for r := 0; r < g.Rows; r++ {
		for c := 0; c < g.Cols; c++ {
			z, k := 0.0, 0.0
			if known(c, r) {
				z, k = g.Z[r*g.Cols+c], 1
			}
			i := (r+1)*W + c + 1
			sum[i] = z + sum[i-1] + sum[i-W] - sum[i-W-1]
			cnt[i] = k + cnt[i-1] + cnt[i-W] - cnt[i-W-1]
		}
	}
	// gradient uses the widest known span up to half the radius on each side.
	gradient := func(c, r, dc, dr int) (float64, bool) {
		lo, hi := 0, 0
		for lo < w/2 && known(c-(lo+1)*dc, r-(lo+1)*dr) {
			lo++
		}
		for hi < w/2 && known(c+(hi+1)*dc, r+(hi+1)*dr) {
			hi++
		}
		if lo+hi < 2 {
			return 0, false
		}
		a, b := g.Z[(r-lo*dr)*g.Cols+c-lo*dc], g.Z[(r+hi*dr)*g.Cols+c+hi*dc]
		return (b - a) / (float64(lo+hi) * m), true
	}
	f := &Relief{g, make([]float64, n), make([]float64, n), make([]float64, n), make([]uint8, n)}
	for r := 0; r < g.Rows; r++ {
		for c := 0; c < g.Cols; c++ {
			if !known(c, r) {
				continue
			}
			gx, ok1 := gradient(c, r, 1, 0)
			gy, ok2 := gradient(c, r, 0, 1)
			if !ok1 || !ok2 {
				continue
			}
			i := r*g.Cols + c
			x0, x1 := max(0, c-w), min(g.Cols, c+w+1)
			y0, y1 := max(0, r-w)*W, min(g.Rows, r+w+1)*W
			box := func(s []float64) float64 { return s[y1+x1] - s[y1+x0] - s[y0+x1] + s[y0+x0] }
			f.slope[i], f.aspect[i] = math.Hypot(gx, gy), math.Atan2(gy, gx)
			f.height[i] = g.Z[i] - box(sum)/box(cnt)
			f.class[i] = g.Class[i]
		}
	}
	return f, nil
}

// cell returns the index of the known cell under a point, or -1.
func (f *Relief) cell(x, y float64) int {
	c, r := int(math.Floor(x/f.g.MetresPerSample)), int(math.Floor(y/f.g.MetresPerSample))
	if c < 0 || r < 0 || c >= f.g.Cols || r >= f.g.Rows || f.class[r*f.g.Cols+c] == 0 {
		return -1
	}
	return r*f.g.Cols + c
}

// discKnown says whether every cell a disc touches is known ground.
func (f *Relief) discKnown(x, y, a float64) bool {
	m := f.g.MetresPerSample
	for r := int(math.Floor((y - a) / m)); r <= int(math.Floor((y+a)/m)); r++ {
		for c := int(math.Floor((x - a) / m)); c <= int(math.Floor((x+a)/m)); c++ {
			dx := x - math.Min(math.Max(x, float64(c)*m), float64(c+1)*m)
			dy := y - math.Min(math.Max(y, float64(r)*m), float64(r+1)*m)
			if dx*dx+dy*dy > a*a {
				continue
			}
			if c < 0 || r < 0 || c >= f.g.Cols || r >= f.g.Rows || f.class[r*f.g.Cols+c] == 0 {
				return false
			}
		}
	}
	return true
}

// each visits the known cells whose centre is in the region.
func (f *Relief) each(r Region, visit func(i int)) {
	m := f.g.MetresPerSample
	for y := 0; y < f.g.Rows; y++ {
		for x := 0; x < f.g.Cols; x++ {
			i := y*f.g.Cols + x
			if f.class[i] != 0 && r.inside((float64(x)+.5)*m, (float64(y)+.5)*m, 0) {
				visit(i)
			}
		}
	}
}
