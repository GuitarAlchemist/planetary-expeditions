package main

import (
	"math"
	"os"
	"path/filepath"
	"testing"
)

func stitchFixture() (Grid, Grid, Grid) {
	ctx := fixture(12)
	ctx.LocalFrame = Frame{-40, 20, 10, -10}
	for i := range ctx.Values {
		ctx.Values[i] = 2
	}
	a, b := fixture(11), fixture(11)
	a.LocalFrame = Frame{0, 10, 1, -1}
	b.LocalFrame = Frame{0, 0, 1, -1}
	return ctx, a, b
}
func TestC0StripRetainsEveryBreakpointAndNativeSurfaceOutside(t *testing.T) {
	ctx, a, b := stitchFixture()
	for r := 0; r < a.Rows; r++ {
		for c := 0; c < a.Columns; c++ {
			a.Values[r*a.Columns+c] = float32(r%2) * .1
			b.Values[r*b.Columns+c] = float32(r%2) * .1
		}
	}
	s, err := westStrip(ctx, a, b, 0, 1, .28)
	if err != nil {
		t.Fatal(err)
	}
	if len(s.Rows) != 21 || s.OuterEast != -10 || s.InnerEast != 0 {
		t.Fatalf("lost breakpoints %+v", s)
	}
	for n := -10.0; n <= 10; n += .025 {
		for _, e := range []float64{s.InnerEast, s.OuterEast} {
			p := Point{e, n}
			actual, ok := s.height(p)
			var expected float64
			var ok2 bool
			if e == 0 {
				expected, ok2 = nearHeight(a, b, p)
			} else {
				expected, ok2 = ctx.height(p, false)
			}
			if !ok || !ok2 || math.Abs(actual-expected) > 1e-9 {
				t.Fatalf("C0 failure %v %.12f vs %.12f", p, actual, expected)
			}
		}
	}
	for _, p := range []Point{{1, 2.75}, {-11, 2.75}} {
		got, mode, ok := modelHeight(s, ctx, a, b, p)
		var expected float64
		var ok2 bool
		if mode == "native-near" {
			expected, ok2 = nearHeight(a, b, p)
		} else {
			expected, ok2 = ctx.height(p, false)
		}
		if !ok || !ok2 || got != expected {
			t.Fatalf("native surface changed %v", p)
		}
	}
	if _, _, ok := modelHeight(s, ctx, a, b, Point{-5, 11}); ok {
		t.Fatal("interpolation outside declared strip")
	}
}
func TestC0StripInterpolatesExactTrianglesNotUnknownOrSteep(t *testing.T) {
	ctx, a, b := stitchFixture()
	s, err := westStrip(ctx, a, b, 0, 1, .28)
	if err != nil {
		t.Fatal(err)
	}
	z, ok := s.height(Point{-5, .5})
	if !ok || math.Abs(z-1) > 1e-9 || math.Abs(s.MaxGrade-.2) > 1e-9 {
		t.Fatalf("expected modeled ramp, z %.9f grade %.9f", z, s.MaxGrade)
	}
	for i := range a.Values {
		a.Values[i] = 20
		b.Values[i] = 20
	}
	if _, err = westStrip(ctx, a, b, 0, 1, .28); err == nil {
		t.Fatal("steep seam wrongly admitted")
	}
	ctx, a, b = stitchFixture()
	ctx.Values[2*ctx.Columns+3] = ctx.NoData
	if _, err = westStrip(ctx, a, b, 0, 1, .28); err == nil {
		t.Fatal("filled unknown boundary")
	}
	ctx, a, b = stitchFixture()
	ctx.VisualOnly = []byte(`{"use":"visual"}`)
	if _, err = westStrip(ctx, a, b, 0, 1, .28); err == nil {
		t.Fatal("accepted visual-only source")
	}
}
func TestRealC0NearReplanAndFullMixedRoute(t *testing.T) {
	source, near := os.Getenv("PLANETARY_NATIVE_CTX_TEST"), os.Getenv("PLANETARY_NATIVE_NEAR_TEST")
	if source == "" || near == "" {
		t.Skip("local pinned products optional")
	}
	a, err := loadHiRISE(filepath.Join(near, "jezero-landing.json"), "5f0dbb0b69272fb482cb68a54cd9743de28f421cd0fb0512789e1e9f9b8c6802")
	if err != nil {
		t.Fatal(err)
	}
	b, err := loadHiRISE(filepath.Join(near, "jezero-landing-south.json"), "6eb969234c0fcbc21429d058ea73ffa33c938daa40f79ecef630b7980cc9dbef")
	if err != nil {
		t.Fatal(err)
	}
	ctx, err := loadCTX(source, a.Anchor)
	if err != nil {
		t.Fatal(err)
	}
	route := assess(ctx, a, b, Waypoint{Name: "Sol434", Latitude: 18.45410468, Longitude: 77.40851169})
	out, err := auditTransition(ctx, a, b, route)
	if err != nil {
		t.Fatal(err)
	}
	if out.Status != "MODELED_C0_ROUTE_CPU" || out.SampleCount != 5681 || out.MaxBoundaryResidualM > 1e-8 || out.NearExpanded != 3640 || out.PreflightMaxGrade > .28 || math.Abs(out.RouteDistanceM-2625.77775455594) > 1e-6 {
		t.Fatalf("unexpected C0 proof %+v", out)
	}
	if out.Strip.MaxGrade > .075 || out.ModeledSamples != 45 || out.NearSamples != 782 || out.RegionalSamples != 4854 {
		t.Fatal("unexpected mixed route data")
	}
}

func TestSol91ReplannedMixedRoute(t *testing.T) {
	source, near := os.Getenv("PLANETARY_NATIVE_CTX_TEST"), os.Getenv("PLANETARY_NATIVE_NEAR_TEST")
	if source == "" || near == "" {
		t.Skip("local pinned products optional")
	}
	a, err := loadHiRISE(filepath.Join(near, "jezero-landing.json"), "5f0dbb0b69272fb482cb68a54cd9743de28f421cd0fb0512789e1e9f9b8c6802")
	if err != nil {
		t.Fatal(err)
	}
	b, err := loadHiRISE(filepath.Join(near, "jezero-landing-south.json"), "6eb969234c0fcbc21429d058ea73ffa33c938daa40f79ecef630b7980cc9dbef")
	if err != nil {
		t.Fatal(err)
	}
	ctx, err := loadCTX(source, a.Anchor)
	if err != nil {
		t.Fatal(err)
	}
	start := ctx.Anchor.local(18.44388017, 77.45220705)
	r := assessFrom(ctx, a, b, Waypoint{Name: "Sol434", Latitude: 18.45410468, Longitude: 77.40851169}, start, 2)
	out, err := auditTransition(ctx, a, b, r)
	if err != nil {
		t.Fatal(err)
	}
	if out.StartClearanceM != 2 || distance(out.RouteEN[0], Point{79.118034, -48.595177}) > .001 || math.Abs(out.RouteDistanceM-2725.767) > .01 || out.SampleCount != 5979 || out.MaxBoundaryResidualM > 1e-8 {
		t.Fatal("Sol91 route continuity witness changed")
	}
}
