// Command sol22-seeds asks which rock shapes the Sol 22 stereo geometry can
// support, proposes visible-surface seeds, and abstains where support is thin.
package main

import (
	"bytes"
	"embed"
	"encoding/json"
	"errors"
	"flag"
	"fmt"
	"math"
	"os"
	"path/filepath"
)

//go:embed *.go
var code embed.FS

// Fixed after counting windows, before any height or band energy was printed.
var visible = Rule{CellM: .025, Cells: 4, MinFill: .9, MinCellPx: 17.2989, MinFacing: 0, MaxJumpM: .1, StridePx: 8, GapPx: 128}

const (
	tiltedFacing = .25 // level ground 2 m below the camera shows about 0.06 to 0.14
	squareFacing = .5  // heuristic view-facing cutoff; not a directional metric correction
	minSignal    = 4.  // band energy over expected noise energy at 0.1 px
)

func (r Rule) facing(f float64) Rule { r.MinFacing = f; return r }
func (r Rule) fill(f float64) Rule   { r.MinFill = f; return r }

type Counts struct {
	Name        string  `json:"windows"`
	MinFacing   float64 `json:"min_facing"`
	MinFill     float64 `json:"min_valid_fraction_per_cell"`
	Calibration int     `json:"calibration"`
	Holdout     int     `json:"holdout"`
	WholeImage  int     `json:"whole_image_without_split"`
	Enough      bool    `json:"meets_12_and_8"`
}

func count(c *Cloud, name string, r Rule) Counts {
	a, b := r.split(c)
	return Counts{name, r.MinFacing, r.MinFill, len(a), len(b), len(r.place(c, 0, c.W)), len(a) >= minCalibration && len(b) >= minHoldout}
}

// Band compares measured energy with the noise expected from stereo ranging.
type Band struct {
	BlockMM   float64    `json:"block_across_mm"`
	Direction string     `json:"direction"`
	Energy    [2]float64 `json:"median_energy_mm2_calibration_holdout"`
	Signal    [2]float64 `json:"median_energy_over_noise_at_0.1_px_calibration_holdout"`
	SignalLow [2]float64 `json:"same_at_0.3_px"`
	Usable    bool       `json:"usable"`
}

func bandTable(c *Cloud, r Rule, sets [2][]Window) (out []Band) {
	for l := 0; 2<<l <= r.Cells; l++ {
		for dir, name := range []string{"left_right", "top_bottom"} {
			b := Band{BlockMM: 1000 * r.CellM * float64(int(1)<<l), Direction: name}
			for s, ws := range sets {
				var energy, ratio []float64
				for _, w := range ws {
					e := [2][]float64{bands(w.H).Across, bands(w.H).Upward}[dir][l]
					// Range error shows in height only by its part along the normal.
					// Errors are taken as shared inside a cell, independent between cells.
					sigma := rangeNoise(c, w.RangeM, .1) * w.Facing
					energy = append(energy, 1e6*e)
					ratio = append(ratio, e/(sigma*sigma/math.Pow(4, float64(l+1))))
				}
				b.Energy[s], b.Signal[s] = quantile(energy, .5), quantile(ratio, .5)
				b.SignalLow[s] = b.Signal[s] / 9
			}
			b.Usable = min(b.Signal[0], b.Signal[1]) >= minSignal
			out = append(out, b)
		}
	}
	return
}

type Seed struct {
	ID        int        `json:"id"`
	Source    [4]int     `json:"source_pixels_x0_y0_x1_y1"`
	RangeM    float64    `json:"range_m"`
	Footprint [2]float64 `json:"footprint_m_across_and_up_slope"`
	Facing    float64    `json:"facing"`
	Tilted    bool       `json:"tilted_toward_camera"`
	Normal    vec        `json:"normal_rover_nav"`
	ReliefMM  float64    `json:"relief_max_minus_min_mm"`
	RMSMM     float64    `json:"relief_rms_mm"`
	NoiseMM   float64    `json:"estimated_noise_rms_mm_at_0.1_px"`
	Bands     Bands      `json:"band_energy"`
	Heights   []float64  `json:"cell_heights_m"`
	Surface   string     `json:"surface"`
}

