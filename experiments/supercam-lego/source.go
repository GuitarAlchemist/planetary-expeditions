package main

import (
	"bytes"
	"crypto/sha256"
	"encoding/hex"
	"encoding/xml"
	"errors"
	"fmt"
	"image"
	_ "image/png"
	"math"
	"os"
	"path/filepath"
	"slices"
)

// The two pinned PDS browse products, v2.0. Only the fused one may supply
// texture statistics: the other carries measurement marks drawn on the rock.
const (
	fusedName     = "ascam_sol0037_scam01037_mos_fr08_fus_rgb_____hedgehog_____________p01"
	annotatedName = "ascam_sol0037_scam01037_mos_fr08_aft_rgb_lri_hedgehog_____________p01"
)

var pinned = map[string]string{
	fusedName + ".png":     "0959a2edb58976b40678731c0f55eae42afcc0f36505fabaa3da7d44fb29a099",
	fusedName + ".xml":     "a250b4c45e91f19a26f8053e8695618caf99ba62e680e5a5d17f74e498a737a2",
	annotatedName + ".png": "6d5067d1fcdd020e97f2244e3494b324975167979c9d215cf1e8b212f49e12ea",
	annotatedName + ".xml": "f3950a8b8b11dbf4d1831cac81c0bd82b82d6db6d67a71c9563dd5b02595e81d",
}

type label struct {
	LID     string   `xml:"Identification_Area>logical_identifier"`
	Version string   `xml:"Identification_Area>version_id"`
	Class   string   `xml:"Identification_Area>product_class"`
	Sources []string `xml:"Reference_List>Internal_Reference>lid_reference"`
	File    string   `xml:"File_Area_Browse>File>file_name"`
}

func digest(b []byte) string { s := sha256.Sum256(b); return hex.EncodeToString(s[:]) }

// checkLabel ties a PDS label to the file it describes.
func checkLabel(raw []byte, name string) (label, error) {
	var l label
	if err := xml.Unmarshal(raw, &l); err != nil {
		return l, err
	}
	wantLID := "urn:nasa:pds:mars2020_supercam:data_special_rmi:" + name[:len(name)-2]
	switch {
	case l.LID != wantLID:
		return l, fmt.Errorf("label LID %q is not %q", l.LID, wantLID)
	case l.File != name+".png":
		return l, fmt.Errorf("label describes %q, not %q", l.File, name+".png")
	case l.Version != "2.0" || l.Class != "Product_Browse" || len(l.Sources) != 3:
		return l, errors.New("label is not the pinned v2.0 browse product with three source frames")
	}
	seen := map[string]bool{}
	for _, source := range l.Sources {
		if source == "" || seen[source] {
			return l, errors.New("label has an empty or duplicate source frame")
		}
		seen[source] = true
	}
	return l, nil
}

func readPinned(dir, file string) ([]byte, error) {
	b, err := os.ReadFile(filepath.Join(dir, file))
	if err != nil {
		return nil, err
	}
	return b, checkDigest(file, b)
}

func checkDigest(file string, b []byte) error {
	want, ok := pinned[file]
	if !ok {
		return fmt.Errorf("%s is not a pinned input", file)
	}
	if got := digest(b); got != want {
		return fmt.Errorf("%s: SHA-256 %s, want %s", file, got, want)
	}
	return nil
}

// picture holds display values only. Lum is ln of the 8-bit display luminance
// and Warm is ln(R/B). Neither is radiance: the browse transfer curve and the
// white balance are not in the label.
type picture struct {
	W, H      int
	Lum, Warm []float64
	RGB       []uint8
	Valid     []bool
}

func loadPicture(dir, name string) (*picture, label, error) {
	rawXML, err := readPinned(dir, name+".xml")
	if err != nil {
		return nil, label{}, err
	}
	l, err := checkLabel(rawXML, name)
	if err != nil {
		return nil, l, err
	}
	raw, err := readPinned(dir, name+".png")
	if err != nil {
		return nil, l, err
	}
	img, _, err := image.Decode(bytes.NewReader(raw))
	if err != nil {
		return nil, l, err
	}
	return fromImage(img), l, nil
}

func fromImage(img image.Image) *picture {
	b := img.Bounds()
	p := &picture{W: b.Dx(), H: b.Dy()}
	n := p.W * p.H
	p.Lum, p.Warm, p.RGB, p.Valid = make([]float64, n), make([]float64, n), make([]uint8, 3*n), make([]bool, n)
	for y := range p.H {
		for x := range p.W {
			r, g, bl, _ := img.At(b.Min.X+x, b.Min.Y+y).RGBA()
			i := y*p.W + x
			R, G, B := float64(r>>8), float64(g>>8), float64(bl>>8)
			p.RGB[3*i], p.RGB[3*i+1], p.RGB[3*i+2] = uint8(r>>8), uint8(g>>8), uint8(bl>>8)
			p.Lum[i] = math.Log((0.2126*R + 0.7152*G + 0.0722*B + 1) / 256)
			p.Warm[i] = math.Log((R + 1) / (B + 1))
		}
	}
	return p
}

