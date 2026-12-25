package main

import (
	"math"
	"testing"
)

func TestSolarFitSynthetic(t *testing.T) {
	sun := vec{.2, .4, -math.Sqrt(.8)}
	ns := []vec{{1, 0, 0}, {0, 1, 0}, {0, 0, -1}, {0, .6, -.8}}
	var ps []point
	for _, n := range ns {
		ps = append(ps, point{N: n, Inc: math.Acos(dot(sun, n)) * 180 / math.Pi, Valid: true})
	}
	got, ok := fitSun(ps)
	if !ok || norm(sub(got, sun)) > 1e-12 {
		t.Fatalf("solar fit %v", got)
	}
	if _, ok := fitSun(ps[:1]); ok {
		t.Fatal("rank deficient normal support accepted")
	}
}
func TestOcclusionWitness(t *testing.T) {
	o, d := vec{0, 0, 0}, vec{0, 0, 1}
	a := tri{vec{-.05, -.05, .10}, vec{.05, -.05, .10}, vec{0, .05, .10}}
	b := tri{vec{-.06, -.06, .101}, vec{.06, -.06, .101}, vec{0, .06, .101}}
	got, ok := corroborated(o, d, []tri{a}, []tri{b})
	if !ok || math.Abs(got-.1) > 1e-12 {
		t.Fatalf("analytic blocker: %v %v", got, ok)
	}
	if _, ok = corroborated(o, d, []tri{a}, nil); ok {
		t.Fatal("single mesh promoted")
	}
	if _, ok = corroborated(o, scale(d, -1), []tri{a}, []tri{b}); ok {
		t.Fatal("rear ray incorrectly occluded")
	}
	self := tri{vec{-.05, -.05, .001}, vec{.05, -.05, .001}, vec{0, .05, .001}}
	if _, ok = hit(o, d, self); ok {
		t.Fatal("self-hit")
	}
	if _, ok = hit(o, d, tri{vec{0, 0, .1}, vec{.1, 0, .1}, vec{.1, 0, .1}}); ok {
		t.Fatal("degenerate triangle intersection")
	}
}
func TestTriangleGapRejection(t *testing.T) {
	a, b, c := point{P: vec{0, 0, 0}, N: vec{0, 0, 1}, Valid: true}, point{P: vec{.01, 0, 0}, N: vec{0, 0, 1}, Valid: true}, point{P: vec{0, .01, 0}, N: vec{0, 0, 1}, Valid: true}
	if !triangleOK(a, b, c, .025) {
		t.Fatal("valid surface rejected")
	}
	c.P[0] = .1
	if triangleOK(a, b, c, .025) {
		t.Fatal("gap closed")
	}
	c.P[0] = 0
	c.Valid = false
	if triangleOK(a, b, c, .025) {
		t.Fatal("unknown vertex replaced")
	}
}
