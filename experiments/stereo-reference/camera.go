package main

import (
	"encoding/xml"
	"errors"
	"fmt"
	"io"
	"math"
)

type vec [3]float64

func (a vec) dot(b vec) float64 { return a[0]*b[0] + a[1]*b[1] + a[2]*b[2] }
func (a vec) sub(b vec) vec     { return vec{a[0] - b[0], a[1] - b[1], a[2] - b[2]} }
func (a vec) add(b vec) vec     { return vec{a[0] + b[0], a[1] + b[1], a[2] + b[2]} }
func (a vec) mul(s float64) vec { return vec{s * a[0], s * a[1], s * a[2]} }
func (a vec) cross(b vec) vec {
	return vec{a[1]*b[2] - a[2]*b[1], a[2]*b[0] - a[0]*b[2], a[0]*b[1] - a[1]*b[0]}
}
func finite(x float64) bool { return !math.IsNaN(x) && !math.IsInf(x, 0) }
func (a vec) finite() bool  { return finite(a[0]) && finite(a[1]) && finite(a[2]) }
func (a vec) norm() float64 { return math.Sqrt(a.dot(a)) }
func (a vec) unit() (vec, error) {
	n := a.norm()
	if !finite(n) || n < 1e-12 {
		return vec{}, errors.New("zero or invalid direction")
	}
	return a.mul(1 / n), nil
}

type camera struct{ C, A, H, V, O, R vec }
type lens struct {
	axis, right, up, optical vec
	focal                    float64
}

func (c camera) validate() (lens, error) {
	if !c.C.finite() || !c.A.finite() || !c.H.finite() || !c.V.finite() || !c.O.finite() || !c.R.finite() {
		return lens{}, errors.New("nonfinite CAHVOR vector")
	}
	a, e := c.A.unit()
	if e != nil {
		return lens{}, e
	}
	o, e := c.O.unit()
	if e != nil {
		return lens{}, e
	}
	if math.Abs(c.A.norm()-1) > 1e-4 || math.Abs(c.O.norm()-1) > 1e-4 {
		return lens{}, errors.New("camera axes are not unit within label precision")
	}
	right, e := c.H.sub(a.mul(c.H.dot(a))).unit()
	if e != nil {
		return lens{}, e
	}
	up, e := right.cross(a).unit()
	if e != nil {
		return lens{}, e
	}
	vertical := c.V.sub(a.mul(c.V.dot(a)))
	f := vertical.norm()
	if !finite(f) || f <= 0 || vertical.dot(up) >= 0 {
		return lens{}, errors.New("degenerate or inverted camera vertical axis")
	}
	return lens{a, right, up, o, f}, nil
}

// project models the original distorted CAHVOR pixels. The axis in the
// published label is used in the denominator; only O is normalized for tau.
func (c camera) project(point vec, l lens) (float64, float64, error) {
	d := point.sub(c.C)
	ahead := d.dot(l.optical)
	if !d.finite() || ahead <= 1e-12 {
		return 0, 0, errors.New("invalid or behind-camera point")
	}
	side := d.sub(l.optical.mul(ahead))
	tau := side.dot(side) / (ahead * ahead)
	mu := c.R[0] + c.R[1]*tau + c.R[2]*tau*tau
	p := d.add(side.mul(mu))
	den := p.dot(c.A)
	if den <= 1e-12 {
		return 0, 0, errors.New("distorted direction behind camera")
	}
	x, y := p.dot(c.H)/den, p.dot(c.V)/den
	if !finite(x) || !finite(y) {
		return 0, 0, errors.New("nonfinite projection")
	}
	return x, y, nil
}

// rectifiedRay is the centered pinhole reference, pixel centers including +.5.
func (l lens) rectifiedRay(x, y, w, h int) vec {
	return l.axis.add(l.right.mul((float64(x) + .5 - float64(w)/2) / l.focal)).sub(l.up.mul((float64(y) + .5 - float64(h)/2) / l.focal))
}

