package main

import (
	"archive/zip"
	"bytes"
	"crypto/sha256"
	"encoding/binary"
	"encoding/hex"
	"encoding/json"
	"errors"
	"fmt"
	"io"
	"math"
	"os"
	"path/filepath"
	"strings"
)

// Everything else is checked against the hashes these receipts carry.
var pinned = map[string]string{
	"sol22/receipt.json":    "dd20952f477ef35bc47b3125bec80c6b96c86eee72b8abc9b57b0bf20dfceaba",
	"sol3/receipt.json":     "2443bea3f17ce8e97828e73326dcb50cad1cf22e35f70f5282175630d258df0d",
	"sol3/terrain-tile.npz": "c57aeaebd127870f9e1dc0b06bdefd5893c5746c63449e609b6e3d2c49d11515",
}

type vec [3]float64

func (a vec) add(b vec) vec     { return vec{a[0] + b[0], a[1] + b[1], a[2] + b[2]} }
func (a vec) sub(b vec) vec     { return vec{a[0] - b[0], a[1] - b[1], a[2] - b[2]} }
func (a vec) mul(s float64) vec { return vec{a[0] * s, a[1] * s, a[2] * s} }
func (a vec) dot(b vec) float64 { return a[0]*b[0] + a[1]*b[1] + a[2]*b[2] }
func (a vec) norm() float64     { return math.Sqrt(a.dot(a)) }
func (a vec) cross(b vec) vec {
	return vec{a[1]*b[2] - a[2]*b[1], a[2]*b[0] - a[0]*b[2], a[0]*b[1] - a[1]*b[0]}
}

func digest(b []byte) string {
	h := sha256.Sum256(b)
	return hex.EncodeToString(h[:])
}

// readPinned refuses a file whose bytes are not the expected ones.
func readPinned(path, want string) ([]byte, error) {
	b, err := os.ReadFile(path)
	if err != nil {
		return nil, err
	}
	if got := digest(b); got != want {
		return nil, fmt.Errorf("%s: SHA-256 %s, want %s", filepath.Base(path), got, want)
	}
	return b, nil
}

// Camera is a CAHVOR model; C in metres, image coordinates in pixels.
type Camera struct {
	C vec `json:"Vector_Center"`
	A vec `json:"Vector_Axis"`
	H vec `json:"Vector_Horizontal"`
	V vec `json:"Vector_Vertical"`
	O vec `json:"Vector_Optical"`
	R vec `json:"Radial_Terms"`
}

func (c Camera) project(p vec) (x, y float64) {
	d, o := p.sub(c.C), c.O.mul(1/c.O.norm())
	xi := d.dot(o)
	side := d.sub(o.mul(xi))
	tau := side.dot(side) / (xi * xi)
	d = d.add(side.mul(c.R[0] + c.R[1]*tau + c.R[2]*tau*tau))
	a := d.dot(c.A)
	return d.dot(c.H) / a, d.dot(c.V) / a
}

// focal lengths in pixels.
func (c Camera) focal() (fx, fy float64) { return c.A.cross(c.H).norm(), c.A.cross(c.V).norm() }

// Cloud is the XYZ map on the left camera's pixel grid, metres, ROVER_NAV_FRAME.
type Cloud struct {
	W, H        int
	P           []vec
	OK          []bool
	Left, Right Camera
}

type file struct{ Name, SHA256 string }

type sol22Receipt struct {
	Rad []struct {
		Eye     string
		Vectors Camera
		Files   []file
	}
	Xyr struct {
		Offset int
		Shape  [3]int
		Valid  int `json:"valid_nonzero_finite_triplets"`
		Files  []file
	}
}