func seedOf(c *Cloud, id int, w Window) Seed {
	fx, _ := c.Left.focal()
	across := float64(w.Size) * w.RangeM / fx
	return Seed{ID: id, Source: [4]int{w.X, w.Y, w.X + w.Size, w.Y + w.Size}, RangeM: w.RangeM,
		Footprint: [2]float64{across, across / w.Facing}, Facing: w.Facing, Tilted: w.Facing >= tiltedFacing, Normal: w.Normal,
		ReliefMM: 1000 * (quantile(w.H, 1) - quantile(w.H, 0)), RMSMM: 1000 * rms(w.H),
		NoiseMM: 1000 * rangeNoise(c, w.RangeM, .1) * w.Facing, Bands: bands(w.H), Heights: w.H,
		Surface: "visible side only; back and hidden parts unknown"}
}

// Sol3 holds what the close-up tile can support at the Sol 22 cell size.
type Sol3 struct {
	Windows       int     `json:"tile_windows_100_mm_with_90_percent_observed_cells"`
	LargestFullMM int     `json:"largest_fully_observed_square_mm"`
	SeedBlockMM   float64 `json:"largest_block_in_any_sol3_seed_mm"`
}

// loadSol3 reads only the observed mask. The invented heights are never used.
func loadSol3(dir string, r Rule) (s Sol3, err error) {
	b, err := readPinned(filepath.Join(dir, "receipt.json"), pinned["sol3/receipt.json"])
	if err != nil {
		return
	}
	var j struct {
		Seeds []struct {
			Span [2]float64 `json:"span_m"`
		}
	}
	if err = json.Unmarshal(b, &j); err != nil {
		return
	}
	for _, seed := range j.Seeds {
		s.SeedBlockMM = max(s.SeedBlockMM, 500*seed.Span[0], 500*seed.Span[1]) // half a width
	}
	if b, err = readPinned(filepath.Join(dir, "terrain-tile.npz"), pinned["sol3/terrain-tile.npz"]); err != nil {
		return
	}
	z, err := readNPZ(b)
	if err != nil {
		return
	}
	o := z["observed"]
	h, w, cell := o.Shape[0], o.Shape[1], int(math.Round(1000*r.CellM)) // 1 mm grid
	side := make([]int, h*w)
	for i, v := range o.Data {
		if v != 0 {
			side[i] = 1
			if i%w > 0 && i >= w {
				side[i] += min(side[i-1], side[i-w], side[i-w-1])
			}
			s.LargestFullMM = max(s.LargestFullMM, side[i])
		}
	}
	size := cell * r.Cells
	for y := 0; y+size <= h; y += size {
		for x := 0; x+size <= w; x += size {
			seen := make([]float64, r.Cells*r.Cells)
			for k := range size * size {
				seen[k/size/cell*r.Cells+k%size/cell] += o.Data[(y+k/size)*w+x+k%size]
			}
			if quantile(seen, 0) >= r.MinFill*float64(cell*cell) {
				s.Windows++
			}
		}
	}
	return
}

type Comparison struct {
	Status  string   `json:"status"`
	Reasons []string `json:"reasons"`
	Sol3    Sol3     `json:"sol3_support"`
}