// XML matches local names regardless of namespace prefix. Duplicate camera
// models are refused; this is not a general PDS archive decoder.
type posXML struct {
	X *float64 `xml:"x_position"`
	Y *float64 `xml:"y_position"`
	Z *float64 `xml:"z_position"`
}
type unitXML struct {
	X *float64 `xml:"x_unit"`
	Y *float64 `xml:"y_unit"`
	Z *float64 `xml:"z_unit"`
}
type pixXML struct {
	X *float64 `xml:"x_pixel"`
	Y *float64 `xml:"y_pixel"`
	Z *float64 `xml:"z_pixel"`
}
type radialXML struct {
	C0 *float64 `xml:"c0"`
	C1 *float64 `xml:"c1"`
	C2 *float64 `xml:"c2"`
}
type cahvorXML struct {
	C posXML    `xml:"Vector_Center"`
	A unitXML   `xml:"Vector_Axis"`
	H pixXML    `xml:"Vector_Horizontal"`
	V pixXML    `xml:"Vector_Vertical"`
	O unitXML   `xml:"Vector_Optical"`
	R radialXML `xml:"Radial_Terms"`
}
type axisXML struct {
	Name     string `xml:"axis_name"`
	Sequence int    `xml:"sequence_number"`
	Elements int    `xml:"elements"`
}
type imageXML struct {
	AxisOrder string `xml:"axis_index_order"`
	Offset    int64  `xml:"offset"`
	Element   struct {
		Type string `xml:"data_type"`
	} `xml:"Element_Array"`
	Axes []axisXML `xml:"Axis_Array"`
}
type label struct {
	camera camera
	w, h   int
	offset int64
}

func readLabel(r io.Reader) (label, error) {
	dec := xml.NewDecoder(r)
	var model cahvorXML
	var im imageXML
	seenModel, seenImage := false, false
	for {
		tok, e := dec.Token()
		if e == io.EOF {
			break
		}
		if e != nil {
			return label{}, e
		}
		st, ok := tok.(xml.StartElement)
		if !ok {
			continue
		}
		switch st.Name.Local {
		case "CAHVOR_Model":
			if seenModel {
				return label{}, errors.New("multiple CAHVOR models")
			}
			seenModel = true
			if e = dec.DecodeElement(&model, &st); e != nil {
				return label{}, e
			}
		case "Array_3D_Image":
			if seenImage {
				return label{}, errors.New("multiple 3D images")
			}
			seenImage = true
			if e = dec.DecodeElement(&im, &st); e != nil {
				return label{}, e
			}
		}
	}
	if !seenModel || !seenImage {
		return label{}, errors.New("missing camera or XYZ image")
	}
	if im.Offset < 0 || im.Element.Type != "IEEE754MSBSingle" || im.AxisOrder != "Last Index Fastest" || len(im.Axes) != 3 || im.Axes[0].Name != "Band" || im.Axes[0].Elements != 3 || im.Axes[0].Sequence != 1 || im.Axes[1].Name != "Line" || im.Axes[1].Sequence != 2 || im.Axes[2].Name != "Sample" || im.Axes[2].Sequence != 3 {
		return label{}, fmt.Errorf("unsupported XYZ layout: %+v", im)
	}
	vectors := [6][3]*float64{{model.C.X, model.C.Y, model.C.Z}, {model.A.X, model.A.Y, model.A.Z}, {model.H.X, model.H.Y, model.H.Z}, {model.V.X, model.V.Y, model.V.Z}, {model.O.X, model.O.Y, model.O.Z}, {model.R.C0, model.R.C1, model.R.C2}}
	var values [6]vec
	for i, v := range vectors {
		for k, x := range v {
			if x == nil {
				return label{}, errors.New("missing required CAHVOR component")
			}
			values[i][k] = *x
		}
	}
	c := camera{values[0], values[1], values[2], values[3], values[4], values[5]}
	if _, err := c.validate(); err != nil {
		return label{}, err
	}
	w, h := im.Axes[2].Elements, im.Axes[1].Elements
	if w <= 0 || h <= 0 || w > 4096 || h > 4096 {
		return label{}, errors.New("XYZ dimensions out of diagnostic bounds")
	}
	return label{c, w, h, im.Offset}, nil
}
