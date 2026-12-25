package main

import (
	"bytes"
	"crypto/sha256"
	"encoding/hex"
	"encoding/json"
	"errors"
	"flag"
	"fmt"
	"image"
	"image/color"
	"image/png"
	"io"
	"math"
	"os"
	"reflect"
	"strings"
)

const (
	maxPNG        = 64 << 20
	maxPixels     = 8_388_608
	kind          = "cinematic-beauty-no-hud"
	angularRadius = 695700.0 / (1.524 * 149597870.7)
)

type projection struct {
	X, Y, NarrowRadius, WideRadius float64
}
type context struct {
	Kind, Shot, SourceRevision, SceneSHA256, SettingsSHA256, ShaderSHA256 string
	Tick                                                                  *int
	Width, Height                                                         int
	Eye, Target, ToSun                                                    []float64
	VerticalFovRadians                                                    float64
	// Nil only if the independently projected Sun is behind the camera.
	Disc *projection
}
type input struct {
	SolarDisc  string
	PNG_SHA256 string
	Context    context
}
type manifest struct {
	Version int
	Off, On input
}
type receipt struct {
	Status                                                string
	OutputSHA256                                          string
	OffSHA256, OnSHA256                                   string
	Enabled                                               bool
	VisibleFraction, RelativeEmission, PeakLinearAddition float64
	ChangedDiscPixels, ChangedOutputPixels                int
	Reason                                                string
}

func fail(s string, a ...any) error { return fmt.Errorf(s, a...) }
func finite(x float64) bool         { return !math.IsNaN(x) && !math.IsInf(x, 0) }
func xyz(v []float64) bool          { return len(v) == 3 && finite(v[0]) && finite(v[1]) && finite(v[2]) }
func dot(a, b []float64) float64    { return a[0]*b[0] + a[1]*b[1] + a[2]*b[2] }
func cross(a, b []float64) []float64 {
	return []float64{a[1]*b[2] - a[2]*b[1], a[2]*b[0] - a[0]*b[2], a[0]*b[1] - a[1]*b[0]}
}
func unit(a []float64) []float64 {
	n := math.Sqrt(dot(a, a))
	if !finite(n) || n < 1e-8 {
		return nil
	}
	return []float64{a[0] / n, a[1] / n, a[2] / n}
}
func digest(b []byte) string { return fmt.Sprintf("%x", sha256.Sum256(b)) }
func validHex(s string, n int) bool {
	if len(s) != n {
		return false
	}
	_, err := hex.DecodeString(s)
	return err == nil
}

// Independent pin check using the same vertical field and camera axes as the Vulkan view.
// A flat screen stretches a disc off-axis. Radii here conservatively approximate its ellipse,
// just as the original solar-disc smoke's narrow/wide expectation.
func projected(c context) (*projection, error) {
	if !xyz(c.Eye) || !xyz(c.Target) || !xyz(c.ToSun) || !finite(c.VerticalFovRadians) ||
		c.VerticalFovRadians <= 0 || c.VerticalFovRadians >= math.Pi {
		return nil, fail("missing/invalid optical geometry")
	}
	forward := unit([]float64{c.Target[0] - c.Eye[0], c.Target[1] - c.Eye[1], c.Target[2] - c.Eye[2]})
	sun := unit(c.ToSun)
	if forward == nil || sun == nil || math.Abs(dot(c.ToSun, c.ToSun)-1) > 1e-5 {
		return nil, fail("invalid camera or unit light direction")
	}
	right := unit(cross(forward, []float64{0, 1, 0}))
	if right == nil {
		return nil, fail("camera has no horizontal axis")
	}
	up := cross(right, forward)
	z := dot(sun, forward)
	if z <= 0 {
		return nil, nil
	}
	// Projection across a nearly grazing camera plane is unsuitable for a flare plate.
	if z < .1 {
		return nil, fail("grazing sun projection")
	}
	focal := float64(c.Height) / 2 / math.Tan(c.VerticalFovRadians/2)
	narrow := focal * angularRadius / math.Sqrt(1-angularRadius*angularRadius) / z
	return &projection{float64(c.Width)/2 + focal*dot(sun, right)/z,
		float64(c.Height)/2 - focal*dot(sun, up)/z, narrow, narrow / z}, nil
}

