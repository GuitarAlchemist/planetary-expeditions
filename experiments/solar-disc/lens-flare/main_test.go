package main

import (
	"bytes"
	"encoding/json"
	"image"
	"image/color"
	"image/png"
	"math"
	"os"
	"path/filepath"
	"strings"
	"testing"
)

func fixture(t *testing.T, visibility string) (manifest, []byte, []byte) {
	t.Helper()
	tick := 120
	c := context{Kind: kind, Shot: "orbit-v1", SourceRevision: strings.Repeat("a", 40),
		SceneSHA256: strings.Repeat("b", 64), SettingsSHA256: strings.Repeat("c", 64), ShaderSHA256: strings.Repeat("d", 64),
		Tick: &tick, Width: 640, Height: 360, Eye: []float64{0, 2, 0}, Target: []float64{0, 2, -1},
		ToSun: []float64{.3, .1, -math.Sqrt(.9)}, VerticalFovRadians: .75}
	if visibility == "axis" {
		c.ToSun = []float64{0, 0, -1}
	}
	if visibility == "behind" {
		c.ToSun = []float64{0, 0, 1}
	}
	var err error
	c.Disc, err = projected(c)
	if err != nil {
		t.Fatal(err)
	}
	off := image.NewNRGBA(image.Rect(0, 0, c.Width, c.Height))
	on := image.NewNRGBA(off.Bounds())
	for y := 0; y < c.Height; y++ {
		for x := 0; x < c.Width; x++ {
			p := color.NRGBA{34, 30, 26, 255}
			off.SetNRGBA(x, y, p)
			if c.Disc != nil && (visibility == "full" || visibility == "half" || visibility == "axis") &&
				(visibility != "half" || float64(x)+.5 > c.Disc.X) {
				v := coverage(c.Disc, x, y, c.Width, c.Height)
				if v > 0 {
					p = color.NRGBA{uint8(34 + 221*v), uint8(30 + 225*v), uint8(26 + 229*v), 255}
				}
			}
			on.SetNRGBA(x, y, p)
		}
	}
	b, a := encode(t, off), encode(t, on)
	m := manifest{1, input{"off", digest(b), c}, input{"on", digest(a), c}}
	return m, b, a
}
func encode(t *testing.T, img image.Image) []byte {
	t.Helper()
	var b bytes.Buffer
	if err := png.Encode(&b, img); err != nil {
		t.Fatal(err)
	}
	return b.Bytes()
}
func TestVisibleAndSuppressed(t *testing.T) {
	var previous receipt
	for _, v := range []string{"full", "half", "hidden", "behind"} {
		t.Run(v, func(t *testing.T) {
			m, b, a := fixture(t, v)
			off, disabled, err := process(m, b, a, false)
			if err != nil || disabled.ChangedOutputPixels != 0 || !bytes.Equal(off, a) {
				t.Fatalf("disabled not byte-identical: %v %#v", err, disabled)
			}
			out, r, err := process(m, b, a, true)
			if err != nil {
				t.Fatal(err)
			}
			if v == "hidden" || v == "behind" {
				if !bytes.Equal(out, a) || r.VisibleFraction != 0 || r.ChangedOutputPixels != 0 {
					t.Fatalf("false flare %#v", r)
				}
			} else {
				if bytes.Equal(out, a) || r.ChangedOutputPixels <= 0 || r.PeakLinearAddition <= 0 || r.PeakLinearAddition > .025 || r.VisibleFraction <= 0 || r.VisibleFraction > 1 {
					t.Fatalf("missing/bad flare %#v", r)
				}
				// Real input pixels only changed in the single intended optical ghost.
				decoded, _ := png.Decode(bytes.NewReader(out))
				orig, _ := png.Decode(bytes.NewReader(a))
				gx, gy := 320+.55*(320-m.On.Context.Disc.X), 180+.55*(180-m.On.Context.Disc.Y)
				for y := 0; y < 360; y++ {
					for x := 0; x < 640; x++ {
						if math.Hypot(float64(x)+.5-gx, float64(y)+.5-gy) >= 12.6 && decoded.At(x, y) != orig.At(x, y) {
							t.Fatal("ghost leaked outside its compact support")
						}
					}
				}
				if v == "half" && (r.PeakLinearAddition >= previous.PeakLinearAddition || r.VisibleFraction >= previous.VisibleFraction) {
					t.Fatalf("partial occlusion didn't attenuate %#v %#v", previous, r)
				}
				previous = r
			}
			repeat, rr, err := process(m, b, a, true)
			if err != nil || rr != r || !bytes.Equal(repeat, out) {
				t.Fatalf("nondeterministic %#v %#v", r, rr)
			}
		})
	}
}
func TestRefusal(t *testing.T) {
	for _, v := range []string{"frame", "camera", "settings", "hash", "scene", "solar-mode", "missing", "NASA", "projection", "out-of-mask", "darkened", "transparent", "resolution", "behind-difference"} {
		t.Run(v, func(t *testing.T) {
			m, b, a := fixture(t, "full")
			switch v {
			case "frame":
				different := 119
				m.Off.Context.Tick = &different
			case "camera":
				m.Off.Context.Eye = []float64{0, 2, .1}
			case "settings":
				m.Off.Context.SettingsSHA256 = strings.Repeat("e", 64)
			case "hash":
				m.On.PNG_SHA256 = strings.Repeat("0", 64)
			case "scene":
				m.Off.Context.SceneSHA256 = strings.Repeat("0", 64)
			case "solar-mode":
				m.On.SolarDisc = "off"
			case "missing":
				m.On.Context.Tick = nil
				m.Off.Context.Tick = nil
			case "NASA":
				m.On.Context.Kind = "NASA-reference"
				m.Off.Context.Kind = "NASA-reference"
			case "projection":
				q := *m.On.Context.Disc
				q.X += 10
				m.On.Context.Disc = &q
				m.Off.Context.Disc = &q
			case "resolution":
				m.On.Context.Width = 300
				m.Off.Context.Width = 300
			case "behind-difference":
				n, _, _ := fixture(t, "behind")
				m.On.Context = n.On.Context
				m.Off.Context = n.Off.Context
			default:
				img, _ := png.Decode(bytes.NewReader(a))
				change := image.NewNRGBA(img.Bounds())
				for y := 0; y < 360; y++ {
					for x := 0; x < 640; x++ {
						change.Set(x, y, img.At(x, y))
					}
				}
				switch v {
				case "out-of-mask":
					change.SetNRGBA(10, 10, color.NRGBA{255, 255, 255, 255})
				case "darkened":
					change.SetNRGBA(int(m.On.Context.Disc.X), int(m.On.Context.Disc.Y), color.NRGBA{0, 0, 0, 255})
				case "transparent":
					change.SetNRGBA(10, 10, color.NRGBA{34, 30, 26, 254})
				}
				a = encode(t, change)
				m.On.PNG_SHA256 = digest(a)
			}
			if _, r, e := process(m, b, a, true); e == nil || r.Status != "NOT_MEASURED" {
				t.Fatalf("accepted invalid pair: %#v, %v", r, e)
			}
		})
	}
}
func TestManifestStrict(t *testing.T) {
	for _, s := range []string{"{}", "{\"unexpected\":1}", "{\"Version\":1} {}", "null false"} {
		m, e := parseManifest([]byte(s))
		if e == nil && validate(m) == nil {
			t.Fatal("accepted invalid manifest")
		}
	}
}

