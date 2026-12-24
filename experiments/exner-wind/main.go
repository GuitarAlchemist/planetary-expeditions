package main

import (
	"flag"
	"fmt"
	"image"
	"image/color"
	"image/png"
	"math"
	"os"
	"slices"
)

func main() {
	picture := flag.String("png", "", "write depth before (top) and after (bottom) to this file")
	flag.Parse()
	if err := demo(*picture); err != nil {
		fmt.Fprintln(os.Stderr, "exner-wind:", err)
		os.Exit(1)
	}
}

// demo blows one heap of sand over a bumpy fixed bed.
func demo(picture string) error {
	const nx, ny = 96, 48
	bed, h := make([]float64, nx*ny), make([]float64, nx*ny)
	for c := range bed {
		x, y := float64(c%nx), float64(c/nx)
		bed[c] = 0.3 * math.Sin(x/7) * math.Cos(y/9)
		h[c] = math.Max(0, 1.5-0.02*((x-22)*(x-22)+(y-24)*(y-24)))
	}
	law := Law{K: 0.01, Threshold: 1, Cover: 0.2, SlopeGain: 1, Porosity: 0.4}
	s, err := NewSim(nx, ny, 1, bed, h, 3, 0.5, Closed, law)
	if err != nil {
		return err
	}
	fmt.Println("SYNTHETIC AND HYPOTHETICAL: invented wind, sand and ground. Not a prediction for Mars.")
	dt, start := s.MaxStep(), s.GrainVolume()
	fmt.Printf("largest step %.4g, used as is\n step  centre x  centre y  lowest depth  highest  mass error  cells limited\n", dt)
	for n := 0; n <= 75; n++ {
		if n%15 == 0 {
			x, y := s.Centre()
			fmt.Printf("%5d  %8.3f  %8.3f  %12.3g  %7.3f  %10.2g  %d\n", n, x, y,
				slices.Min(s.H), slices.Max(s.H), s.GrainVolume()/start-1, s.Limited)
		}
		if n < 75 {
			if err := s.Step(dt); err != nil {
				return err
			}
		}
	}
	if picture == "" {
		return nil
	}
	const zoom = 6
	img := image.NewGray(image.Rect(0, 0, nx*zoom, (2*ny+1)*zoom))
	for y := 0; y < 2*ny+1; y++ {
		for x := 0; x < nx; x++ {
			v := 1.0 // white line between the two maps
			if y < ny {
				v = h[y*nx+x] / 1.5
			} else if y > ny {
				v = s.H[(y-ny-1)*nx+x] / 1.5
			}
			for p := 0; p < zoom*zoom; p++ {
				img.SetGray(x*zoom+p%zoom, y*zoom+p/zoom, color.Gray{Y: uint8(255 * math.Sqrt(math.Min(1, v)))})
			}
		}
	}
	f, err := os.OpenFile(picture, os.O_WRONLY|os.O_CREATE|os.O_EXCL, 0o644)
	if err != nil {
		return err
	}
	if err := png.Encode(f, img); err != nil {
		f.Close()
		return err
	}
	return f.Close()
}
