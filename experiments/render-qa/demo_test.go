package main

import (
	"bytes"
	"crypto/sha256"
	"encoding/json"
	"fmt"
	"image"
	"image/color"
	"image/png"
	"math"
	"os"
	"path/filepath"
	"strings"
	"testing"
)

func demoPicture(horizon int, tint uint8, hud bool) *image.RGBA {
	i := image.NewRGBA(image.Rect(0, 0, 160, 90))
	for y := 0; y < 90; y++ {
		for x := 0; x < 160; x++ {
			c := color.RGBA{190, 167, 129, 255}
			if y >= horizon {
				c = color.RGBA{80 + tint + uint8((x+y)%9), 55 + tint, 35 + tint, 255}
			}
			if hud && (x < 60 && y < 14 || x >= 120 && y < 24) {
				c = color.RGBA{255, 0, 255, 255}
			}
			i.SetRGBA(x, y, c)
		}
	}
	return i
}
func putDemo(t *testing.T, root, ref string, b []byte) Evidence {
	t.Helper()
	p := filepath.Join(root, ref)
	if e := os.MkdirAll(filepath.Dir(p), 0755); e != nil {
		t.Fatal(e)
	}
	if e := os.WriteFile(p, b, 0600); e != nil {
		t.Fatal(e)
	}
	return Evidence{Ref: ref, SHA256: fmt.Sprintf("%x", sha256.Sum256(b))}
}
func putJSON(t *testing.T, root, ref string, v any) Evidence {
	t.Helper()
	b, e := json.Marshal(v)
	if e != nil {
		t.Fatal(e)
	}
	return putDemo(t, root, ref, b)
}
func putPNG(t *testing.T, root, ref string, i image.Image) Evidence {
	t.Helper()
	var b bytes.Buffer
	if e := png.Encode(&b, i); e != nil {
		t.Fatal(e)
	}
	return putDemo(t, root, ref, b.Bytes())
}
func TestDemoHorizonAndHUDMutation(t *testing.T) {
	a, _ := inspectDemoImage(demoPicture(45, 0, false), "departure", "a")
	if a.frame.Status != "PASS" || a.frame.HorizonColumnFraction < .6 {
		t.Fatal(a.frame)
	}
	b, _ := inspectDemoImage(demoPicture(45, 0, true), "midroute", "b")
	if pairDemo(a, b).Status != "FAIL" || a.frame.ScenePixelSHA256 != b.frame.ScenePixelSHA256 {
		t.Fatal("HUD-only mutation manufactured motion")
	}
	ground, _ := inspectDemoImage(demoPicture(0, 0, false), "midroute", "c")
	if ground.frame.Status != "FAIL" {
		t.Fatal("all-ground view admitted")
	}
	blank, _ := inspectDemoImage(demoPicture(90, 0, false), "arrival", "d")
	if blank.frame.Status != "FAIL" {
		t.Fatal("blank view admitted")
	}
	valid, _ := inspectDemoImage(demoPicture(30, 15, false), "arrival", "e")
	if valid.frame.Status != "PASS" || pairDemo(a, valid).Status != "PASS" {
		t.Fatal("distinct camera framing rejected")
	}
}

type demoFixture struct {
	Root       string
	Plan       DemoPlan
	Points     []DemoPoint
	Cumulative []float64
	Total      float64
	Binding    DemoRuntimeBinding
}

