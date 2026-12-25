package stereo

import (
	"math"
	"testing"
)

func calibration() RectifiedPair {
	return RectifiedPair{"synthetic-left", "synthetic-right", "synthetic-acq-1", "synthetic-frame", 100, .24, 64}
}

func images(d int) ([]uint8, []uint8) {
	left, right := make([]uint8, 64), make([]uint8, 64)
	// Nonperiodic deterministic grayscale texture; all values nonzero.
	var state uint32 = 1234567
	for i := range left {
		state = state*1664525 + 1013904223
		left[i] = uint8(1 + (state>>24)%255)
	}
	copy(right, left[d:])
	return left, right
}

func TestKnownDepthAndReprojection(t *testing.T) {
	p := calibration()
	// Independent known world depths: camera baseline .24 m, f=100 px.
	// At 6 and 3 m, the two pinhole projections differ by 4 and 8 px.
	for _, c := range []struct {
		d int
		z float64
	}{{4, 6}, {8, 3}} {
		l, r := images(c.d)
		for _, x := range []int{15, 30, 45} {
			got, ok := Estimate(p, p, l, r, x, 12)
			if !ok || math.Abs(got-c.z) > 1e-12 {
				t.Fatalf("x=%d depth got %v, %t, want %v", x, got, ok, c.z)
			}
			// Reproject independent world point built from the known depth.
			worldX := float64(x) * c.z / 100
			xR := (worldX - .24) * 100 / c.z
			if math.Abs(xR-float64(x-c.d)) > 1e-12 {
				t.Fatal("independent pinhole reprojection mismatch")
			}
		}
	}
}

func TestWrongPairAndScaleRefused(t *testing.T) {
	p := calibration()
	l, r := images(4)
	for name, bad := range map[string]RectifiedPair{
		"wrong acquisition":  func() RectifiedPair { q := p; q.Acquisition = "other"; return q }(),
		"wrong eye":          func() RectifiedPair { q := p; q.RightID = "unrelated"; return q }(),
		"wrong baseline":     func() RectifiedPair { q := p; q.BaselineMeters *= 10; return q }(),
		"wrong focal scale":  func() RectifiedPair { q := p; q.FocalPixels *= .5; return q }(),
		"nonfinite baseline": func() RectifiedPair { q := p; q.BaselineMeters = math.Inf(1); return q }(),
	} {
		t.Run(name, func(t *testing.T) {
			if _, ok := Estimate(bad, p, l, r, 30, 12); ok {
				t.Fatal("untrusted input accepted")
			}
		})
	}
}

func TestOcclusionAmbiguityAndReverseRefused(t *testing.T) {
	p := calibration()
	l, r := images(4)
	for i := 24; i <= 28; i++ {
		r[i] = 0
	}
	if _, ok := Estimate(p, p, l, r, 30, 12); ok {
		t.Fatal("occluded patch accepted")
	}
	l, r = images(4)
	copy(r[20:25], r[24:29])
	// Overlapping memcpy above may change original; explicitly add two
	// identical patches at distinct eligible disparities.
	copy(r[18:23], l[28:33])
	copy(r[24:29], l[28:33])
	if _, ok := Estimate(p, p, l, r, 30, 12); ok {
		t.Fatal("ambiguous right patch accepted")
	}
	l, r = images(4)
	copy(l[33:38], l[28:33]) // unique forward, ambiguous reverse.
	if _, ok := Estimate(p, p, l, r, 30, 12); ok {
		t.Fatal("reverse mismatch accepted")
	}
}

func TestBounds(t *testing.T) {
	p := calibration()
	l, r := images(4)
	if _, ok := Estimate(p, p, l, r, 0, 12); ok {
		t.Fatal("border accepted")
	}
	if _, ok := Estimate(p, p, l, r, 30, 0); ok {
		t.Fatal("invalid range accepted")
	}
}
