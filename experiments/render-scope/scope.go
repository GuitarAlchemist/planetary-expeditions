// Package main contains the command-line adapter and the deterministic image comparison.
// It does not render an image, choose a reference, or turn a visual opinion into a proof.
package main

import (
	"bytes"
	"crypto/sha256"
	"encoding/hex"
	"fmt"
	"image"
	"image/color"
	"image/png"
	"io"
	"os"
	"path/filepath"
	"strings"
)

const schema = "planetary.render-scope.v1"
const maxPixels = 33_554_432 // 8K; bound each decode before allocation

// Context identifies the conditions that must stay fixed (scene, camera, Sun,
// resolution, raster settings, and comparator version). A revision is separate.
type Capture struct {
	Path    string `json:"path"`
	SHA256  string `json:"sha256"`
	Context string `json:"context"`
	RunID   string `json:"run_id"`
}
type Check struct {
	ID         string            `json:"id"`
	Kind       string            `json:"kind"` // exact, masked, occlusion, or observed (advisory)
	Before     Capture           `json:"before"`
	After      Capture           `json:"after"`
	Diagnostic *Capture          `json:"diagnostic,omitempty"`
	Occlusion  *OcclusionWitness `json:"occlusion,omitempty"`
}
type Plan struct {
	Schema      string   `json:"schema"`
	Checks      []Check  `json:"checks"`
	RequiredIDs []string `json:"required_ids"`
}
type Result struct {
	ID        string           `json:"id"`
	Kind      string           `json:"kind"`
	Status    string           `json:"status"`
	Reason    string           `json:"reason,omitempty"`
	Total     int              `json:"total_pixels"`
	Changed   int              `json:"changed_rgb_pixels"`
	Mask      int              `json:"mask_pixels"`
	Inside    int              `json:"inside_changed_rgb_pixels"`
	Outside   int              `json:"outside_changed_rgb_pixels"`
	Occlusion *OcclusionResult `json:"occlusion,omitempty"`
}
type Report struct {
	Schema     string   `json:"schema"`
	Status     string   `json:"status"`
	Reason     string   `json:"reason,omitempty"`
	Checks     []Result `json:"checks"`
	PlanSHA256 string   `json:"plan_sha256,omitempty"`
}

// Compare checks the declared evidence, not file timestamps or inferred camera identity.
// FAIL has priority over missing evidence; an advisory check never approves a required one.
func Compare(root string, p Plan) Report {
	r := Report{Schema: schema, Status: "NOT_MEASURED", Checks: []Result{}}
	if p.Schema != schema || len(p.Checks) == 0 {
		r.Reason = "missing or unsupported plan"
		return r
	}
	ids := map[string]bool{}
	required := map[string]bool{}
	for _, c := range p.Checks {
		if c.ID == "" || ids[c.ID] {
			r.Reason = "missing or duplicate check ID"
			return r
		}
		ids[c.ID] = true
		switch c.Kind {
		case "exact", "masked", "occlusion":
			required[c.ID] = true
		case "observed":
		default:
			r.Reason = "unknown check kind"
			return r
		}
	}
	if len(required) == 0 || len(p.RequiredIDs) == 0 {
		r.Reason = "no required check"
		return r
	}
	r.Status = "PASS"
	expected := map[string]bool{}
	for _, id := range p.RequiredIDs {
		if id == "" || expected[id] {
			r.Status = "NOT_MEASURED"
			r.Reason = "invalid required ID list"
		}
		expected[id] = true
		if !required[id] {
			r.Status = "NOT_MEASURED"
			r.Reason = "required check missing or advisory: " + id
		}
	}
	if len(expected) != len(required) {
		r.Status = "NOT_MEASURED"
		r.Reason = "required check set differs from plan"
	}
	for _, c := range p.Checks {
		result := compareOne(root, c)
		r.Checks = append(r.Checks, result)
		if c.Kind == "observed" {
			continue
		}
		if result.Status == "FAIL" {
			r.Status = "FAIL"
		} else if result.Status == "NOT_MEASURED" && r.Status != "FAIL" {
			r.Status = "NOT_MEASURED"
		}
	}
	return r
}

