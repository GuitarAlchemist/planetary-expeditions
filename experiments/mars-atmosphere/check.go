// Checks the pictures Capture.ps1 takes. Usage: go run experiments/mars-atmosphere/check.go <pictures folder>
// It proves what changed and where on these pictures, not that the amounts are true to Mars.
package main

import (
	"fmt"
	"image"
	_ "image/png"
	"math"
	"os"
	"path/filepath"
	"strings"
)

const width, height = 1280, 720

type rgb [3]float64 // screen values from 0 to 255

var folder string
var failed bool

func load(name string) []rgb {
	file, err := os.Open(filepath.Join(folder, name+".png"))
	if err != nil {
		fmt.Println("NOT_MEASURED:", err)
		os.Exit(2)
	}
	defer file.Close()
	picture, _, err := image.Decode(file)
	if err != nil || picture.Bounds().Dx() != width || picture.Bounds().Dy() != height {
		fmt.Println(name, "is not a 1280 x 720 picture", err)
		os.Exit(2)
	}
	pixels := make([]rgb, 0, width*height)
	for y := 0; y < height; y++ {
		for x := 0; x < width; x++ {
			r, g, b, _ := picture.At(x, y).RGBA()
			pixels = append(pixels, rgb{float64(r >> 8), float64(g >> 8), float64(b >> 8)})
		}
	}
	return pixels
}

func check(name string, ok bool, format string, values ...any) {
	word := "PASS"
	if !ok {
		word, failed = "FAIL", true
	}
	fmt.Printf("%s %s: %s\n", word, name, fmt.Sprintf(format, values...))
}

func luma(p rgb) float64 { return .2126*p[0] + .7152*p[1] + .0722*p[2] }

// The mean color, the spread of the brightness and the number of pixels where the mask holds.
func stats(pixels []rgb, mask func(int) bool) (mean rgb, spread float64, count int) {
	var sum, squares float64
	for i, p := range pixels {
		if mask(i) {
			for c := range p {
				mean[c] += p[c]
			}
			sum += luma(p)
			squares += luma(p) * luma(p)
			count++
		}
	}
	n := math.Max(1, float64(count))
	for c := range mean {
		mean[c] /= n
	}
	return mean, math.Sqrt(math.Max(0, squares/n-sum*sum/n/n)), count
}

func change(a, b rgb) float64 {
	return math.Max(math.Abs(a[0]-b[0]), math.Max(math.Abs(a[1]-b[1]), math.Abs(a[2]-b[2])))
}

// The column where the sky is bluest compared with red, averaged over 21 columns of sky.
func bluest(pixels []rgb, sky func(int) bool) int {
	best, at := math.Inf(-1), 0
	for x := 10; x < width-10; x++ {
		sum, count := 0.0, 0
		for y := 0; y < height; y++ {
			for dx := -10; dx <= 10; dx++ {
				if i := y*width + x + dx; sky(i) {
					sum += pixels[i][2] - pixels[i][0]
					count++
				}
			}
		}
		if count > 500 && sum/float64(count) > best {
			best, at = sum/float64(count), x
		}
	}
	return at
}

