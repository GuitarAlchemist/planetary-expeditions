package main

import (
	"crypto/sha256"
	"encoding/hex"
	"encoding/json"
	"math"
	"os"
	"path/filepath"
	"testing"
)

func fixture(height func(x, y float64) float64) terrain {
	var t terrain
	t.Columns, t.Rows = 11, 11
	t.NoData = -3.4028227e38
	t.LocalFrame.EastPerColumn = .948
	t.LocalFrame.NorthPerRow = -1
	t.heights = make([]float32, t.Rows*t.Columns)
	for y := 0; y < t.Rows; y++ {
		for x := 0; x < t.Columns; x++ {
			t.heights[y*t.Columns+x] = float32(height(float64(x)*t.LocalFrame.EastPerColumn, -float64(y)))
		}
	}
	return t
}

func TestPlaneMetricAndElevationOffset(t *testing.T) {
	for _, base := range []float64{0, -2569} {
		for _, axis := range [][2]float64{{.10, 0}, {0, .10}, {.06, .08}} {
			world := fixture(func(x, y float64) float64 { return base + x*axis[0] + y*axis[1] })
			grade, res, ok := world.fit(5, 5)
			if !ok || math.Abs(grade-.10) > .0001 || res > .0002 {
				t.Fatalf("grade=%f residual=%f known=%v", grade, res, ok)
			}
		}
	}
}

func TestUnknownDoesNotProduceSuitability(t *testing.T) {
	world := fixture(func(x, y float64) float64 { return 0 })
	if _, _, ok := world.fit(3, 5); ok {
		t.Fatal("edge manufactured")
	}
	world.heights[4*world.Columns+4] = world.NoData // inside the full window, not at centered axis samples
	if _, _, ok := world.fit(5, 5); ok {
		t.Fatal("bridged NoData")
	}
	if limitRipple(1, 1, false) != 0 {
		t.Fatal("unknown leaked")
	}
	world.heights[4*world.Columns+4] = float32(math.NaN())
	if _, _, ok := world.fit(5, 5); ok {
		t.Fatal("bridged invalid sample")
	}
}

func TestRoughnessSuppressesFlatBowl(t *testing.T) {
	smooth := fixture(func(x, y float64) float64 { return 0 })
	rough := fixture(func(x, y float64) float64 { return .03 * ((x-5*.948)*(x-5*.948) + (y+5)*(y+5)) })
	g, rms, ok := rough.fit(5, 5)
	flatG, flatR, flatOK := smooth.fit(5, 5)
	if !ok || !flatOK || math.Abs(g) > 1e-5 || rms < .1 ||
		suitability(g, rms) >= suitability(flatG, flatR) {
		t.Fatalf("bowl g=%f residual=%f", g, rms)
	}
}

func TestBoundAndNoMaskPromotion(t *testing.T) {
	for i := 0; i <= 100; i++ {
		g := float64(i) / 100
		for j := 0; j <= 100; j++ {
			rms := float64(j) / 100
			s := suitability(g, rms)
			if s < 0 || s > 1 || suitability(g+.001, rms) > s+1e-12 || suitability(g, rms+.001) > s+1e-12 {
				t.Fatal("not bounded monotone")
			}
			for _, old := range []float64{0, .2, .5, 1} {
				w := limitRipple(old, s, true)
				if w < 0 || w > old || (old == 0 && w != 0) {
					t.Fatal("existing mask widened")
				}
			}
		}
	}
	if suitability(0, 0) != 1 || suitability(.2, 0) != 0 || suitability(0, .45) != 0 {
		t.Fatal("endpoints")
	}
}

func TestMapUnknownAndRepeat(t *testing.T) {
	world := fixture(func(x, y float64) float64 { return .1 * x })
	a, s, err := probe(world)
	b, s2, err2 := probe(world)
	if err != nil || err2 != nil || s.Known != 9 || s.Unknown != 112 || s != s2 || string(a.Pix) != string(b.Pix) {
		t.Fatalf("unexpected deterministic map %+v", s)
	}
	if a.NRGBAAt(0, 0).A != 0 || a.NRGBAAt(5, 5).A != 255 {
		t.Fatal("unknown and low suitability conflated")
	}
}

func TestLoadChecksMetadataAndSamples(t *testing.T) {
	dir := t.TempDir()
	path := filepath.Join(dir, "tile.json")
	world := fixture(func(x, y float64) float64 { return 0 })
	bytes := make([]byte, world.Columns*world.Rows*4)
	sha := sha256.Sum256(bytes)
	world.Source.ProductId = product
	world.LocalFrame.EastPerColumn = 1
	world.Sha256 = hex.EncodeToString(sha[:])
	write := func() {
		raw, err := json.Marshal(world.description)
		if err != nil {
			t.Fatal(err)
		}
		if err = os.WriteFile(path, raw, 0644); err != nil {
			t.Fatal(err)
		}
	}
	if err := os.WriteFile(filepath.Join(dir, "tile.f32"), bytes, 0644); err != nil {
		t.Fatal(err)
	}
	write()
	if _, err := load(path); err != nil {
		t.Fatal(err)
	}
	world.VisualOnly = json.RawMessage(`{"use":"scenery"}`)
	write()
	if _, err := load(path); err == nil {
		t.Fatal("accepted visual-only data")
	}
	world.VisualOnly = nil
	world.Sha256 = "bad"
	write()
	if _, err := load(path); err == nil {
		t.Fatal("accepted altered SHA")
	}
	world.Sha256 = hex.EncodeToString(sha[:])
	world.LocalFrame.EastPerColumn = 20
	write()
	if _, err := load(path); err == nil {
		t.Fatal("accepted incompatible native spacing")
	}
}
