package main

import (
	"bytes"
	"encoding/binary"
	"encoding/json"
	"errors"
	"image"
	"image/color"
	"image/png"
	"math"
	"os"
	"path/filepath"
	"sort"
)

// The Sol 3 photo comes from the same camera view as the heights. So it can
// show whether raised places look different from level ones. It cannot confirm
// the heights, and its display colours are no measure of material.
const photoSHA = "9bcb6a42eafca3aed51f0bdfafc4dbf1e316776488553796e0070cf42ec7b424"

type vec [3]float64

func (a vec) dot(b vec) float64 { return a[0]*b[0] + a[1]*b[1] + a[2]*b[2] }

// The left camera's CAHVOR model, rover frame, from the photo's own PDS label
// (rad.xml, SHA-256 080a1f23...). H and V are in pixels.
var (
	camA = vec{0.531058, 0.427236, 0.731753}
	camH = vec{-2355.55, 4087.55, 523.62}
	camV = vec{-2472.35, -1762.38, 3587.22}
	camO = vec{0.531692, 0.428309, 0.730665}
	camR = vec{-7.27143e-05, -0.47125, 0.729015}
)

// project turns a direction from the camera, in the rover frame, into a pixel.
func project(d vec) (x, y float64) {
	n := math.Sqrt(camO.dot(camO))
	o := vec{camO[0] / n, camO[1] / n, camO[2] / n}
	ahead := d.dot(o)
	side := vec{d[0] - ahead*o[0], d[1] - ahead*o[1], d[2] - ahead*o[2]}
	t := side.dot(side) / (ahead * ahead)
	mu := camR[0] + camR[1]*t + camR[2]*t*t
	for i := range d {
		d[i] += mu * side[i]
	}
	return d.dot(camH) / d.dot(camA), d.dot(camV) / d.dot(camA)
}

type mask struct {
	w, h     int
	at       []vec
	shape    []byte // 0 unknown, 1 level, 2 raised
	observed []bool
}

func readMask(b []byte) (mask, error) {
	if len(b) < 8 {
		return mask{}, errors.New("mask is empty")
	}
	m := mask{w: int(binary.LittleEndian.Uint32(b)), h: int(binary.LittleEndian.Uint32(b[4:]))}
	n := m.w * m.h
	if n == 0 || len(b) != 8+14*n {
		return m, errors.New("mask has the wrong length")
	}
	for i := range n {
		s := b[8+14*i:]
		f := func(k int) float64 { return float64(math.Float32frombits(binary.LittleEndian.Uint32(s[k:]))) }
		if s[12] > 2 || s[13] > 1 {
			return m, errors.New("mask holds an unknown mark")
		}
		m.at = append(m.at, vec{f(0), f(4), f(8)})
		m.shape = append(m.shape, s[12])
		m.observed = append(m.observed, s[13] == 1)
	}
	return m, nil
}

// apart is the chance that a random value of a exceeds a random value of b:
// 0.5 means the two groups cannot be told apart.
func apart(a, b []float64) float64 {
	sort.Float64s(b)
	s := 0.0
	for _, v := range a {
		lo := sort.SearchFloat64s(b, v)
		hi := sort.Search(len(b), func(i int) bool { return b[i] > v })
		s += float64(lo+hi) / 2
	}
	return s / float64(len(a)) / float64(len(b))
}

// couponToCamera turns coupon axes into rover axes, measured from the left camera.
func couponToCamera(source string) func(vec) vec {
	type frame struct {
		Origin vec    `json:"origin_camera"`
		Basis  [3]vec `json:"basis"`
	}
	var tile struct{ Tile frame }
	must(0, json.Unmarshal(must(os.ReadFile(filepath.Join(source, "receipt.json"))), &tile))
	var prior struct {
		Rigid [3]vec `json:"rigid_basis"`
	}
	must(0, json.Unmarshal(must(os.ReadFile(filepath.Join(filepath.Dir(source), "sol3-conservative-completion", "receipt.json"))), &prior))
	return func(p vec) (d vec) {
		var q vec
		for k := range 3 {
			q[k] = tile.Tile.Origin[k] + tile.Tile.Basis[k].dot(p)
		}
		for k := range 3 {
			d[k] = prior.Rigid[k].dot(q)
		}
		return d
	}
}

