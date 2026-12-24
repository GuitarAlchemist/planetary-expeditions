package main

import "math"

// Selection rule. It uses support, distance and facing only, never relief or
// band energy, so it cannot favour a score.
type Rule struct {
	CellM     float64 `json:"cell_across_m"`  // one height sample
	Cells     int     `json:"cells_per_side"` // power of two
	MinFill   float64 `json:"min_valid_fraction_per_cell"`
	MinCellPx float64 `json:"min_cell_px"`                   // widest NASA range filter window
	MinFacing float64 `json:"min_facing"`                    // |normal . sight|; 1 is square-on
	MaxJumpM  float64 `json:"max_jump_along_sight_m_per_px"` // larger steps are hidden edges
	StridePx  int     `json:"scan_stride_px"`
	GapPx     int     `json:"holdout_gap_px"`
}

// Window is one observed patch. Heights are metres above its own mean plane,
// positive toward the camera, row-major, first row at the top of the picture.
type Window struct {
	X, Y, Size, CellPx int
	RangeM, Facing     float64
	Normal             vec
	H                  []float64
}

// smallest returns the unit eigenvector of the smallest eigenvalue of a
// symmetric 3x3 matrix (Jacobi rotations): the normal of the best plane.
func smallest(m [3]vec) vec {
	e := [3]vec{{1, 0, 0}, {0, 1, 0}, {0, 0, 1}} // columns are eigenvectors
	for range 30 {
		for _, pq := range [3][2]int{{0, 1}, {0, 2}, {1, 2}} {
			p, q := pq[0], pq[1]
			if m[p][q] == 0 {
				continue
			}
			t := .5 * math.Atan2(2*m[p][q], m[q][q]-m[p][p])
			c, s := math.Cos(t), math.Sin(t)
			for k := range 3 {
				m[k][p], m[k][q] = c*m[k][p]-s*m[k][q], s*m[k][p]+c*m[k][q]
			}
			for k := range 3 {
				m[p][k], m[q][k] = c*m[p][k]-s*m[q][k], s*m[p][k]+c*m[q][k]
				e[k][p], e[k][q] = c*e[k][p]-s*e[k][q], s*e[k][p]+c*e[k][q]
			}
		}
	}
	b := 0
	for k := range 3 {
		if m[k][k] < m[b][b] {
			b = k
		}
	}
	return vec{e[0][b], e[1][b], e[2][b]}
}

// measure turns one pixel square into cell heights, or refuses it.
func (r Rule) measure(c *Cloud, x0, y0, cell int) (Window, bool) {
	size := cell * r.Cells
	w := Window{X: x0, Y: y0, Size: size, CellPx: cell}
	if x0 < 0 || y0 < 0 || x0+size > c.W || y0+size > c.H {
		return w, false
	}
	n := make([]float64, r.Cells*r.Cells)
	var mean vec
	total := 0.0
	for y := range size {
		for x := range size {
			if i := (y0+y)*c.W + x0 + x; c.OK[i] {
				n[y/cell*r.Cells+x/cell]++
				mean = mean.add(c.P[i])
				total++
			}
		}
	}
	for _, k := range n {
		if k < r.MinFill*float64(cell*cell) {
			return w, false
		}
	}
	mean = mean.mul(1 / total)
	sight := mean.sub(c.Left.C)
	w.RangeM = sight.norm()
	sight = sight.mul(1 / w.RangeM)
	var m [3]vec
	last := make([]int, size) // previous valid row in each column, plus one
	for y := range size {
		left := -1
		for x := range size {
			i := (y0+y)*c.W + x0 + x
			if !c.OK[i] {
				continue
			}
			if left >= 0 && math.Abs(c.P[i].sub(c.P[i-x+left]).dot(sight)) > r.MaxJumpM*float64(x-left) {
				return w, false
			}
			if g := y + 1 - last[x]; last[x] > 0 && math.Abs(c.P[i].sub(c.P[i-g*c.W]).dot(sight)) > r.MaxJumpM*float64(g) {
				return w, false
			}
			left, last[x] = x, y+1
			d := c.P[i].sub(mean)
			for a := range 3 {
				m[a] = m[a].add(d.mul(d[a]))
			}
		}
	}
	w.Normal = smallest(m)
	if w.Normal.dot(sight) > 0 {
		w.Normal = w.Normal.mul(-1)
	}
	w.Facing = -w.Normal.dot(sight)
	if w.Facing < r.MinFacing {
		return w, false
	}
	w.H = make([]float64, len(n))
	for y := range size {
		for x := range size {
			if i := (y0+y)*c.W + x0 + x; c.OK[i] {
				k := y/cell*r.Cells + x/cell
				w.H[k] += c.P[i].sub(mean).dot(w.Normal) / n[k]
			}
		}
	}
	return w, true
}

// place scans rows from the top and keeps every window that passes and does
// not overlap an earlier one. Only columns x0 to x1 are read.
func (r Rule) place(c *Cloud, x0, x1 int) (out []Window) {
	f, _ := c.Left.focal()
	for y := 0; y < c.H; y += r.StridePx {
	next:
		for x := x0; x < x1; x += r.StridePx {
			i := y*c.W + x
			if !c.OK[i] {
				continue
			}
			px := r.CellM * f / c.P[i].sub(c.Left.C).norm()
			cell := int(math.Round(px))
			if px < r.MinCellPx || x+cell*r.Cells > x1 {
				continue
			}
			for _, o := range out {
				if x < o.X+o.Size && o.X < x+cell*r.Cells && y < o.Y+o.Size && o.Y < y+cell*r.Cells {
					continue next
				}
			}
			if w, ok := r.measure(c, x, y, cell); ok {
				out = append(out, w)
			}
		}
	}
	return
}

func (r Rule) split(c *Cloud) (calibration, holdout []Window) {
	return r.place(c, 0, c.W/2-r.GapPx/2), r.place(c, c.W/2+r.GapPx/2, c.W)
}