func loadSol22(dir string) (*Cloud, map[string]string, error) {
	used := map[string]string{"sol22/receipt.json": pinned["sol22/receipt.json"]}
	b, err := readPinned(filepath.Join(dir, "receipt.json"), pinned["sol22/receipt.json"])
	if err != nil {
		return nil, nil, err
	}
	var r sol22Receipt
	if err = json.Unmarshal(b, &r); err != nil {
		return nil, nil, err
	}
	if len(r.Rad) != 2 || r.Rad[0].Eye != "left" || r.Rad[1].Eye != "right" {
		return nil, nil, errors.New("receipt does not list a left and right camera")
	}
	files := append([]file{}, r.Xyr.Files...)
	for _, eye := range r.Rad {
		files = append(files, eye.Files[0]) // the label: source of the camera vectors
	}
	var raw []byte
	for _, f := range files {
		if b, err = readPinned(filepath.Join(dir, f.Name), f.SHA256); err != nil {
			return nil, nil, err
		}
		used["sol22/"+f.Name] = f.SHA256
		if f.Name == "xyr.IMG" {
			raw = b
		}
	}
	c := decodeXYZ(raw[r.Xyr.Offset:], r.Xyr.Shape[2], r.Xyr.Shape[1])
	c.Left, c.Right = r.Rad[0].Vectors, r.Rad[1].Vectors
	n := 0
	for _, ok := range c.OK {
		if ok {
			n++
		}
	}
	if n != r.Xyr.Valid {
		return nil, nil, fmt.Errorf("%d valid points, receipt says %d", n, r.Xyr.Valid)
	}
	return c, used, nil
}

// decodeXYZ reads three big-endian float32 planes. A point counts only if all
// three values are finite and non-zero, the rule used by the acquisition.
func decodeXYZ(b []byte, w, h int) *Cloud {
	c := &Cloud{W: w, H: h, P: make([]vec, w*h), OK: make([]bool, w*h)}
	for i := range c.P {
		c.OK[i] = true
		for k := range 3 {
			v := float64(math.Float32frombits(binary.BigEndian.Uint32(b[4*(k*w*h+i):])))
			if v == 0 || math.IsNaN(v) || math.IsInf(v, 0) {
				c.OK[i] = false
			}
			c.P[i][k] = v
		}
	}
	return c
}

// npy is one little-endian, C-order NumPy array.
type npy struct {
	Shape []int
	Data  []float64
}

func readNPZ(b []byte) (map[string]npy, error) {
	z, err := zip.NewReader(bytes.NewReader(b), int64(len(b)))
	if err != nil {
		return nil, err
	}
	out := map[string]npy{}
	for _, f := range z.File {
		r, err := f.Open()
		if err != nil {
			return nil, err
		}
		b, err := io.ReadAll(r)
		r.Close()
		if err != nil {
			return nil, err
		}
		if len(b) < 10 || string(b[:6]) != "\x93NUMPY" || b[6] != 1 {
			return nil, fmt.Errorf("%s: not a version 1 npy file", f.Name)
		}
		end := 10 + int(binary.LittleEndian.Uint16(b[8:]))
		head, body := string(b[10:end]), b[end:]
		if !strings.Contains(head, "'fortran_order': False") {
			return nil, fmt.Errorf("%s: unsupported order", f.Name)
		}
		a, n := npy{}, 1
		dims := head[strings.Index(head, "(")+1 : strings.Index(head, ")")]
		for _, s := range strings.Split(dims, ",") {
			if s = strings.TrimSpace(s); s != "" {
				d := 0
				fmt.Sscan(s, &d)
				a.Shape = append(a.Shape, d)
				n *= d
			}
		}
		a.Data = make([]float64, n)
		for i := range a.Data {
			switch {
			case strings.Contains(head, "'|b1'"):
				a.Data[i] = float64(body[i])
			case strings.Contains(head, "'<f4'"):
				a.Data[i] = float64(math.Float32frombits(binary.LittleEndian.Uint32(body[4*i:])))
			case strings.Contains(head, "'<f8'"):
				a.Data[i] = math.Float64frombits(binary.LittleEndian.Uint64(body[8*i:]))
			default:
				return nil, fmt.Errorf("%s: unsupported type", f.Name)
			}
		}
		out[strings.TrimSuffix(f.Name, ".npy")] = a
	}
	return out, nil
}