func validate(m manifest) error {
	if m.Version != 1 || m.Off.SolarDisc != "off" || m.On.SolarDisc != "on" ||
		!reflect.DeepEqual(m.Off.Context, m.On.Context) {
		return fail("pair capture contexts differ, modes reversed, or unknown manifest version")
	}
	c := m.On.Context
	if c.Kind != kind || c.Shot == "" || len(c.Shot) > 128 || c.Tick == nil || *c.Tick < 0 ||
		!validHex(c.SourceRevision, 40) || !validHex(c.SceneSHA256, 64) || !validHex(c.SettingsSHA256, 64) || !validHex(c.ShaderSHA256, 64) ||
		!validHex(m.Off.PNG_SHA256, 64) || !validHex(m.On.PNG_SHA256, 64) ||
		c.Width < 1 || c.Height < 1 || c.Width > maxPixels || c.Height > maxPixels || int64(c.Width)*int64(c.Height) > maxPixels {
		return fail("missing film-only context, frame, revision, source/settings/PNG hashes or valid dimensions")
	}
	want, err := projected(c)
	if err != nil {
		return err
	}
	if want == nil {
		if c.Disc != nil {
			return fail("behind-camera Sun must have null projection")
		}
		return nil
	}
	got := c.Disc
	if got == nil || !finite(got.X) || !finite(got.Y) || !finite(got.NarrowRadius) || !finite(got.WideRadius) ||
		math.Hypot(got.X-want.X, got.Y-want.Y) > .25 ||
		got.NarrowRadius <= 0 || got.WideRadius < got.NarrowRadius ||
		math.Abs(got.NarrowRadius-want.NarrowRadius) > .05 || math.Abs(got.WideRadius-want.WideRadius) > .05 ||
		got.WideRadius > float64(min(c.Width, c.Height))*.1 {
		return fail("declared solar ellipse does not match independent optical pin")
	}
	return nil
}
func decode(raw []byte, w, h int) (image.Image, error) {
	// Same bounded, 8-bit opaque PNG policy as the solar-disc checker.
	if len(raw) > maxPNG || len(raw) < 25 || raw[24] != 8 {
		return nil, fail("expected bounded 8-bit PNG")
	}
	cfg, e := png.DecodeConfig(bytes.NewReader(raw))
	if e != nil || cfg.Width != w || cfg.Height != h {
		return nil, fail("PNG dimensions do not match capture")
	}
	return png.Decode(bytes.NewReader(raw))
}
func linear(v uint32) float64 {
	x := float64(v) / 65535
	if x <= .04045 {
		return x / 12.92
	}
	return math.Pow((x+.055)/1.055, 2.4)
}
func srgb(x float64) uint8 {
	x = math.Max(0, math.Min(1, x))
	if x <= .0031308 {
		x *= 12.92
	} else {
		x = 1.055*math.Pow(x, 1/2.4) - .055
	}
	return uint8(math.Round(255 * x))
}
func luminance(r, g, b uint32) float64 { return .2126*linear(r) + .7152*linear(g) + .0722*linear(b) }

// Supersampled geometric coverage of a pixel in the declared projected ellipse.
func coverage(d *projection, x, y, w, h int) float64 {
	dx, dy := d.X-float64(w)/2, d.Y-float64(h)/2
	l := math.Hypot(dx, dy)
	ax, ay := 1.0, 0.0
	if l > 0 {
		ax, ay = dx/l, dy/l
	}
	count := 0
	const samples = 8
	for j := 0; j < samples; j++ {
		for i := 0; i < samples; i++ {
			a, b := float64(x)+(float64(i)+.5)/samples-d.X, float64(y)+(float64(j)+.5)/samples-d.Y
			along := (a*ax + b*ay) / d.WideRadius
			across := (-a*ay + b*ax) / d.NarrowRadius
			if along*along+across*across <= 1 {
				count++
			}
		}
	}
	return float64(count) / (samples * samples)
}

