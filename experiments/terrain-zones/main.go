package main

import (
	"crypto/sha256"
	"encoding/binary"
	"encoding/hex"
	"encoding/json"
	"errors"
	"fmt"
	"image"
	"image/color"
	"image/png"
	"math"
	"os"
	"path/filepath"
	"sort"
	"strings"
)

const product = "JEZ_hirise_soc_006_DTM_MOLAtopography_DeltaGeoid_1m_Eqc_latTs0_lon0_blend40"
const radius = 4 // native posts, roughly 4 m either way

type description struct {
	Columns, Rows int
	NoData        float32
	Sha256        string
	Source        struct {
		ProductId             string
		FirstColumn, FirstRow int
		DOI                   string
	}
	Anchor     struct{ LatitudeDeg, LongitudeDegEast, ElevationMeters float64 }
	LocalFrame struct{ FirstPixelEast, FirstPixelNorth, EastPerColumn, NorthPerRow float64 }
	VisualOnly json.RawMessage `json:"visualOnly,omitempty"`
}

type terrain struct {
	description
	heights []float32
}

func load(path string) (terrain, error) {
	var t terrain
	raw, err := os.ReadFile(path)
	if err != nil {
		return t, err
	}
	if err = json.Unmarshal(raw, &t.description); err != nil {
		return t, err
	}
	d := t.description
	if d.Source.ProductId != product || len(d.VisualOnly) != 0 ||
		d.Columns < 2*radius+1 || d.Rows < 2*radius+1 || d.Columns > 1024 || d.Rows > 1024 ||
		math.Abs(d.LocalFrame.EastPerColumn-math.Cos(d.Anchor.LatitudeDeg*math.Pi/180)) > .001 ||
		math.Abs(d.LocalFrame.NorthPerRow+1) > .001 ||
		d.LocalFrame.EastPerColumn <= 0 || !finite(d.LocalFrame.EastPerColumn) ||
		!finite(d.LocalFrame.FirstPixelEast) || !finite(d.LocalFrame.FirstPixelNorth) {
		return t, errors.New("native, non-visual-only 1m HiRISE tile required")
	}
	samples, err := os.ReadFile(strings.TrimSuffix(path, filepath.Ext(path)) + ".f32")
	if err != nil {
		return t, err
	}
	digest := sha256.Sum256(samples)
	if len(samples) != d.Columns*d.Rows*4 || hex.EncodeToString(digest[:]) != d.Sha256 {
		return t, errors.New("tile sample size or SHA256 mismatch")
	}
	t.heights = make([]float32, d.Columns*d.Rows)
	for i := range t.heights {
		t.heights[i] = math.Float32frombits(binary.LittleEndian.Uint32(samples[4*i:]))
	}
	return t, nil
}

func finite(x float64) bool { return !math.IsNaN(x) && !math.IsInf(x, 0) }

// fit removes a local plane from actual native posts. Slope uses horizontal
// metres, residual is RMS metres. NoData anywhere in this complete window
// makes the sample unknown, never interpreted as smooth ground.
func (t terrain) fit(col, row int) (grade, residual float64, known bool) {
	if col < radius || row < radius || col+radius >= t.Columns || row+radius >= t.Rows {
		return
	}
	center := float64(t.heights[row*t.Columns+col])
	if !finite(center) || float32(center) == t.NoData {
		return
	}
	var sum, sq, xe, yn, xx, yy float64
	for dy := -radius; dy <= radius; dy++ {
		for dx := -radius; dx <= radius; dx++ {
			sample := t.heights[(row+dy)*t.Columns+col+dx]
			if sample == t.NoData || !finite(float64(sample)) {
				return 0, 0, false
			}
			x := float64(dx) * t.LocalFrame.EastPerColumn
			y := float64(dy) * t.LocalFrame.NorthPerRow
			z := float64(sample) - center
			sum += z
			sq += z * z
			xe += x * z
			yn += y * z
			xx += x * x
			yy += y * y
		}
	}
	n := float64((2*radius + 1) * (2*radius + 1))
	return math.Hypot(xe/xx, yn/yy), math.Sqrt(math.Max(0, (sq-sum*sum/n-xe*xe/xx-yn*yn/yy)/n)), true
}

func smooth(lo, hi, x float64) float64 {
	u := math.Max(0, math.Min(1, (x-lo)/(hi-lo)))
	return u * u * (3 - 2*u)
}

// A deliberately conservative illustrative suitability envelope, not a
// sediment/material classification. Grade 0.05..0.20 and metre-scale
// residual 0.10..0.45 are prototype thresholds, not NASA measurements.
func suitability(grade, residual float64) float64 {
	return envelope(grade, residual, 1)
}

func envelope(grade, residual, scale float64) float64 {
	return (1 - smooth(.05*scale, .20*scale, grade)) * (1 - smooth(.10*scale, .45*scale, residual))
}

// The app already owns dust, gravel, actual-rock exclusions and LOD.
// A location envelope can only SUPPRESS that existing effect, never create it.
func limitRipple(existing, suitability float64, known bool) float64 {
	if !known || !finite(existing) || !finite(suitability) {
		return 0
	}
	return math.Max(0, math.Min(1, existing)) * math.Max(0, math.Min(1, suitability))
}

