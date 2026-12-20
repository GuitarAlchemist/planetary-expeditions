// Command check_ground_view checks a Jezero ground-level capture against the raw elevation tiles, without using the
// app's code. It projects the tiles through the capture's camera and compares the horizon line and the marker post with
// the image, then looks for sky showing through the ground. Tiles that are wrong on purpose must not match.
//
// Usage: go run tools/checks/check_ground_view.go tools/checks/terrain.go CAPTURE.png TILE.json "<x, y, z>" ["<x, y, z>"]
//
// Join two tiles with a plus sign: FIRST.json+SECOND.json. The third argument is the camera the app prints. The fourth
// is where it is looking, also printed; without it the camera looks at the landing reference, as it does when the app
// opens. The exit code is 0 for PASS, 1 for FAIL and 2 for unusable input.
package main

import (
	"errors"
	"fmt"
	"image"
	"math"
	"os"
	"sort"
	"strings"
)

const targetHeight = 1.5 // the camera aims this far above the landing reference

// horizon is the highest ground pixel expected in each image column.
func (c *camera) horizon(l land) []float64 {
	const directions = 6000
	reach := 360.0
	if len(l) > 1 {
		reach = 1200
	}
	line := make([]float64, c.width)
	for i := range line {
		line[i] = math.Inf(1)
	}
	heading := math.Atan2(c.forward[0], -c.forward[2])
	for i := range directions {
		sin, cos := math.Sincos(heading + (-42+84*float64(i)/(directions-1))*math.Pi/180)
		for distance := 2.0; distance < reach; distance += 0.5 {
			east, north := c.eye[0]+sin*distance, -c.eye[2]+cos*distance
			up, ok := l.ground(east, north)
			if !ok {
				continue
			}
			if x, y := c.project(east, up, north); x >= 0 && x < float64(c.width) {
				line[int(x)] = math.Min(line[int(x)], y)
			}
		}
	}
	return line
}

// drawnHorizon is the first row that is not sky in each image column, from a quarter of the way down.
func drawnHorizon(img image.Image, sky rgb, width, height int) []float64 {
	line := make([]float64, width)
	for x := range line {
		line[x] = float64(height / 4) // stays here if the column is all sky
		for y := height / 4; y < height; y++ {
			if !pixel(img, x, y).near(sky) {
				line[x] = float64(y)
				break
			}
		}
	}
	return line
}

// skyBelow counts the sky pixels under the drawn horizon: a crack or a hole in the ground shows the sky behind it.
func skyBelow(img image.Image, sky rgb, drawn []float64, height int) int {
	count := 0
	for x, top := range drawn {
		for y := int(top); y < height; y++ {
			if pixel(img, x, y).near(sky) {
				count++
			}
		}
	}
	return count
}

// horizonError is the median and the 99th percentile distance in pixels, leaving out the columns around the post,
// which hides the horizon.
func horizonError(expected, drawn []float64, post int) (median, p99 float64) {
	var distances []float64
	for x := range drawn {
		if x < post-15 || x >= post+15 {
			distances = append(distances, math.Abs(expected[x]-drawn[x]))
		}
	}
	sort.Float64s(distances)
	return percentile(distances, 50), percentile(distances, 99)
}

// findPost returns the left, right, top and bottom edges of the orange post, right and bottom exclusive.
func findPost(img image.Image, width, height int) (bounds [4]int, found bool) {
	const belowLabel = 131
	isPost := func(x, y int) bool {
		p := pixel(img, x, y)
		return p.r > 2*p.b && p.r-p.b > 50
	}
	left, right, top, bottom := width, -1, height, -1
	for x := range width {
		count, first, last := 0, height, -1
		for y := belowLabel; y < height; y++ {
			if isPost(x, y) {
				count++
				first, last = min(first, y), y
			}
		}
		if count > 20 {
			left, right = min(left, x), x
			top, bottom = min(top, first), max(bottom, last)
		}
	}
	return [4]int{left, right + 1, top, bottom + 1}, right >= 0
}