// findRock keeps the lit mosaic only. The black surround is flooded from the
// border, then whatever is not joined to the centre (title, scale bar) goes,
// then `margin` pixels of vignetted rim.
func (p *picture) findRock(margin int) {
	dark := func(i int) bool { return max(p.RGB[3*i], p.RGB[3*i+1], p.RGB[3*i+2]) < 12 }
	out := make([]bool, len(p.Valid))
	border := []int{}
	for x := range p.W {
		border = append(border, x, (p.H-1)*p.W+x)
	}
	for y := range p.H {
		border = append(border, y*p.W, y*p.W+p.W-1)
	}
	flood(p.W, p.H, border, out, dark)
	rock := make([]bool, len(p.Valid))
	flood(p.W, p.H, []int{p.H/2*p.W + p.W/2}, rock, func(i int) bool { return !out[i] })
	bad := newSums(p.W, p.H, func(i int) float64 {
		if rock[i] {
			return 0
		}
		return 1
	})
	for i := range p.Valid {
		x, y := i%p.W, i/p.W
		p.Valid[i] = x >= margin && y >= margin && x+margin < p.W && y+margin < p.H &&
			bad.box(x-margin, y-margin, x+margin+1, y+margin+1) == 0
	}
}

// flood marks every pixel reachable from the seeds through `open` pixels.
func flood(w, h int, seeds []int, seen []bool, open func(int) bool) []int {
	var stack, got []int
	push := func(i int) {
		if !seen[i] && open(i) {
			seen[i] = true
			stack = append(stack, i)
			got = append(got, i)
		}
	}
	for _, s := range seeds {
		push(s)
	}
	for len(stack) > 0 {
		i := stack[len(stack)-1]
		stack = stack[:len(stack)-1]
		if i%w > 0 {
			push(i - 1)
		}
		if i%w < w-1 {
			push(i + 1)
		}
		if i >= w {
			push(i - w)
		}
		if i < w*(h-1) {
			push(i + w)
		}
	}
	return got
}

// annotationBox bounds the saturated marks drawn on the annotated mosaic.
// The same rows of the fused mosaic show small ring marks beside those
// targets, probably laser pits, so the box is barred from both.
func annotationBox(p *picture, margin int) (image.Rectangle, error) {
	box := image.Rectangle{}
	n := 0
	for i, ok := range p.Valid {
		if ok && p.RGB[3*i] > 150 && p.RGB[3*i+2] < 25 {
			box = box.Union(image.Rect(i%p.W, i/p.W, i%p.W+1, i/p.W+1))
			n++
		}
	}
	if n < 1000 || box.Dx()*box.Dy() > p.W*p.H/8 {
		return box, fmt.Errorf("measurement marks not found as one compact row (%d pixels, %v)", n, box)
	}
	return box.Inset(-margin), nil
}

func (p *picture) bar(r image.Rectangle) {
	r = r.Intersect(image.Rect(0, 0, p.W, p.H))
	for y := r.Min.Y; y < r.Max.Y; y++ {
		for x := r.Min.X; x < r.Max.X; x++ {
			p.Valid[y*p.W+x] = false
		}
	}
}

// scaleBar returns the length in pixels of the longest white run in the
// bottom-left corner, which the product captions "1cm".
func scaleBar(p *picture) int {
	best := 0
	for y := p.H * 9 / 10; y < p.H; y++ {
		run := 0
		for x := range p.W / 4 {
			i := 3 * (y*p.W + x)
			if min(p.RGB[i], p.RGB[i+1], p.RGB[i+2]) > 200 {
				run++
				best = max(best, run)
			} else {
				run = 0
			}
		}
	}
	return best
}

// sums is a summed-area table.
type sums struct {
	w int
	s []float64
}

func newSums(w, h int, at func(int) float64) sums {
	t := sums{w + 1, make([]float64, (w+1)*(h+1))}
	for y := range h {
		row := 0.0
		for x := range w {
			row += at(y*w + x)
			t.s[(y+1)*t.w+x+1] = t.s[y*t.w+x+1] + row
		}
	}
	return t
}

func (t sums) box(x0, y0, x1, y1 int) float64 {
	return t.s[y1*t.w+x1] - t.s[y0*t.w+x1] - t.s[y1*t.w+x0] + t.s[y0*t.w+x0]
}

func quantile(v []float64, q float64) float64 {
	if len(v) == 0 {
		return 0
	}
	s := slices.Clone(v)
	slices.Sort(s)
	return s[int(q*float64(len(s)-1)+0.5)]
}