func compareOne(root string, c Check) Result {
	if c.Kind == "occlusion" {
		return compareOcclusion(root, c)
	}
	result := Result{ID: c.ID, Kind: c.Kind, Status: "NOT_MEASURED"}
	missing := func(message string) Result { result.Reason = message; return result }
	if strings.TrimSpace(c.Before.Context) == "" || c.Before.Context != c.After.Context {
		return missing("incompatible capture context")
	}
	if strings.TrimSpace(c.Before.RunID) == "" || strings.TrimSpace(c.After.RunID) == "" || c.Before.RunID == c.After.RunID || samePath(c.Before.Path, c.After.Path) {
		return missing("captures must identify distinct runs and paths")
	}
	if c.Kind == "masked" && (c.Diagnostic == nil || c.Diagnostic.Context != c.Before.Context) {
		return missing("missing or incompatible diagnostic context")
	}
	if c.Kind == "masked" && (strings.TrimSpace(c.Diagnostic.RunID) == "" || c.Diagnostic.RunID == c.Before.RunID || c.Diagnostic.RunID == c.After.RunID || samePath(c.Diagnostic.Path, c.After.Path) || strings.EqualFold(c.Diagnostic.SHA256, c.After.SHA256)) {
		return missing("diagnostic must not reuse candidate evidence")
	}
	a, err := load(root, c.Before)
	if err != nil {
		return missing(err.Error())
	}
	b, err := load(root, c.After)
	if err != nil {
		return missing(err.Error())
	}
	if a.Bounds() != b.Bounds() {
		return missing("capture dimensions differ")
	}
	var mask *image.NRGBA
	if c.Kind == "masked" {
		mask, err = load(root, *c.Diagnostic)
		if err != nil {
			return missing(err.Error())
		}
		if mask.Bounds() != a.Bounds() {
			return missing("diagnostic dimensions differ")
		}
	}
	result.Total = a.Bounds().Dx() * a.Bounds().Dy()
	for i := 0; i < len(a.Pix); i += 4 {
		changed := !sameRGB(a.Pix, b.Pix, i)
		if changed {
			result.Changed++
		}
		if mask != nil {
			member := !sameRGB(a.Pix, mask.Pix, i)
			if member {
				result.Mask++
				if changed {
					result.Inside++
				}
			} else if changed {
				result.Outside++
			}
		}
	}
	switch c.Kind {
	case "exact":
		if result.Changed != 0 {
			result.Status = "FAIL"
		} else {
			result.Status = "PASS"
		}
	case "masked":
		if result.Mask == 0 || result.Mask == result.Total {
			return missing("degenerate diagnostic mask")
		}
		if result.Outside != 0 {
			result.Status = "FAIL"
		} else if result.Inside == 0 {
			return missing("candidate has no measured effect")
		} else {
			result.Status = "PASS"
		}
	case "observed":
		result.Status = "OBSERVED"
	}
	return result
}
func samePath(a, b string) bool       { return strings.EqualFold(filepath.Clean(a), filepath.Clean(b)) }
func sameRGB(a, b []byte, i int) bool { return a[i] == b[i] && a[i+1] == b[i+1] && a[i+2] == b[i+2] }

// Read a manifest-relative, hash-pinned image snapshot. No comparator may reopen different bytes.
func readPinned(root string, c Capture) ([]byte, error) {
	if c.Path == "" || !filepath.IsLocal(c.Path) {
		return nil, fmt.Errorf("capture path must be relative: %q", c.Path)
	}
	base, err := filepath.EvalSymlinks(root)
	if err != nil {
		return nil, err
	}
	path, err := filepath.EvalSymlinks(filepath.Join(base, c.Path))
	if err != nil {
		return nil, err
	}
	rel, err := filepath.Rel(base, path)
	if err != nil || !filepath.IsLocal(rel) {
		return nil, fmt.Errorf("capture resolves outside plan folder")
	}
	f, err := os.Open(path)
	if err != nil {
		return nil, err
	}
	defer f.Close()
	info, err := f.Stat()
	if err != nil {
		return nil, err
	}
	if !info.Mode().IsRegular() || info.Size() > 64<<20 {
		return nil, fmt.Errorf("invalid capture file size or type")
	}
	raw, err := io.ReadAll(io.LimitReader(f, (64<<20)+1))
	if err != nil {
		return nil, err
	}
	if len(raw) > 64<<20 {
		return nil, fmt.Errorf("capture exceeds 64 MiB")
	}
	hash := sha256.Sum256(raw)
	if !strings.EqualFold(hex.EncodeToString(hash[:]), c.SHA256) {
		return nil, fmt.Errorf("SHA-256 mismatch: %s", c.Path)
	}
	return raw, nil
}

// The exact-scope comparator accepts only the renderer's opaque 8-bit PNGs.
func load(root string, c Capture) (*image.NRGBA, error) {
	raw, err := readPinned(root, c)
	if err != nil {
		return nil, err
	}
	// The renderer writes opaque 8-bit PNGs. Do not silently round 16-bit samples.
	if len(raw) < 25 || raw[24] != 8 {
		return nil, fmt.Errorf("expected 8-bit PNG samples")
	}
	cfg, err := png.DecodeConfig(bytes.NewReader(raw))
	if err != nil {
		return nil, err
	}
	if cfg.Width <= 0 || cfg.Height <= 0 || int64(cfg.Width)*int64(cfg.Height) > maxPixels {
		return nil, fmt.Errorf("capture dimensions outside limit")
	}
	img, err := png.Decode(bytes.NewReader(raw))
	if err != nil {
		return nil, err
	}
	out := image.NewNRGBA(image.Rect(0, 0, cfg.Width, cfg.Height))
	bounds := img.Bounds()
	for y := 0; y < cfg.Height; y++ {
		for x := 0; x < cfg.Width; x++ {
			pixel := color.NRGBAModel.Convert(img.At(bounds.Min.X+x, bounds.Min.Y+y)).(color.NRGBA)
			if pixel.A != 255 {
				return nil, fmt.Errorf("nonopaque capture: %s", c.Path)
			}
			out.SetNRGBA(x, y, pixel)
		}
	}
	return out, nil
}
