package main

import (
	"bytes"
	"encoding/json"
	"image"
	"image/color"
	"math"
	"os"
	"path/filepath"
	"testing"
)

func TestOklabKnown(t *testing.T) {
	white := oklab([3]uint8{255, 255, 255})
	black := oklab([3]uint8{})
	red := oklab([3]uint8{255, 0, 0})
	if math.Abs(white.L-100) > 1e-4 || white.Chroma > 1e-4 || black.L != 0 || math.Abs(red.L-62.7955) > .001 || math.Abs(red.A-22.4863) > .001 || math.Abs(red.B-12.5846) > .001 {
		t.Fatalf("wrong color transform: %+v %+v %+v", white, black, red)
	}
}
func TestColorPlans(t *testing.T) {
	root := t.TempDir()
	changes := map[image.Point]color.NRGBA{}
	for y := 0; y < 10; y++ {
		for x := 0; x < 20; x++ {
			if x >= 10 {
				changes[image.Pt(x, y)] = color.NRGBA{R: 190, G: 150, B: 100, A: 255}
			}
		}
	}
	capture := fixture(t, root, "two-groups.png", 20, 10, changes)
	s := ColorScene{ID: "one", Role: "render", SourceNote: "synthetic fixture only", Image: capture, Patches: []ColorPatch{
		{ID: "s1", Group: "soil", X: 2, Y: 2, HalfWidth: 1}, {ID: "s2", Group: "soil", X: 6, Y: 6, HalfWidth: 1},
		{ID: "r1", Group: "rock", X: 12, Y: 2, HalfWidth: 1}, {ID: "r2", Group: "rock", X: 16, Y: 6, HalfWidth: 1}}}
	p := ColorPlan{Schema: colorSchema, RequiredScenes: []string{"one"}, Scenes: []ColorScene{s}}
	r := MeasureColors(root, p)
	if r.Status != "OBSERVED" || r.Scenes[0].RockMinusSoilL == nil || *r.Scenes[0].RockMinusSoilL < 20 || len(r.Scenes[0].Groups) != 2 || r.Scenes[0].Groups[0].MADL != 0 {
		t.Fatalf("invalid observed color result: %+v", r)
	}
	bad := []struct {
		name   string
		mutate func(*ColorPlan)
	}{
		{"missing required scene", func(p *ColorPlan) { p.RequiredScenes = append(p.RequiredScenes, "two") }},
		{"out of bounds", func(p *ColorPlan) { p.Scenes[0].Patches[0].X = 0 }},
		{"overlap", func(p *ColorPlan) { p.Scenes[0].Patches[1].X = 2; p.Scenes[0].Patches[1].Y = 2 }},
		{"duplicate patch ID", func(p *ColorPlan) { p.Scenes[0].Patches[1].ID = "s1" }},
		{"hash mismatch", func(p *ColorPlan) { p.Scenes[0].Image.SHA256 = "wrong" }},
		{"missing context", func(p *ColorPlan) { p.Scenes[0].Image.Context = "" }},
		{"only one rock patch", func(p *ColorPlan) { p.Scenes[0].Patches = p.Scenes[0].Patches[:3] }},
		{"invalid role", func(p *ColorPlan) { p.Scenes[0].Role = "pretend-calibrated" }},
	}
	raw, _ := json.Marshal(p)
	for _, b := range bad {
		t.Run(b.name, func(t *testing.T) {
			var changed ColorPlan
			json.Unmarshal(raw, &changed)
			b.mutate(&changed)
			if r := MeasureColors(root, changed); r.Status != "NOT_MEASURED" {
				t.Fatalf("bad plan observed: %+v", r)
			}
		})
	}
	path := filepath.Join(root, "color-plan.json")
	if err := os.WriteFile(path, raw, 0600); err != nil {
		t.Fatal(err)
	}
	var out bytes.Buffer
	if code := runColor([]string{path}, &out); code != 0 {
		t.Fatalf("observed CLI exit %d", code)
	}
	var emitted ColorReport
	if err := json.Unmarshal(out.Bytes(), &emitted); err != nil || emitted.Status != "OBSERVED" || emitted.PlanSHA256 == "" {
		t.Fatalf("invalid CLI evidence: %s", out.String())
	}
}
