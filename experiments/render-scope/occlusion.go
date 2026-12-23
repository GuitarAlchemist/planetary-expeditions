package main

import (
	"image"
	"strings"
)

// OcclusionWitness isolates an independently toggleable opaque object from an
// effect. The before/after pair keeps the object; the unoccluded pair removes it.
// OccludedDiagnostic uses the same effect mask with the object present.
type OcclusionWitness struct {
	Unoccluded           Capture `json:"unoccluded"`
	UnoccludedDiagnostic Capture `json:"unoccluded_diagnostic"`
	OccludedDiagnostic   Capture `json:"occluded_diagnostic"`
	MinimumOverlap       int     `json:"minimum_overlap_pixels"`
}

type OcclusionResult struct {
	MinimumOverlap       int `json:"minimum_overlap_pixels"`
	UnoccludedMask       int `json:"unoccluded_mask_pixels"`
	Overlap              int `json:"overlap_pixels"`
	ProbeInside          int `json:"probe_inside_changed_rgb_pixels"`
	ProbeOutsideMismatch int `json:"probe_outside_mismatch_pixels"`
	BeautyOutsideMask    int `json:"beauty_outside_mask_pixels"`
}

func compareOcclusion(root string, c Check) Result {
	r := Result{ID: c.ID, Kind: c.Kind, Status: "NOT_MEASURED"}
	missing := func(reason string) Result { r.Reason = reason; return r }
	w := c.Occlusion
	if w == nil || w.MinimumOverlap < 1 || c.Diagnostic != nil {
		return missing("missing independent occlusion witness")
	}
	r.Occlusion = &OcclusionResult{MinimumOverlap: w.MinimumOverlap}
	captures := []Capture{c.Before, c.After, w.Unoccluded, w.UnoccludedDiagnostic, w.OccludedDiagnostic}
	// All five runs must share fixed conditions except the declared toggles.
	var images [5]*image.NRGBA
	for i, capture := range captures {
		if strings.TrimSpace(capture.Context) == "" || capture.Context != c.Before.Context || strings.TrimSpace(capture.RunID) == "" {
			return missing("incompatible capture context or missing run identity")
		}
		for j := 0; j < i; j++ {
			if capture.RunID == captures[j].RunID || samePath(capture.Path, captures[j].Path) {
				return missing("occlusion requires five distinct captures")
			}
		}
		img, err := load(root, capture)
		if err != nil {
			return missing(err.Error())
		}
		if i > 0 && img.Bounds() != images[0].Bounds() {
			return missing("capture dimensions differ")
		}
		if img.Bounds().Dx()*img.Bounds().Dy() > 8_388_608 {
			return missing("occlusion capture exceeds 4K pixel budget")
		}
		images[i] = img
	}
	if strings.EqualFold(w.UnoccludedDiagnostic.SHA256, w.Unoccluded.SHA256) {
		return missing("unoccluded diagnostic has no effect")
	}
	// Each retained image has a 4K pixel bound; only five are retained.
	r.Total = images[0].Bounds().Dx() * images[0].Bounds().Dy()
	for i := 0; i < len(images[0].Pix); i += 4 {
		before, after, bare, bareProbe, occludedProbe := images[0].Pix, images[1].Pix, images[2].Pix, images[3].Pix, images[4].Pix
		object := !sameRGB(before, bare, i)
		eligible := !sameRGB(bare, bareProbe, i)
		beauty := !sameRGB(before, after, i)
		probed := !sameRGB(before, occludedProbe, i)
		if eligible {
			r.Occlusion.UnoccludedMask++
		}
		if beauty {
			r.Changed++
		}
		if object {
			r.Mask++
			if eligible {
				r.Occlusion.Overlap++
			}
			if beauty {
				r.Inside++
			}
			if probed {
				r.Occlusion.ProbeInside++
			}
		} else {
			if beauty {
				r.Outside++
				if !eligible {
					r.Occlusion.BeautyOutsideMask++
				}
			}
			if !sameRGB(bareProbe, occludedProbe, i) {
				r.Occlusion.ProbeOutsideMismatch++
			}
		}
	}
	if r.Mask == 0 || r.Mask == r.Total || r.Occlusion.UnoccludedMask == 0 || r.Occlusion.UnoccludedMask == r.Total || r.Occlusion.Overlap < w.MinimumOverlap {
		return missing("no sufficient independent overlap between object and effect")
	}
	if r.Inside > 0 || r.Occlusion.ProbeInside > 0 || r.Occlusion.ProbeOutsideMismatch > 0 || r.Occlusion.BeautyOutsideMask > 0 {
		r.Status = "FAIL"
		return r
	}
	if r.Outside == 0 {
		return missing("effect entirely hidden or absent; no visible positive control")
	}
	r.Status = "PASS"
	return r
}
