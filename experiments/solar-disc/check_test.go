package main

import (
	"fmt"
	"image"
	"image/color"
	"sort"
	"strings"
	"testing"
)

func TestPlan(t *testing.T) {
	names := make([]string, 0, len(required))
	for k := range required {
		names = append(names, k)
	}
	sort.Strings(names)
	text := []string{"picture,seen,x,y,narrow,wide,sun_az,sun_el,look_az,look_el,eye_x,eye_y,eye_z,fov_radians,width,height,ground_witness_m"}
	for _, k := range names {
		elev, witness := 20, 0
		if strings.HasSuffix(k, "-below-ground") {
			elev = -40
			witness = 4
		}
		text = append(text, fmt.Sprintf("%s,%s,5,5,4,4,280,%d,280,%d,0,1,0,0.8,10,10,%d", k, required[k], elev, elev, witness))
	}
	valid := strings.Join(text, "\n")
	if _, e := parseExpectations([]byte(valid)); e != nil {
		t.Fatal(e)
	}
	cases := map[string]string{"duplicate": strings.Join(append(append([]string{}, text[:len(text)-1]...), text[1]), "\n"), "missing": strings.Join(text[:len(text)-1], "\n"), "nonfinite": strings.Replace(valid, ",5,5,4,4", ",NaN,5,4,4", 1), "bad diameter": strings.Replace(valid, ",5,5,4,4", ",5,5,-1,4", 1), "wrong header": strings.Replace(valid, "picture,seen", "wrong,seen", 1), "wrong expectation": strings.Replace(valid, "jezero-clear,yes", "jezero-clear,no", 1)}
	for n, v := range cases {
		t.Run(n, func(t *testing.T) {
			if _, e := parseExpectations([]byte(v)); e == nil {
				t.Fatal("accepted malformed plan")
			}
		})
	}
}
func TestPixels(t *testing.T) {
	makeImage := func(disc, leak bool) *image.NRGBA {
		im := image.NewNRGBA(image.Rect(0, 0, 10, 10))
		for y := 0; y < 10; y++ {
			for x := 0; x < 10; x++ {
				im.SetNRGBA(x, y, color.NRGBA{A: 255})
			}
		}
		if disc {
			for y := 4; y <= 5; y++ {
				for x := 4; x <= 5; x++ {
					im.SetNRGBA(x, y, color.NRGBA{R: 255, G: 255, B: 255, A: 255})
				}
			}
		}
		if leak {
			im.SetNRGBA(0, 0, color.NRGBA{R: 255, A: 255})
		}
		return im
	}
	off := makeImage(false, false)
	on := makeImage(true, false)
	bad := makeImage(true, true)
	for _, v := range []struct {
		name, seen, want string
		after            image.Image
	}{{"visible", "yes", "PASS", on}, {"exterior mutant", "yes", "FAIL", bad}, {"hidden no effect", "no", "PASS", off}, {"hidden leak", "no", "FAIL", on}, {"open is advisory", "open", "OBSERVED", off}} {
		t.Run(v.name, func(t *testing.T) {
			got, s := compare(expectation{Name: "fixture", Seen: v.seen, X: 5, Y: 5, Narrow: 2, Wide: 2, CaptureWidth: 10, CaptureHeight: 10}, off, v.after)
			if got != v.want {
				t.Fatalf("%s (%s), expected %s", got, s, v.want)
			}
		})
	}
}
