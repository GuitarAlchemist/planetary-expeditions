package main

import (
	"bytes"
	"image"
	"image/color"
	"image/png"
	"testing"
)

func stereoFixture() (stereoReceipt, stereoMatch, [2]grayPlane, [2][4]Raster) {
	r := stereoReceipt{Focal: 100}
	r.Metadata.Baseline = .2
	m := stereoMatch{Left: [2]int{60, 60}, Right: [2]int{50, 60}, Disparity: 10, Depth: 2, Interval: [2]float64{20.0 / 11, 20.0 / 9}}
	var planes [2]grayPlane
	var bands [2][4]Raster
	for j := range planes {
		p := grayPlane{Raster: Raster{W: 120, H: 120, Pix: make([]int16, 120*120*3)}, Valid: make([]bool, 120*120)}
		for i := range p.Valid {
			p.Valid[i] = true
			for c := 0; c < 3; c++ {
				p.Pix[3*i+c] = 50 + int16(i%3)
			}
		}
		planes[j] = p
		bands[j] = decompose(p.Raster)
	}
	return r, m, planes, bands
}
func TestStereoSupportRejectsInvalidNeighborhoodNotOnlyPatch(t *testing.T) {
	r, m, p, bands := stereoFixture()
	good, e := analyzePair(r, m, p, bands)
	if e != nil {
		t.Fatal(e)
	}
	for n, v := range good.Bands {
		if v.Status != "MEASURED" || v.LeftRMS == nil {
			t.Fatalf("unexpected missing %s", n)
		}
	}
	// Invalid at exactly the maximum coarse support from a patch edge, yet
	// outside intermediate/fine support. This catches central-patch-only masks.
	p[1].Valid[60*120+50+47] = false
	q, e := analyzePair(r, m, p, bands)
	if e != nil {
		t.Fatal(e)
	}
	for _, n := range []string{"base", "coarse_detail"} {
		if q.Bands[n].Status != "NOT_MEASURED" || q.Bands[n].LeftRMS != nil {
			t.Fatalf("leaked invalid support: %s", n)
		}
	}
	for _, n := range []string{"fine_detail", "intermediate_detail"} {
		if q.Bands[n].Status != "MEASURED" {
			t.Fatalf("lost valid %s", n)
		}
	}
	p[1].Valid[60*120+50] = false
	if _, e = analyzePair(r, m, p, bands); e == nil {
		t.Fatal("accepted invalid match center")
	}
}
func TestStereoRejectsWrongDepthAndNonEpipolarMatch(t *testing.T) {
	r, m, _, _ := stereoFixture()
	m.Depth = 3
	if validateGeometry(r, m) == nil {
		t.Fatal("wrong depth accepted")
	}
	m.Depth = 2
	m.Right[1]++
	if validateGeometry(r, m) == nil {
		t.Fatal("non-epipolar match accepted")
	}
}
func TestStereoRejectsBakedAnnotation(t *testing.T) {
	im := image.NewNRGBA(image.Rect(0, 0, 3, 3))
	for y := 0; y < 3; y++ {
		for x := 0; x < 3; x++ {
			im.SetNRGBA(x, y, color.NRGBA{R: 10, G: 10, B: 10, A: 255})
		}
	}
	im.SetNRGBA(1, 1, color.NRGBA{R: 0, G: 255, B: 0, A: 255})
	var buf bytes.Buffer
	if e := png.Encode(&buf, im); e != nil {
		t.Fatal(e)
	}
	if _, e := readPlane(buf.Bytes(), [2]int{3, 3}); e == nil {
		t.Fatal("accepted green witness annotation")
	}
}
