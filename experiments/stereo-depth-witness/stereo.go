package stereo

import (
	"errors"
	"math"
)

// RectifiedPair is a narrow synthetic contract: both eyes have the same
// rectified intrinsics, horizontal baseline and known acquisition. Real
// CAHVOR cameras must first be undistorted and rectified from their labels.
type RectifiedPair struct {
	LeftID, RightID, Acquisition, Frame string
	FocalPixels, BaselineMeters         float64
	Width                               int
}

func (p RectifiedPair) Validate(trusted RectifiedPair) error {
	if p.LeftID == "" || p.RightID == "" || p.LeftID == p.RightID ||
		p.Acquisition == "" || p.Frame == "" || p.Width < 16 ||
		!(p.FocalPixels > 0) || !(p.BaselineMeters > 0) ||
		math.IsInf(p.FocalPixels, 0) || math.IsInf(p.BaselineMeters, 0) {
		return errors.New("invalid rectified calibration")
	}
	// Bind scale and pair identity to independently verified provenance.
	// Pixel disparity alone cannot verify metric camera baseline or focal length.
	if p != trusted {
		return errors.New("untrusted pair or calibration")
	}
	return nil
}

// Estimate uses exact 5-pixel textured patches and positive integer
// disparities. Conservative synthetic-only confidence: one unique exact
// match, and the reverse search must return to the same pixel. Missing,
// ambiguous, or occluded points produce no metric depth.
func Estimate(p, trusted RectifiedPair, left, right []uint8, x int, maxDisparity int) (float64, bool) {
	if p.Validate(trusted) != nil || len(left) != p.Width || len(right) != p.Width ||
		maxDisparity <= 0 || maxDisparity >= p.Width {
		return 0, false
	}
	rx, ok := match(left, right, x, -1, maxDisparity)
	if !ok {
		return 0, false
	}
	lx, ok := match(right, left, rx, +1, maxDisparity)
	if !ok || lx != x {
		return 0, false
	}
	d := x - rx
	if d <= 0 {
		return 0, false
	}
	depth := p.FocalPixels * p.BaselineMeters / float64(d)
	return depth, depth > 0 && !math.IsInf(depth, 0)
}

func match(a, b []uint8, x, direction, maximum int) (int, bool) {
	const radius = 2
	if x < radius || x >= len(a)-radius {
		return 0, false
	}
	best, count := 0, 0
	for d := 1; d <= maximum; d++ {
		y := x + direction*d
		if y < radius || y >= len(b)-radius {
			continue
		}
		same := true
		for k := -radius; k <= radius; k++ {
			if a[x+k] != b[y+k] {
				same = false
				break
			}
		}
		if same {
			best, count = y, count+1
		}
	}
	return best, count == 1
}
