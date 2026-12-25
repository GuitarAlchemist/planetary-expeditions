package main

import (
	"fmt"
	"math"
	"net/http"
	"net/http/httptest"
	"testing"
)

func TestRangeContract(t *testing.T) {
	for _, tc := range []struct {
		name         string
		status       int
		contentRange string
		length       int
		ok           bool
	}{
		{"partial", 206, "bytes 1-4/9", 4, true}, {"full", 200, "", 4, false}, {"bad-range", 206, "bytes 0-3/9", 4, false}, {"bad-total", 206, "bytes 1-4/8", 4, false}, {"bad-length", 206, "bytes 1-4/9", 5, false},
	} {
		t.Run(tc.name, func(t *testing.T) {
			srv := httptest.NewServer(http.HandlerFunc(func(w http.ResponseWriter, r *http.Request) {
				if r.Header.Get("Range") != "bytes=1-4" {
					t.Error("incorrect range")
				}
				w.Header().Set("Content-Range", tc.contentRange)
				w.Header().Set("Content-Length", fmt.Sprint(tc.length))
				w.WriteHeader(tc.status)
				fmt.Fprint(w, "1234")
			}))
			defer srv.Close()
			data, err := boundedRange(srv.Client(), srv.URL, 1, 4, 9, 4)
			if (err == nil) != tc.ok {
				t.Fatalf("err=%v", err)
			}
			if tc.ok && string(data) != "1234" {
				t.Fatal("wrong body")
			}
		})
	}
	if _, err := boundedRange(http.DefaultClient, "", 1, 4, 9, 3); err == nil {
		t.Fatal("budget accepted")
	}
}
func fixture() geo {
	return geo{Inc: [7]float64{20, 30, 40, 50, 60, 70, 80}, Em: [7]float64{40, 40, 40, 40, 40, 40, 40}, Phase: [7]float64{15, 25, 40, 55, 70, 85, 100}}
}
func TestGeometryAndFit(t *testing.T) {
	g := fixture()
	if !valid(g, 0) {
		t.Fatal("valid geometry refused")
	}
	if valid(g, 1) {
		t.Fatal("invalid stereo mask accepted")
	}
	bad := g
	bad.Inc[0] = 90
	if valid(bad, 0) {
		t.Fatal("grazing incidence accepted")
	}
	bad = g
	bad.Phase[1] = math.NaN()
	if valid(bad, 0) {
		t.Fatal("NaN angle accepted")
	}
	p, err := split([]geo{g, g})
	if err != nil || p.Holdout[0] != 6 || p.Holdout[1] != 3 || len(p.Train) != 5 {
		t.Fatalf("partition=%+v err=%v", p, err)
	}
	if rankRatio(g, p.Train) < .02 {
		t.Fatal("rank rejected independent terms")
	}
	bad = g
	for j := range bad.Inc {
		bad.Inc[j] = 30
	}
	if rankRatio(bad, p.Train) > .000001 {
		t.Fatal("degenerate rank accepted")
	}
	ss := []sample{{G: g}, {G: g}, {G: g}}
	for k := range ss {
		for j := 0; j < 7; j++ {
			ss[k].I[j] = (.2 + float64(k)*.1) * model(g, j, .6)
		}
	}
	mix, _ := fit(ss, p.Train)
	if math.Abs(mix-.6) > .0001 {
		t.Fatalf("fit %v", mix)
	}
	if e := errorsAt(ss, p.Train, p.Holdout[0], mix); e > 1e-12 {
		t.Fatalf("heldout synthetic %v", e)
	}
	for k := range ss {
		for _, j := range p.Holdout {
			ss[k].I[j] *= 99
		}
	}
	m2, _ := fit(ss, p.Train)
	if m2 != mix {
		t.Fatal("held out values leaked into fit")
	}
	if errorsAt(ss, p.Train, p.Holdout[0], mix) < 4 {
		t.Fatal("mutated holdout not detected")
	}
}
