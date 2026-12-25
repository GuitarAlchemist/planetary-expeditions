package main

import (
	"crypto/sha256"
	"encoding/binary"
	"fmt"
	"math"
	"net/http"
	"os"
	"path/filepath"
	"sort"
	"time"
)

const gx, gy, gw, gh = 512, 640, 512, 384
const gs = 2
const nx, ny = gw / gs, gh / gs

type vec [3]float64

func dot(a, b vec) float64 { return a[0]*b[0] + a[1]*b[1] + a[2]*b[2] }
func norm(a vec) float64   { return math.Sqrt(dot(a, a)) }
func sub(a, b vec) vec     { return vec{a[0] - b[0], a[1] - b[1], a[2] - b[2]} }
func cross(a, b vec) vec {
	return vec{a[1]*b[2] - a[2]*b[1], a[2]*b[0] - a[0]*b[2], a[0]*b[1] - a[1]*b[0]}
}
func scale(a vec, s float64) vec { return vec{a[0] * s, a[1] * s, a[2] * s} }
func vectorFinite(a vec) bool    { return finite(a[0]) && finite(a[1]) && finite(a[2]) }
func (r *rangeReader) widePlane(l layout, name string) ([]float64, error) {
	b, err := l.band(name)
	if err != nil {
		return nil, err
	}
	start := int64(offset + (b*width*height+gy*width+gx)*4)
	end := start + int64(((gh-1)*width+gw)*4) - 1
	size := end - start + 1
	if size > budget-r.consumed {
		return nil, fmt.Errorf("range exceeds budget")
	}
	path := filepath.Join(r.dir, fmt.Sprintf("geometry-band-%03d.bin", b+1))
	data, err := os.ReadFile(path)
	if os.IsNotExist(err) {
		data, err = boundedRange(r.client, r.url, start, end, fileSize, budget-r.consumed)
		if err != nil {
			return nil, err
		}
		if err = os.WriteFile(path, data, 0600); err != nil {
			return nil, err
		}
	}
	if err != nil {
		return nil, err
	}
	if int64(len(data)) != size {
		return nil, fmt.Errorf("wrong range length")
	}
	r.consumed += size
	r.receipts = append(r.receipts, receipt{name, b + 1, l.ids[b], start, end, fmt.Sprintf("%x", sha256.Sum256(data))})
	out := make([]float64, 0, nx*ny)
	for yy := 0; yy < gh; yy += gs {
		for xx := 0; xx < gw; xx += gs {
			k := (yy*width + xx) * 4
			out = append(out, float64(math.Float32frombits(binary.BigEndian.Uint32(data[k:k+4]))))
		}
	}
	return out, nil
}
func solve3(A [3][3]float64, b vec) (vec, bool) {
	for i := 0; i < 3; i++ {
		p := i
		for j := i + 1; j < 3; j++ {
			if math.Abs(A[j][i]) > math.Abs(A[p][i]) {
				p = j
			}
		}
		if math.Abs(A[p][i]) < 1e-9 {
			return vec{}, false
		}
		A[i], A[p] = A[p], A[i]
		b[i], b[p] = b[p], b[i]
		q := A[i][i]
		for k := i; k < 3; k++ {
			A[i][k] /= q
		}
		b[i] /= q
		for j := 0; j < 3; j++ {
			if j == i {
				continue
			}
			q = A[j][i]
			for k := i; k < 3; k++ {
				A[j][k] -= q * A[i][k]
			}
			b[j] -= q * b[i]
		}
	}
	return b, vectorFinite(b)
}

type point struct {
	P, N  vec
	Inc   float64
	Valid bool
}

