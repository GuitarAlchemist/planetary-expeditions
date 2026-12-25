package main

import (
	"math"
	"testing"
)

func TestNativeCropExactBitsAndNoDataRefusal(t *testing.T) {
	g := fixture(5)
	for i := range g.Values {
		g.Values[i] = float32(i) * .1
	}
	g.Source.FirstColumn = 10
	g.Source.FirstRow = 20
	c, b, err := crop(g, 1, 3, 2, 4)
	if err != nil {
		t.Fatal(err)
	}
	if c.Columns != 3 || c.Rows != 3 || c.Source.FirstColumn != 11 || c.Source.FirstRow != 22 || c.SHA256 != digest(b) || c.post(0, 0) != g.post(1, 2) {
		t.Fatal("native crop metadata changed")
	}
	for r := 0; r < 3; r++ {
		for x := 0; x < 3; x++ {
			if math.Float32bits(g.Values[(r+2)*5+x+1]) != le.Uint32(b[4*(r*3+x):]) {
				t.Fatal("native post mutated")
			}
		}
	}
	g.Values[11] = g.NoData
	if _, _, err = crop(g, 1, 3, 2, 4); err == nil {
		t.Fatal("unknown crop post accepted")
	}
}
