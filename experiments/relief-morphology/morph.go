package main

import "math"

// State says where a height came from. Only Measured heights are ever used.
type State byte

const (
	Unknown State = iota
	Measured
	MadeUp
)

// Grid holds measured heights in mm on a square grid. Every other place is NaN.
// Go's min gives NaN when any input is NaN, so "not measured" spreads by itself
// through each pass and no separate mask can fall out of step.
type Grid struct {
	W, H  int
	MM    float64 // grid spacing
	Z     []float64
	Count [3]int // places per State
}

// NewGrid drops every height that was not measured, made-up ones included.
func NewGrid(w, h int, mm float64, z []float64, state []State) Grid {
	g := Grid{W: w, H: h, MM: mm, Z: make([]float64, w*h)}
	for i := range g.Z {
		g.Count[state[i]]++
		g.Z[i] = math.NaN()
		if state[i] == Measured {
			g.Z[i] = z[i]
		}
	}
	return g
}

// Radius turns an element side in mm into cells either side of the centre.
// The side really used is (2r+1) cells.
func (g Grid) Radius(sideMM float64) int {
	return max(1, int(math.Round((sideMM/g.MM-1)/2)))
}

// erode takes the lowest height in a flat square of side 2r+1. A square that
// leaves the grid, or holds one NaN, gives NaN.
func erode(z []float64, w, h, r int) []float64 {
	rows, out := make([]float64, w*h), make([]float64, w*h)
	for i := range z {
		x := i % w
		if x < r || x+r >= w {
			rows[i] = math.NaN()
			continue
		}
		m := z[i-r]
		for _, v := range z[i-r+1 : i+r+1] {
			m = min(m, v)
		}
		rows[i] = m
	}
	for y := 0; y < h; y++ {
		line := out[y*w : (y+1)*w]
		if y < r || y+r >= h {
			for x := range line {
				line[x] = math.NaN()
			}
			continue
		}
		copy(line, rows[(y-r)*w:])
		for k := y - r + 1; k <= y+r; k++ {
			for x, v := range rows[k*w : (k+1)*w] {
				line[x] = min(line[x], v)
			}
		}
	}
	return out
}

func negate(z []float64) []float64 {
	out := make([]float64, len(z))
	for i, v := range z {
		out[i] = -v
	}
	return out
}

// open is an erosion then a dilation (the erosion of the negative, negated).
// The second pass reads results of the first, so NaN reaches 2r, not r.
func open(z []float64, w, h, r int) []float64 {
	return negate(erode(negate(erode(z, w, h, r)), w, h, r))
}

// TopHat gives height minus opening (things that stand up) or, for hollows,
// closing minus height, which is the same sum on the ground turned upside down.
// NaN means UNKNOWN: some height within 2r, across both passes, was not measured.
func TopHat(g Grid, r int, hollow bool) []float64 {
	z := g.Z
	if hollow {
		z = negate(z)
	}
	out := open(z, g.W, g.H, r)
	for i := range out {
		out[i] = z[i] - out[i]
	}
	return out
}

// Certain counts the places whose top-hat is the same whatever the missing
// heights are. An opening never falls when a height rises, so trying "endlessly
// low" and "endlessly high" is enough. It is used only to show how strict the
// both-passes rule is: which places it keeps depends on the heights themselves,
// and that would bias the averages.
func Certain(g Grid, r int, hollow bool) int {
	pad := 2 * r // beyond the grid is missing too
	w, h := g.W+2*pad, g.H+2*pad
	fill := func(v float64) []float64 {
		z := make([]float64, w*h)
		for i := range z {
			z[i] = v
		}
		for i, height := range g.Z {
			if height == height {
				if hollow {
					height = -height
				}
				z[(i/g.W+pad)*w+i%g.W+pad] = height
			}
		}
		return open(z, w, h, r)
	}
	low, high, n := fill(math.Inf(-1)), fill(math.Inf(1)), 0
	for i, height := range g.Z {
		j := (i/g.W+pad)*w + i%g.W + pad
		if height == height && low[j] == high[j] {
			n++
		}
	}
	return n
}

// Shape is one joined-up place (corners count) that stands at least the chosen
// height above the opening. If it is Cut it touches an UNKNOWN place: the sizes
// are then only lower bounds and Kind is "unknown".
type Shape struct {
	X, Y          float64 // middle, mm from the first cell
	Length, Width float64 // mm; Width is the narrowest side at any angle
	Height        float64 // mm, highest top-hat
	Cells         int
	Cut           bool
	Kind          string // compact, between, long or unknown
}

// The two limits are chosen, not measured. A square is 1, a ridge is long.
const compactBelow, longFrom = 2.0, 3.0

// Shapes finds them all, down to one cell.
func Shapes(t []float64, w, h int, mm, minHeight float64) []Shape {
	seen := make([]bool, len(t))
	var found []Shape
	for start := range t {
		if seen[start] || !(t[start] >= minHeight) {
			continue
		}
		s, cells := Shape{}, []int{start}
		seen[start] = true
		for k := 0; k < len(cells); k++ {
			x, y := cells[k]%w, cells[k]/w
			s.X += float64(x) * mm
			s.Y += float64(y) * mm
			s.Height = max(s.Height, t[cells[k]])
			for ny := y - 1; ny <= y+1; ny++ {
				for nx := x - 1; nx <= x+1; nx++ {
					if nx < 0 || ny < 0 || nx >= w || ny >= h || math.IsNaN(t[ny*w+nx]) {
						s.Cut = true
					} else if n := ny*w + nx; !seen[n] && t[n] >= minHeight {
						seen[n] = true
						cells = append(cells, n)
					}
				}
			}
		}
		s.Cells = len(cells)
		s.X /= float64(s.Cells)
		s.Y /= float64(s.Cells)
		s.Length, s.Width = sides(cells, w, mm)
		switch {
		case s.Cut:
			s.Kind = "unknown"
		case s.Length < compactBelow*s.Width:
			s.Kind = "compact"
		case s.Length >= longFrom*s.Width:
			s.Kind = "long"
		default:
			s.Kind = "between"
		}
		found = append(found, s)
	}
	return found
}

// sides turns a box around the cells in 5 degree steps and keeps the narrowest.
func sides(cells []int, w int, mm float64) (length, width float64) {
	extent := func(degrees int) float64 {
		s, c := math.Sincos(float64(degrees) * math.Pi / 180)
		low, high := math.Inf(1), math.Inf(-1)
		for _, i := range cells {
			p := float64(i%w)*c + float64(i/w)*s
			low, high = min(low, p), max(high, p)
		}
		return (high - low + math.Abs(c) + math.Abs(s)) * mm // whole cells, not centres
	}
	width = math.Inf(1)
	for a := 0; a < 180; a += 5 {
		if e := extent(a); e < width {
			width, length = e, extent(a+90)
		}
	}
	return max(length, width), width
}
