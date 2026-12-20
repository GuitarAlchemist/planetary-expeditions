// Command check_terrain_shadow checks the shadows that real ground casts on itself. It works out from the raw tile, and
// not from the app's code, which visible ground the sun cannot reach, then compares that with two captures of the same
// view: one with shadows and one without.
//
// Usage: go run tools/checks/check_terrain_shadow.go tools/checks/terrain.go ON.png OFF.png TILE.json "<camera>" "<looking>" AZIMUTH ELEVATION
//
// The exit code is 0 for PASS, 1 for FAIL and 2 for unusable input.
package main

import (
	"fmt"
	"math"
	"os"
	"strconv"
)

const (
	shadowRadius = 60.0 // metres around the landing reference: the app's shadow map holds nothing beyond
	clearMargin  = 0.25 // metres: ground this far under the sun's grazing line is surely in shadow
)

// sunGap is how far the ground towards the sun rises above the line from a point to the sun, in metres. Positive
// means shadow. The post counts apart, because this check is about the ground.
func sunGap(l land, east, up, north, azimuth, elevation float64) (ground, post float64) {
	sin, cos := math.Sincos(azimuth * math.Pi / 180)
	rise := math.Tan(elevation * math.Pi / 180)
	ground, post = math.Inf(-1), math.Inf(-1)
	base, _ := l.ground(0, 0)
	for d := 0.5; ; d += 0.25 {
		e, n := east+sin*d, north+cos*d
		// Inside the shadow map's square, which is turned to face the sun.
		if math.Abs(e*sin+n*cos) > shadowRadius || math.Abs(e*cos-n*sin) > shadowRadius {
			break
		}
		h, ok := l.ground(e, n)
		if !ok {
			break
		}
		ground = math.Max(ground, h-up-d*rise)
		if math.Abs(e) < 0.5 && math.Abs(n) < 0.5 {
			post = math.Max(post, base+postHeight+0.3-up-d*rise)
		}
	}
	return ground, post
}

// luminance is the linear brightness of a pixel's green channel, the app's 8-bit sRGB undone.
func luminance(p rgb) float64 { return math.Pow((float64(p.g)/255+0.055)/1.055, 2.4) }

func checkShadow(args []string) (bool, error) {
	on, err := loadImage(args[0])
	if err != nil {
		return false, err
	}
	off, err := loadImage(args[1])
	if err != nil {
		return false, err
	}
	l, err := loadLand(args[2])
	if err != nil {
		return false, err
	}
	eye, err := parseVector(args[3])
	if err != nil {
		return false, err
	}
	look, err := parseVector(args[4])
	if err != nil {
		return false, err
	}
	azimuth, err := strconv.ParseFloat(args[5], 64)
	if err != nil {
		return false, err
	}
	elevation, err := strconv.ParseFloat(args[6], 64)
	if err != nil {
		return false, err
	}

	width, height := on.Bounds().Dx(), on.Bounds().Dy()
	cam := newCamera(eye, vec{eye[0] + look[0], eye[1] + look[1], eye[2] + look[2]}, width, height)
	var seen, dark, sure, sureDark, lit, litDark, brighter, oppositeSure, oppositeDark int
	for y := height / 4; y < height; y += 3 {
		for x := 0; x < width; x += 3 {
			// Where the pixel's ray meets the raw ground.
			ray := cam.forward
			for i := range ray {
				ray[i] += (float64(x)+0.5-float64(width)/2)/cam.scale*cam.right[i] - (float64(y)+0.5-float64(height)/2)/cam.scale*cam.above[i]
			}
			ray = ray.unit()
			var east, up, north float64
			hit := false
			for d := 2.0; d < 2*shadowRadius; d += 0.05 {
				east, up, north = eye[0]+ray[0]*d, eye[1]+ray[1]*d, -eye[2]-ray[2]*d
				if h, ok := l.ground(east, north); ok && up <= h {
					up, hit = h, true
					break
				}
			}
			if !hit || math.Hypot(east, north) > shadowRadius-10 {
				continue
			}
			a, b := pixel(on, x, y), pixel(off, x, y)
			ground, post := sunGap(l, east, up, north, azimuth, elevation)
			if post > -0.5 || a.r > 2*a.b && a.r-a.b > 50 || math.Hypot(east, north) < 1 {
				continue // the post or its shadow
			}
			seen++
			ratio := luminance(a) / luminance(b)
			isDark := ratio < 0.93
			if isDark {
				dark++
			}
			if ratio > 1.07 {
				brighter++
			}
			// Ground that faces away from the sun gets none with or without shadows, so nothing changes there.
			const step = 0.5
			he, _ := l.ground(east+step, north)
			hw, _ := l.ground(east-step, north)
			hn, _ := l.ground(east, north+step)
			hs, _ := l.ground(east, north-step)
			sin, cos := math.Sincos(azimuth * math.Pi / 180)
			facing := math.Tan(elevation*math.Pi/180) - (he-hw)/(2*step)*sin - (hn-hs)/(2*step)*cos
			if ground > clearMargin && facing > 0.04 {
				sure++
				if isDark {
					sureDark++
				}
			}
			if ground < -0.03 {
				lit++
				if isDark {
					litDark++
				}
			}
			if opposite, _ := sunGap(l, east, up, north, azimuth+180, elevation); opposite > clearMargin {
				oppositeSure++
				if isDark {
					oppositeDark++
				}
			}
		}
	}
	part := func(a, b int) float64 { return 100 * float64(a) / math.Max(1, float64(b)) }
	fmt.Printf("sun azimuth %g, elevation %g: shadows darken %.2f%% of the %d ground points seen near the marker\n", azimuth, elevation, part(dark, seen), seen)
	fmt.Printf("  surely in shadow by the raw tile: %d points (%.2f%%), %.1f%% of them dark in the capture\n", sure, part(sure, seen), part(sureDark, sure))
	fmt.Printf("  surely sunlit by the raw tile: %d points, %.2f%% of them dark in the capture\n", lit, part(litDark, lit))
	fmt.Printf("  control, shadows expected for the opposite sun: %d points, %.1f%% of them dark in the capture\n", oppositeSure, part(oppositeDark, oppositeSure))
	if sure < 100 {
		fmt.Println("  the real slopes are too shallow to cast a shadow worth measuring with this sun")
	}
	return seen > 1000 && brighter == 0 && part(litDark, lit) < 2 && (sure < 100 || part(sureDark, sure) > 90), nil
}

func main() {
	if len(os.Args) != 8 {
		fmt.Fprintln(os.Stderr, `usage: check_terrain_shadow ON.png OFF.png TILE.json "<camera>" "<looking>" AZIMUTH ELEVATION`)
		os.Exit(2)
	}
	finish(checkShadow(os.Args[1:]))
}
