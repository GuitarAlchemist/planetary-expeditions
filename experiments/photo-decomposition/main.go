// Small deterministic display-space multiscale decomposition; no intrinsic/albedo inference.
package main

import (
	"bytes"
	"crypto/sha256"
	"encoding/binary"
	"encoding/json"
	"errors"
	"fmt"
	"image"
	"image/jpeg"
	"image/png"
	"math"
	"os"
	"path/filepath"
	"runtime"
	"strings"
)

const schema = "planetary.photo-decomposition.v1"

var names = [4]string{"base", "coarse_detail", "intermediate_detail", "fine_detail"}
var steps = [3]int{1, 4, 16}

type ROI struct {
	ID, Region   string
	X, Y, Radius int
}
type Plan struct {
	Schema, Photo string
	PhotoSHA      string `json:"photo_sha256"`
	Width, Height int
	ROIProvenance string `json:"roi_provenance"`
	Regions       []ROI
}

func hash(b []byte) string { return fmt.Sprintf("%x", sha256.Sum256(b)) }
func validate(p Plan) error {
	if p.Schema != schema || p.PhotoSHA == "" || p.ROIProvenance == "" || p.Width < 1 || p.Height < 1 || p.Width > 4096 || p.Height > 4096 || len(p.Regions) != 12 {
		return errors.New("missing/incompatible fixed recipe")
	}
	expected := map[string]string{}
	for _, kind := range []string{"soil", "rock"} {
		for i := 1; i <= 6; i++ {
			expected[fmt.Sprintf("%s-%d", kind, i)] = kind
		}
	}
	for _, r := range p.Regions {
		label, ok := expected[r.ID]
		if !ok || r.Region != label || r.Radius < 1 || r.Radius > 128 || r.X-r.Radius < 0 || r.Y-r.Radius < 0 || r.X+r.Radius >= p.Width || r.Y+r.Radius >= p.Height {
			return fmt.Errorf("empty, mislabeled, duplicate or out-of-image ROI: %s", r.ID)
		}
		delete(expected, r.ID)
	}
	return nil
}

type Raster struct {
	W, H int
	Pix  []int16
}