func makeDemoFixture(t *testing.T) demoFixture {
	t.Helper()
	r := t.TempDir()
	start := demoWaypoint{"sol 91", 18.44388017, 77.45220705}
	end := demoWaypoint{"sol 434", 18.45410468, 77.40851169}
	a := demoAnchor{18.4447, 77.4508}
	s, z := en(a, start), en(a, end)
	p := []DemoPoint{}
	cum := []float64{}
	for j := 0; j <= 150; j++ {
		u := float64(j) / 150
		p = append(p, DemoPoint{s.E + (z.E-s.E)*u, s.N + (z.N-s.N)*u})
		if j == 0 {
			cum = append(cum, 0)
		} else {
			cum = append(cum, cum[j-1]+dist(p[j-1], p[j]))
		}
	}
	total := cum[len(cum)-1]
	hash := strings.Repeat("a", 64)
	name := "NASA Sol 434 waypoint (western fan)"
	var route demoRoute
	route.Schema = "planetary.native-regional-traverse.v1"
	route.Anchor = a
	route.SourceSHA256 = hash
	route.HiRISELandingSHA256 = hash
	route.HiRISESouthSHA256 = hash
	route.Routes = append(route.Routes, struct {
		Name                string
		Latitude, Longitude float64
	}{name, end.LatitudeDeg, end.LongitudeDegEast})
	transition := demoTransition{Schema: "planetary.native-west-transition.v1", Status: "MODELED_C0_ROUTE_CPU", RouteName: name, SourceSHA256: hash, NearLandingSHA256: hash, NearSouthSHA256: hash, RouteDistanceM: total, StartClearanceM: 2, RouteEN: p}
	plan := DemoPlan{Schema: demoSchema, ID: "test-demo", Width: 160, Height: 90, Build: strings.Repeat("b", 40), RendererSHA256: strings.Repeat("c", 64), Route: putJSON(t, r, "route.json", route), Transition: putJSON(t, r, "transition.json", transition), Waypoints: putJSON(t, r, "waypoints.json", demoWaypoints{[]demoWaypoint{start, end}}), Log: putDemo(t, r, "stdout.log", []byte(fmt.Sprintf("REGIONAL Sol 434 ARRIVED | %.3fm |", total)))}
	for j, role := range []string{"departure", "exterior-chase", "midroute", "arrival", "arrival-reveal"} {
		plan.Captures = append(plan.Captures, DemoCapture{role, putPNG(t, r, fmt.Sprintf("cap%d.png", j), demoPicture(45-j*3, uint8(j*9), false))})
	}
	bundle := putJSON(t, r, "bundle.json", DemoRenderBundle{Schema: "planetary.regional-expedition-bundle.v1", NearSHA256: hash, RegionalSHA256: hash, TransitionSHA256: plan.Transition.SHA256, NearColumns: 20, NearRows: 20, RegionalColumns: 20, RegionalRows: 20, NativeTriangles: 100, ModeledTriangles: 10})
	plan.RenderBundle = &bundle
	binding := DemoRuntimeBinding{1, bundle.SHA256, plan.Transition.SHA256, plan.RendererSHA256, total, 30}
	bindingE := putJSON(t, r, "route-receipt.json", binding)
	plan.RuntimeBinding = &bindingE
	return demoFixture{r, plan, p, cum, total, binding}
}
func (f demoFixture) receipt(t *testing.T, mutate func([]DemoPresented)) Evidence {
	t.Helper()
	var frames []DemoPresented
	const step = .45
	add := func(d float64, phase, mode string, cap int) {
		point := routeAt(f.Points, f.Cumulative, d)
		seq := len(frames)
		dist := d
		v := DemoPresented{Schema: 1, Frame: &seq, DistanceM: &dist, EyeM: []float64{point.E, 2, -point.N}, TargetM: []float64{point.E + 1, 2, -point.N}, RouteEyeM: []float64{point.E, 2, -point.N}, CameraMode: mode, Phase: phase, Presented: true}
		if cap >= 0 {
			names := []string{"01-departure.png", "01b-exterior-chase.png", "02-midroute.png", "03-arrival.png", "04-arrival-reveal.png"}
			n := names[cap]
			h := f.Plan.Captures[cap].Image.SHA256
			v.CaptureFile = &n
			v.CaptureSHA256 = &h
		}
		frames = append(frames, v)
	}
	add(0, "intro-hold", "subjective", 0)
	add(0, "intro-hold", "subjective", -1)
	last := 0.0
	for k, fraction := range []float64{.15, .5, 1} {
		goal := f.Total * fraction
		for last+step < goal {
			last += step
			add(last, "route", "subjective", -1)
		}
		last = goal
		mode := "subjective"
		if k == 0 {
			mode = "chase"
		}
		if k == 1 {
			mode = "wide"
		}
		add(goal, "route", mode, k+1)
	}
	add(f.Total, "arrival-pan", "arrival-pan", 4)
	if mutate != nil {
		mutate(frames)
	}
	var b bytes.Buffer
	for _, v := range frames {
		j, e := json.Marshal(v)
		if e != nil {
			t.Fatal(e)
		}
		b.Write(j)
		b.WriteByte('\n')
	}
	return putDemo(t, f.Root, "presented.jsonl", b.Bytes())
}
func TestDemoRouteAndReceipts(t *testing.T) {
	f := makeDemoFixture(t)
	r := judgeRoute(f.Plan, f.Root)
	if r.Status != "PASS" || r.RuntimeArrival != "NOT_MEASURED" || r.LogStatus != "DECLARED_ARRIVED" {
		t.Fatal(r)
	}
	rx := f.receipt(t, nil)
	f.Plan.Runtime = &rx
	r = judgeRoute(f.Plan, f.Root)
	if r.RuntimeArrival != "PASS" || r.RuntimeContinuity != "PASS" {
		t.Fatal(r)
	}
	for _, tc := range []struct {
		name   string
		change func([]DemoPresented)
	}{{"fake endpoint", func(v []DemoPresented) { v[len(v)-1].RouteEyeM[0] += 10 }}, {"fake teleport", func(v []DemoPresented) { *v[3].DistanceM += 4 }}, {"wrong capture digest", func(v []DemoPresented) { *v[0].CaptureSHA256 = strings.Repeat("d", 64) }}, {"intro hold moves", func(v []DemoPresented) { v[2].Phase = "intro-hold" }}, {"invalid phase", func(v []DemoPresented) { v[4].Phase = "fake" }}, {"wrong sequence", func(v []DemoPresented) { *v[4].Frame = 9 }}} {
		t.Run(tc.name, func(t *testing.T) {
			rx := f.receipt(t, tc.change)
			f.Plan.Runtime = &rx
			r := judgeRoute(f.Plan, f.Root)
			if r.RuntimeArrival == "PASS" || r.RuntimeContinuity == "PASS" {
				t.Fatal("mutation accepted", r)
			}
		})
	}
	// even re-pinned false endpoint in CPU plan must fail independent waypoint
	b, _ := demoBytes(f.Root, f.Plan.Transition, 1<<20)
	var m demoTransition
	json.Unmarshal(b, &m)
	m.RouteEN[len(m.RouteEN)-1].E += 4
	f.Plan.Transition = putJSON(t, f.Root, "bad-transition.json", m)
	if r := judgeRoute(f.Plan, f.Root); r.Status != "FAIL" {
		t.Fatal("wrong planned destination accepted", r)
	}
}
func TestDemoNASAQualificationMutations(t *testing.T) {
	f := makeDemoFixture(t)
	p := f.Plan
	reference := putPNG(t, f.Root, "reference.png", demoPicture(45, 1, false))
	mask := image.NewRGBA(image.Rect(0, 0, 160, 90))
	for y := 0; y < 90; y++ {
		for x := 0; x < 160; x++ {
			v := uint8(0)
			if y >= 65 {
				v = 255
			}
			mask.SetRGBA(x, y, color.RGBA{v, v, v, 255})
		}
	}
	me := putPNG(t, f.Root, "mask.png", mask)
	p.NASA = &DemoNASA{Reference: reference, SourceNote: "synthetic reference", Mask: &me}
	candidate := p.Captures[0]
	i := demoPicture(45, 0, false)
	px, _ := inspectDemoImage(i, candidate.Role, candidate.Image.SHA256)
	frames := []demoPixels{px}
	if r := judgeNASA(p, f.Root, frames); r.Status != "NOT_MEASURED" {
		t.Fatal(r)
	}
	q := DemoQualification{Schema: "planetary.demo-nasa-qualification.v1", Frame: candidate.Role, CandidateSHA256: candidate.Image.SHA256, ReferenceSHA256: reference.SHA256, MaskSHA256: me.SHA256, Measurer: "independent-witness", PosePairs: 50, PoseRMSPx: .5, PoseP95Px: .8, SunAzimuthDeltaDeg: .2, SunElevationDeltaDeg: .3, ExposureMatched: true, Pose: putDemo(t, f.Root, "pose.txt", []byte("declared pose support")), Illumination: putDemo(t, f.Root, "light.txt", []byte("declared calibrated source lighting")), IndependentMaskSource: putDemo(t, f.Root, "independent-mask.txt", []byte("independent source footprint"))}
	bind := func(q DemoQualification) { e := putJSON(t, f.Root, "qualification.json", q); p.NASA.Qualification = &e }
	bind(q)
	if r := judgeNASA(p, f.Root, frames); r.Status != "OBSERVED" || r.MaskedRGBMAD == nil || math.Abs(*r.MaskedRGBMAD-1.0/255) > 1e-9 {
		t.Fatal(r)
	}
	for _, change := range []func(*DemoQualification){func(q *DemoQualification) { q.CandidateSHA256 = q.ReferenceSHA256 }, func(q *DemoQualification) { q.PosePairs = 1 }, func(q *DemoQualification) { q.PoseRMSPx = 1 }, func(q *DemoQualification) { q.SunElevationDeltaDeg = 20 }, func(q *DemoQualification) { q.ExposureMatched = false }, func(q *DemoQualification) { q.IndependentMaskSource = me }} {
		bad := q
		change(&bad)
		bind(bad)
		if r := judgeNASA(p, f.Root, frames); r.Status != "NOT_MEASURED" || r.MaskedRGBMAD != nil {
			t.Fatal("fake match admitted", r)
		}
	}
}
func TestDemoManifestBoundsAndDuplicateCapture(t *testing.T) {
	f := makeDemoFixture(t)
	p := f.Plan
	p.Width = 6000
	if p.validate() == nil {
		t.Fatal("unbounded width")
	}
	p = f.Plan
	p.Captures = append(p.Captures, p.Captures[0])
	if p.validate() == nil {
		t.Fatal("unbounded captures")
	}
	p = f.Plan
	p.Captures[1].Image = putPNG(t, f.Root, "hud-mutant.png", demoPicture(45, 0, true))
	r, e := evaluateDemo(p, f.Root)
	if e != nil || r.Status != "FAIL" || len(r.Reasons) == 0 {
		t.Fatal("reencoded duplicate pixels not rejected", r, e)
	}
}
