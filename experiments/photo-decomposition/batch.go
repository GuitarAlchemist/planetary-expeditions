package main

import (
	"bytes"
	"encoding/binary"
	"encoding/json"
	"errors"
	"fmt"
	"image"
	"io"
	"math"
	"os"
	"path/filepath"
	"regexp"
	"strings"
)

const batchSchema = "planetary.photo-decomposition.batch.v1"
const maxBatchPhotos = 64
const maxPhotoBytes = 24 << 20
const maxPhotoPixels = 4_194_304
const maxBatchPixels = 64_000_000

var batchID = regexp.MustCompile(`^[A-Za-z0-9_-]{1,128}$`)
var batchHash = regexp.MustCompile(`^[a-f0-9]{64}$`)
var batchPath = regexp.MustCompile(`^[A-Za-z0-9_.-]+(/[A-Za-z0-9_.-]+)*$`)

type BatchPlan struct {
	Schema     string
	ArchiveURL string
	Photos     []BatchPhoto
}
type BatchPhoto struct {
	ID, SourceID, URL, File, SHA256, Camera, ClassCandidate string
	Sol, Width, Height                                      int
}
type BatchBrick struct {
	ID                 string  `json:"id"`
	SourceID           string  `json:"source_id"`
	Band               string  `json:"band"`
	CoefficientsSHA256 string  `json:"coefficients_sha256"`
	Rect               [4]int  `json:"rect_xywh_px"`
	Support            [4]int  `json:"image_support_xywh_px"`
	SupportTouchesEdge bool    `json:"boundary_extended"`
	ScalePx            int     `json:"filter_dilation_px"`
	SupportRadiusPx    int     `json:"cumulative_filter_support_radius_px"`
	RMSLuma            float64 `json:"rms_display_luma_codes"`
	MinCode            int16   `json:"min_signed_code"`
	MaxCode            int16   `json:"max_signed_code"`
	MetricSupport      string  `json:"metric_support"`
	PhysicalSeedStatus string  `json:"physical_seed_status"`
}
type BatchBand struct {
	Name, File, SHA256                                    string
	TilePx, FilterDilationPx, SupportRadiusPx, BrickCount int
	RMSLuma                                               float64
	MetricSupport                                         string
}
type BatchEntry struct {
	Photo                                   BatchPhoto
	Status, Reason, DuplicateOf             string
	DecodedRGB8SHA256, RecomposedRGB8SHA256 string
	ChangedPixels, MaxErrorCodes            int
	RecipeSHA256, BricksSHA256              string
	RegistrationStatus, PhysicalSeedStatus  string
	Bands                                   []BatchBand
}
type BatchReport struct {
	Schema, Status, ManifestSHA256, ArchiveURL            string
	Listed, Decomposed, Rejected, Duplicates, PixelBricks int
	PhysicalSeedsAdmitted                                 int
	ArchiveCoverage, PhysicalCoverage                     string
	Entries                                               []BatchEntry
	Limits                                                string
}

