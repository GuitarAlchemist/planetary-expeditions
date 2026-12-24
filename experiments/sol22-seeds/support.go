package main

import (
	"fmt"
	"math"
	"slices"
)

func quantile(v []float64, q float64) float64 {
	if len(v) == 0 {
		return math.NaN()
	}
	s := slices.Clone(v)
	slices.Sort(s)
	return s[int(math.Round(q*float64(len(s)-1)))]
}

type Reprojection struct {
	Points   int     `json:"points"`
	MedianPx float64 `json:"median_px"`
	P95Px    float64 `json:"p95_px"`
	MaxPx    float64 `json:"max_px"`
	MeanDx   float64 `json:"mean_dx_px"`
	MeanDy   float64 `json:"mean_dy_px"`
}

// reproject sends every valid point back to the image and compares with the
// zero-based pixel it was stored at. It tests frame and grid, not accuracy.
func reproject(c *Cloud) Reprojection {
	var r Reprojection
	var e []float64
	for i, ok := range c.OK {
		if !ok {
			continue
		}
		x, y := c.Left.project(c.P[i])
		dx, dy := x-float64(i%c.W), y-float64(i/c.W)
		r.MeanDx += dx
		r.MeanDy += dy
		e = append(e, math.Hypot(dx, dy))
	}
	n := float64(len(e))
	r.Points, r.MeanDx, r.MeanDy = len(e), r.MeanDx/n, r.MeanDy/n
	r.MedianPx, r.P95Px, r.MaxPx = quantile(e, .5), quantile(e, .95), quantile(e, 1)
	return r
}

func checkReprojection(r Reprojection, expectedPoints int) error {
	if expectedPoints <= 0 || r.Points != expectedPoints {
		return fmt.Errorf("unexpected reprojection point count %d, expected %d", r.Points, expectedPoints)
	}
	for _, v := range []float64{r.MedianPx, r.P95Px, r.MaxPx, r.MeanDx, r.MeanDy} {
		if math.IsNaN(v) || math.IsInf(v, 0) {
			return fmt.Errorf("non-finite reprojection residual")
		}
	}
	if r.MedianPx < 0 || r.P95Px < r.MedianPx || r.MaxPx < r.P95Px || r.MaxPx > .01 {
		return fmt.Errorf("reprojection outside pinned frame tolerance: %+v", r)
	}
	return nil
}

// Spacing describes samples in one distance band. "Across" is at right angles
// to the line of sight, "along" is on it. Values in millimetres.
type Spacing struct {
	RangeM        [2]float64 `json:"range_m"`
	Points        int        `json:"points"`
	AcrossMM      float64    `json:"across_column_step_median_mm"`
	RowAcrossMM   float64    `json:"across_row_step_median_mm"`
	ColumnAlongMM [2]float64 `json:"along_column_step_median_p90_mm"`
	RowAlongMM    [2]float64 `json:"along_row_step_median_p90_mm"`
	RangeNoiseMM  [2]float64 `json:"estimated_range_noise_mm_for_0.1_and_0.3_px_disparity"`
	LagResidualMM [5]float64 `json:"range_second_difference_mm_at_1_4_8_16_32_px"`
}

var rangeEdges = []float64{14, 16, 18, 20, 24, 28, 33}
var lags = [5]int{1, 4, 8, 16, 32}

// rangeNoise is the usual stereo estimate R^2 / (f B) * disparity error.
func rangeNoise(c *Cloud, rangeM, disparityPx float64) float64 {
	f, _ := c.Left.focal()
	b := c.Right.C.sub(c.Left.C)
	b = b.sub(c.Left.A.mul(b.dot(c.Left.A))) // only the part across the view helps
	return rangeM * rangeM / (f * b.norm()) * disparityPx
}

func spacing(c *Cloud) (out []Spacing) {
	dist := make([]float64, len(c.P))
	for i, p := range c.P {
		dist[i] = p.sub(c.Left.C).norm()
	}
	for b := 0; b+1 < len(rangeEdges); b++ {
		s := Spacing{RangeM: [2]float64{rangeEdges[b], rangeEdges[b+1]}}
		var step [2][2][]float64 // column or row neighbour; across or along
		var bend [5][]float64
		for i, ok := range c.OK {
			if !ok || dist[i] < s.RangeM[0] || dist[i] >= s.RangeM[1] {
				continue
			}
			s.Points++
			sight := c.P[i].sub(c.Left.C).mul(1 / dist[i])
			for k, j := range [2]int{i + 1, i + c.W} {
				if (k == 0 && i%c.W == c.W-1) || j >= len(c.P) || !c.OK[j] {
					continue
				}
				d := c.P[j].sub(c.P[i])
				along := d.dot(sight)
				step[k][0] = append(step[k][0], 1000*d.sub(sight.mul(along)).norm())
				step[k][1] = append(step[k][1], 1000*math.Abs(along))
			}
			for k, l := range lags {
				if x := i % c.W; x >= l && x+l < c.W && c.OK[i-l] && c.OK[i+l] {
					bend[k] = append(bend[k], 1000*math.Abs(dist[i-l]-2*dist[i]+dist[i+l])/math.Sqrt(6))
				}
			}
		}
		if s.Points == 0 {
			continue
		}
		s.AcrossMM, s.RowAcrossMM = quantile(step[0][0], .5), quantile(step[1][0], .5)
		s.ColumnAlongMM = [2]float64{quantile(step[0][1], .5), quantile(step[0][1], .9)}
		s.RowAlongMM = [2]float64{quantile(step[1][1], .5), quantile(step[1][1], .9)}
		mid := (s.RangeM[0] + s.RangeM[1]) / 2
		s.RangeNoiseMM = [2]float64{1000 * rangeNoise(c, mid, .1), 1000 * rangeNoise(c, mid, .3)}
		for k := range lags {
			s.LagResidualMM[k] = quantile(bend[k], .5)
		}
		out = append(out, s)
	}
	return
}