// expectedPost returns the left, right, top and bottom edges of a post standing on the landing reference.
func expectedPost(c *camera, base float64) [4]float64 {
	edges := [4]float64{math.Inf(1), math.Inf(-1), math.Inf(1), math.Inf(-1)}
	for _, east := range []float64{-postHalfSide, postHalfSide} {
		for _, north := range []float64{-postHalfSide, postHalfSide} {
			for _, up := range []float64{base, base + postHeight} {
				x, y := c.project(east, up, north)
				edges = [4]float64{math.Min(edges[0], x), math.Max(edges[1], x), math.Min(edges[2], y), math.Max(edges[3], y)}
			}
		}
	}
	return edges
}

func check(imagePath, tilePaths, cameraText, lookText string) (pass bool, err error) {
	img, err := loadImage(imagePath)
	if err != nil {
		return false, err
	}
	right, err := loadLand(tilePaths)
	if err != nil {
		return false, err
	}
	eye, err := parseVector(cameraText)
	if err != nil {
		return false, err
	}
	base, onTile := right.ground(0, 0)
	eyeGround, eyeOnTile := right.ground(eye[0], -eye[2])
	if !onTile || !eyeOnTile {
		return false, errors.New("the landing reference or the camera is outside the tiles")
	}

	target := vec{0, base + targetHeight, 0}
	if lookText != "" {
		look, err := parseVector(lookText)
		if err != nil {
			return false, err
		}
		target = vec{eye[0] + look[0], eye[1] + look[1], eye[2] + look[2]}
	}

	width, height := img.Bounds().Dx(), img.Bounds().Dy()
	cam := newCamera(eye, target, width, height)
	sky := pixel(img, width-1, height/4)
	drawn := drawnHorizon(img, sky, width, height)

	// The post is compared only where it is wide enough to measure: in front of the camera and near enough.
	expected, post := [4]float64{}, math.MinInt32
	if (vec{0, base, 0}).sub(eye).dot(cam.forward) > 1 {
		expected = expectedPost(&cam, base)
		post = int((expected[0] + expected[1]) / 2)
	}
	postVisible := expected[0] >= 0 && expected[1] <= float64(width) && expected[3]-expected[2] > 40

	fmt.Printf("eye %.2f m above the ground\n", eye[1]-eyeGround)
	median, p99 := horizonError(cam.horizon(right), drawn, post)
	fmt.Printf("horizon: median %.2f px, 99th percentile %.2f px from the raw tile\n", median, p99)
	pass = median < 1 && p99 < 2

	controls := []struct {
		name string
		land land
	}{
		{"east-west mirrored", right.remap(func(t *tile, c, r int) (int, int, bool) { return t.Columns - 1 - c, r, true })},
		{"north-south mirrored", right.remap(func(t *tile, c, r int) (int, int, bool) { return c, t.Rows - 1 - r, true })},
		{"flat ground", right.remap(func(*tile, int, int) (int, int, bool) { return 0, 0, false })},
	}
	for _, control := range controls {
		median, _ := horizonError(cam.horizon(control.land), drawn, post)
		fmt.Printf("  control, %s: median %.2f px\n", control.name, median)
		pass = pass && median > 3
	}

	holes := skyBelow(img, sky, drawn, height)
	fmt.Printf("sky showing through the ground: %d px\n", holes)
	pass = pass && holes == 0

	if !postVisible {
		fmt.Println("post at the landing reference: not in view, or too far to measure")
		return pass, nil
	}
	found, ok := findPost(img, width, height)
	if !ok {
		fmt.Println("post at the landing reference: not found in the image")
		return false, nil
	}
	fmt.Printf("post at the landing reference: expected left/right/top/bottom %.1f %.1f %.1f %.1f found %d %d %d %d\n",
		expected[0], expected[1], expected[2], expected[3], found[0], found[1], found[2], found[3])
	for i := range expected {
		pass = pass && math.Abs(expected[i]-float64(found[i])) < 2
	}
	return pass, nil
}

func main() {
	if len(os.Args) != 4 && len(os.Args) != 5 {
		fmt.Fprintln(os.Stderr, `usage: check_ground_view CAPTURE.png TILE.json[+TILE.json] "<x, y, z>" ["<x, y, z>"]`)
		os.Exit(2)
	}
	finish(check(os.Args[1], os.Args[2], os.Args[3], strings.Join(os.Args[4:], "")))
}
