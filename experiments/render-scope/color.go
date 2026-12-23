package main

import (
	"bytes"
	"crypto/sha256"
	"encoding/json"
	"fmt"
	"image"
	"image/color"
	_ "image/jpeg"
	_ "image/png"
	"io"
	"math"
	"os"
	"path/filepath"
	"sort"
	"strings"
)

const colorSchema = "planetary.render-color.v1"

// A square sample is explicitly selected before comparing variants. The role and context
// are provenance, not a claim of equal camera, irradiance or physical reflectance.
type ColorPatch struct {
	ID        string `json:"id"`
	Group     string `json:"group"`
	X         int    `json:"x"`
	Y         int    `json:"y"`
	HalfWidth int    `json:"half_width"`
}
type ColorScene struct {
	ID         string       `json:"id"`
	Role       string       `json:"role"`
	SourceNote string       `json:"source_note"`
	Image      Capture      `json:"image"`
	Patches    []ColorPatch `json:"patches"`
}
type ColorPlan struct {
	Schema         string       `json:"schema"`
	RequiredScenes []string     `json:"required_scenes"`
	Scenes         []ColorScene `json:"scenes"`
}
type Lab struct {
	L      float64 `json:"L_x100"`
	A      float64 `json:"a_x100"`
	B      float64 `json:"b_x100"`
	Chroma float64 `json:"chroma_x100"`
}
type PatchColor struct {
	ID     string   `json:"id"`
	Group  string   `json:"group"`
	RGB    [3]uint8 `json:"median_srgb"`
	Lab    Lab      `json:"oklab"`
	Pixels int      `json:"pixels"`
}
type GroupColor struct {
	Group  string  `json:"group"`
	Count  int     `json:"patch_count"`
	Median Lab     `json:"median_patch_oklab"`
	MinL   float64 `json:"min_L_x100"`
	MaxL   float64 `json:"max_L_x100"`
	MADL   float64 `json:"median_abs_deviation_L_x100"`
}
type ColorSceneResult struct {
	ID             string       `json:"id"`
	Role           string       `json:"role"`
	Context        string       `json:"context"`
	SourceNote     string       `json:"source_note"`
	Status         string       `json:"status"`
	Reason         string       `json:"reason,omitempty"`
	ImageSHA256    string       `json:"image_sha256"`
	Patches        []PatchColor `json:"patches"`
	Groups         []GroupColor `json:"groups"`
	RockMinusSoilL *float64     `json:"rock_minus_soil_L_x100,omitempty"`
}
type ColorReport struct {
	Schema     string             `json:"schema"`
	Status     string             `json:"status"`
	Reason     string             `json:"reason,omitempty"`
	PlanSHA256 string             `json:"plan_sha256,omitempty"`
	Scope      string             `json:"scope"`
	Scenes     []ColorSceneResult `json:"scenes"`
}

