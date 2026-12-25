package main

import (
	"crypto/sha256"
	"encoding/json"
	"fmt"
	"math"
	"net/http"
	"os"
	"path/filepath"
	"time"
)

type groupScore struct {
	Count                   int
	SignedMedian, AbsMedian float64
}
type shadowScore struct {
	Illumination                    int
	Mix                             float64
	PredOccluded, UnknownVisibility groupScore
	Difference                      float64
}

func summarize(v []float64) groupScore {
	if len(v) == 0 {
		return groupScore{}
	}
	a := make([]float64, len(v))
	for k, x := range v {
		a[k] = math.Abs(x)
	}
	return groupScore{len(v), median(v), median(a)}
}
func shadowCompare(ss []sample, coords [][2]int, tr []int, j int, mix float64, w shadowCounts) shadowScore {
	hit := map[[2]int]bool{}
	for _, p := range w.Positive {
		hit[[2]int{p.X, p.Y}] = true
	}
	var yes, no []float64
	for k, s := range ss {
		r := math.Log(amplitude(s, tr, mix) * model(s.G, j, mix) / s.I[j])
		if hit[coords[k]] {
			yes = append(yes, r)
		} else {
			no = append(no, r)
		}
	}
	a, b := summarize(yes), summarize(no)
	return shadowScore{j + 1, mix, a, b, a.SignedMedian - b.SignedMedian}
}
func protocolGeometry(r *rangeReader, l layout, x0 int, wide bool) ([]sample, [][2]int, error) {
	get := r.plane
	if wide {
		get = r.widePlane
	}
	m, err := get(l, "NAN")
	if err != nil {
		return nil, nil, err
	}
	em, err := get(l, "EMI")
	if err != nil {
		return nil, nil, err
	}
	var inc, ph [7][]float64
	for i := 0; i < 7; i++ {
		inc[i], err = get(l, fmt.Sprintf("INC%d", i+1))
		if err != nil {
			return nil, nil, err
		}
		ph[i], err = get(l, fmt.Sprintf("PHA%d", i+1))
		if err != nil {
			return nil, nil, err
		}
	}
	var ss []sample
	var cs [][2]int
	for yy := 768; yy < 896; yy += 4 {
		for xx := x0; xx < x0+128; xx += 4 {
			k := (yy-768)/4*32 + (xx-x0)/4
			if wide {
				k = (yy-gy)/gs*nx + (xx-gx)/gs
			}
			g := geo{}
			for j := 0; j < 7; j++ {
				g.Inc[j] = inc[j][k]
				g.Phase[j] = ph[j][k]
				g.Em[j] = em[k]
			}
			if valid(g, m[k]) {
				ss = append(ss, sample{G: g})
				cs = append(cs, [2]int{xx, yy})
			}
		}
	}
	return ss, cs, nil
}
func readIOF(r *rangeReader, l layout, ss []sample, cs [][2]int, js []int, wide bool) error {
	get := r.plane
	if wide {
		get = r.widePlane
	}
	for _, j := range js {
		p, err := get(l, fmt.Sprintf("L1_800_iof_%d", j+1))
		if err != nil {
			return err
		}
		for k, c := range cs {
			i := (c[1]-768)/4*32 + (c[0]-640)/4
			if wide {
				i = (c[1]-gy)/gs*nx + (c[0]-gx)/gs
			}
			ss[k].I[j] = p[i]
		}
	}
	return nil
}
func filterSamples(ss []sample, cs [][2]int, train []int, checkIOF []int) ([]sample, [][2]int) {
	var out []sample
	var coords [][2]int
	for k, s := range ss {
		if rankRatio(s.G, train) < .02 {
			continue
		}
		ok := true
		for _, j := range checkIOF {
			if !finite(s.I[j]) || s.I[j] <= 0 {
				ok = false
			}
		}
		if ok {
			out = append(out, s)
			coords = append(coords, cs[k])
		}
	}
	return out, coords
}
func visibleCount(cs [][2]int, w shadowCounts) int {
	m := map[[2]int]bool{}
	for _, p := range w.Positive {
		m[[2]int{p.X, p.Y}] = true
	}
	n := 0
	for _, c := range cs {
		if m[c] {
			n++
		}
	}
	return n
}
func shadowValidation(dir string) error {
	data, err := os.ReadFile(filepath.Join(dir, "source.xml"))
	if err != nil {
		return err
	}
	l, err := parseLabel(data)
	if err != nil {
		return err
	}
	d, err := os.ReadFile(filepath.Join(dir, "shadow-geometry.json"))
	if err != nil {
		return err
	}
	var witness struct {
		HistoricalIllumination1, FreshSpatialIllumination1GeometryOnly, FreshSpatialIllumination7GeometryOnly shadowCounts
		GeometryLabelSHA256                                                                                   string
	}
	if err = json.Unmarshal(d, &witness); err != nil {
		return err
	}
	if witness.GeometryLabelSHA256 != l.labelHash || witness.FreshSpatialIllumination1GeometryOnly.ROI != [4]int{832, 768, 128, 128} || witness.FreshSpatialIllumination7GeometryOnly.ROI != [4]int{832, 768, 128, 128} {
		return fmt.Errorf("shadow witness provenance mismatch")
	}
	r := rangeReader{client: &http.Client{Timeout: 40 * time.Second, CheckRedirect: func(_ *http.Request, _ []*http.Request) error { return http.ErrUseLastResponse }}, url: base + product + ".img", dir: dir, consumed: 22741056}
	// Explicit spatial and illumination partition frozen before fresh I/F access.
	tr, held := []int{1, 2, 3, 4, 5}, []int{0, 6}
	ss, cs, err := protocolGeometry(&r, l, 832, true)
	if err != nil {
		return err
	}
	ss, cs = filterSamples(ss, cs, tr, nil)
	n1, n7 := visibleCount(cs, witness.FreshSpatialIllumination1GeometryOnly), visibleCount(cs, witness.FreshSpatialIllumination7GeometryOnly)
	if err = writeJSON(filepath.Join(dir, "shadow-fresh-partition.json"), map[string]any{"status": "PREDECLARED_DIAGNOSTIC_ONLY", "roi": []int{832, 768, 128, 128}, "train": tr, "holdout": held, "indices": "zero-based", "shadowGeometrySHA256": fmt.Sprintf("%x", sha256.Sum256(d)), "geometrySamples": len(ss), "predictedOccluded1": n1, "predictedOccluded7": n7, "minimumPositive": 20, "criterion": "positive signed-median residual difference >=0.10 both illuminations, UNKNOWN is heterogeneous and cannot establish unshadowed control", "geometryRanges": r.receipts}); err != nil {
		return err
	}
	if n1 < 20 || n7 < 20 {
		return fmt.Errorf("HOLD: geometry support %d and %d below threshold", n1, n7)
	}
	if err = readIOF(&r, l, ss, cs, tr, true); err != nil {
		return err
	}
	ss, cs = filterSamples(ss, cs, tr, tr)
	if len(ss) < 20 {
		return fmt.Errorf("HOLD: insufficient training")
	}
	mix, loss := fit(ss, tr)
	if err = writeJSON(filepath.Join(dir, "shadow-fresh-fit.json"), map[string]any{"mix": mix, "loss": loss, "trainCount": len(ss), "train": tr}); err != nil {
		return err
	}
	if err = readIOF(&r, l, ss, cs, held, true); err != nil {
		return err
	}
	ss, cs = filterSamples(ss, cs, tr, held)
	a := shadowCompare(ss, cs, tr, 0, mix, witness.FreshSpatialIllumination1GeometryOnly)
	b := shadowCompare(ss, cs, tr, 6, mix, witness.FreshSpatialIllumination7GeometryOnly)
	al := shadowCompare(ss, cs, tr, 0, 0, witness.FreshSpatialIllumination1GeometryOnly)
	bl := shadowCompare(ss, cs, tr, 6, 0, witness.FreshSpatialIllumination7GeometryOnly)
	// Historical holdout scoring from prior cached ranges only: cannot promote.
	htr := []int{2, 3, 4, 5, 6}
	hs, hc, err := protocolGeometry(&r, l, 640, false)
	if err != nil {
		return err
	}
	if err = readIOF(&r, l, hs, hc, htr, false); err != nil {
		return err
	}
	hs, hc = filterSamples(hs, hc, htr, htr)
	hm, _ := fit(hs, htr)
	if err = readIOF(&r, l, hs, hc, []int{0}, false); err != nil {
		return err
	}
	hs, hc = filterSamples(hs, hc, htr, []int{0})
	h := shadowCompare(hs, hc, htr, 0, hm, witness.HistoricalIllumination1)
	hl := shadowCompare(hs, hc, htr, 0, 0, witness.HistoricalIllumination1)
	criterion := a.Difference >= .10 && b.Difference >= .10 && a.PredOccluded.Count >= 20 && b.PredOccluded.Count >= 20 && a.UnknownVisibility.Count >= 20 && b.UnknownVisibility.Count >= 20
	result := map[string]any{"status": "HOLD", "reason": "positive local ray witnesses only; UNKNOWN not a clear control, missing farther occluders, surface triangulation and indirect illumination not validated", "freshCriterion": criterion, "historicalMixed": h, "historicalLambert": hl, "freshMixed": []shadowScore{a, b}, "freshLambert": []shadowScore{al, bl}, "ranges": r.receipts, "byteBudgetAccountingConservative": r.consumed}
	if err = writeJSON(filepath.Join(dir, "shadow-validation.json"), result); err != nil {
		return err
	}
	fmt.Printf("historical=%+v fresh1=%+v fresh7=%+v criterion=%v bytes<=%d\n", h, a, b, criterion, r.consumed)
	return nil
}
