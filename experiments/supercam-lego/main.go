// Command supercam-lego turns display contrast on one real Martian rock into a
// small multi-scale brick recipe, then checks it on ground it never saw.
package main

import (
	"bytes"
	"embed"
	"encoding/json"
	"errors"
	"flag"
	"fmt"
	"image"
	"image/color"
	"image/png"
	"math"
	"os"
	"path/filepath"
)

//go:embed *.go
var code embed.FS

const (
	calibrationSeed = 42
	evaluationSeed  = 43
)

// Hypothesis is a material statement the pictures cannot settle.
type Hypothesis struct {
	Property string     `json:"property"`
	Status   string     `json:"status"`
	Range    [2]float64 `json:"range"`
	ScaleMM  float64    `json:"scale_mm,omitempty"`
	Basis    string     `json:"basis"`
}

type Recipe struct {
	Schema         string       `json:"schema"`
	Status         string       `json:"status"`
	RenderAllowed  bool         `json:"renderAllowed"`
	MaterialStatus string       `json:"materialStatus"`
	ObservedDomain string       `json:"observedDomain"`
	MMPerPixel     float64      `json:"mm_per_pixel"`
	Observed       Observed     `json:"observed_calibration"`
	Bricks         []Brick      `json:"bricks_display_domain"`
	Hypotheses     []Hypothesis `json:"hypotheses"`
}

// validate keeps the two sides apart: nothing assumed may pass for measured.
func (r Recipe) validate() error {
	if r.RenderAllowed || r.Status != "HOLD" || r.MaterialStatus != "NOT_MEASURED" {
		return errors.New("a recipe from display pixels must stay HOLD, NOT_MEASURED and not renderable")
	}
	if len(r.Hypotheses) == 0 {
		return errors.New("unresolved material hypotheses must be explicit")
	}
	for _, h := range r.Hypotheses {
		if h.Status != "ASSUMED" || h.Property == "" || h.Basis == "" ||
			!finite(h.Range[0]) || !finite(h.Range[1]) || !(h.Range[0] < h.Range[1]) ||
			!finite(h.ScaleMM) || h.ScaleMM < 0 {
			return fmt.Errorf("%s: a material value must be an ASSUMED range with a basis", h.Property)
		}
	}
	return nil
}

func finite(v float64) bool { return !math.IsNaN(v) && !math.IsInf(v, 0) }

// Relative errors and the positive-power fit are only meaningful when each
// measured band has a finite, nonzero witness. An unsupported band is not zero.
func checkBands(o Observed) error {
	if len(o.Grain) != levels {
		return errors.New("NOT_MEASURED: incomplete contrast bands")
	}
	for l, b := range o.Grain {
		if !finite(b.RMS) || b.RMS <= 0 {
			return fmt.Errorf("NOT_MEASURED: band %d has no finite positive contrast", l+1)
		}
	}
	return nil
}

func calibrate(p *picture, mm float64) (Recipe, error) {
	c, err := observe(p, calibration, mm, math.NaN())
	if err != nil {
		return Recipe{}, err
	}
	if err := checkBands(c); err != nil {
		return Recipe{}, err
	}
	bricks, err := build(c, mm, calibrationSeed)
	if err != nil {
		return Recipe{}, err
	}
	r := Recipe{
		Schema: "planetary-supercam-appearance-recipe/1", Status: "HOLD", MaterialStatus: "NOT_MEASURED",
		ObservedDomain: "ln of 8-bit browse display luminance; not radiance, not albedo",
		MMPerPixel:     mm, Observed: c, Bricks: bricks,
	}
	// One light direction cannot split pigment from relief, so each grain size
	// gets both extremes. Upper ends assume a 2.2 display curve and, for slope,
	// a Lambert surface lit 45 degrees from its normal.
	for _, b := range c.Grain {
		r.Hypotheses = append(r.Hypotheses,
			Hypothesis{"albedo_rms_ln", "ASSUMED", [2]float64{0, 2.2 * b.RMS}, b.ScaleMM, "0 if all contrast is relief; upper end if all is pigment"},
			Hypothesis{"slope_rms", "ASSUMED", [2]float64{0, 2.2 * b.RMS}, b.ScaleMM, "0 if all contrast is pigment; upper end if all is relief, tan(45 deg)=1"})
	}
	r.Hypotheses = append(r.Hypotheses,
		Hypothesis{"roughness_glint_facets", "ASSUMED", [2]float64{0.2, 0.6}, 0, "bright neutral patches suggest shiny facets; no angle series to measure it"},
		Hypothesis{"roughness_warm_coating", "ASSUMED", [2]float64{0.8, 1}, 0, "warm smooth areas suggest dust; warm colour may also be the rock"},
		Hypothesis{"cavity_depth_over_diameter", "ASSUMED", [2]float64{0.3, 1}, 0, "dark floors suggest deep holes; one view gives no depth"})
	return r, r.validate()
}

