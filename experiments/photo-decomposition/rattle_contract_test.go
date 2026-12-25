package main

import "testing"

// The Rattle theorem proves each channel formula for all RGB8 inputs. This
// independent witness checks that the actual Go buffer, edge and PNG paths
// implement those formulas. It is coverage of the Go port, not a Go proof.
func TestRattlePixelContractWitness(t *testing.T) {
	weights := [5]int{1, 4, 6, 4, 1}
	bound := func(at, size int) int {
		if at < 0 {
			return 0
		}
		if at >= size {
			return size - 1
		}
		return at
	}
	oraclePass := func(src Raster, step int, vertical bool) Raster {
		out := Raster{src.W, src.H, make([]int16, len(src.Pix))}
		for y := 0; y < src.H; y++ {
			for x := 0; x < src.W; x++ {
				for channel := 0; channel < 3; channel++ {
					sum := 8
					for i, w := range weights {
						delta := (i - 2) * step
						u, v := x, y
						if vertical {
							v = bound(y+delta, src.H)
						} else {
							u = bound(x+delta, src.W)
						}
						sum += w * int(src.Pix[(v*src.W+u)*3+channel])
					}
					out.Pix[(y*src.W+x)*3+channel] = int16(sum / 16)
				}
			}
		}
		return out
	}
	checked := 0
	for _, size := range [][2]int{{1, 1}, {2, 3}, {17, 19}, {65, 67}} {
		w, h := size[0], size[1]
		input := Raster{w, h, make([]int16, w*h*3)}
		for y := 0; y < h; y++ {
			for x := 0; x < w; x++ {
				i := 3 * (y*w + x)
				input.Pix[i] = int16((x*37 + y*97) % 256)
				input.Pix[i+1] = int16(255 * ((x + y) % 2))
				input.Pix[i+2] = int16((x*x + 19*y*y + 8) % 256)
			}
		}
		prev := input
		levels := [4]Raster{input}
		for n, step := range steps {
			expected := oraclePass(oraclePass(prev, step, false), step, true)
			actual := blur(prev, step)
			if !identical(expected, actual) {
				t.Fatalf("tap formula mismatch at %v, radius %d", size, step)
			}
			for _, sample := range actual.Pix {
				if sample < 0 || sample > 255 {
					t.Fatal("blur escaped RGB8")
				}
			}
			levels[n+1] = actual
			prev = actual
			checked += len(actual.Pix)
		}
		bands := decompose(input)
		for band, actual := range bands {
			for i, value := range actual.Pix {
				expected := levels[3].Pix[i]
				if band > 0 {
					expected = levels[3-band].Pix[i] - levels[4-band].Pix[i]
				}
				if value != expected || value < -255 || value > 255 {
					t.Fatalf("band %d sample %d: got %d expected %d", band, i, value, expected)
				}
			}
			encoded, err := codedPNG(actual)
			if err != nil {
				t.Fatal(err)
			}
			decoded, err := readBand(encoded)
			if err != nil || !identical(actual, decoded) {
				t.Fatalf("band %d signed PNG mismatch: %v", band, err)
			}
			bands[band] = decoded
		}
		reconstructed, err := recompose(bands)
		if err != nil || !identical(input, reconstructed) {
			t.Fatalf("round-trip failed at %v: %v", size, err)
		}
	}
	t.Logf("checked %d actual Go blur-channel outputs; exact signed codec/recomposition", checked)
}
