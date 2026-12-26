package main

import (
	"bytes"
	"crypto/sha256"
	"encoding/binary"
	"encoding/hex"
	"encoding/json"
	"errors"
	"flag"
	"fmt"
	"math"
	"os"
	"sort"
	"strings"
)

type receipt struct {
	Samples int     `json:"samples"`
	Missing int     `json:"missing"`
	Invalid int     `json:"invalid_projection"`
	P50     float64 `json:"median_px"`
	P95     float64 `json:"p95_px"`
	Max     float64 `json:"max_px"`
	Fov     float64 `json:"rectified_vertical_fov_degrees"`
}

func audit(l label, b []byte, stride int) (receipt, error) {
	lens, e := l.camera.validate()
	if e != nil {
		return receipt{}, e
	}
	if stride < 1 || stride > 128 {
		return receipt{}, errors.New("stride must be 1..128")
	}
	n := l.w * l.h
	size := int64(12) * int64(n)
	if l.offset > int64(len(b)) || int64(len(b))-l.offset != size {
		return receipt{}, errors.New("XYZ image length differs from label")
	}
	data := b[l.offset : l.offset+size]
	errorsPx := make([]float64, 0, n/(stride*stride)+1)
	s := receipt{Fov: 2 * math.Atan(float64(l.h)/(2*lens.focal)) * 180 / math.Pi}
	for y := 0; y < l.h; y += stride {
		for x := 0; x < l.w; x += stride {
			i := y*l.w + x
			var p vec
			for k := 0; k < 3; k++ {
				off := 4 * (k*n + i)
				p[k] = float64(math.Float32frombits(binary.BigEndian.Uint32(data[off : off+4])))
			}
			if p == (vec{}) {
				s.Missing++
				continue
			}
			if !p.finite() {
				s.Invalid++
				continue
			}
			u, v, e := l.camera.project(p, lens)
			if e != nil {
				s.Invalid++
				continue
			}
			errorsPx = append(errorsPx, math.Hypot(u-float64(x), v-float64(y)))
		}
	}
	s.Samples = len(errorsPx)
	if s.Samples == 0 {
		return s, errors.New("no valid XYZ samples")
	}
	sort.Float64s(errorsPx)
	quant := func(p float64) float64 {
		at := p * float64(len(errorsPx)-1)
		lo := int(at)
		hi := int(math.Ceil(at))
		return errorsPx[lo] + (at-float64(lo))*(errorsPx[hi]-errorsPx[lo])
	}
	s.P50 = quant(.5)
	s.P95 = quant(.95)
	s.Max = errorsPx[len(errorsPx)-1]
	return s, nil
}
func checkHash(b []byte, pin string) error {
	expected, e := hex.DecodeString(strings.TrimSpace(pin))
	if e != nil || len(expected) != sha256.Size {
		return errors.New("invalid expected SHA256")
	}
	got := sha256.Sum256(b)
	if !bytes.Equal(expected, got[:]) {
		return errors.New("source SHA256 mismatch")
	}
	return nil
}
func run() error {
	lp := flag.String("label", "", "local XYZ label")
	labelPin := flag.String("label-sha256", "", "optional expected label SHA256")
	xyzPin := flag.String("xyz-sha256", "", "optional expected XYZ SHA256")
	xp := flag.String("xyz", "", "local native XYZ image")
	stride := flag.Int("stride", 8, "sample every N pixels")
	maxError := flag.Float64("max-error", .001, "maximum acceptable error, pixels")
	flag.Parse()
	if *lp == "" || *xp == "" || !finite(*maxError) || *maxError <= 0 {
		return errors.New("label, xyz and positive finite max-error required")
	}
	if (*labelPin == "") != (*xyzPin == "") {
		return errors.New("supply both hashes or neither")
	}
	labelBytes, e := os.ReadFile(*lp)
	if e != nil {
		return e
	}
	if *labelPin != "" {
		if e = checkHash(labelBytes, *labelPin); e != nil {
			return e
		}
	}
	l, e := readLabel(bytes.NewReader(labelBytes))
	if e != nil {
		return e
	}
	stat, e := os.Stat(*xp)
	if e != nil {
		return e
	}
	if stat.Size() > 256*1024*1024 {
		return errors.New("XYZ file too large for diagnostic")
	}
	b, e := os.ReadFile(*xp)
	if e != nil {
		return e
	}
	if *xyzPin != "" {
		if e = checkHash(b, *xyzPin); e != nil {
			return e
		}
	}
	s, e := audit(l, b, *stride)
	if e != nil {
		return e
	}
	enc := json.NewEncoder(os.Stdout)
	enc.SetIndent("", "  ")
	if e = enc.Encode(s); e != nil {
		return e
	}
	if s.Invalid != 0 || s.Max > *maxError {
		return fmt.Errorf("reprojection gate failed: %d invalid, max %.9g > %.9g", s.Invalid, s.Max, *maxError)
	}
	return nil
}
func main() {
	if e := run(); e != nil {
		fmt.Fprintln(os.Stderr, e)
		os.Exit(2)
	}
}