func score(got, want [levels]float64) float64 {
	s := 0.0
	for l := range got {
		s += math.Abs(got[l]-want[l]) / want[l] / levels
	}
	return s
}

func rms(o Observed) (e [levels]float64) {
	for l, b := range o.Grain {
		e[l] = b.RMS
	}
	return
}

// singleBand is the best one-size texture the calibration rock allows.
func singleBand(want [levels]float64, mm float64) Brick {
	best, bestScore := Brick{}, math.Inf(1)
	for l := 1; l <= levels; l++ {
		unit := measure(noise(layerRNG(calibrationSeed, l-1), l))
		for g := 0.005; g < 1; g *= 1.03 {
			e := unit
			for k := range e {
				e[k] *= g
			}
			if s := score(e, want); s < bestScore {
				best, bestScore = Brick{"grain", float64(int(1)<<l) * mm, g, 0}, s
			}
		}
	}
	return best
}

// powerLaw is the strong rival: seven sizes, but only two free numbers.
func powerLaw(want [levels]float64, mm float64) []Brick {
	resp := responses(calibrationSeed)
	var best []Brick
	bestScore := math.Inf(1)
	for ratio := 0.7; ratio < 2.5; ratio += 0.05 {
		for g := 0.002; g < 0.2; g *= 1.05 {
			var e [levels]float64
			for k := range levels {
				for l := range levels {
					e[k] += resp[k][l] * math.Pow(g*math.Pow(ratio, float64(l)), 2)
				}
				e[k] = math.Sqrt(e[k])
			}
			if s := score(e, want); s < bestScore {
				bestScore, best = s, nil
				for l := range levels {
					best = append(best, Brick{"grain", float64(int(2)<<l) * mm, g * math.Pow(ratio, float64(l)), 0})
				}
			}
		}
	}
	return best
}

type Input struct {
	File   string `json:"file"`
	SHA256 string `json:"sha256"`
}

type Receipt struct {
	Schema         string            `json:"schema"`
	Mandate        string            `json:"mandate"`
	Status         string            `json:"status"`
	RenderAllowed  bool              `json:"renderAllowed"`
	MaterialStatus string            `json:"materialStatus"`
	Inputs         []Input           `json:"inputs"`
	LIDs           []string          `json:"product_lids"`
	Frames         []string          `json:"source_frames_shared_by_both_mosaics"`
	CodeSHA        string            `json:"code_sha256"`
	Scale          map[string]any    `json:"scale"`
	Split          map[string]any    `json:"split"`
	Holdout        Observed          `json:"observed_holdout"`
	Replay         []map[string]any  `json:"holdout_grain_by_scale"`
	Scores         map[string]any    `json:"mean_relative_error"`
	Stitch         []float64         `json:"annotated_over_fused_rms_by_scale"`
	Limits         []string          `json:"limits"`
	Outputs        map[string]string `json:"outputs_sha256"`
	RecipeFile     string            `json:"recipe"`
}

func prepare(dir string) (fused, marked *picture, box image.Rectangle, labels [2]label, err error) {
	if fused, labels[0], err = loadPicture(dir, fusedName); err != nil {
		return
	}
	if marked, labels[1], err = loadPicture(dir, annotatedName); err != nil {
		return
	}
	if fused.W != marked.W || fused.H != marked.H {
		err = errors.New("the pinned mosaics do not have a common pixel grid")
		return
	}
	for i := range labels[0].Sources {
		if labels[0].Sources[i] != labels[1].Sources[i] {
			err = errors.New("the two mosaics do not share their source frames")
			return
		}
	}
	fused.findRock(32)
	marked.findRock(32)
	if box, err = annotationBox(marked, 40); err != nil {
		return
	}
	fused.bar(box)
	marked.bar(box)
	return
}