func strictBatch(data []byte, dst any) error {
	d := json.NewDecoder(bytes.NewReader(data))
	d.DisallowUnknownFields()
	if e := d.Decode(dst); e != nil {
		return e
	}
	if d.Decode(new(any)) != io.EOF {
		return errors.New("trailing JSON")
	}
	return nil
}
func boundedBatchFile(path string, limit int64) ([]byte, error) {
	f, e := os.Open(path)
	if e != nil {
		return nil, e
	}
	defer f.Close()
	st, e := f.Stat()
	if e != nil || !st.Mode().IsRegular() || st.Size() > limit {
		return nil, errors.New("nonregular or oversized input")
	}
	b, e := io.ReadAll(io.LimitReader(f, limit+1))
	if e != nil || int64(len(b)) > limit {
		return nil, errors.New("oversized input")
	}
	return b, nil
}
func photoPath(root, ref string) (string, error) {
	if !batchPath.MatchString(ref) {
		return "", errors.New("invalid relative photo path")
	}
	for _, p := range strings.Split(ref, "/") {
		if p == "." || p == ".." || strings.HasSuffix(p, ".") {
			return "", errors.New("invalid path component")
		}
	}
	base, e := filepath.EvalSymlinks(root)
	if e != nil {
		return "", e
	}
	p, e := filepath.EvalSymlinks(filepath.Join(base, filepath.FromSlash(ref)))
	if e != nil {
		return "", e
	}
	rel, e := filepath.Rel(base, p)
	if e != nil || !filepath.IsLocal(rel) {
		return "", errors.New("photo escapes evidence root")
	}
	return p, nil
}
func validatePhoto(p BatchPhoto) error {
	if !batchID.MatchString(p.ID) || !batchID.MatchString(p.SourceID) || p.URL != "https://mars.nasa.gov/mars2020/multimedia/raw-images/"+p.SourceID || !batchHash.MatchString(p.SHA256) || p.Sol < 0 || p.Sol > 10000 || !batchID.MatchString(p.Camera) || p.Width < 1 || p.Height < 1 || p.Width > 4096 || p.Height > 4096 || int64(p.Width)*int64(p.Height) > maxPhotoPixels {
		return errors.New("invalid identity, NASA source, dimensions or digest")
	}
	switch p.ClassCandidate {
	case "terrain-candidate", "rover-dominant-candidate", "flat-field-or-sky-candidate", "unknown":
	default:
		return errors.New("unknown manual candidate class")
	}
	return nil
}
func decodeBatchPhoto(raw []byte, p BatchPhoto) (Raster, error) {
	if hash(raw) != p.SHA256 {
		return Raster{}, errors.New("photo digest mismatch")
	}
	c, kind, e := image.DecodeConfig(bytes.NewReader(raw))
	if e != nil || c.Width != p.Width || c.Height != p.Height || (kind != "png" && kind != "jpeg") {
		return Raster{}, errors.New("photo type or dimensions mismatch")
	}
	if kind == "png" && (len(raw) < 29 || raw[24] != 8) {
		return Raster{}, errors.New("PNG is not RGB8-compatible source")
	}
	im, _, e := image.Decode(bytes.NewReader(raw))
	if e != nil {
		return Raster{}, e
	}
	for y := im.Bounds().Min.Y; y < im.Bounds().Max.Y; y++ {
		for x := im.Bounds().Min.X; x < im.Bounds().Max.X; x++ {
			r, g, b, a := im.At(x, y).RGBA()
			if a != 65535 || kind == "png" && (r%257 != 0 || g%257 != 0 || b%257 != 0) {
				return Raster{}, errors.New("source is not an opaque decoded RGB8 raster")
			}
		}
	}
	// JPEG YCbCr conversion legitimately has 16-bit intermediate RGB values;
	// preserve the original decoder contract (upper 8 bits), not a second color transform.
	return fromImage(im), nil
}
func rectMetric(r Raster, x, y, w, h int) (rms float64, lo, hi int16) {
	lo = 32767
	hi = -32768
	sum := 0.0
	for yy := y; yy < y+h; yy++ {
		for xx := x; xx < x+w; xx++ {
			i := 3 * (yy*r.W + xx)
			l := 0.2126*float64(r.Pix[i]) + .7152*float64(r.Pix[i+1]) + .0722*float64(r.Pix[i+2])
			sum += l * l
			for c := 0; c < 3; c++ {
				lo = min(lo, r.Pix[i+c])
				hi = max(hi, r.Pix[i+c])
			}
		}
	}
	return math.Sqrt(sum / float64(w*h)), lo, hi
}
func brickInventory(p BatchPhoto, b Raster, level int, sha string) (BatchBand, []BatchBrick) {
	// Coarser levels have larger spatial bricks, but all coefficients are on the same pixel grid.
	tile := [4]int{256, 128, 64, 32}[level]
	dilation := [4]int{16, 16, 4, 1}[level]
	radius := supportRadius[level]
	bricks := []BatchBrick{}
	for y := 0; y < b.H; y += tile {
		for x := 0; x < b.W; x += tile {
			w, h := min(tile, b.W-x), min(tile, b.H-y)
			x0, y0 := max(0, x-radius), max(0, y-radius)
			x1, y1 := min(b.W, x+w+radius), min(b.H, y+h+radius)
			rms, lo, hi := rectMetric(b, x, y, w, h)
			bricks = append(bricks, BatchBrick{ID: fmt.Sprintf("%s-%s-%04d-%04d", p.ID, names[level], x, y), SourceID: p.SourceID, Band: names[level], CoefficientsSHA256: sha, Rect: [4]int{x, y, w, h}, Support: [4]int{x0, y0, x1 - x0, y1 - y0}, SupportTouchesEdge: x-radius < 0 || y-radius < 0 || x+w+radius > b.W || y+h+radius > b.H, ScalePx: dilation, SupportRadiusPx: radius, RMSLuma: rms, MinCode: lo, MaxCode: hi, MetricSupport: "UNKNOWN", PhysicalSeedStatus: "NOT_MEASURED"})
		}
	}
	rms, _, _ := rectMetric(b, 0, 0, b.W, b.H)
	return BatchBand{Name: names[level], File: names[level] + "-coefficients.png", SHA256: sha, TilePx: tile, FilterDilationPx: dilation, SupportRadiusPx: radius, BrickCount: len(bricks), RMSLuma: rms, MetricSupport: "UNKNOWN"}, bricks
}
func writeBatchJSON(path string, v any) (string, error) {
	b, e := json.MarshalIndent(v, "", "  ")
	if e != nil {
		return "", e
	}
	b = append(b, '\n')
	f, e := os.OpenFile(path, os.O_WRONLY|os.O_CREATE|os.O_EXCL, 0644)
	if e != nil {
		return "", e
	}
	defer f.Close()
	if _, e = f.Write(b); e != nil {
		return "", e
	}
	return hash(b), nil
}
func codedBand16PNG(b []byte, w, h int) bool {
	return len(b) >= 29 && bytes.Equal(b[:8], []byte{137, 80, 78, 71, 13, 10, 26, 10}) && int(binary.BigEndian.Uint32(b[16:20])) == w && int(binary.BigEndian.Uint32(b[20:24])) == h && b[24] == 16
}
func batchDecompose(p BatchPhoto, r Raster, out string) (BatchEntry, error) {
	e := BatchEntry{Photo: p, Status: "REJECTED", RegistrationStatus: "NOT_MEASURED", PhysicalSeedStatus: "NOT_MEASURED", DecodedRGB8SHA256: rgbDigest(r)}
	if err := os.Mkdir(out, 0755); err != nil {
		return e, err
	}
	bands := decompose(r)
	var saved [4]Raster
	hashes := map[string]string{}
	var bricks []BatchBrick
	for level, band := range bands {
		data, err := codedPNG(band)
		if err != nil {
			return e, err
		}
		fn := filepath.Join(out, names[level]+"-coefficients.png")
		if err = os.WriteFile(fn, data, 0644); err != nil {
			return e, err
		}
		stored, err := boundedBatchFile(fn, maxPhotoBytes*3)
		if err != nil || !codedBand16PNG(stored, r.W, r.H) || hash(stored) != hash(data) {
			return e, errors.New("persisted coefficient bytes mismatch")
		}
		saved[level], err = readBand(stored)
		if err != nil || !identical(saved[level], band) {
			return e, errors.New("persisted signed coefficient roundtrip mismatch")
		}
		hashes[names[level]] = hash(stored)
		meta, tiles := brickInventory(p, band, level, hash(stored))
		e.Bands = append(e.Bands, meta)
		bricks = append(bricks, tiles...)
	}
	recovered, err := recompose(saved)
	if err != nil || !identical(r, recovered) {
		return e, errors.New("recomposition not byte-exact RGB8")
	}
	e.RecomposedRGB8SHA256 = rgbDigest(recovered)
	if err = writePNG(filepath.Join(out, "recomposed.png"), display(recovered, false, 1)); err != nil {
		return e, err
	}
	if e.BricksSHA256, err = writeBatchJSON(filepath.Join(out, "bricks.json"), bricks); err != nil {
		return e, err
	}
	// Keep the existing saved-image recompose contract, deliberately without ROIs.
	recipe := map[string]any{"schema": schema, "batch_schema": batchSchema, "source": p.URL, "source_id": p.SourceID, "photo_sha256": p.SHA256, "dimensions": [2]int{p.Width, p.Height}, "decoded_rgb8_sha256": e.DecodedRGB8SHA256, "recomposed_rgb8_sha256": e.RecomposedRGB8SHA256, "recomposed_changed_pixels": 0, "recomposed_max_error_codes": 0, "band_sha256": hashes, "bricks_manifest": "bricks.json", "bricks_sha256": e.BricksSHA256, "qualification": "DIAGNOSTIC_ONLY", "registration_status": "NOT_MEASURED", "metric_support": "UNKNOWN", "physical_seed_status": "NOT_MEASURED", "roi_provenance": "none; no fabricated material or geometry masks", "class_candidate": p.ClassCandidate, "limitations": "Image-space overlapping signed bands; no inferred geometry, material, scene-linear light, meters or coverage claim."}
	if e.RecipeSHA256, err = writeBatchJSON(filepath.Join(out, "recipe.json"), recipe); err != nil {
		return e, err
	}
	e.Status = "DIAGNOSTIC_ONLY"
	return e, nil
}
func runBatch(manifestPath, root, out string) (BatchReport, error) {
	report := BatchReport{Schema: batchSchema, Status: "PARTIAL", ArchiveCoverage: "UNKNOWN", PhysicalCoverage: "UNKNOWN", Limits: "Only supplied local manifest items are inventoried. Classes are manual candidates; RGB8 bands are not materials or physical layers. Source/stereo/pose/mask/m-per-pixel gates remain NOT_MEASURED, defer to registered stereo experiment; no physical seed admitted."}
	raw, err := boundedBatchFile(manifestPath, 1<<20)
	if err != nil {
		return report, err
	}
	var p BatchPlan
	if err = strictBatch(raw, &p); err != nil || p.Schema != batchSchema || len(p.Photos) < 1 || len(p.Photos) > maxBatchPhotos || !strings.HasPrefix(p.ArchiveURL, "https://mars.nasa.gov/mars2020/multimedia/raw-images/") {
		return report, errors.New("invalid or unbounded batch manifest")
	}
	report.ManifestSHA256 = hash(raw)
	report.ArchiveURL = p.ArchiveURL
	report.Listed = len(p.Photos)
	if err = os.Mkdir(out, 0755); err != nil {
		return report, err
	}
	ids, sourceIDs, sourceHashes, byteHashes, pixelHashes := map[string]string{}, map[string]string{}, map[string]string{}, map[string]string{}, map[string]string{}
	pixels := 0
	for _, photo := range p.Photos {
		row := BatchEntry{Photo: photo, Status: "REJECTED", RegistrationStatus: "NOT_MEASURED", PhysicalSeedStatus: "NOT_MEASURED"}
		if err = validatePhoto(photo); err != nil {
			row.Reason = err.Error()
			report.Rejected++
			report.Entries = append(report.Entries, row)
			continue
		}
		if _, ok := ids[photo.ID]; ok {
			row.Reason = "duplicate output ID"
			report.Rejected++
			report.Entries = append(report.Entries, row)
			continue
		}
		ids[photo.ID] = photo.ID
		path, err := photoPath(root, photo.File)
		if err != nil {
			row.Reason = err.Error()
			report.Rejected++
			report.Entries = append(report.Entries, row)
			continue
		}
		data, err := boundedBatchFile(path, maxPhotoBytes)
		if err != nil || hash(data) != photo.SHA256 {
			row.Reason = "missing/oversized/altered source"
			report.Rejected++
			report.Entries = append(report.Entries, row)
			continue
		}
		if prior := sourceIDs[photo.SourceID]; prior != "" {
			if sourceHashes[photo.SourceID] != photo.SHA256 {
				row.Reason = "conflicting bytes for same NASA source ID"
				report.Rejected++
				report.Entries = append(report.Entries, row)
				continue
			}
			row.Status = "SKIPPED_DUPLICATE"
			row.DuplicateOf = prior
			row.Reason = "source ID already inventoried"
			report.Duplicates++
			report.Entries = append(report.Entries, row)
			continue
		}
		if prior := byteHashes[photo.SHA256]; prior != "" {
			row.Status = "SKIPPED_DUPLICATE"
			row.DuplicateOf = prior
			row.Reason = "exact source bytes repeated"
			sourceIDs[photo.SourceID] = prior
			sourceHashes[photo.SourceID] = photo.SHA256
			report.Duplicates++
			report.Entries = append(report.Entries, row)
			continue
		}
		if pixels+photo.Width*photo.Height > maxBatchPixels {
			row.Reason = "batch pixel budget exceeded"
			report.Rejected++
			report.Entries = append(report.Entries, row)
			continue
		}
		pixels += photo.Width * photo.Height
		r, err := decodeBatchPhoto(data, photo)
		if err != nil {
			row.Reason = err.Error()
			report.Rejected++
			report.Entries = append(report.Entries, row)
			continue
		}
		pix := fmt.Sprintf("%dx%d:%s", r.W, r.H, rgbDigest(r))
		if prior := pixelHashes[pix]; prior != "" {
			row.Status = "SKIPPED_DUPLICATE"
			row.DuplicateOf = prior
			row.Reason = "exact decoded pixel grid repeated"
			sourceIDs[photo.SourceID] = prior
			sourceHashes[photo.SourceID] = photo.SHA256
			report.Duplicates++
			report.Entries = append(report.Entries, row)
			continue
		}
		row, err = batchDecompose(photo, r, filepath.Join(out, photo.ID))
		if err != nil {
			row.Reason = err.Error()
			report.Rejected++
			report.Entries = append(report.Entries, row)
			continue
		}
		sourceIDs[photo.SourceID] = photo.ID
		sourceHashes[photo.SourceID] = photo.SHA256
		byteHashes[photo.SHA256] = photo.ID
		pixelHashes[pix] = photo.ID
		report.Decomposed++
		for _, b := range row.Bands {
			report.PixelBricks += b.BrickCount
		}
		report.Entries = append(report.Entries, row)
	}
	if report.Rejected == 0 {
		report.Status = "DIAGNOSTIC_ONLY"
	}
	_, err = writeBatchJSON(filepath.Join(out, "batch-report.json"), report)
	return report, err
}
