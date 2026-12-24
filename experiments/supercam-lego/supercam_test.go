package main

import (
	"fmt"
	"image"
	"math"
	"math/rand/v2"
	"os"
	"reflect"
	"slices"
	"strings"
	"testing"
)

// Tests that need the NASA pictures run when SUPERCAM_DIR names their folder.
func realDir(t *testing.T) string {
	d := os.Getenv("SUPERCAM_DIR")
	if d == "" {
		t.Skip("SUPERCAM_DIR not set")
	}
	return d
}

func TestUnpinnedOrChangedInputIsRefused(t *testing.T) {
	if checkDigest("other.png", nil) == nil {
		t.Error("an unknown file was accepted")
	}
	if checkDigest(fusedName+".png", []byte("changed")) == nil {
		t.Error("a changed picture was accepted")
	}
}

func TestLabelMustDescribeItsPicture(t *testing.T) {
	raw, err := readPinned(realDir(t), fusedName+".xml")
	if err != nil {
		t.Fatal(err)
	}
	if _, err := checkLabel(raw, fusedName); err != nil {
		t.Error(err)
	}
	if _, err := checkLabel(raw, annotatedName); err == nil {
		t.Error("the fused label was accepted for the annotated picture")
	}
	for _, c := range [][2]string{{"<version_id>2.0", "<version_id>1.0"}, {"Product_Browse</product_class>", "Product_Observational</product_class>"}, {"<file_name>a", "<file_name>b"}} {
		s := strings.ReplaceAll(string(raw), c[0], c[1])
		if s == string(raw) {
			t.Fatalf("%q is not in the label", c[0])
		}
		if _, err := checkLabel([]byte(s), fusedName); err == nil {
			t.Errorf("label accepted after %q became %q", c[0], c[1])
		}
	}
}

func TestSyntheticLabelContract(t *testing.T) {
	// Invented XML metadata, not an extracted archive label.
	name := fusedName
	valid := fmt.Sprintf(`<Product_Browse><Identification_Area><logical_identifier>urn:nasa:pds:mars2020_supercam:data_special_rmi:%s</logical_identifier><version_id>2.0</version_id><product_class>Product_Browse</product_class></Identification_Area><Reference_List><Internal_Reference><lid_reference>synthetic-a</lid_reference></Internal_Reference><Internal_Reference><lid_reference>synthetic-b</lid_reference></Internal_Reference><Internal_Reference><lid_reference>synthetic-c</lid_reference></Internal_Reference></Reference_List><File_Area_Browse><File><file_name>%s.png</file_name></File></File_Area_Browse></Product_Browse>`, name[:len(name)-2], name)
	if _, err := checkLabel([]byte(valid), name); err != nil {
		t.Fatal(err)
	}
	for _, change := range [][2]string{{"<version_id>2.0", "<version_id>1.0"}, {"synthetic-a", ""}, {"<file_name>" + name, "<file_name>wrong"}} {
		if _, err := checkLabel([]byte(strings.ReplaceAll(valid, change[0], change[1])), name); err == nil {
			t.Errorf("bad label accepted: %v", change)
		}
	}
}

func TestFrozenMaskSyntheticHoldout(t *testing.T) {
	// 6+ windows on each side, separated by the same gap as the pinned recipe.
	const w, h = 2848, 512
	p := &picture{W: w, H: h, Lum: make([]float64, w*h), Warm: make([]float64, w*h), Valid: make([]bool, w*h)}
	for i := range p.Lum {
		x, y := float64(i%w), float64(i/w)
		p.Valid[i] = true
		p.Lum[i] = -1.8 + .08*math.Sin(x*.81+y*.13) + .1*math.Cos(x*.067-y*.093)
		p.Warm[i] = .2 + .1*math.Cos(x*.032+y*.013)
	}
	// Mask a known synthetic drawn mark. It must not enter any window.
	box := image.Rect(100, 100, 110, 110)
	p.bar(box)
	if checkWindow(p.validSums(), w, h, image.Rect(0, 0, window, window)) == nil {
		t.Fatal("window over synthetic annotation accepted")
	}
	before, err := observe(p, calibration, .025, math.NaN())
	if err != nil {
		t.Fatal(err)
	}
	h0, err := observe(p, holdout, .025, before.WarmCut)
	if err != nil {
		t.Fatal(err)
	}
	for i := range p.Lum {
		if i%w >= farFrom {
			p.Lum[i] *= 2
			p.Warm[i] += 1
		}
	}
	after, err := observe(p, calibration, .025, math.NaN())
	if err != nil {
		t.Fatal(err)
	}
	if !reflect.DeepEqual(before, after) {
		t.Fatal("held-out values altered the frozen-mask calibration")
	}
	h1, err := observe(p, holdout, .025, before.WarmCut)
	if err != nil {
		t.Fatal(err)
	}
	if reflect.DeepEqual(h0, h1) {
		t.Fatal("mutant has no effect on held-out evidence")
	}
}

