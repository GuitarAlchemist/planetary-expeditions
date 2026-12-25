package main

import (
	"bytes"
	"crypto/sha256"
	"encoding/json"
	"errors"
	"fmt"
	"image"
	_ "image/jpeg"
	_ "image/png"
	"io"
	"math"
	"os"
	"path/filepath"
	"sort"
	"strings"
)

// A narrow regional beauty-demo contract. Pixel guards are daylight framing
// and variation diagnostics, not a semantic horizon mask or realism rating.
const demoSchema = "planetary.render-demo.v1"
const demoMaxBytes = 32 << 20
const demoMaxPixels = 8_388_608
const maxPresented = 20000
const marsRadius = 3396190.0

func pinned(e Evidence) bool { return safePath(e.Ref) && digest.MatchString(e.SHA256) }

type DemoCapture struct {
	Role  string
	Image Evidence
}
type DemoPlan struct {
	Schema, ID                            string
	Width, Height                         int
	Captures                              []DemoCapture
	Route, Transition, Waypoints, Log     Evidence
	Build                                 string // exact source commit for a new runtime witness; empty for historical capture
	Runtime, RuntimeBinding, RenderBundle *Evidence
	RendererSHA256                        string
	NASA                                  *DemoNASA
}
type DemoNASA struct {
	Reference     Evidence
	SourceNote    string
	Qualification *Evidence
	Mask          *Evidence
}
type DemoQualification struct {
	Schema, Frame, CandidateSHA256, ReferenceSHA256, MaskSHA256, Measurer string
	Pose, Illumination, IndependentMaskSource                             Evidence
	PosePairs                                                             int
	PoseRMSPx, PoseP95Px, SunAzimuthDeltaDeg, SunElevationDeltaDeg        float64
	ExposureMatched                                                       bool
}
type DemoRenderBundle struct {
	Schema, NearSHA256, RegionalSHA256, TransitionSHA256                                    string
	NearColumns, NearRows, RegionalColumns, RegionalRows, NativeTriangles, ModeledTriangles int
}
type DemoRuntimeBinding struct {
	Schema            int     `json:"schema"`
	RouteBundleSHA256 string  `json:"route_bundle_sha256"`
	TransitionSHA256  string  `json:"transition_sha256"`
	RendererSHA256    string  `json:"renderer_sha256"`
	DistanceM         float64 `json:"distance_m"`
	ScenicSpeedMPS    float64 `json:"scenic_speed_mps"`
}
type DemoPresented struct {
	Schema        int       `json:"schema"`
	Frame         *int      `json:"frame"`
	DistanceM     *float64  `json:"distance_m"`
	EyeM          []float64 `json:"eye_m"`
	TargetM       []float64 `json:"target_m"`
	RouteEyeM     []float64 `json:"route_eye_m"`
	CameraMode    string    `json:"camera_mode"`
	Phase         string    `json:"phase,omitempty"`
	Presented     bool      `json:"presented"`
	CaptureFile   *string   `json:"capture_file"`
	CaptureSHA256 *string   `json:"capture_sha256"`
}
type DemoPoint struct{ E, N float64 }
type demoAnchor struct{ LatitudeDeg, LongitudeDegEast float64 }
type demoRoute struct {
	Schema, SourceSHA256, HiRISELandingSHA256, HiRISESouthSHA256 string
	Anchor                                                       demoAnchor
	Routes                                                       []struct {
		Name                string
		Latitude, Longitude float64
	}
}
type demoTransition struct {
	Schema, Status, RouteName, SourceSHA256, NearLandingSHA256, NearSouthSHA256              string
	RouteDistanceM, StartClearanceM, PreflightMaxGrade, MaxHeightStepM, MaxBoundaryResidualM float64
	RouteEN                                                                                  []DemoPoint
}
type demoWaypoint struct {
	Name                          string
	LatitudeDeg, LongitudeDegEast float64
}
type demoWaypoints struct{ Points []demoWaypoint }