func run(dir, out string) error {
	fused, marked, box, labels, err := prepare(dir)
	if err != nil {
		return err
	}
	barPx := scaleBar(fused)
	if barPx < 300 || barPx > 500 {
		return fmt.Errorf("scale bar of %d pixels is not credible", barPx)
	}
	mm := 10 / float64(barPx)
	recipe, err := calibrate(fused, mm)
	if err != nil {
		return err
	}
	// The recipe is final here. Only now is the holdout read.
	held, err := observe(fused, holdout, mm, recipe.Observed.WarmCut)
	if err != nil {
		return err
	}
	if err := checkBands(held); err != nil {
		return err
	}
	want, cal := rms(held), rms(recipe.Observed)
	tile := render(recipe.Bricks, mm, evaluationSeed)
	syn := measure(tile)
	one := singleBand(cal, mm)
	oneE := measure(render([]Brick{one}, mm, evaluationSeed))
	law := measure(render(powerLaw(cal, mm), mm, evaluationSeed))
	grains := len(recipe.Bricks) - 1 // the last brick is the glints
	turned := append([]Brick{}, recipe.Bricks[:grains]...)
	for l := range turned {
		turned[l].Gain = recipe.Bricks[grains-1-l].Gain
	}
	turnedE := measure(render(turned, mm, evaluationSeed))

	r := Receipt{Schema: "planetary-supercam-lego-receipt/1", Mandate: "MARS-LEGO-SUPERCAM-01", Status: "HOLD", RenderAllowed: false, MaterialStatus: "NOT_MEASURED",
		LIDs: []string{labels[0].LID, labels[1].LID}, Frames: labels[0].Sources, Holdout: held, Outputs: map[string]string{}, RecipeFile: "recipe.json"}
	for _, n := range []string{fusedName, annotatedName} {
		for _, e := range []string{".png", ".xml"} {
			r.Inputs = append(r.Inputs, Input{n + e, pinned[n+e]})
		}
	}
	var src bytes.Buffer
	for _, n := range []string{"main.go", "recipe.go", "source.go"} {
		b, _ := code.ReadFile(n)
		src.Write(bytes.ReplaceAll(b, []byte("\r\n"), []byte("\n")))
	}
	r.CodeSHA = digest(src.Bytes())
	r.Scale = map[string]any{"scale_bar_px": barPx, "mm_per_pixel": mm, "distance_mm_from_caption": 2551,
		"microradian_per_pixel": mm / 2551 * 1e6, "note": "one scale for the whole picture; the rock is not flat or square-on"}
	r.Split = map[string]any{"calibration_x_px": [2]int{0, nearEnd}, "holdout_x_px": [2]int{farFrom, fused.W},
		"gap_mm": float64(farFrom-nearEnd) * mm, "barred_annotation_box_px": [4]int{box.Min.X, box.Min.Y, box.Max.X, box.Max.Y},
		"same_rock": true}
	for l := range levels {
		r.Replay = append(r.Replay, map[string]any{"scale_mm": float64(int(2)<<l) * mm, "calibration": cal[l], "holdout": want[l],
			"holdout_p25": held.Grain[l].P25, "holdout_p75": held.Grain[l].P75, "synthetic": syn[l],
			"synthetic_inside_holdout_quartiles": syn[l] >= held.Grain[l].P25 && syn[l] <= held.Grain[l].P75})
	}
	r.Scores = map[string]any{"recipe_vs_calibration": score(syn, cal), "recipe_vs_holdout": score(syn, want),
		"two_number_power_law_vs_holdout": score(law, want),
		"best_single_band_vs_holdout":     score(oneE, want), "same_bricks_sizes_reversed_vs_holdout": score(turnedE, want),
		"flat_vs_holdout": 1.0, "calibration_rock_vs_holdout": score(cal, want)}
	// One random draw proves little, so repeat the two best with eight seeds.
	rival := powerLaw(cal, mm)
	var ours, theirs []float64
	for s := uint64(evaluationSeed); s < evaluationSeed+8; s++ {
		ours = append(ours, score(measure(render(recipe.Bricks, mm, s)), want))
		theirs = append(theirs, score(measure(render(rival, mm, s)), want))
	}
	r.Scores["recipe_vs_holdout_seeds_43_to_50"] = ours
	r.Scores["two_number_power_law_vs_holdout_seeds_43_to_50"] = theirs
	// Same frames, other stitch: how much the published processing matters.
	at := []image.Rectangle{}
	for _, w := range append(calibration.windows(fused), holdout.windows(fused)...) {
		if checkWindow(marked.validSums(), marked.W, marked.H, w) == nil {
			at = append(at, w)
		}
	}
	if len(at) < 6 {
		return errors.New("NOT_MEASURED: too few common stitch windows")
	}
	a, b := grain(fused.Lum, fused.W, fused.H, at, mm), grain(marked.Lum, marked.W, marked.H, at, mm)
	if err := checkBands(Observed{Grain: a}); err != nil {
		return err
	}
	if err := checkBands(Observed{Grain: b}); err != nil {
		return err
	}
	for l := range a {
		r.Stitch = append(r.Stitch, b[l].RMS/a[l].RMS)
	}
	r.Limits = []string{
		"The input is an 8-bit browse picture. Its display curve, white balance and sharpening are unknown: these are display contrasts, not radiance.",
		"The second stitch of the same frames gives different display contrasts; the ratios show processing sensitivity, not a calibrated uncertainty bound.",
		"Calibrated RMI frames were not available locally, so albedo, roughness, slope and depth are ASSUMED ranges.",
		"The two illustrative pigment/relief scenarios are not physical uncertainty bounds; coupled illumination, pigment and relief remain ambiguous.",
		"Holdout is other ground on the same rock, same Sol and same light. It is not an independent target.",
		"Support masks and scale are selected from the paired full images before the split; the recipe is fitted only to calibration display samples with these choices frozen.",
		"Pixel scale is a caption-based nominal projection, not the measured surface tangent metric.",
		"Both mosaics come from the same three frames and do not confirm each other.",
		"The two finest scales may show lens blur, focus and stitching as much as rock.",
		"Cavities are too few for a size law and are not in the synthetic tile.",
		"Matching contrast by size is not matching the look: bright-patch candidates have spatial structure in the browse image; here they are scattered, and rims, cracks and edges are missing.",
		"Glint cover does not carry over: compare facet_glints of recipe.json with observed_holdout.",
		"Grain bricks have the same strength in every direction; the rock does not.",
	}
	if err := os.MkdirAll(filepath.Dir(out), 0o755); err != nil {
		return err
	}
	if err := os.Mkdir(out, 0o755); err != nil {
		return fmt.Errorf("output must be a new directory: %w", err)
	}
	save := func(name string, b []byte) error {
		r.Outputs[name] = digest(b)
		return os.WriteFile(filepath.Join(out, name), b, 0o644)
	}
	if err := save("recipe.json", asJSON(recipe)); err != nil {
		return err
	}
	if err := save("preview.png", preview(fused, tile, render([]Brick{one}, mm, evaluationSeed), box)); err != nil {
		return err
	}
	if err := os.WriteFile(filepath.Join(out, "receipt.json"), asJSON(r), 0o644); err != nil {
		return err
	}
	fmt.Printf("%s\n", asJSON(map[string]any{"scale": r.Scale, "split": r.Split, "replay": r.Replay, "scores": r.Scores, "stitch": r.Stitch,
		"bricks": recipe.Bricks, "facets": []Patches{recipe.Observed.Facets, held.Facets}, "cavities": []Patches{recipe.Observed.Cavities, held.Cavities},
		"warm": []float64{recipe.Observed.WarmFraction, held.WarmFraction}, "windows": []int{recipe.Observed.Windows, held.Windows}}))
	return nil
}

