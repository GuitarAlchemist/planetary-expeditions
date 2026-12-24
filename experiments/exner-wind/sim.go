// Synthetic sand transport on a small grid. Every number here is invented:
// nothing is calibrated for Mars or for any real place.
package main

import (
	"fmt"
	"math"
	"slices"
)

type Border int

const (
	Closed   Border = iota // nothing crosses
	Periodic               // what leaves one side enters the other
	Open                   // sand may leave; no sand is blown in
)

// Law is the flux law. On a face whose normal wind component is un:
//
//	q = K * max(0, |U|^2 - Threshold^2) * un * cover * slope
//	cover = min(1, h/Cover)                      of the upwind cell
//	slope = clamp(1 - SlopeGain*rise/run, 0, 2)  along the flux, on bed + sediment
//
// There is no shelter behind a crest and no slope-driven creep, so sand only
// ever moves with the wind.
type Law struct {
	K, Threshold, Cover, SlopeGain, Porosity float64
}

const maxSlopeFactor = 2

// A film thinner than this stays where it is. A cell emptied step after step
// would otherwise shrink to the smallest numbers a float64 has, where rounding is
// no longer relative and the depth can end just below zero.
const stuckFilm = 1e-200

// Sim holds cell values row by row: cell (i,j) is j*NX+i.
type Sim struct {
	NX, NY int
	Cell   float64
	Bed, H []float64
	UX, UY float64
	Border Border
	Law    Law

	// Volume flux per unit width through each face in the last step, limits
	// applied. QX has NX+1 faces per row, QY has NY+1 rows; positive is +x, +y.
	QX, QY []float64
	// Limited counts cells whose outflow has been cut, over all steps.
	Limited int
	// Crossed is the grain volume (pores excluded) that has left the grid.
	Crossed float64

	keep []float64 // share of the asked outflow each cell can supply
}

func NewSim(nx, ny int, cell float64, bed, h []float64, ux, uy float64, border Border, law Law) (*Sim, error) {
	if nx < 1 || ny < 1 || len(bed) != nx*ny || len(h) != nx*ny {
		return nil, fmt.Errorf("grid %dx%d does not match %d bed and %d depth values", nx, ny, len(bed), len(h))
	}
	s := &Sim{NX: nx, NY: ny, Cell: cell, UX: ux, UY: uy, Border: border, Law: law,
		Bed: append([]float64(nil), bed...), H: append([]float64(nil), h...),
		QX: make([]float64, (nx+1)*ny), QY: make([]float64, nx*(ny+1)), keep: make([]float64, nx*ny)}
	return s, s.check()
}

func finite(values ...float64) bool {
	for _, v := range values {
		if math.IsNaN(v) || math.IsInf(v, 0) {
			return false
		}
	}
	return true
}

func (s *Sim) check() error {
	l := s.Law
	if !finite(s.Cell) || s.Cell <= 0 {
		return fmt.Errorf("cell size %v must be positive", s.Cell)
	}
	if !finite(l.K, l.Threshold, l.Cover, l.SlopeGain, l.Porosity) ||
		l.K < 0 || l.Threshold < 0 || l.Cover <= 0 || l.SlopeGain < 0 || l.Porosity < 0 || l.Porosity >= 1 {
		return fmt.Errorf("flux law %+v is out of range", l)
	}
	if s.Border < Closed || s.Border > Open {
		return fmt.Errorf("unknown border %d", s.Border)
	}
	cx, cy := s.capacity()
	if !finite(s.UX, s.UY, cx, cy) {
		return fmt.Errorf("wind (%v, %v) is not usable", s.UX, s.UY)
	}
	for c := range s.H {
		if !finite(s.Bed[c]) {
			// An unknown height must never turn into height zero.
			return fmt.Errorf("bed height of cell (%d,%d) is unknown", c%s.NX, c/s.NX)
		}
		if !finite(s.H[c]) || s.H[c] < 0 {
			return fmt.Errorf("depth %v of cell (%d,%d) is not valid", s.H[c], c%s.NX, c/s.NX)
		}
	}
	return nil
}

// capacity is the flux on flat, fully covered ground, per axis.
func (s *Sim) capacity() (float64, float64) {
	excess := s.Law.K * math.Max(0, s.UX*s.UX+s.UY*s.UY-s.Law.Threshold*s.Law.Threshold)
	return excess * s.UX, excess * s.UY
}

// MaxStep is the largest time step Step accepts:
//
//	dt * (|qx|+|qy|) / ((1-porosity)*cell) * (1/Cover + 2*SlopeGain/cell) <= 1
//
// The first term is sand carried off, the second the levelling effect of the
// slope factor (each cell sees it on two faces per axis). It is worked out for
// slope factor 1. Downhill the factor reaches 2, so a thin cell can still be
// asked for more than it holds: that is what limit is for.
func (s *Sim) MaxStep() float64 {
	cx, cy := s.capacity()
	total := math.Abs(cx) + math.Abs(cy)
	if total == 0 {
		return math.Inf(1)
	}
	return (1 - s.Law.Porosity) * s.Cell / (total * (1/s.Law.Cover + 2*s.Law.SlopeGain/s.Cell))
}

