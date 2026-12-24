// Command relief-morphology measures the sizes of ground relief in mm on a
// height grid, using measured heights only. See README.md.
package main

import (
	"bytes"
	"crypto/sha256"
	"encoding/binary"
	"encoding/json"
	"flag"
	"fmt"
	"log"
	"math"
	"os"
	"path/filepath"
	"sort"
)

// Num is a number that may be UNKNOWN (NaN), and says so in JSON.
type Num float64

func (n Num) MarshalJSON() ([]byte, error) {
	if math.IsNaN(float64(n)) {
		return []byte(`"UNKNOWN"`), nil
	}
	return json.Marshal(float64(n))
}

// Row is one element size, for things standing up or for hollows.
type Row struct {
	Relief             string
	ElementMM          float64
	Known              int
	Coverage           Num // known results / measured heights
	CertainCoverage    Num // see Certain
	MeanMM             Num // over the known places of this size
	MeanSamePlacesMM   Num // over the places known at every size
	Compact, Between   int
	Long, Cut, TooThin int
	MedianWidthMM      Num // whole shapes only
	MedianHeightMM     Num
	Whole              []Shape
}

func median(v []float64) Num {
	if len(v) == 0 {
		return Num(math.NaN())
	}
	sort.Float64s(v)
	return Num((v[(len(v)-1)/2] + v[len(v)/2]) / 2)
}

// Measure runs every element size, smallest first. Shapes under three cells
// wide are counted as too thin and never sized.
func Measure(g Grid, sizes []float64, minHeight float64) []Row {
	var rows []Row
	for _, hollow := range []bool{false, true} {
		hats := make([][]float64, len(sizes))
		for i, side := range sizes {
			hats[i] = TopHat(g, g.Radius(side), hollow)
		}
		for i, side := range sizes {
			r := g.Radius(side)
			row := Row{Relief: "standing up", ElementMM: float64(2*r+1) * g.MM}
			if hollow {
				row.Relief = "hollow"
			}
			sum, sameSum, same := 0.0, 0.0, 0
			for p, v := range hats[i] {
				if v != v {
					continue
				}
				row.Known++
				sum += v
				// NaN reach grows with size, so the last size is the strictest.
				if last := hats[len(hats)-1][p]; last == last {
					same++
					sameSum += v
				}
			}
			measured := float64(g.Count[Measured])
			row.Coverage = Num(float64(row.Known) / measured)
			row.CertainCoverage = Num(float64(Certain(g, r, hollow)) / measured)
			row.MeanMM = Num(sum / float64(row.Known))
			row.MeanSamePlacesMM = Num(sameSum / float64(same))
			var widths, heights []float64
			for _, s := range Shapes(hats[i], g.W, g.H, g.MM, minHeight) {
				switch {
				case s.Cut:
					row.Cut++
					continue
				case s.Width < 3*g.MM:
					row.TooThin++
					continue
				case s.Kind == "compact":
					row.Compact++
				case s.Kind == "long":
					row.Long++
				default:
					row.Between++
				}
				widths, heights = append(widths, s.Width), append(heights, s.Height)
				row.Whole = append(row.Whole, s)
			}
			row.MedianWidthMM, row.MedianHeightMM = median(widths), median(heights)
			rows = append(rows, row)
		}
	}
	return rows
}

