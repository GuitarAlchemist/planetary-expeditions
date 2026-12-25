package main

import (
	"encoding/json"
	"fmt"
	"os"
	"path/filepath"
	"testing"
)

func synthetic(w, h int, f func(x, y int) int16) Raster {
	r := Raster{w, h, make([]int16, w*h*3)}
	for y := 0; y < h; y++ {
		for x := 0; x < w; x++ {
			for c := 0; c < 3; c++ {
				r.Pix[(y*w+x)*3+c] = f(x, y)
			}
		}
	}
	return r
}
func TestConstantAndExactRecomposition(t *testing.T) {
	r := synthetic(65, 67, func(x, y int) int16 { return 139 })
	b := decompose(r)
	if !identical(r, b[0]) {
		t.Fatal("constant base drift")
	}
	for _, band := range b[1:] {
		for _, v := range band.Pix {
			if v != 0 {
				t.Fatal("constant contains spurious detail")
			}
		}
	}
	for i, v := range b {
		raw, e := codedPNG(v)
		if e != nil {
			t.Fatal(e)
		}
		b[i], e = readBand(raw)
		if e != nil || !identical(v, b[i]) {
			t.Fatal("coefficient roundtrip failure")
		}
	}
	recomposed, e := recompose(b)
	if e != nil || !identical(r, recomposed) {
		t.Fatal("constant recomposition failed")
	}
}
func TestStepEdgeIsNotSemanticMatter(t *testing.T) {
	// Perfectly constant material lit by a step shadow: detail bands still contain energy.
	r := synthetic(129, 129, func(x, y int) int16 {
		if x < 64 {
			return 50
		}
		return 150
	})
	b := decompose(r)
	q := []ROI{{X: 64, Y: 64, Radius: 3}}
	if measure(b[3], q).RMSLuma < 10 {
		t.Fatal("fine band erased a lighting step")
	}
	if measure(b[2], q).RMSLuma == 0 || measure(b[1], q).RMSLuma == 0 {
		t.Fatal("coarser step response erased")
	}
	r2, e := recompose(b)
	if e != nil || !identical(r, r2) {
		t.Fatal("step recomposition failed")
	}
	t.Logf("pure illumination step: detail RMS coarse %.2f, mid %.2f, fine %.2f", measure(b[1], q).RMSLuma, measure(b[2], q).RMSLuma, measure(b[3], q).RMSLuma)
}
func TestFineCheckerboardAndNonconstantCodec(t *testing.T) {
	r := synthetic(129, 129, func(x, y int) int16 {
		if (x+y)%2 == 0 {
			return 20
		}
		return 220
	})
	b := decompose(r)
	q := []ROI{{X: 64, Y: 64, Radius: 24}}
	if measure(b[3], q).RMSLuma < 99 || measure(b[2], q).RMSLuma != 0 || measure(b[1], q).RMSLuma != 0 {
		t.Fatal("fine grain scale mismatch")
	}
	// Ensure signed negative/positive coefficients survive PNG, not only constant zeros.
	for i, v := range b {
		raw, e := codedPNG(v)
		if e != nil {
			t.Fatal(e)
		}
		b[i], e = readBand(raw)
		if e != nil || !identical(v, b[i]) {
			t.Fatal("signed coefficient roundtrip failed")
		}
	}
	r2, e := recompose(b)
	if e != nil || !identical(r, r2) {
		t.Fatal("checkerboard recomposition failed")
	}
}
func TestInvalidMasksFailClosed(t *testing.T) {
	p := Plan{Schema: schema, PhotoSHA: "x", ROIProvenance: "manual", Width: 100, Height: 100}
	for _, k := range []string{"soil", "rock"} {
		for i := 1; i <= 6; i++ {
			p.Regions = append(p.Regions, ROI{ID: fmt.Sprintf("%s-%d", k, i), Region: k, X: 20 + i, Y: 20, Radius: 2})
		}
	}
	if e := validate(p); e != nil {
		t.Fatal(e)
	}
	p.Regions[0].Region = "rock"
	if validate(p) == nil {
		t.Fatal("mislabeled mask accepted")
	}
	p.Regions[0].Region = "soil"
	p.Regions[0].Radius = 0
	if validate(p) == nil {
		t.Fatal("empty mask accepted")
	}
	p.Regions[0].Radius = 2
	p.Regions[0].X = 0
	if validate(p) == nil {
		t.Fatal("out-of-bounds mask accepted")
	}
}

func TestSavedRecompositionRejectsTamperedBand(t *testing.T) {
	dir := t.TempDir()
	source := synthetic(21, 19, func(x, y int) int16 { return int16((x*11 + y*7) % 256) })
	b := decompose(source)
	hashes := map[string]string{}
	for i, r := range b {
		data, e := codedPNG(r)
		if e != nil {
			t.Fatal(e)
		}
		hashes[names[i]] = hash(data)
		if e = os.WriteFile(filepath.Join(dir, names[i]+"-coefficients.png"), data, 0644); e != nil {
			t.Fatal(e)
		}
	}
	recipe, _ := json.Marshal(map[string]any{"schema": schema, "dimensions": [2]int{source.W, source.H}, "band_sha256": hashes, "decoded_rgb8_sha256": rgbDigest(source)})
	if e := os.WriteFile(filepath.Join(dir, "recipe.json"), recipe, 0644); e != nil {
		t.Fatal(e)
	}
	if e := recomposeSaved(dir, filepath.Join(dir, "recomposed.png")); e != nil {
		t.Fatal(e)
	}
	path := filepath.Join(dir, "fine_detail-coefficients.png")
	data, e := os.ReadFile(path)
	if e != nil {
		t.Fatal(e)
	}
	data[len(data)/2] ^= 1
	if e = os.WriteFile(path, data, 0644); e != nil {
		t.Fatal(e)
	}
	bad := filepath.Join(dir, "bad.png")
	if e = recomposeSaved(dir, bad); e == nil {
		t.Fatal("tampered coefficient allowed")
	}
	if _, e = os.Stat(bad); !os.IsNotExist(e) {
		t.Fatal("invalid reconstruction created output")
	}
}