type DemoFrameResult struct {
	Role, SHA256, ScenePixelSHA256                                    string
	Status                                                            string
	SceneLumaSD, HorizonColumnFraction, HorizonMedianY, TerrainLumaSD float64
	HorizonProxy                                                      string
}
type DemoPairResult struct {
	From, To, Status           string
	SceneRGBMAD, TerrainRGBMAD float64
}
type DemoRouteResult struct {
	Status, LogStatus, RuntimeArrival, RuntimeContinuity string
	PlannedLengthM, StartErrorM, EndErrorM, MaxPlanStepM float64
	PresentedFrames                                      int
	MaxPresentedStepM                                    *float64
	Reason                                               string
}
type DemoNASAResult struct {
	Status, Reason  string
	ReferenceSHA256 string   `json:",omitempty"`
	MaskPixels      int      `json:",omitempty"`
	MaskedRGBMAD    *float64 `json:",omitempty"`
}
type DemoReport struct {
	Schema, ID, Status, Qualification string
	Frames                            []DemoFrameResult
	Pairs                             []DemoPairResult
	Route                             DemoRouteResult
	NASA                              DemoNASAResult
	Reasons                           []string
}

func strictDemo(b []byte, v any) error {
	d := json.NewDecoder(bytes.NewReader(b))
	d.DisallowUnknownFields()
	if err := d.Decode(v); err != nil {
		return err
	}
	if d.Decode(new(any)) != io.EOF {
		return errors.New("trailing JSON")
	}
	return nil
}
func boundedDemoFile(path string, max int64) ([]byte, error) {
	f, e := os.Open(path)
	if e != nil {
		return nil, e
	}
	defer f.Close()
	st, e := f.Stat()
	if e != nil || !st.Mode().IsRegular() || st.Size() > max {
		return nil, errors.New("invalid evidence file or size")
	}
	b, e := io.ReadAll(io.LimitReader(f, max+1))
	if e != nil || int64(len(b)) > max {
		return nil, errors.New("oversized evidence")
	}
	return b, nil
}
func demoBytes(root string, e Evidence, max int64) ([]byte, error) {
	if !pinned(e) || root == "" {
		return nil, errors.New("unbound evidence")
	}
	base, err := filepath.EvalSymlinks(root)
	if err != nil {
		return nil, err
	}
	path, err := filepath.EvalSymlinks(filepath.Join(base, filepath.FromSlash(e.Ref)))
	if err != nil {
		return nil, err
	}
	rel, err := filepath.Rel(base, path)
	if err != nil || !filepath.IsLocal(rel) {
		return nil, errors.New("evidence escapes root")
	}
	b, err := boundedDemoFile(path, max)
	if err != nil {
		return nil, err
	}
	if fmt.Sprintf("%x", sha256.Sum256(b)) != e.SHA256 {
		return nil, errors.New("evidence digest mismatch")
	}
	return b, nil
}
func finiteDemo(v float64) bool { return !math.IsNaN(v) && !math.IsInf(v, 0) }
func demoDecode(b []byte, w, h int, allowJPEG bool) (image.Image, error) {
	c, kind, e := image.DecodeConfig(bytes.NewReader(b))
	if e != nil || c.Width != w || c.Height != h || w < 1 || h < 1 || int64(w)*int64(h) > demoMaxPixels || (kind != "png" && (!allowJPEG || kind != "jpeg")) {
		return nil, errors.New("image dimensions/format")
	}
	i, _, e := image.Decode(bytes.NewReader(b))
	if e != nil {
		return nil, e
	}
	return i, nil
}
func (p DemoPlan) validate() error {
	if p.Schema != demoSchema || !id.MatchString(p.ID) || p.Width < 64 || p.Height < 64 || p.Width > 4096 || p.Height > 4096 || int64(p.Width)*int64(p.Height) > demoMaxPixels {
		return errors.New("demo dimensions or identity outside bounds")
	}
	roles := []string{"departure", "midroute", "arrival"}
	if len(p.Captures) > 1 && p.Captures[1].Role == "exterior-chase" {
		roles = []string{"departure", "exterior-chase", "midroute", "arrival"}
	}
	if len(p.Captures) == len(roles)+1 {
		roles = append(roles, "arrival-reveal")
	}
	if len(p.Captures) != len(roles) {
		return errors.New("invalid milestone count")
	}
	for j, f := range p.Captures {
		if f.Role != roles[j] || !pinned(f.Image) {
			return errors.New("missing/misordered capture")
		}
	}
	for _, e := range []Evidence{p.Route, p.Transition, p.Waypoints, p.Log} {
		if !pinned(e) {
			return errors.New("unbound plan evidence")
		}
	}
	if p.Runtime != nil && (!pinned(*p.Runtime) || len(p.Build) != 40 || !digest.MatchString(p.Build+strings.Repeat("0", 24)) || p.RuntimeBinding == nil || !pinned(*p.RuntimeBinding) || p.RenderBundle == nil || !pinned(*p.RenderBundle) || !digest.MatchString(p.RendererSHA256)) {
		return errors.New("runtime must pin build, renderer, route bundle, binding and receipt")
	}
	if p.NASA != nil {
		if !pinned(p.NASA.Reference) || strings.TrimSpace(p.NASA.SourceNote) == "" {
			return errors.New("unbound NASA reference")
		}
		for _, e := range []*Evidence{p.NASA.Qualification, p.NASA.Mask} {
			if e != nil && !pinned(*e) {
				return errors.New("unbound NASA qualification")
			}
		}
	}
	return nil
}