// readMask reads the Sol 3 file: columns, rows, then x, y, z (m), shape, observed.
// An unobserved height is made up or outside the patch. The file gives both a number
// and does not say which is which, so both are Unknown and neither is used. The 1 mm spacing is checked, not trusted.
func readMask(data []byte) (Grid, error) {
	if len(data) < 8 {
		return Grid{}, fmt.Errorf("file too short")
	}
	w, h := int(int32(binary.LittleEndian.Uint32(data))), int(int32(binary.LittleEndian.Uint32(data[4:])))
	if w < 2 || h < 2 || w > 1<<15 || h > 1<<15 || len(data) != 8+14*w*h {
		return Grid{}, fmt.Errorf("%d x %d cells do not fit %d bytes", w, h, len(data))
	}
	at := func(i, k int) float64 {
		return float64(math.Float32frombits(binary.LittleEndian.Uint32(data[8+14*i+4*k:])))
	}
	// The square morphological footprint is meaningful only on a finite,
	// regular orthogonal 1 mm grid. Verify both basis vectors and every edge.
	const tolMM = .01
	type step2 struct{ x, y float64 }
	edge := func(i, j int) step2 {
		return step2{1000 * (at(j, 0) - at(i, 0)), 1000 * (at(j, 1) - at(i, 1))}
	}
	dx, dy := edge(0, 1), edge(0, w)
	finiteXY := func(i int) bool {
		for _, k := range []int{0, 1} {
			v := at(i, k)
			if math.IsNaN(v) || math.IsInf(v, 0) {
				return false
			}
		}
		return true
	}
	if !finiteXY(0) || !finiteXY(1) || !finiteXY(w) ||
		math.Abs(math.Hypot(dx.x, dx.y)-1) > tolMM ||
		math.Abs(math.Hypot(dy.x, dy.y)-1) > tolMM ||
		math.Abs(dx.x*dy.x+dx.y*dy.y) > tolMM {
		return Grid{}, fmt.Errorf("grid basis is not finite, orthogonal and 1 mm")
	}
	z, state := make([]float64, w*h), make([]State, w*h)
	for i := range z {
		if !finiteXY(i) {
			return Grid{}, fmt.Errorf("cell %d has a nonfinite coordinate", i)
		}
		z[i] = at(i, 2) * 1000
		finite := !math.IsNaN(z[i]) && !math.IsInf(z[i], 0)
		if finite && data[8+14*i+13] == 1 {
			state[i] = Measured
		}
		for _, n := range []int{i + 1, i + w} {
			if n >= w*h || (n == i+1 && n%w == 0) {
				continue
			}
			actual, expected := edge(i, n), dx
			if n == i+w {
				expected = dy
			}
			if !finiteXY(n) || math.Hypot(actual.x-expected.x, actual.y-expected.y) > tolMM {
				return Grid{}, fmt.Errorf("cells %d and %d do not follow the grid basis", i, n)
			}
		}
	}
	return NewGrid(w, h, 1, z, state), nil
}

func main() {
	log.SetFlags(0)
	mask := flag.String("mask", "", "Sol 3 mask.bin (read only)")
	out := flag.String("out", "", "JSON file to write, under artifacts/")
	minHeight := flag.Float64("height", 3, "least height of a shape in mm (chosen)")
	flag.Parse()
	if *mask == "" || *out == "" {
		log.Fatal("give -mask and -out")
	}
	data, err := os.ReadFile(*mask)
	if err != nil {
		log.Fatal(err)
	}
	g, err := readMask(data)
	if err != nil {
		log.Fatal(err)
	}
	rows := Measure(g, []float64{5, 9, 15, 25, 41}, *minHeight)
	fmt.Printf("measured %d, unknown %d (made up or outside the patch, not used), of %d places\n", g.Count[Measured], g.Count[Unknown], len(g.Z))
	fmt.Println("relief       element  coverage  certain   mean  same-places | compact between long cut thin | median width height (mm)")
	for _, r := range rows {
		fmt.Printf("%-12s %4.0f mm   %5.1f%%   %5.1f%%  %5.2f  %5.2f       | %5d %7d %4d %4d %4d | %5.1f %5.1f\n", r.Relief, r.ElementMM, 100*r.Coverage, 100*r.CertainCoverage,
			r.MeanMM, r.MeanSamePlacesMM, r.Compact, r.Between, r.Long, r.Cut, r.TooThin, r.MedianWidthMM, r.MedianHeightMM)
	}
	var text bytes.Buffer
	e := json.NewEncoder(&text)
	e.SetIndent("", " ")
	if err := e.Encode(map[string]any{
		"input_sha256": fmt.Sprintf("%x", sha256.Sum256(data)), "spacing_mm": g.MM,
		"measured": g.Count[Measured], "unknown_made_up_or_outside": g.Count[Unknown],
		"chosen": map[string]any{"least_height_mm": *minHeight, "compact_below": compactBelow, "long_from": longFrom, "least_width_cells": 3},
		"scope":  "one patch seen from one place; not a claim about Mars, minerals or materials", "rows": rows,
	}); err != nil {
		log.Fatal(err)
	}
	if err := os.MkdirAll(filepath.Dir(*out), 0o755); err != nil {
		log.Fatal(err)
	}
	if err := writeNewFile(*out, text.Bytes()); err != nil {
		log.Fatal(err)
	}
}

func writeNewFile(path string, data []byte) error {
	f, err := os.OpenFile(path, os.O_WRONLY|os.O_CREATE|os.O_EXCL, 0o644)
	if err != nil {
		return err
	}
	_, err = f.Write(data)
	closeErr := f.Close()
	if err != nil {
		return err
	}
	return closeErr
}