// This is a display-color observation, not a photometric calibration, image registration,
// or candidate promotion gate. Never emits PASS.
func MeasureColors(root string, p ColorPlan) ColorReport {
	r := ColorReport{Schema: colorSchema, Status: "NOT_MEASURED", Scope: "Assumes display sRGB; manually declared patches; documents scene conditions. No physical albedo or global similarity score.", Scenes: []ColorSceneResult{}}
	if p.Schema != colorSchema || len(p.RequiredScenes) == 0 || len(p.RequiredScenes) > 32 || len(p.Scenes) > 32 {
		r.Reason = "invalid color plan"
		return r
	}
	expected := map[string]bool{}
	seen := map[string]bool{}
	for _, id := range p.RequiredScenes {
		if id == "" || expected[id] {
			r.Reason = "duplicate or empty required scene"
			return r
		}
		expected[id] = true
	}
	for _, s := range p.Scenes {
		if s.ID == "" || seen[s.ID] || !expected[s.ID] {
			r.Reason = "duplicate or unexpected color scene"
			return r
		}
		seen[s.ID] = true
	}
	r.Status = "OBSERVED"
	for _, s := range p.Scenes {
		result := measureScene(root, s)
		r.Scenes = append(r.Scenes, result)
		if result.Status != "OBSERVED" {
			r.Status = "NOT_MEASURED"
		}
	}
	for _, id := range p.RequiredScenes {
		if !seen[id] {
			r.Status = "NOT_MEASURED"
			r.Scenes = append(r.Scenes, ColorSceneResult{ID: id, Status: "NOT_MEASURED", Reason: "required scene absent"})
		}
	}
	return r
}
func measureScene(root string, s ColorScene) ColorSceneResult {
	r := ColorSceneResult{ID: s.ID, Role: s.Role, Context: s.Image.Context, SourceNote: s.SourceNote, Status: "NOT_MEASURED", ImageSHA256: s.Image.SHA256}
	missing := func(reason string) ColorSceneResult { r.Reason = reason; return r }
	if (s.Role != "reference" && s.Role != "render") || strings.TrimSpace(s.Image.Context) == "" || strings.TrimSpace(s.SourceNote) == "" || len(s.Patches) < 2 || len(s.Patches) > 128 {
		return missing("missing context, role, source, or patches")
	}
	raw, err := readPinned(root, s.Image)
	if err != nil {
		return missing(err.Error())
	}
	cfg, format, err := image.DecodeConfig(bytes.NewReader(raw))
	if err != nil {
		return missing(err.Error())
	}
	if format != "jpeg" && format != "png" {
		return missing("unsupported display image format")
	}
	if format == "png" && (len(raw) < 25 || raw[24] != 8) {
		return missing("expected 8-bit PNG samples")
	}
	if cfg.Width <= 0 || cfg.Height <= 0 || int64(cfg.Width)*int64(cfg.Height) > maxPixels {
		return missing("display image dimensions outside limit")
	}
	img, _, err := image.Decode(bytes.NewReader(raw))
	if err != nil {
		return missing(err.Error())
	}
	seen := map[string]bool{}
	var rectangles []image.Rectangle
	group := map[string][]Lab{}
	for _, p := range s.Patches {
		if p.ID == "" || p.Group == "" || seen[p.ID] || p.HalfWidth < 1 || p.HalfWidth > 32 || p.X < p.HalfWidth || p.Y < p.HalfWidth || p.X >= cfg.Width-p.HalfWidth || p.Y >= cfg.Height-p.HalfWidth {
			return missing("invalid patch: " + p.ID)
		}
		seen[p.ID] = true
		rect := image.Rect(p.X-p.HalfWidth, p.Y-p.HalfWidth, p.X+p.HalfWidth+1, p.Y+p.HalfWidth+1)
		for _, prev := range rectangles {
			if rect.Overlaps(prev) {
				return missing("overlapping patches: " + p.ID)
			}
		}
		rectangles = append(rectangles, rect)
		var channels [3][]float64
		for y := p.Y - p.HalfWidth; y <= p.Y+p.HalfWidth; y++ {
			for x := p.X - p.HalfWidth; x <= p.X+p.HalfWidth; x++ {
				c := color.NRGBAModel.Convert(img.At(img.Bounds().Min.X+x, img.Bounds().Min.Y+y)).(color.NRGBA)
				if c.A != 255 {
					return missing("nonopaque sampled pixel")
				}
				channels[0] = append(channels[0], float64(c.R))
				channels[1] = append(channels[1], float64(c.G))
				channels[2] = append(channels[2], float64(c.B))
			}
		}
		rgb := [3]uint8{uint8(math.RoundToEven(median(channels[0]))), uint8(math.RoundToEven(median(channels[1]))), uint8(math.RoundToEven(median(channels[2])))}
		lab := oklab(rgb)
		group[p.Group] = append(group[p.Group], lab)
		r.Patches = append(r.Patches, PatchColor{ID: p.ID, Group: p.Group, RGB: rgb, Lab: lab, Pixels: len(channels[0])})
	}
	groups := make([]string, 0, len(group))
	for k := range group {
		groups = append(groups, k)
	}
	sort.Strings(groups)
	medians := map[string]float64{}
	for _, name := range groups {
		labs := group[name]
		if len(labs) < 2 {
			return missing("group requires at least two separate patches: " + name)
		}
		l, a, b, c := []float64{}, []float64{}, []float64{}, []float64{}
		for _, v := range labs {
			l = append(l, v.L)
			a = append(a, v.A)
			b = append(b, v.B)
			c = append(c, v.Chroma)
		}
		ml := median(l)
		deviations := make([]float64, len(l))
		for i, v := range l {
			deviations[i] = math.Abs(v - ml)
		}
		medians[name] = ml
		r.Groups = append(r.Groups, GroupColor{Group: name, Count: len(l), Median: Lab{L: ml, A: median(a), B: median(b), Chroma: median(c)}, MinL: l[0], MaxL: l[len(l)-1], MADL: median(deviations)})
	}
	if rock, ok := medians["rock"]; ok {
		if soil, ok := medians["soil"]; ok {
			v := rock - soil
			r.RockMinusSoilL = &v
		}
	}
	r.Status = "OBSERVED"
	return r
}
func median(x []float64) float64 { sort.Float64s(x); n := len(x); return (x[(n-1)/2] + x[n/2]) / 2 }
func oklab(rgb [3]uint8) Lab {
	linear := func(v uint8) float64 {
		x := float64(v) / 255
		if x <= .04045 {
			return x / 12.92
		}
		return math.Pow((x+.055)/1.055, 2.4)
	}
	r, g, b := linear(rgb[0]), linear(rgb[1]), linear(rgb[2])
	l := math.Cbrt(.4122214708*r + .5363325363*g + .0514459929*b)
	m := math.Cbrt(.2119034982*r + .6806995451*g + .1073969566*b)
	s := math.Cbrt(.0883024619*r + .2817188376*g + .6299787005*b)
	a := 100 * (1.9779984951*l - 2.428592205*m + .4505937099*s)
	bb := 100 * (.0259040371*l + .7827717662*m - .808675766*s)
	return Lab{L: 100 * (.2104542553*l + .793617785*m - .0040720468*s), A: a, B: bb, Chroma: math.Hypot(a, bb)}
}
func runColor(args []string, output io.Writer) int {
	report := ColorReport{Schema: colorSchema, Status: "NOT_MEASURED", Reason: "usage: render-scope color <plan.json>"}
	if len(args) == 1 {
		path, err := filepath.Abs(args[0])
		if err != nil {
			report.Reason = err.Error()
		} else if file, err := os.Open(path); err != nil {
			report.Reason = err.Error()
		} else {
			defer file.Close()
			var p ColorPlan
			raw, err := io.ReadAll(io.LimitReader(file, (1<<20)+1))
			d := json.NewDecoder(bytes.NewReader(raw))
			d.DisallowUnknownFields()
			if err != nil || len(raw) > 1<<20 {
				report.Reason = "invalid or oversized plan"
			} else if err := d.Decode(&p); err != nil {
				report.Reason = err.Error()
			} else if err := d.Decode(new(any)); err != io.EOF {
				report.Reason = "trailing plan content"
			} else {
				report = MeasureColors(filepath.Dir(path), p)
				report.PlanSHA256 = fmt.Sprintf("%x", sha256.Sum256(raw))
			}
		}
	}
	enc := json.NewEncoder(output)
	enc.SetIndent("", "  ")
	if err := enc.Encode(report); err != nil {
		return 2
	}
	if report.Status == "OBSERVED" {
		return 0
	}
	return 2
}