func asJSON(v any) []byte {
	b, err := json.MarshalIndent(v, "", "  ")
	if err != nil {
		panic(err) // only NaN or Inf can do this, and neither may be reported
	}
	return append(b, '\n')
}

// preview shows, in the same grey scale: unseen rock, recipe, one-size control.
func preview(p *picture, tile, one []float64, box image.Rectangle) []byte {
	const side, gap = 640, 16
	v, at := p.validSums(), image.Rectangle{}
search:
	for y := 0; y+side <= p.H; y += 16 {
		for x := farFrom; x+side <= p.W; x += 16 {
			if q := image.Rect(x, y, x+side, y+side); checkWindow(v, p.W, p.H, q) == nil {
				at = q
				break search
			}
		}
	}
	img := image.NewGray(image.Rect(0, 0, 3*side+2*gap, side))
	put := func(col int, f func(x, y int) float64) {
		var all []float64
		for y := range side {
			for x := range side {
				all = append(all, f(x, y))
			}
		}
		mid := quantile(all, .5)
		for i, a := range all {
			img.SetGray(col*(side+gap)+i%side, i/side, color.Gray{Y: uint8(min(255, 110*math.Exp(a-mid)))})
		}
	}
	if !at.Empty() {
		put(0, func(x, y int) float64 { return p.Lum[(at.Min.Y+y)*p.W+at.Min.X+x] })
	}
	put(1, func(x, y int) float64 { return tile[y*tileSize+x] })
	put(2, func(x, y int) float64 { return one[y*tileSize+x] })
	var b bytes.Buffer
	if err := png.Encode(&b, img); err != nil {
		panic(err)
	}
	return b.Bytes()
}

func main() {
	dir := flag.String("in", "", "folder with the two pinned mosaics and their XML labels")
	out := flag.String("out", "", "new output folder (keep it under artifacts/)")
	flag.Parse()
	if *dir == "" || *out == "" {
		flag.Usage()
		os.Exit(2)
	}
	if err := run(*dir, *out); err != nil {
		fmt.Fprintln(os.Stderr, "refused:", err)
		os.Exit(1)
	}
}