func main() {
	if len(os.Args) != 2 {
		fmt.Println("Usage: go run experiments/mars-atmosphere/check.go <pictures folder>")
		os.Exit(2)
	}
	folder = os.Args[1]
	// The capture plan is explicit; a missing required view is not a successful smaller experiment.
	plan, err := os.ReadFile(filepath.Join(folder, "required-views.txt"))
	if err != nil {
		fmt.Println("NOT_MEASURED: required view manifest missing", err)
		os.Exit(2)
	}
	views := strings.Fields(strings.TrimPrefix(string(plan), "\uFEFF"))
	if strings.Join(views, " ") != "sunward away ground" && strings.Join(views, " ") != "sunward away ground valley" {
		fmt.Println("NOT_MEASURED: unexpected view manifest")
		os.Exit(2)
	}
	// Preflight all declared captures before the first comparison. No stale partial pass.
	for _, view := range views {
		for _, suffix := range []string{"low-off", "low-on", "high-off", "high-on", "high-nosky", "high-nearonly"} {
			name := view + "-" + suffix + ".png"
			if info, err := os.Stat(filepath.Join(folder, name)); err != nil || !info.Mode().IsRegular() {
				fmt.Println("NOT_MEASURED: missing required capture", name)
				os.Exit(2)
			}
		}
	}
	if info, err := os.Stat(filepath.Join(folder, "sunward-turned-on.png")); err != nil || !info.Mode().IsRegular() {
		fmt.Println("NOT_MEASURED: missing required capture sunward-turned-on.png")
		os.Exit(2)
	}
	for _, view := range views {
		plain, noSky, nearOnly := load(view+"-high-off"), load(view+"-high-nosky"), load(view+"-high-nearonly")
		label := func(i int) bool {
			return plain[i] == noSky[i] && plain[i][0] > 200 && plain[i][2] < 130 && plain[i][1] > 200
		}
		sky := func(i int) bool { return plain[i] != noSky[i] }
		far := func(i int) bool { return !sky(i) && !label(i) && plain[i] != nearOnly[i] }
		near := func(i int) bool { return !sky(i) && !label(i) && plain[i] == nearOnly[i] }
		feet := func(i int) bool { return near(i) && i/width >= height*3/4 }
		for _, sun := range []string{"low", "high"} {
			off, on := load(view+"-"+sun+"-off"), load(view+"-"+sun+"-on")
			name := view + ", " + sun + " sun"

			worst, moved := 0.0, 0
			for i := range off {
				if feet(i) {
					worst = math.Max(worst, change(off[i], on[i]))
				}
				if label(i) && off[i] != on[i] {
					moved++
				}
			}
			_, _, count := stats(off, feet)
			check(name+", ground at the feet keeps its color", worst <= 2 && count > 100000, "at most %.0f of 255 over %d pixels", worst, count)
			check(name+", labels are untouched", moved == 0, "%d pixels changed", moved)

			farOff, flatOff, farCount := stats(off, far)
			farOn, flatOn, _ := stats(on, far)
			if farCount > 2000 {
				nearOff, _, _ := stats(off, near)
				nearOn, _, _ := stats(on, near)
				check(name+", haze grows with distance", change(farOff, farOn) > 4*change(nearOff, nearOn),
					"far ground moves by %.1f, near ground by %.1f; brightness spread far away %.1f to %.1f", change(farOff, farOn), change(nearOff, nearOn), flatOff, flatOn)
			}
			if _, _, count := stats(off, sky); count > 2000 {
				offSky, _, _ := stats(off, sky)
				onSky, _, _ := stats(on, sky)
				fmt.Printf("     %s, sky: %.0f to %.0f mean; far ground %.0f to %.0f\n", name, offSky, onSky, farOff, farOn)
				if view == "away" {
					check(name+", the sky away from the sun stays warm", onSky[0] > onSky[2]+20, "red %.0f, blue %.0f", onSky[0], onSky[2])
				}
			}
		}
	}

	// Where the sun is on screen: 640 pixels are tan(31.5 degrees), and the view looks at azimuth 265.
	plain, noSky := load("sunward-high-off"), load("sunward-high-nosky")
	sky := func(i int) bool { return plain[i] != noSky[i] }
	column := func(sun float64) int {
		return int(math.Round(width/2 + math.Tan((sun-265)*math.Pi/180)*(width/2)/math.Tan(63.0/2*math.Pi/180)))
	}
	for _, sun := range []struct {
		name    string
		azimuth float64
	}{{"low", 280}, {"turned", 295}} {
		on := load("sunward-" + sun.name + "-on")
		at, expected := bluest(on, sky), column(sun.azimuth)
		check(fmt.Sprintf("the glow is where the sun is, azimuth %.0f", sun.azimuth), math.Abs(float64(at-expected)) < 25, "bluest at column %d, sun at %d", at, expected)
		mean, _, _ := stats(on, func(i int) bool { return sky(i) && abs(i%width-expected) < 40 && i/width > height/4 })
		check(fmt.Sprintf("and it is bluish, azimuth %.0f", sun.azimuth), mean[2] > mean[0], "red %.0f, green %.0f, blue %.0f", mean[0], mean[1], mean[2])
	}
	if failed {
		os.Exit(1)
	}
}

func abs(n int) int {
	if n < 0 {
		return -n
	}
	return n
}