// compare decides whether a comparison is allowed; it reads no Sol 3 energy.
func compare(s Sol3, square Counts, table []Band, r Rule) Comparison {
	c := Comparison{Status: "ALLOWED", Sol3: s}
	refuse := func(f string, a ...any) {
		c.Status, c.Reasons = "NOT_MEASURED", append(c.Reasons, fmt.Sprintf(f, a...))
	}
	if cell := 1000 * r.CellM; s.SeedBlockMM < cell {
		refuse("the largest block in a Sol 3 seed is %.1f mm; the smallest trusted Sol 22 block is %.0f mm", s.SeedBlockMM, cell)
	}
	if s.Windows < minHoldout {
		refuse("only %d Sol 3 tile windows are observed well enough", s.Windows)
	}
	if square.Calibration < minCalibration || square.Holdout < minHoldout {
		refuse("Sol 22 has %d calibration and %d holdout windows seen squarely enough (facing >= %.1f); directional physical footprints are not established", square.Calibration, square.Holdout, squareFacing)
	}
	expected := 0
	for l := 0; 2<<l <= r.Cells; l++ {
		expected += 2
	}
	if len(table) != expected {
		refuse("incomplete square-cohort band evidence: %d of %d bands", len(table), expected)
	}
	for _, b := range table {
		if !b.Usable {
			refuse("%s %.0f mm band is not clearly above the range noise", b.Direction, b.BlockMM)
		}
	}
	return c
}

type Receipt struct {
	Schema         string            `json:"schema"`
	Mandate        string            `json:"mandate"`
	Status         string            `json:"status"`
	RenderAllowed  bool              `json:"renderAllowed"`
	MaterialStatus string            `json:"materialStatus"`
	Inputs         map[string]string `json:"inputs_sha256"`
	CodeSHA        string            `json:"code_sha256"`
	Reprojection   Reprojection      `json:"reprojection_left_cahvor"`
	BaselineM      float64           `json:"baseline_from_camera_centres_m"`
	FocalPx        [2]float64        `json:"focal_px"`
	ValidFraction  float64           `json:"valid_fraction"`
	Filter         string            `json:"nasa_range_filter_px"`
	Spacing        []Spacing         `json:"spacing_by_range"`
	Rule           Rule              `json:"rule"`
	SmallestBlock  float64           `json:"smallest_block_mm"`
	SmallestShape  float64           `json:"smallest_feature_mm"`
	Counts         []Counts          `json:"window_counts"`
	Bands          []Band            `json:"bands"`
	RockFaceStatus string            `json:"rock_face_seed_holdout_status"`
	SeedCount      int               `json:"visible_patch_seeds"`
	ClearSeeds     []int             `json:"seed_ids_with_relief_above_noise_at_0.1_px"`
	SeedVerdict    string            `json:"seed_verdict"`
	Check          Check             `json:"visible_patch_holdout_check"`
	Comparison     Comparison        `json:"sol3_comparison"`
	Limits         []string          `json:"limits"`
	Outputs        map[string]string `json:"outputs_sha256"`
}

func codeHash() string {
	var src bytes.Buffer
	for _, n := range []string{"haar.go", "main.go", "regions.go", "seeds.go", "source.go", "support.go"} {
		b, _ := code.ReadFile(n)
		src.Write(bytes.ReplaceAll(b, []byte("\r\n"), []byte("\n")))
	}
	return digest(src.Bytes())
}

func writeJSON(path string, v any) (string, error) {
	b, err := json.MarshalIndent(v, "", "  ")
	if err != nil {
		return "", err
	}
	b = append(b, '\n')
	return digest(b), os.WriteFile(path, b, 0o644)
}

