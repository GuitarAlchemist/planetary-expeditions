package main

import (
	"bytes"
	"encoding/json"
	"errors"

	"image/png"
	"math"
	"os"
	"path/filepath"
)

const stereoReceiptSHA = "919d2037746d53a4e0fffc216b49af9b1fa9067284b7ac11c1d02e722bdbcfe7"
const witnessSHA = "da4bcc5e8bc3859e7be4e428d5eb7d8d98566e0f3ea9a7eb5732509023708b25"
const patchRadius = 5 // original 11x11 correspondence, no expansion to unverified match
// Complete sequential filter support radius, per band (base, coarse, intermediate, fine).
var supportRadius = [4]int{2 * (steps[0] + steps[1] + steps[2]), 2 * (steps[0] + steps[1] + steps[2]), 2 * (steps[0] + steps[1]), 2 * steps[0]}

type stereoMatch struct {
	Left      [2]int     `json:"rectified_left"`
	Right     [2]int     `json:"rectified_right"`
	Disparity int        `json:"disparity_px"`
	Depth     float64    `json:"depth_forward_m"`
	Interval  [2]float64 `json:"quantization_range_m"`
	Score     float64    `json:"score"`
	LocalDX   int        `json:"local_peak_dx"`
	LocalDY   int        `json:"local_peak_dy"`
}
type stereoReceipt struct {
	Status   string
	Size     [2]int  `json:"rectified_size"`
	Focal    float64 `json:"rectified_f_px"`
	Overlap  int     `json:"overlap_pixels"`
	Accepted int
	Matches  []stereoMatch
	Metadata struct {
		Baseline float64 `json:"baseline_m"`
	}
}
type grayPlane struct {
	Raster
	Valid []bool
}

func readPlane(data []byte, size [2]int) (grayPlane, error) {
	im, e := png.Decode(bytes.NewReader(data))
	if e != nil {
		return grayPlane{}, e
	}
	if im.Bounds().Dx() != size[0] || im.Bounds().Dy() != size[1] {
		return grayPlane{}, errors.New("wrong rectified grid")
	}
	p := grayPlane{fromImage(im), make([]bool, size[0]*size[1])}
	for y := 0; y < p.H; y++ {
		for x := 0; x < p.W; x++ {
			r, g, b, a := im.At(x+im.Bounds().Min.X, y+im.Bounds().Min.Y).RGBA()
			if r != g || r != b || (a != 0 && a != 65535) || r%257 != 0 {
				return grayPlane{}, errors.New("expected unmarked gray RGB8 / binary validity alpha")
			}
			p.Valid[y*p.W+x] = a == 65535
		}
	}
	return p, nil
}

// Full support is required in BOTH eyes. No edge clamping or invalid zero samples
// can leak into an accepted metric. An invalid band remains absent, not zero.
func validSupport(p grayPlane, c [2]int, radius int) bool {
	if radius < 0 || c[0]-radius < 0 || c[1]-radius < 0 || c[0]+radius >= p.W || c[1]+radius >= p.H {
		return false
	}
	for y := c[1] - radius; y <= c[1]+radius; y++ {
		for x := c[0] - radius; x <= c[0]+radius; x++ {
			if !p.Valid[y*p.W+x] {
				return false
			}
		}
	}
	return true
}
func validateGeometry(r stereoReceipt, m stereoMatch) error {
	d := m.Left[0] - m.Right[0]
	if m.Left[1] != m.Right[1] || d < 2 || d != m.Disparity || r.Focal <= 0 || r.Metadata.Baseline <= 0 {
		return errors.New("invalid stereo geometry")
	}
	if math.IsNaN(r.Focal) || math.IsInf(r.Focal, 0) || math.IsNaN(r.Metadata.Baseline) || math.IsInf(r.Metadata.Baseline, 0) {
		return errors.New("nonfinite stereo geometry")
	}
	b := r.Metadata.Baseline
	expected := [3]float64{r.Focal * b / float64(d), r.Focal * b / float64(d+1), r.Focal * b / float64(d-1)}
	actual := [3]float64{m.Depth, m.Interval[0], m.Interval[1]}
	for i, v := range actual {
		if math.IsNaN(v) || math.IsInf(v, 0) || math.Abs(v-expected[i]) > .005 {
			return errors.New("depth/quantization disagrees with geometry")
		}
	}
	return nil
}

type pairedBand struct {
	Status              string     `json:"status"`
	SupportRadiusPx     int        `json:"support_radius_px"`
	SupportRadiusRangeM [2]float64 `json:"projected_support_radius_quantization_range_m"`
	LeftRMS             *float64   `json:"left_rms_gray_codes,omitempty"`
	RightRMS            *float64   `json:"right_rms_gray_codes,omitempty"`
	LeftRelative        *float64   `json:"left_rms_over_source_mean,omitempty"`
	RightRelative       *float64   `json:"right_rms_over_source_mean,omitempty"`
}
type stereoPatch struct {
	Match              stereoMatch           `json:"match"`
	ProjectedMPerPixel float64               `json:"frontoparallel_m_per_px"`
	QuantizationRange  [2]float64            `json:"frontoparallel_m_per_px_quantization_range"`
	PatchWidthRangeM   [2]float64            `json:"frontoparallel_patch_width_quantization_range_m"`
	SourceMean         [2]float64            `json:"source_mean_gray_codes"`
	Bands              map[string]pairedBand `json:"bands"`
}