// Step advances by dt, or changes nothing and says why.
func (s *Sim) Step(dt float64) error {
	if err := s.check(); err != nil {
		return err
	}
	maxDT := s.MaxStep()
	if !finite(dt) || !(dt > 0 && dt <= maxDT) {
		return fmt.Errorf("time step %v is outside (0, %v]", dt, maxDT)
	}

	// Evaluate on private copies so a failed floating-point step cannot
	// change the depth, face fluxes or accumulated boundary loss.
	next := *s
	next.H, next.QX, next.QY, next.keep = slices.Clone(s.H), slices.Clone(s.QX), slices.Clone(s.QY), slices.Clone(s.keep)
	next.flux()
	if !finite(next.QX...) || !finite(next.QY...) {
		return fmt.Errorf("non-finite face flux")
	}
	next.limit(dt)
	if !finite(next.QX...) || !finite(next.QY...) || !finite(next.keep...) {
		return fmt.Errorf("non-finite limited flux")
	}
	next.apply(dt)
	if err := next.check(); err != nil {
		return err
	}
	if !finite(next.Crossed, next.GrainVolume()) {
		return fmt.Errorf("non-finite grain budget")
	}
	*s = next
	return nil
}

// face gives the flux from cell a to its +x or +y neighbour b; -1 is outside.
func (s *Sim) face(capacity float64, a, b int) float64 {
	from, to := a, b
	if capacity < 0 {
		from, to = b, a
	}
	if capacity == 0 || from < 0 || (to < 0 && s.Border != Open) {
		return 0
	}
	if s.H[from] < stuckFilm {
		return 0
	}
	slope := 1.0 // the ground outside an open border is unknown: assume level
	if to >= 0 {
		rise := (s.Bed[to] + s.H[to]) - (s.Bed[from] + s.H[from])
		weighted := s.Law.SlopeGain * rise / s.Cell
		if !finite(rise, weighted) {
			return math.NaN()
		}
		slope = math.Min(maxSlopeFactor, math.Max(0, 1-weighted))
	}
	return capacity * math.Min(1, s.H[from]/s.Law.Cover) * slope
}

// at finds a cell, wrapping when periodic; -1 is outside.
func (s *Sim) at(i, j int) int {
	if s.Border == Periodic {
		i, j = (i+s.NX)%s.NX, (j+s.NY)%s.NY
	}
	if i < 0 || i >= s.NX || j < 0 || j >= s.NY {
		return -1
	}
	return j*s.NX + i
}

// faces visits every face with the cells on its low and high side.
func (s *Sim) faces(visit func(q *float64, a, b int, alongX bool)) {
	for j := 0; j < s.NY; j++ {
		for i := 0; i <= s.NX; i++ {
			visit(&s.QX[j*(s.NX+1)+i], s.at(i-1, j), s.at(i, j), true)
		}
	}
	for j := 0; j <= s.NY; j++ {
		for i := 0; i < s.NX; i++ {
			visit(&s.QY[j*s.NX+i], s.at(i, j-1), s.at(i, j), false)
		}
	}
}

func (s *Sim) flux() {
	cx, cy := s.capacity()
	s.faces(func(q *float64, a, b int, alongX bool) {
		if alongX {
			*q = s.face(cx, a, b)
		} else {
			*q = s.face(cy, a, b)
		}
	})
}

// around gives the faces of cell c: west, east, south, north.
func (s *Sim) around(c int) (w, e, so, n float64) {
	i, j := c%s.NX, c/s.NX
	return s.QX[j*(s.NX+1)+i], s.QX[j*(s.NX+1)+i+1], s.QY[c], s.QY[c+s.NX]
}

// limit scales down what leaves a cell so that it never sends more than it
// holds. The scaled value is stored on the face, so the receiving cell gets
// exactly what was sent and mass is still conserved.
func (s *Sim) limit(dt float64) {
	for c, h := range s.H {
		w, e, so, n := s.around(c)
		out := (math.Max(0, e) + math.Max(0, -w)) + (math.Max(0, n) + math.Max(0, -so))
		asked := out * dt / ((1 - s.Law.Porosity) * s.Cell)
		s.keep[c] = 1
		if asked > h {
			// A hair less than everything, so rounding cannot go below zero.
			s.keep[c] = h / asked * (1 - 1e-14)
			s.Limited++
		}
	}
	s.faces(func(q *float64, a, b int, _ bool) {
		if *q > 0 {
			*q *= s.keep[a]
		} else if *q < 0 {
			*q *= s.keep[b]
		}
	})
}

// apply is the Exner equation: depth changes by what the faces bring and take.
func (s *Sim) apply(dt float64) {
	k := dt / ((1 - s.Law.Porosity) * s.Cell)
	for c := range s.H {
		w, e, so, n := s.around(c)
		s.H[c] += k * ((w - e) + (so - n))
	}
	if s.Border != Open {
		return
	}
	s.faces(func(q *float64, a, b int, _ bool) {
		if b < 0 {
			s.Crossed += *q * dt * s.Cell
		} else if a < 0 {
			s.Crossed -= *q * dt * s.Cell
		}
	})
}

// GrainVolume is the sand on the grid without its pores.
func (s *Sim) GrainVolume() float64 {
	sum := 0.0
	for _, h := range s.H {
		sum += h
	}
	return sum * (1 - s.Law.Porosity) * s.Cell * s.Cell
}

// Centre is the centre of mass of the loose sand, measured from the corner of
// cell (0,0).
func (s *Sim) Centre() (x, y float64) {
	sum := 0.0
	for c, h := range s.H {
		sum += h
		x += h * (float64(c%s.NX) + 0.5) * s.Cell
		y += h * (float64(c/s.NX) + 0.5) * s.Cell
	}
	return x / sum, y / sum
}
