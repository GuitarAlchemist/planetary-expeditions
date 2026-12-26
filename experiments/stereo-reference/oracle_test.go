package main

import (
	"encoding/binary"
	"math"
	"strings"
	"testing"
)

func fixture() label {
	return label{camera: camera{C: vec{1, 2, 3}, A: vec{0, 0, 1}, H: vec{100, 0, 2}, V: vec{0, 100, 1}, O: vec{0, 0, 1}}, w: 5, h: 3, offset: 16}
}
func cube(l label) []byte {
	n := l.w * l.h
	b := make([]byte, int(l.offset)+12*n)
	for y := 0; y < l.h; y++ {
		for x := 0; x < l.w; x++ {
			p := l.camera.C.add(vec{float64(x-2) / 100, float64(y-1) / 100, 1})
			for k := 0; k < 3; k++ {
				i := int(l.offset) + 4*(k*n+y*l.w+x)
				binary.BigEndian.PutUint32(b[i:i+4], math.Float32bits(float32(p[k])))
			}
		}
	}
	return b
}
func TestSyntheticProjectionAndMutations(t *testing.T) {
	l := fixture()
	b := cube(l)
	got, err := audit(l, b, 1)
	if err != nil || got.Samples != 15 || got.Max > 2e-5 || got.Invalid != 0 {
		t.Fatalf("exact camera failed: %+v %v", got, err)
	}
	mutant := l
	mutant.camera.H[2] += .25
	shifted, err := audit(mutant, b, 1)
	if err != nil || shifted.P50 < .24 {
		t.Fatalf("principal-point mutant not detected: %+v %v", shifted, err)
	}
	wrong := l
	wrong.camera.R = vec{.1, 0, 0}
	radial, err := audit(wrong, b, 1)
	if err != nil || radial.Max < .2 {
		t.Fatalf("radial distortion mutant missed: %+v %v", radial, err)
	}
	if _, err := audit(l, b[:len(b)-1], 1); err == nil {
		t.Fatal("accepted truncated image")
	}
	if _, err := audit(l, b, 0); err == nil {
		t.Fatal("accepted zero stride")
	}
	// All-zero source point means no observation, not a valid point at camera origin.
	for k := 0; k < 3; k++ {
		i := int(l.offset) + 4*k*l.w*l.h
		binary.BigEndian.PutUint32(b[i:i+4], 0)
	}
	got, err = audit(l, b, 1)
	if err != nil || got.Samples != 14 || got.Missing != 1 {
		t.Fatalf("missing point handling: %+v %v", got, err)
	}
}
func TestRectifiedCameraBasisAndNonlinearProjection(t *testing.T) {
	c := fixture().camera
	l, err := c.validate()
	if err != nil {
		t.Fatal(err)
	}
	ray := l.rectifiedRay(2, 1, 5, 3)
	if ray != l.axis {
		t.Fatal("center ray not axis")
	}
	ray = l.rectifiedRay(3, 2, 5, 3)
	u, v, err := c.project(c.C.add(ray), l)
	if err != nil || math.Abs(u-3) > 1e-9 || math.Abs(v-2) > 1e-9 {
		t.Fatalf("pixel center mismatch %.9f %.9f %v", u, v, err)
	}
	c.R = vec{.1, .2, .3}
	l, _ = c.validate()
	u, v, err = c.project(c.C.add(vec{.2, .1, 1}), l)
	tau := .05
	mu := .1 + .2*tau + .3*tau*tau
	if err != nil || math.Abs(u-(2+20*(1+mu))) > 1e-10 || math.Abs(v-(1+10*(1+mu))) > 1e-10 {
		t.Fatalf("wrong distortion %.9f %.9f", u, v)
	}
	if _, _, err := c.project(c.C.add(vec{0, 0, -1}), l); err == nil {
		t.Fatal("behind-camera point accepted")
	}
	c.A = vec{}
	if _, err := c.validate(); err == nil {
		t.Fatal("zero axis accepted")
	}
}
func TestLabelParsing(t *testing.T) {
	const model = `<geom:CAHVOR_Model><Vector_Center><x_position>1</x_position><y_position>2</y_position><z_position>3</z_position></Vector_Center><Vector_Axis><x_unit>0</x_unit><y_unit>0</y_unit><z_unit>1</z_unit></Vector_Axis><Vector_Horizontal><x_pixel>100</x_pixel><y_pixel>0</y_pixel><z_pixel>2</z_pixel></Vector_Horizontal><Vector_Vertical><x_pixel>0</x_pixel><y_pixel>100</y_pixel><z_pixel>1</z_pixel></Vector_Vertical><Vector_Optical><x_unit>0</x_unit><y_unit>0</y_unit><z_unit>1</z_unit></Vector_Optical><Radial_Terms><c0>0</c0><c1>0</c1><c2>0</c2></Radial_Terms></geom:CAHVOR_Model>`
	const image = `<Array_3D_Image><offset>16</offset><axis_index_order>Last Index Fastest</axis_index_order><Element_Array><data_type>IEEE754MSBSingle</data_type></Element_Array><Axis_Array><axis_name>Band</axis_name><sequence_number>1</sequence_number><elements>3</elements></Axis_Array><Axis_Array><axis_name>Line</axis_name><sequence_number>2</sequence_number><elements>3</elements></Axis_Array><Axis_Array><axis_name>Sample</axis_name><sequence_number>3</sequence_number><elements>5</elements></Axis_Array></Array_3D_Image>`
	l, err := readLabel(strings.NewReader(`<Product xmlns:geom="urn:test:geom">` + model + image + `</Product>`))
	if err != nil || l != fixture() {
		t.Fatalf("label %+v %v", l, err)
	}
	for _, data := range []string{model + model + image, model + strings.Replace(image, "IEEE754MSBSingle", "SignedMSB2", 1), image, model + strings.Replace(image, "<elements>5", "<elements>5000", 1), strings.Replace(model, "<c1>0</c1>", "", 1) + image, model + strings.Replace(image, "Last Index Fastest", "First Index Fastest", 1), model + strings.Replace(image, "<sequence_number>3</sequence_number>", "<sequence_number>2</sequence_number>", 1), model + strings.Replace(image, "<axis_index_order>Last Index Fastest</axis_index_order>", "", 1)} {
		if _, err := readLabel(strings.NewReader("<Product>" + data + "</Product>")); err == nil {
			t.Fatal("invalid label accepted")
		}
	}
}

func TestSourcePin(t *testing.T) {
	if checkHash([]byte("abc"), "ba7816bf8f01cfea414140de5dae2223b00361a396177a9cb410ff61f20015ad") != nil {
		t.Fatal("correct pin failed")
	}
	if checkHash([]byte("abd"), "ba7816bf8f01cfea414140de5dae2223b00361a396177a9cb410ff61f20015ad") == nil {
		t.Fatal("mutation accepted")
	}
	if checkHash([]byte("abc"), "short") == nil {
		t.Fatal("short pin accepted")
	}
}
