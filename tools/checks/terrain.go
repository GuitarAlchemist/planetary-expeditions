// What the checks in this folder share: the raw elevation tiles, the camera and the images. None of it is the app's
// code. Each check is one file plus this one, and needs only Go's standard library.
package main

import (
	"encoding/binary"
	"encoding/json"
	"errors"
	"fmt"
	"image"
	"image/png"
	"math"
	"os"
	"strconv"
	"strings"
)

const (
	fieldOfView  = math.Pi / 4 // vertical
	postHalfSide = 0.15
	postHeight   = 2.8 // above the ground
)

type vec [3]float64 // x east, y up, z south

func (a vec) sub(b vec) vec     { return vec{a[0] - b[0], a[1] - b[1], a[2] - b[2]} }
func (a vec) dot(b vec) float64 { return a[0]*b[0] + a[1]*b[1] + a[2]*b[2] }
func (a vec) cross(b vec) vec {
	return vec{a[1]*b[2] - a[2]*b[1], a[2]*b[0] - a[0]*b[2], a[0]*b[1] - a[1]*b[0]}
}
func (a vec) unit() vec {
	n := math.Sqrt(a.dot(a))
	return vec{a[0] / n, a[1] / n, a[2] / n}
}

type tile struct {
	Columns, Rows int
	NoData        float32
	Anchor        struct{ ElevationMeters float32 }
	Source        struct{ FirstColumn, FirstRow int }
	LocalFrame    struct{ FirstPixelEast, FirstPixelNorth, EastPerColumn, NorthPerRow float64 }

	up []float32 // heights above the landing reference, row by row from the north-west; NaN where there is no data
}

func loadTile(path string) (*tile, error) {
	text, err := os.ReadFile(path)
	if err != nil {
		return nil, err
	}
	var t tile
	if err := json.Unmarshal(text, &t); err != nil {
		return nil, err
	}
	samples, err := os.ReadFile(strings.TrimSuffix(path, ".json") + ".f32")
	if err != nil {
		return nil, err
	}
	if t.Columns < 2 || t.Rows < 2 || len(samples) != 4*t.Columns*t.Rows {
		return nil, errors.New("the samples do not fit the tile's description")
	}
	t.up = make([]float32, t.Columns*t.Rows)
	for i := range t.up {
		t.up[i] = math.Float32frombits(binary.LittleEndian.Uint32(samples[4*i:]))
		if t.up[i] == t.NoData {
			t.up[i] = float32(math.NaN())
		}
		t.up[i] -= t.Anchor.ElevationMeters
	}
	return &t, nil
}

// remap returns the tile with each height taken from another place, or zero where from reports false.
func (t *tile) remap(from func(t *tile, column, row int) (int, int, bool)) *tile {
	wrong := *t
	wrong.up = make([]float32, len(t.up))
	for row := range t.Rows {
		for column := range t.Columns {
			if c, r, ok := from(t, column, row); ok {
				wrong.up[row*t.Columns+column] = t.up[r*t.Columns+c]
			}
		}
	}
	return &wrong
}

// ground is the height between the four nearest samples. It reports false outside the tile and beside missing data.
func (t *tile) ground(east, north float64) (float64, bool) {
	column := (east - t.LocalFrame.FirstPixelEast) / t.LocalFrame.EastPerColumn
	row := (north - t.LocalFrame.FirstPixelNorth) / t.LocalFrame.NorthPerRow
	// Written so that a NaN is outside too.
	if !(column >= 0 && row >= 0 && column < float64(t.Columns-1) && row < float64(t.Rows-1)) {
		return 0, false
	}
	c, r := int(column), int(row)
	x, y := column-float64(c), row-float64(r)
	at := func(c, r int) float64 { return float64(t.up[r*t.Columns+c]) }
	up := (at(c, r)*(1-x)+at(c+1, r)*x)*(1-y) + (at(c, r+1)*(1-x)+at(c+1, r+1)*x)*y
	return up, !math.IsNaN(up)
}

// land is one or more tiles in the same local frame.
type land []*tile

// loadLand reads tiles named "FIRST.json+SECOND.json".
func loadLand(paths string) (land, error) {
	var all land
	for path := range strings.SplitSeq(paths, "+") {
		t, err := loadTile(path)
		if err != nil {
			return nil, err
		}
		all = append(all, t)
	}
	return all, nil
}

func (l land) ground(east, north float64) (float64, bool) {
	for _, t := range l {
		if up, ok := t.ground(east, north); ok {
			return up, true
		}
	}
	return 0, false
}

func (l land) remap(from func(t *tile, column, row int) (int, int, bool)) land {
	var wrong land
	for _, t := range l {
		wrong = append(wrong, t.remap(from))
	}
	return wrong
}

type camera struct {
	eye, forward, right, above vec
	width, height              int
	scale                      float64
}

func newCamera(eye, target vec, width, height int) camera {
	forward := target.sub(eye).unit()
	right := forward.cross(vec{0, 1, 0}).unit()
	return camera{eye, forward, right, right.cross(forward), width, height, float64(height) / 2 / math.Tan(fieldOfView/2)}
}

func (c *camera) project(east, up, north float64) (x, y float64) {
	d := vec{east, up, -north}.sub(c.eye)
	depth := d.dot(c.forward)
	return float64(c.width)/2 + c.scale*d.dot(c.right)/depth, float64(c.height)/2 - c.scale*d.dot(c.above)/depth
}

type rgb struct{ r, g, b int }

func pixel(img image.Image, x, y int) rgb {
	r, g, b, _ := img.At(img.Bounds().Min.X+x, img.Bounds().Min.Y+y).RGBA()
	return rgb{int(r >> 8), int(g >> 8), int(b >> 8)}
}

// near allows for rounding in the image.
func (a rgb) near(b rgb) bool {
	close := func(a, b int) bool { return a-b <= 2 && b-a <= 2 }
	return close(a.r, b.r) && close(a.g, b.g) && close(a.b, b.b)
}

func loadImage(path string) (image.Image, error) {
	file, err := os.Open(path)
	if err != nil {
		return nil, err
	}
	defer file.Close()
	return png.Decode(file)
}

// percentile interpolates linearly between the two nearest of some sorted values.
func percentile(sorted []float64, percent float64) float64 {
	at := float64(len(sorted)-1) * percent / 100
	low := int(at)
	if float64(low) == at {
		return sorted[low]
	}
	return sorted[low] + (sorted[low+1]-sorted[low])*(at-float64(low))
}

// parseVector reads "<x, y, z>", as the app prints it.
func parseVector(text string) (vec, error) {
	var v vec
	parts := strings.Split(strings.Trim(text, "<>"), ",")
	if len(parts) != 3 {
		return v, fmt.Errorf("%q is not \"<x, y, z>\"", text)
	}
	for i, part := range parts {
		value, err := strconv.ParseFloat(strings.TrimSpace(part), 64)
		if err != nil {
			return v, err
		}
		v[i] = value
	}
	return v, nil
}

// finish ends a check with the exit code 0 for PASS, 1 for FAIL and 2 for unusable input.
func finish(pass bool, err error) {
	if err != nil {
		fmt.Fprintln(os.Stderr, "cannot check:", err)
		os.Exit(2)
	}
	if !pass {
		fmt.Println("FAIL")
		os.Exit(1)
	}
	fmt.Println("PASS")
}
