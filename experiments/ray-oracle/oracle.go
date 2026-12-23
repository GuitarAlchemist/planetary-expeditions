// Independent synthetic box-shadow witnesses. No renderer or runtime dependencies.
package main

import "sort"

// Units are arbitrary. z=0 is the ground; light points from the receiver toward the Sun.
// Private types are used only with the documented small, bounded integer fixtures.
type xy struct{ x, y int64 }
type v3 struct{ x, y, z int64 }
type box struct{ lo, hi v3 }
type fraction struct{ n, d int64 } // denominator > 0
func less(a, b fraction) bool      { return a.n*b.d < b.n*a.d }

// Ray witness: intersect the three closed slabs in ray-parameter space.
// The z slab establishes a finite, strictly positive first interval.
func rayHit(p xy, light v3, b box) bool {
	lo, hi := fraction{b.lo.z, light.z}, fraction{b.hi.z, light.z}
	clip := func(origin, dir, min, max int64) bool {
		if dir == 0 {
			return min <= origin && origin <= max
		}
		a, c := fraction{min - origin, dir}, fraction{max - origin, dir}
		if dir < 0 {
			a, c = fraction{-c.n, -dir}, fraction{-a.n, -dir}
		}
		if less(lo, a) {
			lo = a
		}
		if less(c, hi) {
			hi = c
		}
		return !less(hi, lo)
	}
	return clip(p.x, light.x, b.lo.x, b.hi.x) && clip(p.y, light.y, b.lo.y, b.hi.y)
}

func cross(a, b, p xy) int64 { return (b.x-a.x)*(p.y-a.y) - (b.y-a.y)*(p.x-a.x) }

// Projection witness: project every corner along incoming sunlight, onto z=0.
// Coordinates are scaled by light.z so hull membership uses exact integers.
// No slab intersection, ray parameter, normal, or division is used here.
func footprint(b box, light v3) []xy {
	var corners []xy
	for _, x := range []int64{b.lo.x, b.hi.x} {
		for _, y := range []int64{b.lo.y, b.hi.y} {
			for _, z := range []int64{b.lo.z, b.hi.z} {
				corners = append(corners, xy{x*light.z - z*light.x, y*light.z - z*light.y})
			}
		}
	}
	sort.Slice(corners, func(i, j int) bool {
		a, c := corners[i], corners[j]
		if a.x == c.x {
			return a.y < c.y
		}
		return a.x < c.x
	})
	unique := corners[:0]
	for _, p := range corners {
		if len(unique) == 0 || unique[len(unique)-1] != p {
			unique = append(unique, p)
		}
	}
	chain := func(start, stop, step int) []xy {
		var h []xy
		for i := start; i != stop; i += step {
			p := unique[i]
			for len(h) >= 2 && cross(h[len(h)-2], h[len(h)-1], p) <= 0 {
				h = h[:len(h)-1]
			}
			h = append(h, p)
		}
		return h
	}
	lower := chain(0, len(unique), 1)
	upper := chain(len(unique)-1, -1, -1)
	return append(lower[:len(lower)-1], upper[:len(upper)-1]...)
}

// Closed hull: touching an edge/corner counts as blocked (point-source model).
func contains(h []xy, p xy) bool {
	if len(h) < 3 {
		return false
	}
	for i, a := range h {
		if cross(a, h[(i+1)%len(h)], p) < 0 {
			return false
		}
	}
	return true
}