func run(sol22, sol3, out string) error {
	c, inputs, err := loadSol22(sol22)
	if err != nil {
		return err
	}
	reprojection := reproject(c)
	if err := checkReprojection(reprojection, 1085472); err != nil {
		return err
	}
	close, err := loadSol3(sol3, visible)
	if err != nil {
		return err
	}
	for _, n := range []string{"sol3/receipt.json", "sol3/terrain-tile.npz"} {
		inputs[n] = pinned[n]
	}
	r := Receipt{Schema: "planetary-sol22-seeds-receipt/1", Mandate: "MARS-LEGO-SOL22-03", Status: "HOLD", MaterialStatus: "NOT_MEASURED",
		Inputs: inputs, CodeSHA: codeHash(), Reprojection: reprojection, BaselineM: c.Right.C.sub(c.Left.C).norm(),
		Filter:  "Range_Filter_Deen_2020: window 10.27, from 7.34 to 17.30 (XYR label)",
		Spacing: spacing(c), Rule: visible, SmallestBlock: 1000 * visible.CellM, SmallestShape: 2000 * visible.CellM, Outputs: map[string]string{}}
	r.FocalPx[0], r.FocalPx[1] = c.Left.focal()
	r.ValidFraction = float64(r.Reprojection.Points) / float64(len(c.OK))

	cal, held := visible.split(c)
	if len(cal) < minCalibration || len(held) < minHoldout {
		return errors.New("not enough windows for a seed bank")
	}
	square := count(c, "seen squarely", visible.facing(squareFacing))
	tilted := count(c, "tilted toward the camera", visible.facing(tiltedFacing))
	r.Counts = []Counts{count(c, "any facing", visible), count(c, "any facing, every pixel valid", visible.fill(1)), tilted, square}
	r.RockFaceStatus = "NOT_MEASURED"
	if tilted.Enough {
		return errors.New("tilted faces now have support: they need their own holdout check")
	}
	r.Bands = bandTable(c, visible, [2][]Window{cal, held})

	scale := fitScaler(cal)
	chosen := pick(scale.all(cal), seedCount)
	var seeds []Seed
	for id, i := range chosen {
		s := seedOf(c, id, cal[i])
		if seeds = append(seeds, s); s.RMSMM*s.RMSMM >= minSignal*s.NoiseMM*s.NoiseMM {
			r.ClearSeeds = append(r.ClearSeeds, id)
		}
	}
	r.SeedCount, r.Check = len(seeds), check(cal, held, chosen, scale)
	r.SeedVerdict = "CANDIDATES_ONLY: the set beats one seed, but no better than random sets of the same size, and band shapes are not clearly above range noise"
	if r.Check.Status != "SET_BEATS_SINGLE_AND_SHUFFLED" || r.Check.Seeds < r.Check.Random[0] {
		return errors.New("the seed verdict no longer matches the check")
	}
	var squareBands []Band
	if square.Enough {
		a, b := visible.facing(squareFacing).split(c)
		squareBands = bandTable(c, visible.facing(squareFacing), [2][]Window{a, b})
	}
	r.Comparison = compare(close, square, squareBands, visible)
	if r.Comparison.Status != "NOT_MEASURED" {
		return errors.New("the Sol 3 comparison is allowed but not written")
	}
	r.Limits = []string{
		"Reprojection tests frame and pixel grid only; it is not absolute accuracy.",
		"Range noise is an estimate from an assumed disparity error, not a measurement.",
		"One scene, one viewpoint. Windows are not independent and may share a rock.",
		"Directional footprint estimates assume stretching along image rows. The actual tangent metric is unmeasured; these estimates are heuristic, not transferable physical scales.",
		"Left half calibrates and right half is held out; the right half has no tilted faces.",
		"A window is a visible patch, not an identified rock. Backs are unknown.",
		"Exploratory frozen split: the 90 percent support rule replaced 100 percent after counting geometrically supported windows in both halves, before band energy was read.",
		"No material, albedo, roughness or mineral claim. NASA-derived files stay out of Git.",
	}
	if err = os.MkdirAll(filepath.Dir(out), 0o755); err != nil {
		return err
	}
	if err = os.Mkdir(out, 0o755); err != nil { // never overwrite a result
		return err
	}
	if r.Outputs["seeds.json"], err = writeJSON(filepath.Join(out, "seeds.json"), seeds); err != nil {
		return err
	}
	sha, err := writeJSON(filepath.Join(out, "receipt.json"), r)
	fmt.Println("receipt.json", sha)
	return err
}

func main() {
	sol22 := flag.String("sol22", "", "folder of the Sol 22 reference")
	sol3 := flag.String("sol3", "", "folder of the Sol 3 seed garden")
	out := flag.String("out", "", "new output folder")
	flag.Parse()
	if err := run(*sol22, *sol3, *out); err != nil {
		fmt.Fprintln(os.Stderr, err)
		os.Exit(1)
	}
}