type demoPixels struct {
	frame          DemoFrameResult
	image          image.Image
	scene, terrain []float64
}

func demoRGB(i image.Image, x, y int) (float64, float64, float64, bool) {
	r, g, b, a := i.At(x+i.Bounds().Min.X, y+i.Bounds().Min.Y).RGBA()
	return float64(r) / 65535, float64(g) / 65535, float64(b) / 65535, a == 65535
}
func luma(r, g, b float64) float64 { return .2126*r + .7152*g + .0722*b }
func sd(sum, sq, n float64) float64 {
	if n < 1 {
		return 0
	}
	return math.Sqrt(math.Max(0, sq/n-(sum/n)*(sum/n)))
}

// Fixed regional HUD exclusions: title upper-left 50% x 17%, mini-map upper-right 25% x 28%; no adaptive crop.
func excludedDemoHUD(x, y, w, h int) bool {
	return x*100 < 50*w && y*100 < 17*h || x*100 >= 75*w && y*100 < 28*h
}

// Hash decoded RGB, not PNG bytes, so codec or HUD-only edits cannot fake diversity.
func inspectDemoImage(i image.Image, role, sha string) (demoPixels, error) {
	w, h := i.Bounds().Dx(), i.Bounds().Dy()
	p := demoPixels{image: i, frame: DemoFrameResult{Role: role, SHA256: sha, HorizonProxy: "FAIL"}}
	hasher := sha256.New()
	var n, s, ss, tn, ts, tss float64
	for y := 0; y < h; y++ {
		row := make([]byte, 0, w*3)
		for x := 0; x < w; x++ {
			r, g, b, opaque := demoRGB(i, x, y)
			if !opaque {
				return p, errors.New("nonopaque demo capture")
			}
			if excludedDemoHUD(x, y, w, h) {
				continue
			}
			row = append(row, byte(math.Round(r*255)), byte(math.Round(g*255)), byte(math.Round(b*255)))
			l := luma(r, g, b)
			n++
			s += l
			ss += l * l
			if y*100 >= 70*h {
				tn++
				ts += l
				tss += l * l
			}
		}
		hasher.Write(row)
	}
	p.frame.ScenePixelSHA256 = fmt.Sprintf("%x", hasher.Sum(nil))
	p.frame.SceneLumaSD = sd(s, ss, n)
	p.frame.TerrainLumaSD = sd(ts, tss, tn)
	// Regular grid, each cell averaged, not a screenshot hash or single pixel.
	for gy := 0; gy < 45; gy++ {
		for gx := 0; gx < 80; gx++ {
			x0, x1 := gx*w/80, (gx+1)*w/80
			y0, y1 := gy*h/45, (gy+1)*h/45
			if excludedDemoHUD(x0, y0, w, h) || excludedDemoHUD(x1-1, y0, w, h) {
				continue
			}
			var rr, gg, bb, count float64
			for y := y0; y < y1; y++ {
				for x := x0; x < x1; x++ {
					r, g, b, _ := demoRGB(i, x, y)
					rr += r
					gg += g
					bb += b
					count++
				}
			}
			if count == 0 {
				continue
			}
			v := []float64{rr / count, gg / count, bb / count}
			p.scene = append(p.scene, v...)
			if y0*100 >= 70*h {
				p.terrain = append(p.terrain, v...)
			}
		}
	}
	// For this representative daytime exterior only: a bright upper band must
	// transition into a darker lower band over majority of sampled columns.
	// A positive finding is a horizon-like boundary, not segmentation truth.
	var ys []float64
	eligible := 0
	band := max(2, h/40)
	for j := 0; j < 32; j++ {
		x := (j + 1) * w / 33
		if x < w/20 || x >= 74*w/100 {
			continue
		}
		eligible++
		v := make([]float64, h+1)
		for y := 0; y < h; y++ {
			r, g, b, _ := demoRGB(i, x, y)
			v[y+1] = v[y] + luma(r, g, b)
		}
		mean := func(a, b int) float64 { return (v[b] - v[a]) / float64(b-a) }
		if mean(18*h/100, 23*h/100)-mean(85*h/100, 95*h/100) < .10 {
			continue
		}
		best, by := 0.0, 0
		for y := 26 * h / 100; y <= 82*h/100; y++ {
			c := mean(y-band, y) - mean(y, y+band)
			if c > best {
				best, by = c, y
			}
		}
		if best >= .055 {
			ys = append(ys, float64(by)/float64(h))
		}
	}
	p.frame.HorizonColumnFraction = float64(len(ys)) / float64(eligible)
	if len(ys) > 0 {
		sort.Float64s(ys)
		p.frame.HorizonMedianY = ys[len(ys)/2]
	}
	if p.frame.HorizonColumnFraction >= .6 && p.frame.HorizonMedianY >= .26 && p.frame.HorizonMedianY <= .82 {
		p.frame.HorizonProxy = "OBSERVED"
	}
	p.frame.Status = "PASS"
	if p.frame.SceneLumaSD < .025 || p.frame.HorizonProxy != "OBSERVED" {
		p.frame.Status = "FAIL"
	}
	return p, nil
}
func mad(a, b []float64) float64 {
	if len(a) == 0 || len(a) != len(b) {
		return 0
	}
	s := 0.0
	for j := range a {
		s += math.Abs(a[j] - b[j])
	}
	return s / float64(len(a))
}
func pairDemo(a, b demoPixels) DemoPairResult {
	p := DemoPairResult{From: a.frame.Role, To: b.frame.Role, SceneRGBMAD: mad(a.scene, b.scene), TerrainRGBMAD: mad(a.terrain, b.terrain), Status: "PASS"}
	if a.frame.ScenePixelSHA256 == b.frame.ScenePixelSHA256 || p.SceneRGBMAD < .012 {
		p.Status = "FAIL"
	}
	return p
}

