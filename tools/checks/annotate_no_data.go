// Command annotate_no_data marks the gap in a capture of the deliberate missing-data control, so that nobody takes it
// for a fault in the join. It is for people only: no check reads its output, and it never writes to the capture.
//
// Usage: go run tools/checks/annotate_no_data.go tools/checks/terrain.go CAPTURE.png PREVIEW.png
//
// The exit code is 2 if the capture has no such gap or the preview would replace it.
package main

import (
	"errors"
	"fmt"
	"image"
	"image/color"
	"image/draw"
	"image/png"
	"os"
)

const (
	callout = "TEST NO DATA"
	dotSize = 3
)

// glyphs are the 5 x 5 dots of the letters the callout uses, row by row from the top.
var glyphs = map[rune]string{
	'A': "0111010001111111000110001",
	'D': "1111010001100011000111110",
	'E': "1111110000111101000011111",
	'N': "1000111001101011001110001",
	'O': "0111010001100011000101110",
	'S': "0111110000011100000111110",
	'T': "1111100100001000010000100",
}

// gapAt returns the rows of the tallest run of sky below some ground in one image column.
func gapAt(img image.Image, sky rgb, x, height int) (top, bottom int) {
	ground, start := false, 0
	for y := height / 4; y <= height; y++ {
		if y < height && pixel(img, x, y).near(sky) {
			continue
		}
		if ground && y-start > bottom-top {
			top, bottom = start, y
		}
		ground, start = true, y+1
	}
	return top, bottom
}

func annotate(capturePath, previewPath string) error {
	img, err := loadImage(capturePath)
	if err != nil {
		return err
	}
	if from, err := os.Stat(capturePath); err != nil {
		return err
	} else if to, err := os.Stat(previewPath); err == nil && os.SameFile(from, to) {
		return errors.New("the preview would replace the capture")
	}

	width, height := img.Bounds().Dx(), img.Bounds().Dy()
	x := width / 2
	top, bottom := gapAt(img, pixel(img, width-1, height/4), x, height)
	if bottom-top < 10 {
		return errors.New("no gap in the ground to mark")
	}

	preview := image.NewRGBA(image.Rect(0, 0, width, height))
	draw.Draw(preview, preview.Bounds(), img, img.Bounds().Min, draw.Src)
	fill := func(x, y, w, h int, c color.Color) {
		draw.Draw(preview, image.Rect(x, y, x+w, y+h), image.NewUniform(c), image.Point{}, draw.Src)
	}
	ink, paper := color.RGBA{255, 255, 255, 255}, color.RGBA{170, 0, 110, 255}

	// A box below the gap, with a line up to the middle of it.
	boxWidth, boxHeight := (len(callout)*6+3)*dotSize, 9*dotSize
	left, boxTop := x-boxWidth/2, min(bottom+30, height-boxHeight)
	middle := (top + bottom) / 2
	fill(x-1, middle, 3, boxTop-middle, paper)
	fill(x-5, middle-5, 11, 11, paper)
	fill(left, boxTop, boxWidth, boxHeight, paper)
	for i, letter := range callout {
		for dot, on := range glyphs[letter] {
			if on == '1' {
				fill(left+(2+i*6+dot%5)*dotSize, boxTop+(2+dot/5)*dotSize, dotSize, dotSize, ink)
			}
		}
	}

	file, err := os.Create(previewPath)
	if err != nil {
		return err
	}
	if err := png.Encode(file, preview); err != nil {
		file.Close()
		return err
	}
	fmt.Printf("marked the gap in rows %d to %d of column %d: %s\n", top, bottom-1, x, previewPath)
	return file.Close()
}

func main() {
	if len(os.Args) != 3 {
		fmt.Fprintln(os.Stderr, "usage: annotate_no_data CAPTURE.png PREVIEW.png")
		os.Exit(2)
	}
	if err := annotate(os.Args[1], os.Args[2]); err != nil {
		fmt.Fprintln(os.Stderr, "cannot annotate:", err)
		os.Exit(2)
	}
}
