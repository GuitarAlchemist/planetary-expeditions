package main

import (
	"encoding/json"
	"math"
	"os"
	"path/filepath"
	"testing"
)

func TestProjectionKnownPoint(t *testing.T) {
	// 1000 px focal length, centre (50, 40), 10% radial stretch.
	c := Camera{C: vec{1, 2, 3}, A: vec{0, 0, 1}, H: vec{1000, 0, 50}, V: vec{0, 1000, 40}, O: vec{0, 0, 1}, R: vec{.1}}
	x, y := c.project(vec{1.2, 1.9, 5}) // slopes 0.1 and -0.05
	if math.Abs(x-160) > 1e-9 || math.Abs(y+15) > 1e-9 {
		t.Fatal(x, y)
	}
	if fx, fy := c.focal(); fx != 1000 || fy != 1000 {
		t.Fatal(fx, fy)
	}
}

func TestHaar(t *testing.T) {
	h := make([]float64, 16)
	for i := range h {
		h[i] = math.Sin(float64(3*i*i + 1))
	}
	base, levels := haar(h, 4)
	total := base * base / 16
	for i, v := range unhaar(base, levels) {
		if math.Abs(v-h[i]) > 1e-12 {
			t.Fatal("round trip", i)
		}
	}
	b := bands(h)
	for l := range b.Across {
		total += b.Across[l] + b.Upward[l] + b.Mixed[l]
	}
	if math.Abs(total-rms(h)*rms(h)) > 1e-12 {
		t.Fatal("energy is not kept")
	}
	// One-cell vertical stripes of height 1 live only in the finest left-right band.
	for i := range h {
		h[i] = 1 - 2*float64(i%2)
	}
	b = bands(h)
	if b.Across[0] != 1 || b.Across[1] != 0 || b.Upward[0] != 0 || b.Mixed[0] != 0 {
		t.Fatal(b)
	}
}

// synthetic is a bumpy wall 16 m away, seen square-on.
func synthetic() *Cloud {
	c := &Cloud{W: 1000, H: 500}
	c.Left = Camera{A: vec{0, 0, 1}, H: vec{15000, 0, 500}, V: vec{0, 15000, 250}, O: vec{0, 0, 1}}
	c.Right = c.Left
	c.Right.C = vec{.24}
	for i := range c.W * c.H {
		x, y := float64(i%c.W), float64(i/c.W)
		z := 16 + .01*math.Sin(x*x/9000)*math.Cos(y/31) + .004*math.Sin(x/17+y/23)
		c.P = append(c.P, vec{(x - 500) / 15000 * z, (y - 250) / 15000 * z, z})
		c.OK = append(c.OK, true)
	}
	return c
}

func bank(t *testing.T, c *Cloud) string {
	cal, held := visible.split(c)
	if len(cal) < minCalibration || len(held) < minHoldout {
		t.Fatal(len(cal), len(held))
	}
	var out []Seed
	for id, i := range pick(fitScaler(cal).all(cal), seedCount) {
		out = append(out, seedOf(c, id, cal[i]))
	}
	b, _ := json.Marshal(out)
	return string(b)
}

func TestHoldoutCannotChangeSeeds(t *testing.T) {
	c := synthetic()
	if r := reproject(c); r.MaxPx > 1e-9 {
		t.Fatal(r)
	}
	before := bank(t, c)
	for i := range c.P {
		if x := i % c.W; x >= c.W/2+visible.GapPx/2 {
			c.P[i] = c.P[i].mul(1 + .002*math.Sin(float64(x)/40))
		}
	}
	if bank(t, c) != before {
		t.Fatal("the holdout leaked into the seeds")
	}
	c.P[100*c.W+100][2] += .02
	if bank(t, c) == before {
		t.Fatal("calibration has no effect: the test proves nothing")
	}
}

func TestWindowRefusals(t *testing.T) {
	c := synthetic()
	if w, ok := visible.measure(c, 40, 40, 23); !ok || w.Facing < .95 {
		t.Fatal("good window refused", w.Facing)
	}
	for i := range 23 * 23 / 8 { // more than 10% of the first cell
		c.OK[(40+i/23)*c.W+40+i%23] = false
	}
	if _, ok := visible.measure(c, 40, 40, 23); ok {
		t.Fatal("missing support accepted")
	}
	c = synthetic()
	c.P[80*c.W+80][2] += .5
	if _, ok := visible.measure(c, 40, 40, 23); ok {
		t.Fatal("jump in depth accepted")
	}
	if _, ok := visible.measure(c, 950, 40, 23); ok {
		t.Fatal("window outside the picture accepted")
	}
}

func TestChangedByteRefused(t *testing.T) {
	p := filepath.Join(t.TempDir(), "x")
	b := []byte("official bytes")
	want := digest(b)
	os.WriteFile(p, b, 0o600)
	if _, err := readPinned(p, want); err != nil {
		t.Fatal(err)
	}
	b[3] ^= 1
	os.WriteFile(p, b, 0o600)
	if _, err := readPinned(p, want); err == nil {
		t.Fatal("changed byte accepted")
	}
}

func TestRealFiles(t *testing.T) {
	dir := os.Getenv("SOL22_REFERENCE")
	if dir == "" {
		t.Skip("SOL22_REFERENCE is not set")
	}
	c, _, err := loadSol22(dir)
	if err != nil {
		t.Fatal(err)
	}
	if r := reproject(c); r.Points != 1085472 || r.MaxPx > .01 {
		t.Fatal(r)
	}
	b, _ := os.ReadFile(filepath.Join(dir, "receipt.json"))
	b[len(b)/2] ^= 1
	bad := t.TempDir()
	os.WriteFile(filepath.Join(bad, "receipt.json"), b, 0o600)
	if _, _, err = loadSol22(bad); err == nil {
		t.Fatal("changed receipt accepted")
	}
}

func TestComparisonRequiresCalibrationAndQualifiedBands(t *testing.T) {
	s := Sol3{Windows: 20, SeedBlockMM: 50}
	band := []Band{{Usable: true, BlockMM: 25, Direction: "left_right"}}
	if got := compare(s, Counts{Calibration: 11, Holdout: 8}, band, visible); got.Status != "NOT_MEASURED" {
		t.Fatalf("insufficient calibration admitted: %+v", got)
	}
	if got := compare(s, Counts{Calibration: 12, Holdout: 8}, nil, visible); got.Status != "NOT_MEASURED" {
		t.Fatalf("missing square-cohort band evidence admitted: %+v", got)
	}
	if got := compare(s, Counts{Calibration: 12, Holdout: 8}, band, visible); got.Status != "NOT_MEASURED" {
		t.Fatalf("partial square-cohort band evidence admitted: %+v", got)
	}
}

func TestReprojectionGateRejectsInvalidCoordinates(t *testing.T) {
	valid := Reprojection{Points: 5, MedianPx: .001, P95Px: .002, MaxPx: .003}
	if err := checkReprojection(valid, 5); err != nil {
		t.Fatal(err)
	}
	for _, bad := range []Reprojection{
		{Points: 0},
		{Points: 5, MaxPx: .02},
		{Points: 5, MeanDx: math.NaN()},
		{Points: 5, MaxPx: math.Inf(1)},
	} {
		if checkReprojection(bad, 5) == nil {
			t.Fatalf("invalid projection accepted: %+v", bad)
		}
	}
}