func process(m manifest, off, on []byte, enabled bool) ([]byte, receipt, error) {
	r := receipt{Status: "NOT_MEASURED", Enabled: enabled, OffSHA256: digest(off), OnSHA256: digest(on)}
	if err := validate(m); err != nil {
		return nil, r, err
	}
	if m.Off.PNG_SHA256 != r.OffSHA256 || m.On.PNG_SHA256 != r.OnSHA256 {
		return nil, r, fail("PNG bytes differ from pinned capture receipts")
	}
	c := m.On.Context
	b, e := decode(off, c.Width, c.Height)
	if e != nil {
		return nil, r, e
	}
	a, e := decode(on, c.Width, c.Height)
	if e != nil {
		return nil, r, e
	}
	d := c.Disc
	var seenArea, emission float64
	for y := 0; y < c.Height; y++ {
		for x := 0; x < c.Width; x++ {
			r0, g0, b0, a0 := b.At(x, y).RGBA()
			r1, g1, b1, a1 := a.At(x, y).RGBA()
			if a0 != 65535 || a1 != 65535 {
				return nil, r, fail("nonopaque capture")
			}
			if r0 == r1 && g0 == g1 && b0 == b1 {
				continue
			}
			// Refuse any unrelated difference or negative contribution, as the solar-disc checker does.
			if d == nil || math.Hypot(float64(x)+.5-d.X, float64(y)+.5-d.Y) > d.WideRadius+1 ||
				r1 < r0 || g1 < g0 || b1 < b0 {
				return nil, r, fail("pair altered outside projected disc or darkened at (%d,%d)", x, y)
			}
			r.ChangedDiscPixels++
			seenArea += coverage(d, x, y, c.Width, c.Height)
			emission += luminance(r1, g1, b1) - luminance(r0, g0, b0)
		}
	}
	if d != nil {
		area := math.Pi * d.NarrowRadius * d.WideRadius
		r.VisibleFraction = math.Min(1, seenArea/area)
		r.RelativeEmission = math.Min(1, emission/area)
	}
	// Conservative visible-signature fraction: saturated beauty pixels can hide a contribution.
	// No measured positive solar signature means no flare, even if the projected Sun is on screen.
	output := on
	reason := "no visible solar signature"
	if !enabled {
		reason = "effect disabled"
	} else if d != nil && r.VisibleFraction > 0 && r.RelativeEmission > 0 {
		w, h := float64(c.Width), float64(c.Height)
		edge := math.Min(math.Min(d.X, w-d.X), math.Min(d.Y, h-d.Y))
		distance := math.Hypot(d.X-w/2, d.Y-h/2)
		if edge > 0 && distance > math.Max(3*d.WideRadius, .02*math.Min(w, h)) {
			u := math.Min(1, edge/(.09*math.Min(w, h)))
			// A single restrained optic ghost, on the line through the lens centre opposite the Sun.
			// This is an artistic display-referred approximation, not instrument calibration.
			peak := .025 * r.VisibleFraction * r.RelativeEmission * u * u * (3 - 2*u)
			gx, gy := w/2+.55*(w/2-d.X), h/2+.55*(h/2-d.Y)
			radius := .035 * math.Min(w, h)
			dst := image.NewNRGBA(a.Bounds())
			for y := 0; y < c.Height; y++ {
				for x := 0; x < c.Width; x++ {
					r0, g0, b0, _ := a.At(x, y).RGBA()
					p := color.NRGBA{uint8(r0 >> 8), uint8(g0 >> 8), uint8(b0 >> 8), 255}
					d2 := math.Pow((float64(x)+.5-gx)/radius, 2) + math.Pow((float64(y)+.5-gy)/radius, 2)
					if d2 < 1 {
						add := peak * (1 - d2) * (1 - d2)
						q := color.NRGBA{srgb(linear(r0) + .8*add), srgb(linear(g0) + add), srgb(linear(b0) + .8*add), 255}
						if q != p {
							r.ChangedOutputPixels++
							p = q
						}
					}
					dst.SetNRGBA(x, y, p)
				}
			}
			if r.ChangedOutputPixels > 0 {
				var buf bytes.Buffer
				if e = png.Encode(&buf, dst); e != nil {
					return nil, r, e
				}
				output = buf.Bytes()
				r.PeakLinearAddition = peak
				reason = "artistic lens ghost applied"
			} else {
				reason = "ghost below 8-bit quantization"
			}
		} else {
			reason = "sun outside frame or too close to optical axis"
		}
	}
	r.Status = "PROCESSED"
	r.Reason = reason
	r.OutputSHA256 = digest(output)
	return output, r, nil
}
func readBounded(path string, maxBytes int64) ([]byte, error) {
	f, e := os.Open(path)
	if e != nil {
		return nil, e
	}
	defer f.Close()
	s, e := f.Stat()
	if e != nil || !s.Mode().IsRegular() || s.Size() > maxBytes {
		return nil, fail("invalid input %s", path)
	}
	b, e := io.ReadAll(io.LimitReader(f, maxBytes+1))
	if e != nil || int64(len(b)) > maxBytes {
		return nil, fail("input exceeds bound")
	}
	return b, nil
}