func analyzePair(r stereoReceipt, m stereoMatch, p [2]grayPlane, bands [2][4]Raster) (stereoPatch, error) {
	if e := validateGeometry(r, m); e != nil {
		return stereoPatch{}, e
	}
	centers := [2][2]int{m.Left, m.Right}
	rois := [2][]ROI{}
	q := stereoPatch{Match: m, ProjectedMPerPixel: m.Depth / r.Focal, QuantizationRange: [2]float64{m.Interval[0] / r.Focal, m.Interval[1] / r.Focal}, Bands: map[string]pairedBand{}}
	for i, c := range centers {
		if !validSupport(p[i], c, patchRadius) {
			return stereoPatch{}, errors.New("matched patch lacks valid sampling")
		}
		rois[i] = []ROI{{X: c[0], Y: c[1], Radius: patchRadius}}
		q.SourceMean[i] = measure(p[i].Raster, rois[i]).MeanRGB[0]
		q.PatchWidthRangeM[i] = float64(2*patchRadius+1) * q.QuantizationRange[i]
	}
	for i, name := range names {
		radius := supportRadius[i]
		row := pairedBand{Status: "NOT_MEASURED", SupportRadiusPx: radius, SupportRadiusRangeM: [2]float64{float64(radius) * q.QuantizationRange[0], float64(radius) * q.QuantizationRange[1]}}
		if validSupport(p[0], centers[0], patchRadius+radius) && validSupport(p[1], centers[1], patchRadius+radius) {
			var l, r = measure(bands[0][i], rois[0]).RMSLuma, measure(bands[1][i], rois[1]).RMSLuma
			row.Status = "MEASURED"
			row.LeftRMS, row.RightRMS = &l, &r
			if i > 0 && q.SourceMean[0] > 0 && q.SourceMean[1] > 0 {
				a, b := l/q.SourceMean[0], r/q.SourceMean[1]
				row.LeftRelative, row.RightRelative = &a, &b
			}
		}
		q.Bands[name] = row
	}
	return q, nil
}

func stereoRun(receiptPath, dir, output string) error {
	raw, e := os.ReadFile(receiptPath)
	if e != nil {
		return e
	}
	if hash(raw) != stereoReceiptSHA {
		return errors.New("stereo receipt digest mismatch")
	}
	var r stereoReceipt
	if e = json.Unmarshal(raw, &r); e != nil {
		return e
	}
	if r.Status != "SPARSE_BROWSE_GEOMETRY" || r.Accepted != 3 || len(r.Matches) != r.Accepted || r.Size != [2]int{820, 600} {
		return errors.New("unexpected stereo witness")
	}
	manifestBytes, e := os.ReadFile(filepath.Join(dir, "export.json"))
	if e != nil {
		return e
	}
	var manifest struct {
		ReceiptSHA string `json:"receipt_sha256"`
		WitnessSHA string `json:"witness_sha256"`
		Method     string
		Images     map[string]string
	}
	if e = json.Unmarshal(manifestBytes, &manifest); e != nil {
		return e
	}
	if manifest.ReceiptSHA != stereoReceiptSHA || manifest.WitnessSHA != witnessSHA || manifest.Method == "" || len(manifest.Images) != 2 {
		return errors.New("wrong rectification export")
	}
	var planes [2]grayPlane
	var bands [2][4]Raster
	for i, name := range []string{"left", "right"} {
		data, e := os.ReadFile(filepath.Join(dir, name+"-unmarked.png"))
		if e != nil {
			return e
		}
		if hash(data) != manifest.Images[name] {
			return errors.New("export image digest mismatch")
		}
		planes[i], e = readPlane(data, r.Size)
		if e != nil {
			return e
		}
		bands[i] = decompose(planes[i].Raster)
	}
	overlap := 0
	for i, v := range planes[0].Valid {
		if v && planes[1].Valid[i] {
			overlap++
		}
	}
	if overlap != r.Overlap {
		return errors.New("rectification validity overlap mismatch")
	}
	patches := []stereoPatch{}
	for _, m := range r.Matches {
		q, e := analyzePair(r, m, planes, bands)
		if e != nil {
			return e
		}
		patches = append(patches, q)
	}
	report := map[string]any{"schema": "planetary.stereo-photo-bands.v1", "status": "SPARSE_DIAGNOSTIC", "stereo_receipt_sha256": hash(raw), "export_sha256": hash(manifestBytes), "export_image_sha256": manifest.Images, "source_method": manifest.Method, "rectified_f_px": r.Focal, "rectified_size": r.Size, "patch_width_px": 2*patchRadius + 1, "overlap_pixels": overlap, "patches": patches, "limitations": "Quantization-only fronto-parallel footprint at matched center; unknown sloped depth/variation inside larger support, calibration and match uncertainty omitted. Band responses overlap; surrounding texture or shadow contributes to support. Single display gray code space, not calibrated radiance. RMS / local source mean is illustrative contrast, not radiometric correction. Pair centers matched only in 11x11; no dense surface or material inference, no acceptance score."}
	f, e := os.OpenFile(output, os.O_WRONLY|os.O_CREATE|os.O_EXCL, 0644)
	if e != nil {
		return e
	}
	defer f.Close()
	enc := json.NewEncoder(f)
	enc.SetIndent("", "  ")
	return enc.Encode(report)
}
