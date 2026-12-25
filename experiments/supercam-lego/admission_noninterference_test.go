package main

import (
	"crypto/sha256"
	"encoding/json"
	"math"
	"reflect"
	"strings"
	"testing"
)

// Runs the real SuperCam calibration, not the Boolean Rattle admission model.
// All data here is synthetic display contrast; no NASA photometry claim.
func TestSyntheticHoldoutCannotChangeFrozenRecipe(t *testing.T) {
	const mm = .0256
	w, h := farFrom+window, window
	p := &picture{W: w, H: h, Lum: make([]float64, w*h), Warm: make([]float64, w*h), Valid: make([]bool, w*h)}
	for i := range p.Valid {
		x, y := i%w, i/w
		p.Valid[i] = true
		p.Lum[i] = .1*math.Sin(float64(x)*.27) + .15*math.Sin(float64(y)*.031) + .02*math.Sin(float64(i)*.73)
		p.Warm[i] = .4 * math.Sin(float64(i)*.55)
		if x%64 >= 20 && x%64 < 28 && y%64 >= 20 && y%64 < 28 {
			p.Lum[i] += 1.2
			p.Warm[i] = -.5
		}
	}
	marshal := func(r Recipe) []byte {
		b, e := json.Marshal(r)
		if e != nil {
			t.Fatal(e)
		}
		return b
	}
	recipe, e := calibrate(p, mm)
	if e != nil {
		t.Fatal(e)
	}
	if recipe.RenderAllowed || recipe.Status != "HOLD" || recipe.MaterialStatus != "NOT_MEASURED" {
		t.Fatal("synthetic display contrast received a production or physical-material claim")
	}
	originalHash := sha256.Sum256(marshal(recipe))
	// Deliberate mutant admits the excluded holdout to fitting; its evidence
	// must respond to the same mutation. Do not change the production selector.
	broad := region{0, w}
	leakyBefore, e := observe(p, broad, mm, math.NaN())
	if e != nil {
		t.Fatal(e)
	}

	// Alter every pixel from the independent split, including its support mask.
	for i := range p.Valid {
		if i%w >= farFrom {
			p.Lum[i] = 8 * math.Sin(float64(i))
			p.Warm[i] = -7 * math.Cos(float64(i)*.35)
			p.Valid[i] = i%3 != 0
		}
	}
	replay, e := calibrate(p, mm)
	if e != nil {
		t.Fatal(e)
	}
	replayHash := sha256.Sum256(marshal(replay))
	if originalHash != replayHash || !reflect.DeepEqual(recipe, replay) {
		t.Fatalf("holdout changed frozen recipe %x -> %x", originalHash, replayHash)
	}
	leakyAfter, e := observe(p, broad, mm, math.NaN())
	if e != nil {
		t.Fatal(e)
	}
	if reflect.DeepEqual(leakyBefore, leakyAfter) {
		t.Fatal("positive control: overlapping selector failed to detect the held-out change")
	}
	// The excluded gap is not admissible fit support either.
	for i := range p.Valid {
		if i%w >= nearEnd && i%w < farFrom {
			p.Lum[i] = 20
			p.Warm[i] = -20
			p.Valid[i] = false
		}
	}
	afterGap, e := observe(p, calibration, mm, math.NaN())
	if e != nil {
		t.Fatal(e)
	}
	if !reflect.DeepEqual(recipe.Observed, afterGap) {
		t.Fatal("gap leaked into calibration observation")
	}
	// Control: changing the calibration itself must be detectable.
	for i := range p.Valid {
		if i%w < window {
			p.Lum[i] += math.Sin(float64(i))
			p.Warm[i] += 2
		}
	}
	afterFit, e := observe(p, calibration, mm, math.NaN())
	if e != nil {
		t.Fatal(e)
	}
	if reflect.DeepEqual(afterGap, afterFit) {
		t.Fatal("positive control: calibration mutation not detected")
	}
	t.Logf("actual calibrate: %d changed holdout cells, exact recipe %x; overlapping selector RED, excluded gap preserved, calibration mutation detected; remains HOLD", h*window, originalHash)
}

func TestAbsentCalibrationGlintsAreNotMeasured(t *testing.T) {
	w, h := nearEnd, window
	p := &picture{W: w, H: h, Lum: make([]float64, w*h), Warm: make([]float64, w*h), Valid: make([]bool, w*h)}
	for i := range p.Valid {
		p.Valid[i] = true
		p.Lum[i] = .03 * math.Sin(float64(i)*.33)
		p.Warm[i] = .03 * math.Cos(float64(i)*.4)
	}
	r, e := calibrate(p, .0256)
	if e == nil || !strings.Contains(e.Error(), "NOT_MEASURED") || r.RenderAllowed {
		t.Fatalf("unsupported glint calibration not refused: %v", e)
	}
	t.Log(e.Error())
}