// The standard JSON decoder otherwise permits duplicate/case-insensitive member aliases.
// A provenance record has exactly one value per key.
func uniqueJSON(b []byte) error {
	d := json.NewDecoder(bytes.NewReader(b))
	var value func(int) error
	value = func(depth int) error {
		if depth > 16 {
			return fail("manifest nesting exceeds bound")
		}
		t, e := d.Token()
		if e != nil {
			return e
		}
		switch t {
		case json.Delim('{'):
			seen := map[string]bool{}
			for d.More() {
				key, e := d.Token()
				if e != nil {
					return e
				}
				k, ok := key.(string)
				if !ok {
					return fail("invalid object key")
				}
				k = strings.ToLower(k)
				if seen[k] {
					return fail("duplicate manifest member %s", k)
				}
				seen[k] = true
				if e = value(depth + 1); e != nil {
					return e
				}
			}
			_, e = d.Token()
			return e
		case json.Delim('['):
			for d.More() {
				if e = value(depth + 1); e != nil {
					return e
				}
			}
			_, e = d.Token()
			return e
		default:
			return nil
		}
	}
	if e := value(0); e != nil {
		return e
	}
	if _, e := d.Token(); !errors.Is(e, io.EOF) {
		return fail("trailing manifest value")
	}
	return nil
}

func fields(raw []byte, names ...string) (map[string]json.RawMessage, error) {
	var result map[string]json.RawMessage
	if e := json.Unmarshal(raw, &result); e != nil {
		return nil, e
	}
	if len(result) != len(names) {
		return nil, fail("required acquisition members missing or unexpected")
	}
	for _, n := range names {
		if _, ok := result[n]; !ok {
			return nil, fail("missing acquisition member %s", n)
		}
	}
	return result, nil
}
func completeManifest(b []byte) error {
	record, e := fields(b, "Version", "Off", "On")
	if e != nil {
		return e
	}
	for _, name := range []string{"Off", "On"} {
		entry, e := fields(record[name], "SolarDisc", "PNG_SHA256", "Context")
		if e != nil {
			return e
		}
		c, e := fields(entry["Context"], "Kind", "Shot", "SourceRevision", "SceneSHA256", "SettingsSHA256", "ShaderSHA256", "Tick", "Width", "Height", "Eye", "Target", "ToSun", "VerticalFovRadians", "Disc")
		if e != nil {
			return e
		}
		if string(bytes.TrimSpace(c["Disc"])) != "null" {
			if _, e = fields(c["Disc"], "X", "Y", "NarrowRadius", "WideRadius"); e != nil {
				return e
			}
		}
	}
	return nil
}
func parseManifest(b []byte) (manifest, error) {
	var m manifest
	if e := uniqueJSON(b); e != nil {
		return m, e
	}
	if e := completeManifest(b); e != nil {
		return m, e
	}
	d := json.NewDecoder(bytes.NewReader(b))
	d.DisallowUnknownFields()
	if e := d.Decode(&m); e != nil {
		return m, e
	}
	if e := d.Decode(new(any)); !errors.Is(e, io.EOF) {
		return m, fail("multiple or malformed manifest values")
	}
	return m, nil
}
func writeNew(path string, output []byte) error {
	f, e := os.OpenFile(path, os.O_WRONLY|os.O_CREATE|os.O_EXCL, 0644)
	if e != nil {
		return e
	}
	_, e = f.Write(output)
	closeErr := f.Close()
	if e != nil {
		return e
	}
	return closeErr
}
func run() error {
	mp := flag.String("manifest", "", "recorder's matched frame manifest")
	offPath := flag.String("off", "", "solar disc OFF PNG")
	onPath := flag.String("on", "", "solar disc ON PNG")
	outPath := flag.String("out", "", "new film-only output PNG")
	enable := flag.Bool("enable", false, "explicitly opt in to lens ghost")
	flag.Parse()
	if flag.NArg() != 0 || *mp == "" || *offPath == "" || *onPath == "" || *outPath == "" {
		return fail("manifest, off, on and new out are required")
	}
	raw, e := readBounded(*mp, 64<<10)
	if e != nil {
		return e
	}
	m, e := parseManifest(raw)
	if e != nil {
		return e
	}
	off, e := readBounded(*offPath, maxPNG)
	if e != nil {
		return e
	}
	on, e := readBounded(*onPath, maxPNG)
	if e != nil {
		return e
	}
	output, r, e := process(m, off, on, *enable)
	if e != nil {
		return e
	}
	// No modifying or replacing raw evidence, not even when the output would be byte-identical.
	if e = writeNew(*outPath, output); e != nil {
		return e
	}
	return json.NewEncoder(os.Stdout).Encode(r)
}
func main() {
	if e := run(); e != nil {
		fmt.Fprintln(os.Stderr, "NOT_MEASURED", e)
		os.Exit(2)
	}
}