func fromImage(im image.Image) Raster {
	b := im.Bounds()
	r := Raster{b.Dx(), b.Dy(), make([]int16, b.Dx()*b.Dy()*3)}
	for y := 0; y < r.H; y++ {
		for x := 0; x < r.W; x++ {
			a, b, c, _ := im.At(x+im.Bounds().Min.X, y+im.Bounds().Min.Y).RGBA()
			i := 3 * (y*r.W + x)
			r.Pix[i] = int16(a >> 8)
			r.Pix[i+1] = int16(b >> 8)
			r.Pix[i+2] = int16(c >> 8)
		}
	}
	return r
}
func clamp(x, hi int) int { return max(0, min(hi-1, x)) }
func blur(src Raster, step int) Raster {
	// Separable binomial spline, dilated without decimation; nearest-edge extension.
	// Round after each horizontal/vertical integer pass. Difference layers telescope exactly.
	w, h := src.W, src.H
	tmp := make([]int16, len(src.Pix))
	dst := make([]int16, len(src.Pix))
	for y := 0; y < h; y++ {
		for x := 0; x < w; x++ {
			a, m, c, n, b := 3*(y*w+clamp(x-2*step, w)), 3*(y*w+clamp(x-step, w)), 3*(y*w+x), 3*(y*w+clamp(x+step, w)), 3*(y*w+clamp(x+2*step, w))
			for j := 0; j < 3; j++ {
				tmp[c+j] = int16((int(src.Pix[a+j]) + 4*int(src.Pix[m+j]) + 6*int(src.Pix[c+j]) + 4*int(src.Pix[n+j]) + int(src.Pix[b+j]) + 8) / 16)
			}
		}
	}
	for y := 0; y < h; y++ {
		ra, rm, rc, rn, rb := clamp(y-2*step, h)*w*3, clamp(y-step, h)*w*3, y*w*3, clamp(y+step, h)*w*3, clamp(y+2*step, h)*w*3
		for x := 0; x < w*3; x++ {
			dst[rc+x] = int16((int(tmp[ra+x]) + 4*int(tmp[rm+x]) + 6*int(tmp[rc+x]) + 4*int(tmp[rn+x]) + int(tmp[rb+x]) + 8) / 16)
		}
	}
	return Raster{w, h, dst}
}
func subtract(a, b Raster) Raster {
	d := make([]int16, len(a.Pix))
	for i := range d {
		d[i] = a.Pix[i] - b.Pix[i]
	}
	return Raster{a.W, a.H, d}
}
func decompose(src Raster) [4]Raster {
	a := blur(src, steps[0])
	b := blur(a, steps[1])
	c := blur(b, steps[2])
	return [4]Raster{c, subtract(b, c), subtract(a, b), subtract(src, a)}
}
func recompose(b [4]Raster) (Raster, error) {
	r := Raster{b[0].W, b[0].H, make([]int16, len(b[0].Pix))}
	for j := range b {
		if b[j].W != r.W || b[j].H != r.H || len(b[j].Pix) != len(r.Pix) {
			return Raster{}, errors.New("band dimensions differ")
		}
	}
	for i := range r.Pix {
		v := int(b[0].Pix[i]) + int(b[1].Pix[i]) + int(b[2].Pix[i]) + int(b[3].Pix[i])
		if v < 0 || v > 255 {
			return Raster{}, errors.New("recomposition outside decoded RGB8")
		}
		r.Pix[i] = int16(v)
	}
	return r, nil
}
func codedPNG(r Raster) ([]byte, error) {
	// RGB16 exact signed coefficient storage: v+32768, alpha opaque.
	im := image.NewNRGBA64(image.Rect(0, 0, r.W, r.H))
	for i := 0; i < r.W*r.H; i++ {
		for j := 0; j < 3; j++ {
			binary.BigEndian.PutUint16(im.Pix[i*8+j*2:], uint16(int(r.Pix[i*3+j])+32768))
		}
		im.Pix[i*8+6] = 255
		im.Pix[i*8+7] = 255
	}
	var out bytes.Buffer
	err := (&png.Encoder{CompressionLevel: png.BestSpeed}).Encode(&out, im)
	return out.Bytes(), err
}
func readBand(data []byte) (Raster, error) {
	im, err := png.Decode(bytes.NewReader(data))
	if err != nil {
		return Raster{}, err
	}
	b := im.Bounds()
	r := Raster{b.Dx(), b.Dy(), make([]int16, b.Dx()*b.Dy()*3)}
	// Coefficients must be opaque to avoid premultiplication loss.
	for y := 0; y < r.H; y++ {
		for x := 0; x < r.W; x++ {
			a, c, d, e := im.At(x+b.Min.X, y+b.Min.Y).RGBA()
			if e != 65535 {
				return Raster{}, errors.New("nonopaque encoded band")
			}
			i := 3 * (y*r.W + x)
			r.Pix[i] = int16(int(a) - 32768)
			r.Pix[i+1] = int16(int(c) - 32768)
			r.Pix[i+2] = int16(int(d) - 32768)
		}
	}
	return r, nil
}
func identical(a, b Raster) bool {
	if a.W != b.W || a.H != b.H || len(a.Pix) != len(b.Pix) {
		return false
	}
	for i := range a.Pix {
		if a.Pix[i] != b.Pix[i] {
			return false
		}
	}
	return true
}
func rgbDigest(r Raster) string {
	data := make([]byte, len(r.Pix))
	for i, v := range r.Pix {
		data[i] = byte(v)
	}
	return hash(data)
}

type Metric struct {
	Pixels  int        `json:"pixels"`
	MeanRGB [3]float64 `json:"mean_rgb_codes"`
	RMSRGB  float64    `json:"rms_rgb_codes"`
	RMSLuma float64    `json:"rms_display_luma_codes"`
	MaxAbs  int        `json:"max_abs_code"`
}

