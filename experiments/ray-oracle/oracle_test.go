package main

import (
	"encoding/json"
	"os"
	"testing"
)

// Changing the finite cohort or its published counts requires an explicit versioned receipt.
func TestPublishedReceipt(t *testing.T) {
	data, err := os.ReadFile("receipt.v1.json")
	if err != nil {
		t.Fatal(err)
	}
	var published report
	if err := json.Unmarshal(data, &published); err != nil {
		t.Fatal(err)
	}
	if actual := sweep(); actual != published {
		t.Fatalf("published=%+v actual=%+v", published, actual)
	}
}

func TestHandWitnesses(t *testing.T) {
	b := box{v3{0, 0, 2}, v3{2, 2, 4}}
	cases := []struct {
		name string
		p    xy
		l    v3
		want bool
	}{
		{"vertical-inside", xy{1, 1}, v3{0, 0, 1}, true}, {"vertical-outside", xy{3, 1}, v3{0, 0, 1}, false},
		{"top-edge-grazes", xy{-4, 1}, v3{1, 0, 1}, true}, {"beyond-top-edge", xy{-5, 1}, v3{1, 0, 1}, false},
		{"bottom-corner", xy{0, 2}, v3{1, 0, 1}, true}, {"beyond-bottom", xy{1, 2}, v3{1, 0, 1}, false},
		{"negative-x", xy{5, 2}, v3{-1, 0, 1}, true},
		{"diagonal-inside-aabb-outside-shadow", xy{-4, 0}, v3{1, 1, 1}, false},
		{"fractional-ray", xy{-1, 1}, v3{2, 1, 3}, true},
	}
	for _, k := range cases {
		t.Run(k.name, func(t *testing.T) {
			a := rayHit(k.p, k.l, b)
			p := xy{k.p.x * k.l.z, k.p.y * k.l.z}
			c := contains(footprint(b, k.l), p)
			if a != k.want || c != k.want {
				t.Fatalf("ray=%t projection=%t want=%t", a, c, k.want)
			}
		})
	}
}
func TestFiniteDomainAndMutants(t *testing.T) {
	r := sweep()
	if !r.healthy() {
		t.Fatalf("%+v", r)
	}
}
func TestNonVacuousReceipt(t *testing.T) {
	r := sweep()
	r.ShiftedOriginMismatches = 0
	if r.healthy() {
		t.Fatal("surviving mutant accepted")
	}
	r = sweep()
	r.Rays--
	if r.healthy() {
		t.Fatal("omitted case accepted")
	}
}
