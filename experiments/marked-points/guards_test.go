package main

import (
	"encoding/binary"
	"math"
	"os"
	"path/filepath"
	"testing"
)

func TestReadMaskRejectsNonMetricGrid(t *testing.T) {
	for _, name := range []string{"regular", "sheared", "NaN coordinate", "reversed edge"} {
		t.Run(name, func(t *testing.T) {
			const w, h = 3, 3
			data := binary.LittleEndian.AppendUint32(nil, w)
			data = binary.LittleEndian.AppendUint32(data, h)
			for i := 0; i < w*h; i++ {
				x, y := float32(i%w)*.001, float32(i/w)*.001
				if name == "sheared" {
					x += float32(i/w) * .0006
					y *= .8
				}
				if i == 4 && name == "NaN coordinate" {
					x = float32(math.NaN())
				}
				if i == 4 && name == "reversed edge" {
					x = 0
				}
				for _, v := range []float32{x, y, .25} {
					data = binary.LittleEndian.AppendUint32(data, math.Float32bits(v))
				}
				data = append(data, 1, 1)
			}
			path := filepath.Join(t.TempDir(), "mask.bin")
			if err := os.WriteFile(path, data, 0600); err != nil {
				t.Fatal(err)
			}
			_, _, err := readMask(path)
			if (err == nil) != (name == "regular") {
				t.Fatalf("%s: %v", name, err)
			}
		})
	}
}

func TestValidateRejectsInvalidMarks(t *testing.T) {
	g := &Ground{Cols: 20, Rows: 20, MetresPerSample: .1, Z: make([]float64, 400), Class: make([]uint8, 400)}
	for i := range g.Class {
		g.Class[i] = 1
	}
	f, err := newRelief(g, .4)
	if err != nil {
		t.Fatal(err)
	}
	reg := Region{0, 0, 2, 2}
	good := Stone{1, 1, .1, .08, 0}
	if err := validate(f, reg, []Stone{good}, 0); err != nil {
		t.Fatal(err)
	}
	for _, bad := range []Stone{{1, 1, .1, -.08, 0}, {1, 1, .1, .2, 0}, {1, 1, .1, math.NaN(), 0}, {1, 1, .1, .08, math.Inf(1)}, {1, 1, .1, .08, math.Pi}} {
		if err := validate(f, reg, []Stone{bad}, 0); err == nil {
			t.Errorf("invalid mark accepted: %+v", bad)
		}
	}
	// Discs are disjoint (1 cm edge-to-edge), but the model requires 2 cm.
	pair := []Stone{good, {1.21, 1, .1, .08, 0}}
	if err := validate(f, reg, pair, 0); err != nil {
		t.Fatal("non-overlap control:", err)
	}
	if err := validate(f, reg, pair, .02); err == nil {
		t.Fatal("minimum gap violation accepted")
	}
}

func TestExclusiveResults(t *testing.T) {
	path := filepath.Join(t.TempDir(), "run")
	if err := prepareResultDirectory(path); err != nil {
		t.Fatal(err)
	}
	file := filepath.Join(path, "heldout-1.json")
	if err := writeNewResult(file, []byte("sentinel")); err != nil {
		t.Fatal(err)
	}
	if err := prepareResultDirectory(path); err == nil {
		t.Fatal("existing run accepted")
	}
	if err := writeNewResult(file, []byte("new")); err == nil {
		t.Fatal("overwrite accepted")
	}
	b, err := os.ReadFile(file)
	if err != nil || string(b) != "sentinel" {
		t.Fatalf("receipt corrupted: %q %v", b, err)
	}
}
