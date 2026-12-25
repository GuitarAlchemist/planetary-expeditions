package main

import "math"

type tri struct{ A, B, C vec }

// Finite, local, independent visibility witness. Restrict triangles to native adjacent
// samples with short edges and consistent normals. Missing intersections are UNKNOWN.
func triangleOK(a, b, c point, maxEdge float64) bool {
	if !a.Valid || !b.Valid || !c.Valid {
		return false
	}
	u, v := sub(b.P, a.P), sub(c.P, a.P)
	if norm(u) > maxEdge || norm(v) > maxEdge || norm(sub(b.P, c.P)) > maxEdge {
		return false
	}
	n := cross(u, v)
	if norm(n) < 1e-9 {
		return false
	}
	n = scale(n, 1/norm(n))
	return math.Abs(dot(n, a.N)) >= .5 && math.Abs(dot(n, b.N)) >= .5 && math.Abs(dot(n, c.N)) >= .5
}
func triangles(ps []point, step int, maxEdge float64) []tri {
	var ts []tri
	for j := 0; j < ny-step; j += step {
		for i := 0; i < nx-step; i += step {
			k := j*nx + i
			a, b, c, d := ps[k], ps[k+step], ps[k+step*nx], ps[k+step*nx+step]
			if triangleOK(a, b, c, maxEdge) {
				ts = append(ts, tri{a.P, b.P, c.P})
			}
			if triangleOK(d, c, b, maxEdge) {
				ts = append(ts, tri{d.P, c.P, b.P})
			}
		}
	}
	return ts
}
func hit(o, d vec, t tri) (float64, bool) {
	// Moller-Trumbore, two-sided surface. Exclude boundary hit and self-hit.
	e1, e2 := sub(t.B, t.A), sub(t.C, t.A)
	p := cross(d, e2)
	det := dot(e1, p)
	if math.Abs(det) < 1e-12 {
		return 0, false
	}
	inv := 1 / det
	q := sub(o, t.A)
	u := dot(q, p) * inv
	if u < .03 || u > .97 {
		return 0, false
	}
	r := cross(q, e1)
	v := dot(d, r) * inv
	if v < .03 || u+v > .97 {
		return 0, false
	}
	dist := dot(e2, r) * inv
	if dist < .015 || dist > .50 {
		return 0, false
	}
	return dist, true
}
func nearest(o, d vec, ts []tri) (float64, bool) {
	best := math.Inf(1)
	for _, t := range ts {
		v, ok := hit(o, d, t)
		if ok && v < best {
			best = v
		}
	}
	return best, !math.IsInf(best, 1)
}
func corroborated(o, d vec, fin, coarse []tri) (float64, bool) {
	a, ok := nearest(o, d, fin)
	if !ok {
		return 0, false
	}
	b, ok := nearest(o, d, coarse)
	if !ok || math.Abs(a-b) > .015 {
		return 0, false
	}
	return a, true
}

type shadowWitness struct {
	X, Y      int
	DistanceM float64
}
type shadowCounts struct {
	ROI                                                         [4]int
	Direction                                                   vec
	Positive                                                    []shadowWitness
	Admissible, Unknown, FineTriangleCount, CoarseTriangleCount int
}

func shadowRegion(ps []point, dir vec, xx, yy int, ft, ct []tri) shadowCounts {
	out := shadowCounts{ROI: [4]int{xx, yy, 128, 128}, Direction: dir, FineTriangleCount: len(ft), CoarseTriangleCount: len(ct)}
	for j := yy; j < yy+128; j += 4 {
		for i := xx; i < xx+128; i += 4 {
			k := (j-gy)/gs*nx + (i-gx)/gs
			p := ps[k]
			if !p.Valid || dot(dir, p.N) <= .10 {
				continue
			}
			out.Admissible++
			dist, ok := corroborated(p.P, dir, ft, ct)
			if ok {
				out.Positive = append(out.Positive, shadowWitness{i, j, dist})
			} else {
				out.Unknown++
			}
		}
	}
	return out
}