func TestAxisAndExclusiveOutput(t *testing.T) {
	m, b, a := fixture(t, "axis")
	out, r, e := process(m, b, a, true)
	if e != nil || r.VisibleFraction <= 0 || !bytes.Equal(out, a) {
		t.Fatalf("axis handling %#v %v", r, e)
	}
	path := filepath.Join(t.TempDir(), "film.png")
	if e = writeNew(path, out); e != nil {
		t.Fatal(e)
	}
	if e = writeNew(path, []byte("replacement")); e == nil {
		t.Fatal("overwrote existing output")
	}
	got, e := os.ReadFile(path)
	if e != nil || !bytes.Equal(got, out) {
		t.Fatal("input changed")
	}
	for _, s := range []string{"{\"Version\":1,\"Version\":2}", "{\"Version\":1,\"version\":2}", "{\"Off\":{\"Context\":{\"Kind\":\"x\",\"Kind\":\"y\"}}}"} {
		if _, e := parseManifest([]byte(s)); e == nil {
			t.Fatal("duplicate key accepted")
		}
	}
}

func TestExplicitAcquisitionFields(t *testing.T) {
	m, _, _ := fixture(t, "behind")
	raw, e := json.Marshal(m)
	if e != nil {
		t.Fatal(e)
	}
	parsed, e := parseManifest(raw)
	if e != nil || validate(parsed) != nil {
		t.Fatalf("complete manifest refused: %v", e)
	}
	missing := bytes.ReplaceAll(raw, []byte(",\"Disc\":null"), nil)
	if _, e := parseManifest(missing); e == nil {
		t.Fatal("implicit missing behind-camera projection accepted")
	}
}