func fitSun(ps []point) (vec, bool) {
	var A [3][3]float64
	var b vec
	for _, p := range ps {
		if !p.Valid {
			continue
		}
		for i := 0; i < 3; i++ {
			b[i] += p.N[i] * cosd(p.Inc)
			for j := 0; j < 3; j++ {
				A[i][j] += p.N[i] * p.N[j]
			}
		}
	}
	return solve3(A, b)
}
func q(v []float64, p float64) float64 {
	if len(v) == 0 {
		return -1
	}
	vv := append([]float64(nil), v...)
	sort.Float64s(vv)
	return vv[int(float64(len(vv)-1)*p)]
}
func inspectGeometry(dir string) error {
	labelData, err := os.ReadFile(filepath.Join(dir, "source.xml"))
	if err != nil {
		return err
	}
	l, err := parseLabel(labelData)
	if err != nil {
		return err
	}
	r := rangeReader{client: &http.Client{Timeout: 40 * time.Second, CheckRedirect: func(_ *http.Request, _ []*http.Request) error { return http.ErrUseLastResponse }}, url: base + product + ".img", dir: dir}
	names := []string{"NAN", "XYZ1", "XYZ2", "XYZ3", "UVS1", "UVS2", "UVS3", "INC1", "INC7"}
	v := map[string][]float64{}
	for _, n := range names {
		p, e := r.widePlane(l, n)
		if e != nil {
			return e
		}
		v[n] = p
	}
	ps := make([]point, nx*ny)
	var lengths, edges, dots []float64
	var fit, test []point
	var nmin = vec{1e9, 1e9, 1e9}
	var nmax = vec{-1e9, -1e9, -1e9}
	var pmin = vec{1e9, 1e9, 1e9}
	var pmax = vec{-1e9, -1e9, -1e9}
	var validN int
	for k := range ps {
		p := vec{v["XYZ1"][k], v["XYZ2"][k], v["XYZ3"][k]}
		n := vec{v["UVS1"][k], v["UVS2"][k], v["UVS3"][k]}
		a := v["INC1"][k]
		if v["NAN"][k] != 0 || !vectorFinite(p) || !vectorFinite(n) || norm(p) == 0 || !finite(a) || a <= 0 || a > 180 || norm(n) < .9 || norm(n) > 1.1 {
			continue
		}
		validN++
		lengths = append(lengths, norm(n))
		for j := 0; j < 3; j++ {
			nmin[j] = math.Min(nmin[j], n[j])
			nmax[j] = math.Max(nmax[j], n[j])
			pmin[j] = math.Min(pmin[j], p[j])
			pmax[j] = math.Max(pmax[j], p[j])
		}
		ps[k] = point{p, n, a, true}
		if k%nx < nx/2 {
			fit = append(fit, ps[k])
		} else {
			test = append(test, ps[k])
		}
	}
	for k, p := range ps {
		if !p.Valid || k%nx == nx-1 || k/nx == ny-1 {
			continue
		}
		a, b := ps[k+1], ps[k+nx]
		if !a.Valid || !b.Valid {
			continue
		}
		u, w := sub(a.P, p.P), sub(b.P, p.P)
		edges = append(edges, norm(u), norm(w))
		c := cross(u, w)
		if norm(c) > 1e-12 {
			dots = append(dots, math.Abs(dot(scale(c, 1/norm(c)), p.N)))
		}
	}
	s, ok := fitSun(fit)
	var errors []float64
	for _, p := range test {
		errors = append(errors, math.Abs(dot(s, p.N)-cosd(p.Inc)))
	}
	if !ok || math.Abs(norm(s)-1) > .01 || q(errors, .95) > .001 {
		return fmt.Errorf("HOLD: unreliable solar vector")
	}
	ft, ct := triangles(ps, 1, .025), triangles(ps, 2, .040)
	historical := shadowRegion(ps, scale(s, 1/norm(s)), 640, 768, ft, ct)
	fresh := shadowRegion(ps, scale(s, 1/norm(s)), 832, 768, ft, ct)
	ps7 := append([]point(nil), ps...)
	fit7, test7 := []point{}, []point{}
	for k := range ps7 {
		a := v["INC7"][k]
		ps7[k].Inc = a
		if !finite(a) || a <= 0 || a > 180 {
			ps7[k].Valid = false
		}
		if ps7[k].Valid {
			if k%nx < nx/2 {
				fit7 = append(fit7, ps7[k])
			} else {
				test7 = append(test7, ps7[k])
			}
		}
	}
	s7, ok7 := fitSun(fit7)
	e7 := []float64{}
	for _, p := range test7 {
		e7 = append(e7, math.Abs(dot(s7, p.N)-cosd(p.Inc)))
	}
	if !ok7 || math.Abs(norm(s7)-1) > .01 || q(e7, .95) > .001 {
		return fmt.Errorf("HOLD: illumination7 solar vector unreliable")
	}
	fresh7 := shadowRegion(ps7, scale(s7, 1/norm(s7)), 832, 768, ft, ct)
	if err = writeJSON(filepath.Join(dir, "shadow-geometry.json"), map[string]any{"status": "DIAGNOSTIC_ONLY", "historicalIllumination1": historical, "freshSpatialIllumination1GeometryOnly": fresh, "freshSpatialIllumination7GeometryOnly": fresh7, "illumination7CosErrorP95": q(e7, .95), "minPositive": 20, "negative": "UNKNOWN not illuminated", "geometryLabelSHA256": l.labelHash}); err != nil {
		return err
	}
	fmt.Printf("shadow historical %d/%d fresh %d/%d ft=%d ct=%d\n", len(historical.Positive), historical.Admissible, len(fresh.Positive), fresh.Admissible, len(ft), len(ct))
	fmt.Printf("fresh illumination7 %d/%d solar direction %v p95 cos error %g\n", len(fresh7.Positive), fresh7.Admissible, s7, q(e7, .95))
	result := map[string]any{"status": "GEOMETRY_INSPECTION", "expandedROI": []int{gx, gy, gw, gh}, "stride": gs, "valid": validN, "total": len(ps), "normalRange": []vec{nmin, nmax}, "xyzRange": []vec{pmin, pmax}, "normalLengthMedian": q(lengths, .5), "edgeMedianM": q(edges, .5), "edgeP95M": q(edges, .95), "normalMeshAbsDotMedian": q(dots, .5), "sunFit": s, "sunNorm": norm(s), "sunSolve": ok, "sunHoldoutCosErrorMedian": q(errors, .5), "sunHoldoutCosErrorP95": q(errors, .95), "fitPoints": len(fit), "testPoints": len(test), "bytes": r.consumed, "ranges": r.receipts, "labelSHA256": l.labelHash}
	if err = writeJSON(filepath.Join(dir, "geometry-inspection.json"), result); err != nil {
		return err
	}
	fmt.Printf("valid %d/%d sun %+v norm %.5f holdout cos error median %.5f p95 %.5f edge %.5f p95 %.5f normal-mesh dot %.5f bytes %d\n", validN, len(ps), s, norm(s), q(errors, .5), q(errors, .95), q(edges, .5), q(edges, .95), q(dots, .5), r.consumed)
	return nil
}
