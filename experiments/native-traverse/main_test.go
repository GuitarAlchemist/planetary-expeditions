package main

import (
	"math"
	"os"
	"path/filepath"
	"reflect"
	"testing"
)

func fixture(n int) Grid {
	return Grid{Description: Description{Columns: n, Rows: n, NoData: -3.4028227e38, LocalFrame: Frame{0, 0, 10, -10}}, Values: make([]float32, n*n)}
}
func TestNativeTriangleSaddleNotBilinear(t *testing.T) {
	g := fixture(2)
	g.Values = []float32{0, 0, 0, 8}
	p := Point{5, -5}
	h, ok := g.height(p, false)
	b, _ := g.height(p, true)
	grade, _ := g.grade(Cell{0, 0})
	if !ok || h != 4 || b != 2 || grade != .8 {
		t.Fatalf("h=%v bilinear=%v grade=%v", h, b, grade)
	}
}
func TestUnknownOrMissingFourCorners(t *testing.T) {
	g := fixture(3)
	g.Values[4] = g.NoData
	for r := 0; r < 2; r++ {
		for c := 0; c < 2; c++ {
			if _, ok := g.grade(Cell{c, r}); ok {
				t.Fatal("bridge through NoData")
			}
		}
	}
	if _, _, why := path(g, g.center(Cell{0, 0}), g.center(Cell{1, 1}), .28, 100); why == "" {
		t.Fatal("path unexpectedly bridges missing native post")
	}
	g.Values[4] = float32(math.NaN())
	if _, ok := g.height(Point{5, -5}, false); ok {
		t.Fatal("NaN accepted")
	}
}
func TestSteepSideTrianglesRefuseEvenFlatCenter(t *testing.T) {
	g := fixture(2)
	g.Values = []float32{0, 9, 9, 0}
	if h, _ := g.height(Point{5, -5}, false); h != 0 {
		t.Fatal(h)
	}
	if _, _, why := path(g, Point{5, -5}, Point{6, -6}, .28, 100); why == "" {
		t.Fatal("center-only slope falsely admitted")
	}
}
func TestDeterministicDetourAndNoCornerCutting(t *testing.T) {
	g := fixture(8)
	g.Values[3*g.Columns+3] = g.NoData
	s, e := g.center(Cell{0, 0}), g.center(Cell{6, 6})
	a, _, why := path(g, s, e, .28, 1000)
	b, _, why2 := path(g, s, e, .28, 1000)
	if why != "" || why2 != "" || !reflect.DeepEqual(a, b) {
		t.Fatalf("no deterministic detour %q %q", why, why2)
	}
	if len(a) <= 7 {
		t.Fatal("route cut corner")
	}
	for i, c := range a {
		if _, ok := g.grade(c); !ok {
			t.Fatal("unknown cell used")
		}
		if i > 0 {
			p := a[i-1]
			if p.C != c.C && p.R != c.R {
				for _, side := range []Cell{{c.C, p.R}, {p.C, c.R}} {
					if _, ok := g.grade(side); !ok {
						t.Fatal("corner cut")
					}
				}
			}
		}
	}
}
func TestKnownGapRefusesAndBudgetIsExplicit(t *testing.T) {
	g := fixture(8)
	for r := 0; r < 8; r++ {
		g.Values[r*g.Columns+4] = g.NoData
	}
	s, e := g.center(Cell{0, 0}), g.center(Cell{6, 6})
	if _, _, why := path(g, s, e, .28, 1000); why != "no admissible route" {
		t.Fatal(why)
	}
	if _, _, why := path(fixture(8), s, e, .28, 1); why != "search limit (no conclusion)" {
		t.Fatal(why)
	}
}
func TestNearFarSeamNonzeroMustRemainExplicit(t *testing.T) {
	ctx := fixture(5)
	for i := range ctx.Values {
		ctx.Values[i] = 2
	}
	h1, h2 := fixture(2), fixture(2)
	h2.LocalFrame.FirstPixelNorth = -10
	p := seam([]Point{{5, -5}, {15, -5}}, ctx, h1, h2)
	if p == nil || math.Abs(p.DeltaToCurrentGround-2) > 1e-9 || math.Abs(p.East-10) > 1e-8 {
		t.Fatalf("seam %+v", p)
	}
}
func TestInvalidInputAndPinnedRawRefusal(t *testing.T) {
	g := fixture(2)
	if _, _, why := path(g, Point{math.NaN(), 0}, Point{5, -5}, .28, 100); why != "invalid input" {
		t.Fatal(why)
	}
	p := filepath.Join(t.TempDir(), "blended.f32")
	if err := os.WriteFile(p, []byte{1, 2, 3, 4}, 0600); err != nil {
		t.Fatal(err)
	}
	if _, err := loadCTX(p, Anchor{}); err == nil {
		t.Fatal("non-native input accepted")
	}
}
func TestJoinMetadataAndExactPinnedData(t *testing.T) {
	if os.Getenv("PLANETARY_NATIVE_CTX_TEST") == "" {
		t.Skip("local pinned products optional")
	}
	ctx, err := loadCTX(os.Getenv("PLANETARY_NATIVE_CTX_TEST"), Anchor{18.4447, 77.4508, -2569.8335})
	if err != nil {
		t.Fatal(err)
	}
	if math.Abs(ctx.LocalFrame.FirstPixelEast+16315.944982891688) > 1e-5 || math.Abs(ctx.LocalFrame.FirstPixelNorth-16379.126779873623) > 1e-5 {
		t.Fatalf("native local frame changed: %+v", ctx.LocalFrame)
	}
	z, ok := ctx.at(399, 1210)
	if !ok || math.Abs(z+1799.6697998046875) > 1e-6 {
		t.Fatalf("ridge native post %.9f", z)
	}
	s := Point{}
	e := ctx.Anchor.local(18.45410468, 77.40851169)
	a, _, why := path(ctx, s, e, .28, maxExpanded)
	if why != "" || len(a) != 126 {
		t.Fatalf("route proof %q nodes %d", why, len(a))
	}
}