func TestUnsupportedContrastRefused(t *testing.T) {
	c := Observed{Grain: make([]Band, levels)}
	for i := range c.Grain {
		c.Grain[i].RMS = .1
	}
	if err := checkBands(c); err != nil {
		t.Fatal(err)
	}
	for _, bad := range []float64{0, math.NaN(), math.Inf(1)} {
		c.Grain[0].RMS = bad
		if err := checkBands(c); err == nil {
			t.Errorf("unsupported band accepted: %g", bad)
		}
	}
	c.Grain[0].RMS = .1
	if _, err := build(c, .025, 1); err == nil {
		t.Fatal("missing bright-patch evidence accepted")
	}
}

func TestDrawnMarksAndHoldoutNeverReachTheRecipe(t *testing.T) {
	fused, marked, box, _, err := prepare(realDir(t))
	if err != nil {
		t.Fatal(err)
	}
	v := fused.validSums()
	for name, r := range map[string]image.Rectangle{
		"annotation row": image.Rect(box.Min.X+300, box.Min.Y, box.Min.X+556, box.Min.Y+256),
		"scale bar":      image.Rect(60, fused.H-256, 316, fused.H),
		"title":          image.Rect(0, 0, 256, 256),
		"outside":        image.Rect(-10, 900, 246, 1156),
	} {
		if checkWindow(v, fused.W, fused.H, r) == nil {
			t.Errorf("a window on the %s was accepted", name)
		}
	}
	for _, p := range []*picture{fused, marked} {
		for i, ok := range p.Valid {
			if ok && p.RGB[3*i] > 150 && p.RGB[3*i+2] < 25 {
				t.Fatalf("a drawn mark is still usable at %d,%d", i%p.W, i/p.W)
			}
		}
	}

	const mm = 0.0256
	before, err := calibrate(fused, mm)
	if err != nil {
		t.Fatal(err)
	}
	rng := rand.New(rand.NewPCG(1, 1))
	spoil := func(from, to int) {
		for i := range fused.Lum {
			if x := i % fused.W; x >= from && x < to {
				fused.Lum[i], fused.Warm[i] = -5*rng.Float64(), 3*rng.Float64()
			}
		}
	}
	spoil(farFrom, fused.W)
	after, err := calibrate(fused, mm)
	if err != nil {
		t.Fatal(err)
	}
	if !reflect.DeepEqual(before, after) {
		t.Error("changing the holdout changed the recipe")
	}
	spoil(600, 700) // and the same damage on calibration ground must show
	if after, err = calibrate(fused, mm); err == nil && reflect.DeepEqual(before, after) {
		t.Error("the leak check cannot see a change")
	}
}

func TestHaarPutsKnownPatternsAtTheirSize(t *testing.T) {
	at := []image.Rectangle{image.Rect(0, 0, window, window)}
	f := make([]float64, window*window)
	for _, b := range grain(f, window, window, at, 1) {
		if b.RMS != 0 {
			t.Fatal("a flat field has contrast")
		}
	}
	for i := range f {
		f[i] = float64(i%window/16%2)*2 - 1 // bars 16 px wide: Haar size 32
	}
	e := grain(f, window, window, at, 1)
	top := slices.MaxFunc(e, func(a, b Band) int { return int(math.Copysign(1, a.RMS-b.RMS)) })
	if top.ScaleMM != 32 {
		t.Errorf("bars of period 32 peak at %v", top.ScaleMM)
	}
	g := slices.Clone(f)
	for i := range g {
		g[i] += 0.7 // a brighter exposure
	}
	for l, b := range grain(g, window, window, at, 1) {
		if math.Abs(b.RMS-e[l].RMS) > 1e-9 {
			t.Error("exposure changed the contrast")
		}
	}
}

func TestAssumedNeverPassesForMeasured(t *testing.T) {
	good := func() Recipe {
		return Recipe{Status: "HOLD", MaterialStatus: "NOT_MEASURED",
			Hypotheses: []Hypothesis{{"roughness", "ASSUMED", [2]float64{0.2, 0.6}, 0, "why"}}}
	}
	if err := good().validate(); err != nil {
		t.Fatal(err)
	}
	for name, spoil := range map[string]func(*Recipe){
		"empty material assumptions": func(r *Recipe) { r.Hypotheses = nil },
		"infinite range":             func(r *Recipe) { r.Hypotheses[0].Range[1] = math.Inf(1) },
		"measured roughness":         func(r *Recipe) { r.Hypotheses[0].Status = "MEASURED" },
		"single value":               func(r *Recipe) { r.Hypotheses[0].Range = [2]float64{0.4, 0.4} },
		"no basis":                   func(r *Recipe) { r.Hypotheses[0].Basis = "" },
		"render allowed":             func(r *Recipe) { r.RenderAllowed = true },
		"material measured":          func(r *Recipe) { r.MaterialStatus = "MEASURED" },
		"promoted":                   func(r *Recipe) { r.Status = "PASS" },
	} {
		r := good()
		spoil(&r)
		if r.validate() == nil {
			t.Errorf("%s was accepted", name)
		}
	}
}
