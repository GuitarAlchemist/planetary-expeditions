package main

import (
	"image"
	"image/color"
	"testing"
)

func TestOcclusion(t *testing.T) {
	root := t.TempDir()
	obj := image.Pt(1, 1)
	outside := image.Pt(2, 1)
	other := image.Pt(3, 1)
	solid := color.NRGBA{R: 80, A: 255}
	probe := color.NRGBA{R: 255, B: 255, A: 255}
	dust := color.NRGBA{R: 21, G: 30, B: 40, A: 255}
	f := func(name string, changes map[image.Point]color.NRGBA) Capture {
		return fixture(t, root, name, 4, 3, changes)
	}
	bare := f("bare.png", nil)
	before := f("before.png", map[image.Point]color.NRGBA{obj: solid})
	after := f("after.png", map[image.Point]color.NRGBA{obj: solid, outside: dust})
	bareProbe := f("bareprobe.png", map[image.Point]color.NRGBA{obj: probe, outside: probe})
	blockedProbe := f("blockedprobe.png", map[image.Point]color.NRGBA{obj: solid, outside: probe})
	leakBeauty := f("leakbeauty.png", map[image.Point]color.NRGBA{obj: dust, outside: dust})
	leakProbe := f("leakprobe.png", map[image.Point]color.NRGBA{obj: probe, outside: probe})
	wrongProbe := f("wrongprobe.png", map[image.Point]color.NRGBA{obj: solid, outside: probe, other: probe})
	wrongBeauty := f("wrongbeauty.png", map[image.Point]color.NRGBA{obj: solid, outside: dust, other: dust})
	noOverlap := f("nooverlap.png", map[image.Point]color.NRGBA{outside: probe})
	noChange := f("nochange.png", map[image.Point]color.NRGBA{obj: solid})
	cases := []struct {
		name     string
		a, bp, p Capture
		minimum  int
		want     string
	}{
		{"independent overlap", after, bareProbe, blockedProbe, 1, "PASS"},
		{"beauty leak mutant", leakBeauty, bareProbe, blockedProbe, 1, "FAIL"},
		{"diagnostic leak mutant", after, bareProbe, leakProbe, 1, "FAIL"},
		{"outside diagnostic mutant", after, bareProbe, wrongProbe, 1, "FAIL"},
		{"outside beauty mutant", wrongBeauty, bareProbe, blockedProbe, 1, "FAIL"},
		{"unexercised occlusion", after, noOverlap, blockedProbe, 1, "NOT_MEASURED"},
		{"overlap too small", after, bareProbe, blockedProbe, 2, "NOT_MEASURED"},
		{"no visible effect", noChange, bareProbe, blockedProbe, 1, "NOT_MEASURED"},
		{"duplicate capture", after, bareProbe, after, 1, "NOT_MEASURED"},
		{"invalid minimum", after, bareProbe, blockedProbe, 0, "NOT_MEASURED"},
	}
	for _, tc := range cases {
		t.Run(tc.name, func(t *testing.T) {
			check := Check{ID: "protected", Kind: "occlusion", Before: before, After: tc.a, Occlusion: &OcclusionWitness{Unoccluded: bare, UnoccludedDiagnostic: tc.bp, OccludedDiagnostic: tc.p, MinimumOverlap: tc.minimum}}
			r := Compare(root, Plan{Schema: schema, RequiredIDs: []string{"protected"}, Checks: []Check{check}})
			if r.Status != tc.want {
				t.Fatalf("got %+v; want %s", r, tc.want)
			}
			if tc.want == "PASS" && (r.Checks[0].Occlusion.Overlap != 1 || r.Checks[0].Inside != 0 || r.Checks[0].Outside != 1) {
				t.Fatalf("unexpected counts: %+v", r.Checks[0])
			}
		})
	}
}
