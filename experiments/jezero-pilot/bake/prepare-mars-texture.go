package main

import (
	"fmt"
	"image/jpeg"
	"math"
	"os"
	"sort"
)

func check(e error) {
	if e != nil {
		panic(e)
	}
}
func main() {
	f, e := os.Open("Mars.jpg")
	check(e)
	im, e := jpeg.Decode(f)
	check(e)
	f.Close()
	b := im.Bounds()
	const w, h = 1024, 512
	if b.Dx() != 2*b.Dy() {
		panic("not 2:1")
	}
	out := make([]byte, 0, w*h*4)
	l := make([]float64, 0, w*h)
	for y := 0; y < h; y++ {
		for x := 0; x < w; x++ {
			x0, x1 := x*b.Dx()/w, (x+1)*b.Dx()/w
			y0, y1 := y*b.Dy()/h, (y+1)*b.Dy()/h
			var c [3]uint64
			for iy := y0; iy < y1; iy++ {
				for ix := x0; ix < x1; ix++ {
					r, g, b, _ := im.At(ix, iy).RGBA()
					c[0] += uint64(r >> 8)
					c[1] += uint64(g >> 8)
					c[2] += uint64(b >> 8)
				}
			}
			n := uint64((x1 - x0) * (y1 - y0))
			rr, gg, bb := byte(c[0]/n), byte(c[1]/n), byte(c[2]/n)
			out = append(out, rr, gg, bb, 255)
			l = append(l, .2126*float64(rr)+.7152*float64(gg)+.0722*float64(bb))
		}
	}
	sort.Float64s(l)
	check(os.WriteFile("mars-viking-1024x512.rgba", out, 0644))
	fmt.Printf("source=%dx%d output=%d bytes p05/50/95 encoded luma = %.1f/%.1f/%.1f; spread %.1f\n", b.Dx(), b.Dy(), len(out), l[len(l)/20], l[len(l)/2], l[len(l)*19/20], math.Abs(l[len(l)*19/20]-l[len(l)/20]))
	for _, p := range [][2]int{{0, 0}, {512, 70}, {512, 256}, {800, 300}, {512, 460}} {
		i := (p[1]*w + p[0]) * 4
		fmt.Printf("%v %v\n", p, out[i:i+4])
	}
}
