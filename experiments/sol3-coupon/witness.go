package main

import (
	"encoding/binary"
	"encoding/json"
	"errors"
	"math"
	"os"
	"path/filepath"
	"sort"
)

// A second opinion on the drawn meshes, from the raw stereo points and the
// camera model in the photo's label. It shares no code, and no transform of the
// points, with the app. It can show that a mesh adds or loses surface relative
// to those points. It cannot show that the points themselves are right.
const (
	pointsSHA  = "9afd46758947046b88314872a9cff94dbdc0f523466ac18441515ad777166312"
	pw, ph     = 1648, 1200
	pointsHead = 39552
	near       = 0.002 // metres
)

var camC = vec{0.934931, 0.501151, -1.94014} // same label, metres

func (a vec) sub(b vec) vec     { return vec{a[0] - b[0], a[1] - b[1], a[2] - b[2]} }
func (a vec) add(b vec) vec     { return vec{a[0] + b[0], a[1] + b[1], a[2] + b[2]} }
func (a vec) mul(k float64) vec { return vec{a[0] * k, a[1] * k, a[2] * k} }
func (a vec) len() float64      { return math.Sqrt(a.dot(a)) }
func (a vec) unit() vec         { return a.mul(1 / a.len()) }
func (a vec) cross(b vec) vec {
	return vec{a[1]*b[2] - a[2]*b[1], a[2]*b[0] - a[0]*b[2], a[0]*b[1] - a[1]*b[0]}
}
func angle(a, b vec) float64 { return math.Acos(max(-1, min(1, a.dot(b)))) * 180 / math.Pi }

// cloud holds the raw points as seen from the camera, by pixel.
type cloud struct {
	at []vec
	ok []bool
}

func readCloud(b []byte) cloud {
	c := cloud{make([]vec, pw*ph), make([]bool, pw*ph)}
	for i := range c.at {
		var p vec
		for k := range 3 {
			p[k] = float64(math.Float32frombits(binary.BigEndian.Uint32(b[pointsHead+4*(k*pw*ph+i):])))
		}
		if p != (vec{}) {
			c.at[i], c.ok[i] = p.sub(camC), true
		}
	}
	return c
}

// facing fits a plane to the points around a pixel, as distance along the line
// of sight over the two directions across it. Seen surfaces never fold there,
// however steep they are.
func (c cloud) facing(x, y int) (vec, bool) {
	if x < 2 || y < 2 || x >= pw-2 || y >= ph-2 || !c.ok[y*pw+x] {
		return vec{}, false
	}
	here := c.at[y*pw+x]
	s := here.unit()
	e := s.cross(vec{0, 0, 1}).unit()
	f := s.cross(e)
	var m [3][4]float64
	n := 0
	for v := y - 2; v <= y+2; v++ {
		for u := x - 2; u <= x+2; u++ {
			d := c.at[v*pw+u].sub(here)
			if !c.ok[v*pw+u] || d.len() > 0.010 {
				continue
			}
			n++
			row := [4]float64{d.dot(e), d.dot(f), 1, d.dot(s)}
			for i := range 3 {
				for j := range 4 {
					m[i][j] += row[i] * row[j]
				}
			}
		}
	}
	if n < 20 {
		return vec{}, false
	}
	for i := range 3 { // Gauss-Jordan; the normal matrix needs no pivoting
		for j := range 3 {
			if j != i {
				k := m[j][i] / m[i][i]
				for l := range 4 {
					m[j][l] -= k * m[i][l]
				}
			}
		}
	}
	return e.mul(m[0][3] / m[0][0]).add(f.mul(m[1][3] / m[1][1])).sub(s).unit(), true
}

// place says where a drawn spot lies against what the camera measured there:
// "on" a measured point, "hidden" behind the measured surface, "between" two
// measured surfaces or in front of one, or "blank" where nothing was measured.
func (c cloud) place(p vec) (string, int) {
	x, y := project(p)
	px, py := int(math.Round(x)), int(math.Round(y))
	r, best, at, farthest := p.len(), math.Inf(1), -1, 0.0
	for v := py - 2; v <= py+2; v++ {
		for u := px - 2; u <= px+2; u++ {
			if u < 0 || v < 0 || u >= pw || v >= ph || !c.ok[v*pw+u] {
				continue
			}
			q := c.at[v*pw+u]
			if d := q.sub(p).len(); d < best {
				best, at = d, v*pw+u
			}
			farthest = max(farthest, q.len())
		}
	}
	switch {
	case at < 0:
		return "blank", at
	case best <= near:
		return "on", at
	case r > farthest+near:
		return "hidden", at
	}
	return "between", at
}

func middle(v []float64, q float64) float64 {
	if len(v) == 0 {
		return -1
	}
	sort.Float64s(v)
	return v[int(q*float64(len(v)-1))]
}

var slopes = []string{"0-30", "30-60", "60-90", "over 90"}

func slopeBin(n, up vec) int { return min(3, int(angle(n, up)/30)) }

type witness struct {
	Triangles int `json:"triangles"`
	// Surface in square centimetres.
	Seen   map[string]float64 `json:"marked_seen_cm2"`
	MadeUp map[string]float64 `json:"marked_made_up_cm2"`
	// By slope of the raw points, not of the mesh. Samples lie on a measured point.
	Angle map[string][2]float64 `json:"angle_to_raw_normal_deg_p50_p95"`
	Area  map[string]float64    `json:"marked_seen_cm2_by_raw_slope"`
}