func measure(r Raster, regions []ROI) Metric {
	m := Metric{}
	for _, q := range regions {
		for y := q.Y - q.Radius; y <= q.Y+q.Radius; y++ {
			for x := q.X - q.Radius; x <= q.X+q.Radius; x++ {
				i := 3 * (y*r.W + x)
				v := [3]float64{float64(r.Pix[i]), float64(r.Pix[i+1]), float64(r.Pix[i+2])}
				l := .2126*v[0] + .7152*v[1] + .0722*v[2]
				m.RMSLuma += l * l
				for j, a := range v {
					m.MeanRGB[j] += a
					m.RMSRGB += a * a
					m.MaxAbs = max(m.MaxAbs, int(math.Abs(a)))
				}
				m.Pixels++
			}
		}
	}
	for j := range m.MeanRGB {
		m.MeanRGB[j] /= float64(m.Pixels)
	}
	m.RMSRGB = math.Sqrt(m.RMSRGB / float64(3*m.Pixels))
	m.RMSLuma = math.Sqrt(m.RMSLuma / float64(m.Pixels))
	return m
}
func display(r Raster, detail bool, gain int) *image.NRGBA {
	im := image.NewNRGBA(image.Rect(0, 0, r.W, r.H))
	for i := 0; i < r.W*r.H; i++ {
		for j := 0; j < 3; j++ {
			v := int(r.Pix[i*3+j])
			if detail {
				v = 128 + gain*v
			}
			im.Pix[i*4+j] = byte(max(0, min(255, v)))
		}
		im.Pix[i*4+3] = 255
	}
	return im
}
func writePNG(path string, im image.Image) error {
	f, e := os.Create(path)
	if e != nil {
		return e
	}
	defer f.Close()
	return png.Encode(f, im)
}
func run(photo, planPath, out string) error {
	planBytes, e := os.ReadFile(planPath)
	if e != nil {
		return e
	}
	var p Plan
	if e = json.Unmarshal(planBytes, &p); e != nil {
		return e
	}
	if e = validate(p); e != nil {
		return e
	}
	raw, e := os.ReadFile(photo)
	if e != nil {
		return e
	}
	if hash(raw) != strings.ToLower(p.PhotoSHA) {
		return errors.New("photo digest mismatch")
	}
	config, e := jpeg.DecodeConfig(bytes.NewReader(raw))
	if e != nil || config.Width != p.Width || config.Height != p.Height {
		return errors.New("photo dimensions mismatch")
	}
	im, e := jpeg.Decode(bytes.NewReader(raw))
	if e != nil {
		return e
	}
	source := fromImage(im)
	bands := decompose(source)
	if e = os.Mkdir(out, 0755); e != nil {
		return e
	}
	decoded := [4]Raster{}
	bandHashes := map[string]string{}
	stats := map[string]map[string]Metric{}
	for i, r := range bands {
		stored, e := codedPNG(r)
		if e != nil {
			return e
		}
		if e = os.WriteFile(filepath.Join(out, names[i]+"-coefficients.png"), stored, 0644); e != nil {
			return e
		}
		decoded[i], e = readBand(stored)
		if e != nil || !identical(r, decoded[i]) {
			return errors.New("coefficient PNG roundtrip failed")
		}
		bandHashes[names[i]] = hash(stored)
		m := map[string]Metric{}
		for _, q := range p.Regions {
			m[q.ID] = measure(r, []ROI{q})
		}
		for _, kind := range []string{"soil", "rock"} {
			q := []ROI{}
			for _, v := range p.Regions {
				if v.Region == kind {
					q = append(q, v)
				}
			}
			m[kind+"_aggregate"] = measure(r, q)
		}
		stats[names[i]] = m
		gain := 4
		if i == 1 {
			gain = 2
		}
		if e = writePNG(filepath.Join(out, names[i]+"-display.png"), display(r, i > 0, gain)); e != nil {
			return e
		}
	}
	recomposed, e := recompose(decoded)
	if e != nil || !identical(source, recomposed) {
		return errors.New("decoded RGB recomposition not exact")
	}
	if e = writePNG(filepath.Join(out, "source-decoded.png"), display(source, false, 1)); e != nil {
		return e
	}
	if e = writePNG(filepath.Join(out, "recomposed.png"), display(recomposed, false, 1)); e != nil {
		return e
	}
	sourceStats := map[string]Metric{}
	for _, q := range p.Regions {
		sourceStats[q.ID] = measure(source, []ROI{q})
	}
	stats["source"] = sourceStats
	report := map[string]any{"schema": schema, "source": p.Photo, "photo_sha256": hash(raw), "plan_sha256": hash(planBytes), "decoded_rgb8_sha256": rgbDigest(source),
		"recomposed_rgb8_sha256": rgbDigest(recomposed), "recomposed_changed_pixels": 0, "recomposed_max_error_codes": 0,
		"runtime": runtime.Version(), "dimensions": [2]int{p.Width, p.Height}, "roi_provenance": p.ROIProvenance, "regions": p.Regions,
		"method":       "Undecimated integer binomial [1,4,6,4,1]/16; horizontal then vertical rounded, clamped edges; sequential dilations 1,4,16 pixels. Fine=original-L1, intermediate=L1-L2, coarse=L2-L3, base=L3. Display RGB8 coefficients stored exact as RGB16 PNG value=32768+signed code.",
		"dilations_px": steps, "band_sha256": bandHashes, "metrics": stats, "limitations": "Display-processed JPEG; no scene-linear calibration, geometry recovery, orthogonal spectral energy, or intrinsic material/light separation. Band responses overlap and an illumination edge also has fine energy. Manual labels are prior sample hypotheses, not semantic masks verified by this tool. Pixel scales are not metres."}
	f, e := os.Create(filepath.Join(out, "recipe.json"))
	if e != nil {
		return e
	}
	defer f.Close()
	enc := json.NewEncoder(f)
	enc.SetIndent("", "  ")
	return enc.Encode(report)
}
func recomposeSaved(dir, output string) error {
	var recipe struct {
		Schema     string
		Dimensions [2]int
		BandSHA    map[string]string `json:"band_sha256"`
		DecodedSHA string            `json:"decoded_rgb8_sha256"`
	}
	raw, e := os.ReadFile(filepath.Join(dir, "recipe.json"))
	if e != nil {
		return e
	}
	if e = json.Unmarshal(raw, &recipe); e != nil || recipe.Schema != schema || len(recipe.BandSHA) != 4 || recipe.DecodedSHA == "" {
		return errors.New("invalid reconstruction recipe")
	}
	bands := [4]Raster{}
	for i, name := range names {
		stored, e := os.ReadFile(filepath.Join(dir, name+"-coefficients.png"))
		if e != nil {
			return e
		}
		if hash(stored) != recipe.BandSHA[name] {
			return fmt.Errorf("coefficient digest mismatch: %s", name)
		}
		bands[i], e = readBand(stored)
		if e != nil {
			return e
		}
		if bands[i].W != recipe.Dimensions[0] || bands[i].H != recipe.Dimensions[1] {
			return errors.New("coefficient dimensions mismatch")
		}
		for _, v := range bands[i].Pix {
			if v < -255 || v > 255 || i == 0 && v < 0 {
				return errors.New("invalid coefficient range")
			}
		}
	}
	recomposed, e := recompose(bands)
	if e != nil {
		return e
	}
	if rgbDigest(recomposed) != recipe.DecodedSHA {
		return errors.New("reconstructed RGB digest mismatch")
	}
	f, e := os.OpenFile(output, os.O_WRONLY|os.O_CREATE|os.O_EXCL, 0644)
	if e != nil {
		return e
	}
	defer f.Close()
	if e = png.Encode(f, display(recomposed, false, 1)); e != nil {
		return e
	}
	fmt.Printf("recomposed RGB8 SHA256 %s\n", recipe.DecodedSHA)
	return nil
}
func main() {
	if len(os.Args) == 5 && os.Args[1] == "batch" {
		report, e := runBatch(os.Args[2], os.Args[3], os.Args[4])
		if e != nil {
			fmt.Fprintln(os.Stderr, e)
			os.Exit(2)
		}
		fmt.Printf("%s: %d/%d decomposed, %d duplicates, %d rejected, %d pixel bricks, physical seeds admitted %d\n", report.Status, report.Decomposed, report.Listed, report.Duplicates, report.Rejected, report.PixelBricks, report.PhysicalSeedsAdmitted)
		if report.Rejected > 0 {
			os.Exit(1)
		}
		return
	}
	if len(os.Args) == 5 && os.Args[1] == "stereo" {
		if e := stereoRun(os.Args[2], os.Args[3], os.Args[4]); e != nil {
			fmt.Fprintln(os.Stderr, e)
			os.Exit(2)
		}
		return
	}
	if len(os.Args) == 4 && os.Args[1] == "recompose" {
		if e := recomposeSaved(os.Args[2], os.Args[3]); e != nil {
			fmt.Fprintln(os.Stderr, e)
			os.Exit(2)
		}
		return
	}
	if len(os.Args) != 4 {
		fmt.Fprintln(os.Stderr, "usage: photo-decomposition PHOTO.jpg PLAN.json NEW_OUTPUT_DIR | recompose OUTPUT_DIR NEW.png | stereo RECEIPT.json EXPORT_DIR NEW.json | batch MANIFEST.json SOURCE_ROOT NEW_OUTPUT_DIR")
		os.Exit(2)
	}
	if e := run(os.Args[1], os.Args[2], os.Args[3]); e != nil {
		fmt.Fprintln(os.Stderr, e)
		os.Exit(2)
	}
}