func en(a demoAnchor, p demoWaypoint) DemoPoint {
	return DemoPoint{E: (p.LongitudeDegEast - a.LongitudeDegEast) * math.Pi / 180 * marsRadius * math.Cos(a.LatitudeDeg*math.Pi/180), N: (p.LatitudeDeg - a.LatitudeDeg) * math.Pi / 180 * marsRadius}
}
func dist(a, b DemoPoint) float64 { return math.Hypot(a.E-b.E, a.N-b.N) }
func routeAt(points []DemoPoint, cum []float64, d float64) DemoPoint {
	j := sort.Search(len(cum), func(i int) bool { return cum[i] >= d })
	if j == 0 {
		return points[0]
	}
	if j == len(cum) {
		return points[len(points)-1]
	}
	t := (d - cum[j-1]) / (cum[j] - cum[j-1])
	return DemoPoint{points[j-1].E + t*(points[j].E-points[j-1].E), points[j-1].N + t*(points[j].N-points[j-1].N)}
}
func judgeRoute(p DemoPlan, root string) DemoRouteResult {
	out := DemoRouteResult{Status: "NOT_MEASURED", LogStatus: "NOT_MEASURED", RuntimeArrival: "NOT_MEASURED", RuntimeContinuity: "NOT_MEASURED"}
	var r demoRoute
	var t demoTransition
	var w demoWaypoints
	for _, x := range []struct {
		e Evidence
		v any
	}{{p.Route, &r}, {p.Transition, &t}, {p.Waypoints, &w}} {
		b, e := demoBytes(root, x.e, 1<<20)
		if e != nil || json.Unmarshal(b, x.v) != nil {
			out.Reason = "missing or altered route artifact"
			return out
		}
	}
	// Existing source receipts are pinned but only a selected subset is parsed.
	if r.Schema != "planetary.native-regional-traverse.v1" || t.Schema != "planetary.native-west-transition.v1" || t.Status != "MODELED_C0_ROUTE_CPU" || r.SourceSHA256 != t.SourceSHA256 || r.HiRISELandingSHA256 != t.NearLandingSHA256 || r.HiRISESouthSHA256 != t.NearSouthSHA256 || !digest.MatchString(r.SourceSHA256) || !digest.MatchString(r.HiRISELandingSHA256) || !digest.MatchString(r.HiRISESouthSHA256) || r.Anchor != (demoAnchor{18.4447, 77.4508}) || t.StartClearanceM != 2 || len(t.RouteEN) < 2 || len(t.RouteEN) > 4096 || t.RouteDistanceM <= 0 || t.RouteDistanceM > 3000 || t.PreflightMaxGrade < 0 || t.PreflightMaxGrade > .28 || t.MaxHeightStepM < 0 || t.MaxHeightStepM > .5 || t.MaxBoundaryResidualM < 0 || t.MaxBoundaryResidualM > .001 {
		out.Status = "FAIL"
		out.Reason = "invalid native regional plan contract"
		return out
	}
	var start, end *demoWaypoint
	for _, v := range w.Points {
		q := v
		if v.Name == "sol 91" {
			if start != nil {
				out.Status = "FAIL"
				return out
			}
			start = &q
		}
		if v.Name == "sol 434" {
			if end != nil {
				out.Status = "FAIL"
				return out
			}
			end = &q
		}
	}
	if start == nil || end == nil {
		out.Status = "FAIL"
		out.Reason = "missing independent NASA waypoint"
		return out
	}
	match := false
	for _, z := range r.Routes {
		if z.Name == t.RouteName && z.Latitude == end.LatitudeDeg && z.Longitude == end.LongitudeDegEast {
			match = true
		}
	}
	if !match {
		out.Status = "FAIL"
		out.Reason = "claimed destination differs from NASA waypoint"
		return out
	}
	out.StartErrorM = dist(t.RouteEN[0], en(r.Anchor, *start))
	out.EndErrorM = dist(t.RouteEN[len(t.RouteEN)-1], en(r.Anchor, *end))
	cum := make([]float64, len(t.RouteEN))
	for i, v := range t.RouteEN {
		if !finiteDemo(v.E) || !finiteDemo(v.N) || math.Abs(v.E) > 16000 || math.Abs(v.N) > 16000 {
			out.Status = "FAIL"
			return out
		}
		if i > 0 {
			d := dist(t.RouteEN[i-1], v)
			if d <= 0 || d > 30 {
				out.Status = "FAIL"
				out.Reason = "unbounded planned route step"
				return out
			}
			out.MaxPlanStepM = math.Max(out.MaxPlanStepM, d)
			cum[i] = cum[i-1] + d
		}
	}
	out.PlannedLengthM = cum[len(cum)-1]
	if out.StartErrorM > .05 || out.EndErrorM > .05 || math.Abs(out.PlannedLengthM-t.RouteDistanceM) > .02 {
		out.Status = "FAIL"
		out.Reason = "georeferenced endpoint or route length mismatch"
		return out
	}
	out.Status = "PASS"
	log, e := demoBytes(root, p.Log, 1<<20)
	if e == nil && strings.Contains(string(log), fmt.Sprintf("REGIONAL Sol 434 ARRIVED | %.3fm |", t.RouteDistanceM)) {
		out.LogStatus = "DECLARED_ARRIVED"
	}
	if p.Runtime == nil {
		out.Reason = "CPU route and stdout are not actual presented-frame pose receipts"
		return out
	}
	b, e := demoBytes(root, *p.Runtime, 16<<20)
	bindingBytes, be := demoBytes(root, *p.RuntimeBinding, 1<<20)
	bundleBytes, rbe := demoBytes(root, *p.RenderBundle, 1<<20)
	var binding DemoRuntimeBinding
	var bundle DemoRenderBundle
	if e != nil || be != nil || rbe != nil || strictDemo(bindingBytes, &binding) != nil || strictDemo(bundleBytes, &bundle) != nil {
		out.Reason = "missing/altered runtime receipt or route binding"
		return out
	}
	out.RuntimeArrival = "FAIL"
	out.RuntimeContinuity = "FAIL"
	if bundle.Schema != "planetary.regional-expedition-bundle.v1" || bundle.TransitionSHA256 != p.Transition.SHA256 || !digest.MatchString(bundle.NearSHA256) || !digest.MatchString(bundle.RegionalSHA256) || bundle.NearColumns < 2 || bundle.NearRows < 2 || bundle.RegionalColumns < 2 || bundle.RegionalRows < 2 || bundle.NearColumns > 4096 || bundle.NearRows > 4096 || bundle.RegionalColumns > 4096 || bundle.RegionalRows > 4096 || bundle.NativeTriangles < 1 || bundle.NativeTriangles > 2000000 || bundle.ModeledTriangles < 1 || bundle.ModeledTriangles > 100000 {
		out.Reason = "bundle transition or mesh bounds mismatch"
		return out
	}
	if binding.Schema != 1 || binding.RouteBundleSHA256 != p.RenderBundle.SHA256 || binding.TransitionSHA256 != p.Transition.SHA256 || binding.RendererSHA256 != p.RendererSHA256 || binding.ScenicSpeedMPS != 30 || !finiteDemo(binding.DistanceM) || math.Abs(binding.DistanceM-out.PlannedLengthM) > .02 {
		out.Reason = "runtime route/bundle/renderer identity mismatch"
		return out
	}
	lines := bytes.Split(bytes.TrimSuffix(b, []byte("\n")), []byte("\n"))
	if len(lines) < 2 || len(lines) > maxPresented {
		out.Reason = "unbounded presented stream"
		return out
	}
	out.PresentedFrames = len(lines)
	last := 0.0
	maxStep := 0.0
	captureIndex := 0
	routeFrames := 0
	arrivalPhase := false
	chaseSeen := false
	exteriorCapture := false
	var final DemoPoint
	validVec := func(x []float64) bool {
		return len(x) == 3 && finiteDemo(x[0]) && finiteDemo(x[1]) && finiteDemo(x[2]) && math.Abs(x[0]) <= 100000 && math.Abs(x[1]) <= 100000 && math.Abs(x[2]) <= 100000
	}
	names := map[string]string{"departure": "01-departure.png", "exterior-chase": "01b-exterior-chase.png", "midroute": "02-midroute.png", "arrival": "03-arrival.png", "arrival-reveal": "04-arrival-reveal.png"}
	fractions := map[string]float64{"departure": 0, "exterior-chase": .15, "midroute": .5, "arrival": 1, "arrival-reveal": 1}
	for j, line := range lines {
		if len(line) > 4096 {
			out.Reason = "oversized presented line"
			return out
		}
		var f DemoPresented
		if strictDemo(line, &f) != nil || f.Schema != 1 || f.Frame == nil || *f.Frame != j || f.DistanceM == nil || !f.Presented || !validVec(f.EyeM) || !validVec(f.TargetM) || !validVec(f.RouteEyeM) {
			out.Reason = "malformed presented frame"
			return out
		}
		d := *f.DistanceM
		if !finiteDemo(d) || d < last || d > out.PlannedLengthM+.02 || d-last > .500001 || (j == 0 && d != 0) {
			out.Reason = "presented sequence or bounded step violated"
			return out
		}
		if f.EyeM[0] == f.TargetM[0] && f.EyeM[1] == f.TargetM[1] && f.EyeM[2] == f.TargetM[2] {
			out.Reason = "zero camera direction"
			return out
		}
		switch f.CameraMode {
		case "subjective", "wide", "arrival-pan":
		case "chase":
			chaseSeen = true
		default:
			out.Reason = "unknown camera mode"
			return out
		}
		switch f.Phase {
		case "intro-hold":
			if d != 0 || routeFrames != 0 || arrivalPhase {
				out.Reason = "intro hold moves or follows route"
				return out
			}
		case "route", "":
			if arrivalPhase {
				out.Reason = "route resumed after arrival hold"
				return out
			}
			if d > last {
				routeFrames++
			}
		case "arrival-pan", "arrival-hold":
			if math.Abs(d-out.PlannedLengthM) > .05 {
				out.Reason = "arrival hold before endpoint"
				return out
			}
			arrivalPhase = true
		default:
			out.Reason = "unknown presented phase"
			return out
		}
		final = DemoPoint{f.RouteEyeM[0], -f.RouteEyeM[2]}
		expected := routeAt(t.RouteEN, cum, math.Min(d, out.PlannedLengthM))
		if dist(expected, final) > .05 {
			out.Reason = "presented route coordinates differ from interpolation"
			return out
		}
		if f.CaptureSHA256 != nil || f.CaptureFile != nil {
			if f.CaptureSHA256 == nil || f.CaptureFile == nil || captureIndex >= len(p.Captures) {
				out.Reason = "incomplete or extra capture receipt"
				return out
			}
			cap := p.Captures[captureIndex]
			if *f.CaptureSHA256 != cap.Image.SHA256 || *f.CaptureFile != names[cap.Role] || math.Abs(d-out.PlannedLengthM*fractions[cap.Role]) > .05 {
				out.Reason = "capture milestone, name or hash mismatch"
				return out
			}
			if cap.Role == "exterior-chase" {
				if f.CameraMode != "chase" {
					out.Reason = "exterior-chase evidence is not a chase presentation"
					return out
				}
				exteriorCapture = true
			}
			captureIndex++
		}
		maxStep = math.Max(maxStep, d-last)
		last = d
	}
	out.MaxPresentedStepM = &maxStep
	out.RuntimeContinuity = "PASS"
	if routeFrames == 0 || math.Abs(last-out.PlannedLengthM) > .05 || dist(final, en(r.Anchor, *end)) > .05 || captureIndex != len(p.Captures) || chaseSeen && !exteriorCapture {
		out.Reason = "runtime lacks exact destination or required capture milestones"
		return out
	}
	out.RuntimeArrival = "PASS"
	out.Reason = "coordinate/continuity JSONL checked; declaration remains renderer-produced, not Chromecast proof"
	return out
}
func judgeNASA(p DemoPlan, root string, frames []demoPixels) DemoNASAResult {
	out := DemoNASAResult{Status: "NOT_MEASURED", Reason: "missing independently qualified pose, mask and illumination"}
	if p.NASA == nil {
		return out
	}
	n := p.NASA
	b, e := demoBytes(root, n.Reference, demoMaxBytes)
	if e != nil {
		out.Reason = "unverified NASA reference"
		return out
	}
	out.ReferenceSHA256 = n.Reference.SHA256
	if n.Qualification == nil || n.Mask == nil {
		return out
	}
	qbytes, e := demoBytes(root, *n.Qualification, 1<<20)
	var q DemoQualification
	var qfields map[string]json.RawMessage
	if e != nil || strictDemo(qbytes, &q) != nil || json.Unmarshal(qbytes, &qfields) != nil {
		return out
	}
	for _, key := range []string{"PosePairs", "PoseRMSPx", "PoseP95Px", "SunAzimuthDeltaDeg", "SunElevationDeltaDeg", "ExposureMatched"} {
		if _, ok := qfields[key]; !ok {
			out.Reason = "incomplete numeric pose/light qualification"
			return out
		}
	}
	if q.Schema != "planetary.demo-nasa-qualification.v1" || !id.MatchString(q.Measurer) || q.ReferenceSHA256 != n.Reference.SHA256 || q.MaskSHA256 != n.Mask.SHA256 || q.PosePairs < 20 || q.PoseRMSPx < 0 || q.PoseRMSPx > .75 || q.PoseP95Px < q.PoseRMSPx || q.PoseP95Px > 1.5 || math.Abs(q.SunAzimuthDeltaDeg) > 1 || math.Abs(q.SunElevationDeltaDeg) > 1 || !q.ExposureMatched {
		out.Reason = "pose/light/identity qualification not satisfied"
		return out
	}
	for _, x := range []Evidence{q.Pose, q.Illumination, q.IndependentMaskSource} {
		if _, e = demoBytes(root, x, 1<<20); e != nil || x.SHA256 == q.CandidateSHA256 || x.SHA256 == q.ReferenceSHA256 || x.SHA256 == q.MaskSHA256 {
			return out
		}
	}
	if q.IndependentMaskSource.SHA256 == n.Mask.SHA256 || q.IndependentMaskSource.SHA256 == q.CandidateSHA256 || q.ReferenceSHA256 == q.CandidateSHA256 {
		out.Reason = "non-independent mask or reused reference"
		return out
	}
	var f *demoPixels
	for i := range frames {
		if frames[i].frame.Role == q.Frame && frames[i].frame.SHA256 == q.CandidateSHA256 {
			f = &frames[i]
		}
	}
	if f == nil {
		out.Reason = "candidate capture hash does not match qualification"
		return out
	}
	ref, e := demoDecode(b, p.Width, p.Height, true)
	if e != nil {
		out.Reason = "reference raster not matched"
		return out
	}
	mb, e := demoBytes(root, *n.Mask, demoMaxBytes)
	if e != nil {
		return out
	}
	mask, e := demoDecode(mb, p.Width, p.Height, false)
	if e != nil {
		return out
	}
	sum := 0.0
	for y := 0; y < p.Height; y++ {
		for x := 0; x < p.Width; x++ {
			r, g, b, o := demoRGB(mask, x, y)
			if !o || r != g || g != b || (r != 0 && r != 1) {
				out.Reason = "mask is not an independent binary raster"
				return out
			}
			if r == 0 {
				continue
			}
			if excludedDemoHUD(x, y, p.Width, p.Height) {
				out.Reason = "mask intersects HUD"
				return out
			}
			rr, rg, rb, ro := demoRGB(ref, x, y)
			cr, cg, cb, _ := demoRGB(f.image, x, y)
			if !ro {
				return out
			}
			sum += math.Abs(rr-cr) + math.Abs(rg-cg) + math.Abs(rb-cb)
			out.MaskPixels++
		}
	}
	if out.MaskPixels < p.Width*p.Height/20 || out.MaskPixels >= p.Width*p.Height*95/100 {
		out.Reason = "insufficient or full mask"
		return out
	}
	v := sum / (3 * float64(out.MaskPixels))
	out.MaskedRGBMAD = &v
	out.Status = "OBSERVED"
	out.Reason = "qualified display RGB error only; pose/mask/light provenance supplied by declared measurer; not a photorealism score"
	return out
}
func evaluateDemo(p DemoPlan, root string) (DemoReport, error) {
	r := DemoReport{Schema: demoSchema, ID: p.ID, Status: "PASS", Qualification: "daylight visual proxy only; no realism, semantic segmentation, receiver playback or historical rover claim"}
	if e := p.validate(); e != nil {
		return r, e
	}
	var frames []demoPixels
	for _, f := range p.Captures {
		b, e := demoBytes(root, f.Image, demoMaxBytes)
		if e != nil {
			r.Frames = append(r.Frames, DemoFrameResult{Role: f.Role, Status: "NOT_MEASURED"})
			continue
		}
		i, e := demoDecode(b, p.Width, p.Height, false)
		if e != nil {
			r.Frames = append(r.Frames, DemoFrameResult{Role: f.Role, Status: "NOT_MEASURED"})
			continue
		}
		px, e := inspectDemoImage(i, f.Role, f.Image.SHA256)
		if e != nil {
			r.Frames = append(r.Frames, DemoFrameResult{Role: f.Role, Status: "NOT_MEASURED"})
			continue
		}
		frames = append(frames, px)
		r.Frames = append(r.Frames, px.frame)
	}
	update := func(s string) {
		if s == "FAIL" || s == "NOT_MEASURED" && r.Status != "FAIL" {
			r.Status = s
		}
	}
	for _, f := range r.Frames {
		update(f.Status)
	}
	if len(frames) == len(p.Captures) {
		for j := range frames {
			for k := 0; k < j; k++ {
				if frames[j].frame.ScenePixelSHA256 == frames[k].frame.ScenePixelSHA256 {
					update("FAIL")
					r.Reasons = append(r.Reasons, "duplicate scene pixels: "+frames[k].frame.Role+" / "+frames[j].frame.Role)
				}
			}
			if j > 0 {
				d := pairDemo(frames[j-1], frames[j])
				r.Pairs = append(r.Pairs, d)
				update(d.Status)
			}
		}
	}
	r.Route = judgeRoute(p, root)
	update(r.Route.Status)
	update(r.Route.RuntimeArrival)
	update(r.Route.RuntimeContinuity)
	r.NASA = judgeNASA(p, root, frames)
	return r, nil
}