func (c cloud) judge(raw []byte, toCamera func(vec) vec, up vec) witness {
	w := witness{Triangles: len(raw) / 37, Seen: map[string]float64{}, MadeUp: map[string]float64{}, Angle: map[string][2]float64{}, Area: map[string]float64{}}
	angles := make([][]float64, 4)
	for ; len(raw) >= 37; raw = raw[37:] {
		var t [3]vec
		for i := range 9 {
			t[i/3][i%3] = float64(math.Float32frombits(binary.LittleEndian.Uint32(raw[4*i:])))
		}
		for i := range t {
			t[i] = toCamera(t[i])
		}
		a, b := t[1].sub(t[0]), t[2].sub(t[0])
		n := a.cross(b)
		if n.len() == 0 {
			continue
		}
		if n.dot(up) < 0 { // a mesh side, whichever way it was wound
			n = n.mul(-1)
		}
		// One sample about every millimetre, so that a long triangle is judged along its length.
		k := int(math.Ceil(max(a.len(), b.len(), t[2].sub(t[1]).len()) / 0.001))
		area := n.len() / 2 * 1e4 / float64(k*k)
		into := w.MadeUp
		if raw[36] == 1 {
			into = w.Seen
		}
		for i := range k {
			for j := range 2*i + 1 {
				// The middle of small triangle j in strip i.
				s := (float64(i) + map[bool]float64{true: 2.0 / 3, false: 1.0 / 3}[j%2 == 0]) / float64(k)
				q := (float64(j/2) + map[bool]float64{true: 1.0 / 3, false: 2.0 / 3}[j%2 == 0]) / float64(k)
				p := t[0].add(a.mul(s - q)).add(b.mul(q))
				kind, at := c.place(p)
				into[kind] += area
				if kind != "on" || raw[36] != 1 {
					continue
				}
				if m, ok := c.facing(at%pw, at/pw); ok {
					bin := slopeBin(m, up)
					side := n.unit()
					if side.dot(m) < 0 {
						side = side.mul(-1)
					}
					angles[bin] = append(angles[bin], angle(side, m))
					w.Area[slopes[bin]] += area
				}
			}
		}
	}
	for i, a := range angles {
		w.Angle[slopes[i]] = [2]float64{middle(a, 0.5), middle(a, 0.95)}
	}
	return w
}

func witnessCheck(meshes, points, source, out string) {
	file := must(os.ReadFile(filepath.Join(points, "xyr.IMG")))
	if digest(filepath.Join(points, "xyr.IMG")) != pointsSHA {
		must(0, errors.New("not the pinned Sol 3 points"))
	}
	c := readCloud(file)
	toCamera := couponToCamera(source)
	zero := toCamera(vec{})
	up := toCamera(vec{0, 0, 1}).sub(zero)

	// The camera model must send each raw point back to its own pixel, or nothing below means anything.
	var off []float64
	for i, p := range c.at {
		if c.ok[i] {
			x, y := project(p)
			off = append(off, math.Hypot(x-float64(i%pw), y-float64(i/pw)))
		}
	}

	// Leave one point out: how far, across the surface, is it from the mean of its four neighbours?
	// The whole picture, by raw slope, in mm.
	left := make([][]float64, 4)
	for y := 2; y < ph-2; y++ {
		for x := 2; x < pw-2; x++ {
			i := y*pw + x
			m, ok := c.facing(x, y)
			if !ok || !c.ok[i-1] || !c.ok[i+1] || !c.ok[i-pw] || !c.ok[i+pw] {
				continue
			}
			mean := c.at[i-1].add(c.at[i+1]).add(c.at[i-pw]).add(c.at[i+pw]).mul(0.25)
			b := slopeBin(m, up)
			left[b] = append(left[b], math.Abs(c.at[i].sub(mean).dot(m))*1000)
		}
	}
	held := map[string]any{}
	for i, v := range left {
		held[slopes[i]] = map[string]float64{"points": float64(len(v)), "p50": middle(v, 0.5), "p95": middle(v, 0.95)}
	}

	r := map[string]any{
		"schema":                          "planetary-sol3-surface-witness/1",
		"independence":                    "raw points and label camera model, own transform and plane fit; same source points as the mesh, so not an accuracy check",
		"raw_point_to_own_pixel_px":       map[string]float64{"p50": middle(off, 0.5), "p95": middle(off, 0.95)},
		"left_out_point_to_neighbours_mm": held,
		"near_mm":                         near * 1000,
		"mask_sha256":                     digest(filepath.Join(meshes, "mask.bin")),
	}
	for _, name := range []string{"grid", "stereo"} {
		path := filepath.Join(meshes, name+".bin")
		r[name] = c.judge(must(os.ReadFile(path)), toCamera, up)
		r[name+"_mesh_sha256"] = digest(path)
	}
	b := append(must(json.MarshalIndent(r, "", "  ")), '\n')
	must(0, os.WriteFile(filepath.Join(out, "witness.json"), b, 0o644))
	os.Stdout.Write(b)
}