func photoCheck(maskPath, reference, source, out string) {
	m := must(readMask(must(os.ReadFile(maskPath))))
	raw := must(os.ReadFile(filepath.Join(reference, "browse.png")))
	if digest(filepath.Join(reference, "browse.png")) != photoSHA {
		must(0, errors.New("not the pinned Sol 3 photo"))
	}
	photo := must(png.Decode(bytes.NewReader(raw)))
	toCamera := couponToCamera(source)

	n := len(m.at)
	light, warm, seen := make([]float64, n), make([]float64, n), make([]bool, n)
	plan := image.NewRGBA(image.Rect(0, 0, 2*m.w+8, m.h))
	missed := 0
	for i, p := range m.at {
		if !m.observed[i] {
			continue
		}
		x, y := project(toCamera(p))
		px, py := int(math.Round(x)), int(math.Round(y))
		if !(image.Point{X: px, Y: py}).In(photo.Bounds()) {
			missed++
			continue
		}
		r, g, b, _ := photo.At(px, py).RGBA()
		seen[i] = true
		light[i] = math.Log((0.2126*float64(r)+0.7152*float64(g)+0.0722*float64(b))/257 + 1)
		warm[i] = math.Log((float64(r)/257 + 1) / (float64(b)/257 + 1))
		c, row := i%m.w, m.h-1-i/m.w
		// Brightened for the eye only; the numbers use the file as it is.
		lift := func(v uint32) uint8 { return uint8(min(255, float64(v)/257*2)) }
		shown := color.RGBA{lift(r), lift(g), lift(b), 255}
		plan.SetRGBA(c, row, shown)
		if m.shape[i] == 2 {
			shown = color.RGBA{shown.R / 2, shown.G/2 + 50, 255, 255}
		} else if m.shape[i] == 0 {
			shown = color.RGBA{128, 128, 128, 255}
		}
		plan.SetRGBA(m.w+8+c, row, shown)
	}
	// compare moves the mask by dx, dy mm over the photo; 0, 0 is the real one.
	compare := func(dx, dy int) (float64, float64, int, int) {
		var lr, ll, wr, wl []float64
		for i := range n {
			x, y := i%m.w+dx, i/m.w+dy
			if x < 0 || x >= m.w || y < 0 || y >= m.h || !m.observed[i] {
				continue
			}
			j := y*m.w + x
			if !seen[j] {
				continue
			}
			switch m.shape[i] {
			case 2:
				lr, wr = append(lr, light[j]), append(wr, warm[j])
			case 1:
				ll, wl = append(ll, light[j]), append(wl, warm[j])
			}
		}
		if len(lr) < 1000 || len(ll) < 1000 {
			must(0, errors.New("too few raised or level places on the photo"))
		}
		return apart(lr, ll), apart(wr, wl), len(lr), len(ll)
	}
	l, w, raised, level := compare(0, 0)
	r := map[string]any{"schema": "planetary-sol3-shape-photo-check/1", "status": "HOLD",
		"photo_sha256": photoSHA, "mask_sha256": digest(maskPath), "observed_places_off_photo": missed,
		"raised": raised, "level": level,
		"chance_raised_is_brighter": l, "chance_raised_is_redder": w,
		"note": "0.5 means no difference. Same view as the heights, display colours, one light direction: a check that the mask lies on what the photo shows, not an accuracy or realism score."}
	var moved []map[string]float64
	for _, s := range [][2]int{{150, 0}, {-150, 0}, {0, 150}, {0, -150}, {150, 150}, {-150, 150}, {150, -150}, {-150, -150}} {
		l, w, _, _ := compare(s[0], s[1])
		moved = append(moved, map[string]float64{"right_mm": float64(s[0]), "away_mm": float64(s[1]), "brighter": l, "redder": w})
	}
	r["same_mask_moved"] = moved
	must(0, os.WriteFile(filepath.Join(out, "photo-check.json"), append(must(json.MarshalIndent(r, "", "  ")), '\n'), 0o644))
	var b bytes.Buffer
	must(0, png.Encode(&b, plan))
	must(0, os.WriteFile(filepath.Join(out, "photo-mask.png"), b.Bytes(), 0o644))
	os.Stdout.Write(must(json.Marshal(r)))
}
