package main

import (
	"bytes"
	"crypto/sha256"
	"encoding/json"
	"fmt"
	"image"
	"image/color"
	"image/png"
	"os"
	"path/filepath"
	"testing"
)

func fixture(t *testing.T, root, name string, w, h int, changes map[image.Point]color.NRGBA) Capture {
	t.Helper()
	img := image.NewNRGBA(image.Rect(0, 0, w, h))
	for y := 0; y < h; y++ {
		for x := 0; x < w; x++ {
			img.SetNRGBA(x, y, color.NRGBA{R: 20, G: 30, B: 40, A: 255})
		}
	}
	for point, p := range changes {
		img.SetNRGBA(point.X, point.Y, p)
	}
	var b bytes.Buffer
	if err := png.Encode(&b, img); err != nil {
		t.Fatal(err)
	}
	if err := os.WriteFile(filepath.Join(root, name), b.Bytes(), 0600); err != nil {
		t.Fatal(err)
	}
	return Capture{Path: name, SHA256: fmt.Sprintf("%x", sha256.Sum256(b.Bytes())), Context: "sceneA / pose1 / sun10 / 4x3 / raster1 / comparator1", RunID: name}
}
func TestScope(t *testing.T) {
	root := t.TempDir()
	base := fixture(t, root, "base.png", 4, 3, nil)
	equal := fixture(t, root, "equal.png", 4, 3, nil)
	pink := color.NRGBA{R: 255, B: 255, A: 255}
	changed := color.NRGBA{R: 21, G: 30, B: 40, A: 255}
	mask := fixture(t, root, "mask.png", 4, 3, map[image.Point]color.NRGBA{{X: 1, Y: 1}: pink})
	inside := fixture(t, root, "inside.png", 4, 3, map[image.Point]color.NRGBA{{X: 1, Y: 1}: changed})
	outside := fixture(t, root, "outside.png", 4, 3, map[image.Point]color.NRGBA{{X: 1, Y: 1}: changed, {X: 0, Y: 0}: changed})
	wide := fixture(t, root, "wide.png", 5, 3, nil)
	transparent := fixture(t, root, "alpha.png", 4, 3, map[image.Point]color.NRGBA{{X: 1, Y: 1}: {A: 70}})
	all := map[image.Point]color.NRGBA{}
	for y := 0; y < 3; y++ {
		for x := 0; x < 4; x++ {
			all[image.Pt(x, y)] = pink
		}
	}
	fullMask := fixture(t, root, "full.png", 4, 3, all)
	renamedCandidate := fixture(t, root, "renamed.png", 4, 3, map[image.Point]color.NRGBA{{X: 1, Y: 1}: changed})
	missingID := equal
	missingID.RunID = ""
	wrongHash := inside
	wrongHash.SHA256 = base.SHA256
	wrongContext := inside
	wrongContext.Context = "another camera"
	absent := Capture{Path: "absent.png", SHA256: base.SHA256, Context: base.Context, RunID: "absent"}
	escape := base
	escape.Path = "../base.png"
	plan := func(checks ...Check) Plan {
		p := Plan{Schema: schema, Checks: checks}
		for _, c := range checks {
			if c.Kind != "observed" {
				p.RequiredIDs = append(p.RequiredIDs, c.ID)
			}
		}
		return p
	}
	exact := func(a Capture) Check { return Check{ID: "exact", Kind: "exact", Before: base, After: a} }
	masked := func(a Capture, k *Capture) Check {
		return Check{ID: "masked", Kind: "masked", Before: base, After: a, Diagnostic: k}
	}
	observation := Check{ID: "review", Kind: "observed", Before: base, After: outside}
	cases := []struct {
		name         string
		p            Plan
		status       string
		countOutside int
	}{
		{"exact equal", plan(exact(equal)), "PASS", 0},
		{"exact changed", plan(exact(inside)), "FAIL", 0},
		{"one interior pixel", plan(masked(inside, &mask)), "PASS", 0},
		{"same capture twice", plan(exact(base)), "NOT_MEASURED", 0},
		{"candidate as diagnostic", plan(masked(inside, &inside)), "NOT_MEASURED", 0},
		{"renamed candidate as diagnostic", plan(masked(inside, &renamedCandidate)), "NOT_MEASURED", 0},
		{"missing run identity", plan(exact(missingID)), "NOT_MEASURED", 0},
		{"one exterior mutant", plan(masked(outside, &mask)), "FAIL", 1},
		{"no effect", plan(masked(equal, &mask)), "NOT_MEASURED", 0},
		{"empty mask", plan(masked(inside, &equal)), "NOT_MEASURED", 0},
		{"full mask", plan(masked(inside, &fullMask)), "NOT_MEASURED", 0},
		{"absent mask", plan(masked(inside, nil)), "NOT_MEASURED", 0},
		{"missing PNG", plan(exact(absent)), "NOT_MEASURED", 0},
		{"wrong SHA", plan(exact(wrongHash)), "NOT_MEASURED", 0},
		{"wrong context", plan(exact(wrongContext)), "NOT_MEASURED", 0},
		{"wrong dimensions", plan(exact(wide)), "NOT_MEASURED", 0},
		{"nonopaque", plan(exact(transparent)), "NOT_MEASURED", 0},
		{"escaped path", plan(exact(escape)), "NOT_MEASURED", 0},
		{"advisory cannot overrule fail", plan(exact(outside), observation), "FAIL", 0},
		{"advisory cannot overrule missing", plan(exact(absent), observation), "NOT_MEASURED", 0},
		{"only advisory", plan(observation), "NOT_MEASURED", 0},
		{"duplicate ID", plan(exact(base), exact(base)), "NOT_MEASURED", 0},
		{"no required plan", plan(), "NOT_MEASURED", 0},
		{"omitted required check", Plan{Schema: schema, Checks: []Check{exact(equal)}, RequiredIDs: []string{"exact", "missing"}}, "NOT_MEASURED", 0},
		{"advisory replacing required check", Plan{Schema: schema, Checks: []Check{exact(equal), observation}, RequiredIDs: []string{"exact", "review"}}, "NOT_MEASURED", 0},
		{"existing violation with omitted check", Plan{Schema: schema, Checks: []Check{exact(inside)}, RequiredIDs: []string{"exact", "missing"}}, "FAIL", 0},
		{"failure wins over missing", plan(exact(absent), masked(outside, &mask)), "FAIL", 0},
	}
	for _, c := range cases {
		t.Run(c.name, func(t *testing.T) {
			r := Compare(root, c.p)
			if r.Status != c.status {
				t.Fatalf("wanted %s, got %+v", c.status, r)
			}
			if c.countOutside > 0 && r.Checks[0].Outside != c.countOutside {
				t.Fatal(r)
			}
		})
	}
	manifests := []struct {
		p    Plan
		code int
	}{{plan(exact(equal)), 0}, {plan(exact(inside)), 1}, {plan(exact(absent)), 2}}
	for _, m := range manifests {
		raw, _ := json.Marshal(m.p)
		file := filepath.Join(root, "plan.json")
		if err := os.WriteFile(file, raw, 0600); err != nil {
			t.Fatal(err)
		}
		var out bytes.Buffer
		if got := run([]string{file}, &out); got != m.code {
			t.Fatalf("exit=%d (%s)", got, out.String())
		}
	}
}