type summary struct {
	Schema                                                          string
	SourceSHA256                                                    string
	SourceProduct                                                   string
	FirstColumn, FirstRow                                           int
	Columns, Rows                                                   int
	Latitude, LongitudeEast                                         float64
	FirstEast, FirstNorth, EastStep, NorthStep                      float64
	Known, Unknown                                                  int
	GradeP10P50P90                                                  [3]float64
	ResidualMetersP10P50P90                                         [3]float64
	EnvelopeP10P50P90                                               [3]float64
	Low, Mid, High                                                  int
	CoreKnown, CoreUnknown, CoreLow, CoreMid, CoreHigh              int
	HighThresholdMinus20Percent, HighThresholdPlus20Percent         int
	CoreHighThresholdMinus20Percent, CoreHighThresholdPlus20Percent int
	Interpretation                                                  string
}

func quantiles(a []float64) [3]float64 {
	sort.Float64s(a)
	return [3]float64{a[(len(a)-1)/10], a[(len(a)-1)/2], a[(len(a)-1)*9/10]}
}

func probe(t terrain) (*image.NRGBA, summary, error) {
	pic := image.NewNRGBA(image.Rect(0, 0, t.Columns, t.Rows))
	s := summary{
		Schema:       "planetary.ripple-suitability.v1",
		SourceSHA256: t.Sha256, SourceProduct: t.Source.ProductId,
		FirstColumn: t.Source.FirstColumn, FirstRow: t.Source.FirstRow,
		Columns: t.Columns, Rows: t.Rows,
		Latitude: t.Anchor.LatitudeDeg, LongitudeEast: t.Anchor.LongitudeDegEast,
		FirstEast: t.LocalFrame.FirstPixelEast, FirstNorth: t.LocalFrame.FirstPixelNorth,
		EastStep: t.LocalFrame.EastPerColumn, NorthStep: t.LocalFrame.NorthPerRow,
		Interpretation: "OBSERVED native topography + illustrative envelope; not a measured material map; alpha 0 = unknown",
	}
	var grades, residuals, weights []float64
	for r := 0; r < t.Rows; r++ {
		for c := 0; c < t.Columns; c++ {
			// Existing local-soil full-detail core; world z is minus north.
			east := t.LocalFrame.FirstPixelEast + float64(c)*t.LocalFrame.EastPerColumn
			north := t.LocalFrame.FirstPixelNorth + float64(r)*t.LocalFrame.NorthPerRow
			core := math.Hypot(east-1.1, north+3.7) < 60
			g, rms, known := t.fit(c, r)
			if !known {
				s.Unknown++
				if core {
					s.CoreUnknown++
				}
				continue
			}
			if core {
				s.CoreKnown++
			}
			s.Known++
			w := suitability(g, rms)
			if envelope(g, rms, .8) > .8 {
				s.HighThresholdMinus20Percent++
				if core {
					s.CoreHighThresholdMinus20Percent++
				}
			}
			if envelope(g, rms, 1.2) > .8 {
				s.HighThresholdPlus20Percent++
				if core {
					s.CoreHighThresholdPlus20Percent++
				}
			}
			grades = append(grades, g)
			residuals = append(residuals, rms)
			weights = append(weights, w)
			if w < .2 {
				s.Low++
				if core {
					s.CoreLow++
				}
			} else if w > .8 {
				s.High++
				if core {
					s.CoreHigh++
				}
			} else {
				s.Mid++
				if core {
					s.CoreMid++
				}
			}
			v := uint8(math.Round(w * 255))
			pic.SetNRGBA(c, r, color.NRGBA{R: v, G: v, B: v, A: 255})
		}
	}
	if s.Known == 0 {
		return nil, s, errors.New("no complete native neighborhoods")
	}
	s.GradeP10P50P90 = quantiles(grades)
	s.ResidualMetersP10P50P90 = quantiles(residuals)
	s.EnvelopeP10P50P90 = quantiles(weights)
	return pic, s, nil
}

func run(path, out string) error {
	t, err := load(path)
	if err != nil {
		return err
	}
	pic, s, err := probe(t)
	if err != nil {
		return err
	}
	// Fresh output only; original terrain is read-only.
	if err = os.Mkdir(out, 0755); err != nil {
		return err
	}
	f, err := os.Create(filepath.Join(out, "ripple-suitability.png"))
	if err != nil {
		return err
	}
	encodeErr := png.Encode(f, pic)
	closeErr := f.Close()
	if encodeErr != nil {
		return encodeErr
	}
	if closeErr != nil {
		return closeErr
	}
	raw, err := json.MarshalIndent(s, "", "  ")
	if err != nil {
		return err
	}
	fmt.Println(string(raw))
	return os.WriteFile(filepath.Join(out, "receipt.json"), raw, 0644)
}

func main() {
	if len(os.Args) != 3 {
		fmt.Fprintln(os.Stderr, "Usage: terrain-zones native-HIRISE.json fresh-output-dir")
		os.Exit(2)
	}
	if err := run(os.Args[1], os.Args[2]); err != nil {
		fmt.Fprintln(os.Stderr, "NOT_MEASURED:", err)
		os.Exit(2)
	}
}
