// Checks the fixed solar-disc captures; no model or shader result chooses the allowed mask.
package main

import (
	"bytes"
	"encoding/csv"
	"fmt"
	"image"
	"image/png"
	"math"
	"os"
	"path/filepath"
	"strconv"
	"strings"
)

var required = map[string]string{
	"jezero-clear": "yes", "jezero-moved": "yes", "jezero-behind-eye": "no", "jezero-low": "open", "jezero-set": "no", "jezero-returned": "yes",
	"phobos-clear": "yes", "phobos-mars-edge": "open", "phobos-behind-mars": "no", "phobos-returned": "yes", "phobos-below-ground": "no",
	"deimos-clear": "yes", "deimos-mars-edge": "open", "deimos-behind-mars": "no", "deimos-returned": "yes", "deimos-below-ground": "no",
}

type expectation struct {
	Name, Seen                  string
	X, Y, Narrow, Wide          float64
	CaptureWidth, CaptureHeight int
}

func parseExpectations(table []byte) ([]expectation, error) {
	reader := csv.NewReader(bytes.NewReader(table))
	reader.FieldsPerRecord = 17
	rows, err := reader.ReadAll()
	if err != nil {
		return nil, err
	}
	if len(rows) != len(required)+1 || strings.Join(rows[0], ",") != "picture,seen,x,y,narrow,wide,sun_az,sun_el,look_az,look_el,eye_x,eye_y,eye_z,fov_radians,width,height,ground_witness_m" {
		return nil, fmt.Errorf("incomplete or unknown solar-disc plan")
	}
	seen := map[string]bool{}
	out := make([]expectation, 0, len(required))
	for _, row := range rows[1:] {
		name, want := row[0], row[1]
		if required[name] != want || want == "" || seen[name] {
			return nil, fmt.Errorf("missing, repeated or altered expectation %s", name)
		}
		seen[name] = true
		var vals [15]float64
		for i := range vals {
			v, e := strconv.ParseFloat(row[i+2], 64)
			if e != nil || math.IsNaN(v) || math.IsInf(v, 0) {
				return nil, fmt.Errorf("invalid numeric value for %s", name)
			}
			vals[i] = v
		}
		if vals[2] < 0 || vals[3] < vals[2] || (want != "no" && vals[2] <= 0) {
			return nil, fmt.Errorf("invalid disc diameter for %s", name)
		}
		if vals[5] < -90 || vals[5] > 90 || vals[7] < -90 || vals[7] > 90 || vals[11] <= 0 || vals[11] >= math.Pi || vals[12] <= 0 || vals[13] <= 0 || vals[12] != math.Trunc(vals[12]) || vals[13] != math.Trunc(vals[13]) || vals[12]*vals[13] > 8_388_608 {
			return nil, fmt.Errorf("invalid scene context for %s", name)
		}
		if strings.HasSuffix(name, "-below-ground") && (vals[14] <= 0 || vals[5] != -40) {
			return nil, fmt.Errorf("missing independent near-ground witness for %s", name)
		}
		out = append(out, expectation{Name: name, Seen: want, X: vals[0], Y: vals[1], Narrow: vals[2], Wide: vals[3], CaptureWidth: int(vals[12]), CaptureHeight: int(vals[13])})
	}
	return out, nil
}

func missing(format string, values ...any) {
	fmt.Printf("NOT_MEASURED "+format+"\n", values...)
	os.Exit(2)
}
func read(name string, limit int64) []byte {
	info, err := os.Stat(name)
	if err != nil || !info.Mode().IsRegular() || info.Size() > limit {
		missing("invalid or missing input %s", name)
	}
	data, err := os.ReadFile(name)
	if err != nil || int64(len(data)) > limit {
		missing("invalid input %s", name)
	}
	return data
}
func load(folder, name string) image.Image {
	path := filepath.Join(folder, name+".png")
	raw := read(path, 64<<20)
	if len(raw) < 25 || raw[24] != 8 {
		missing("%s: expected 8-bit PNG", path)
	}
	cfg, err := png.DecodeConfig(bytes.NewReader(raw))
	if err != nil || cfg.Width <= 0 || cfg.Height <= 0 || int64(cfg.Width)*int64(cfg.Height) > 8_388_608 {
		missing("%s: invalid dimensions", path)
	}
	picture, err := png.Decode(bytes.NewReader(raw))
	if err != nil {
		missing("%s: %v", path, err)
	}
	return picture
}

func compare(e expectation, before, after image.Image) (string, string) {
	if before.Bounds() != after.Bounds() {
		return "NOT_MEASURED", "different sizes"
	}
	reach := e.Wide/2 + 1 // includes partially covered edge pixels, not a precise diameter estimator
	changed, outside, darker := 0, 0, 0
	sumX, sumY := 0.0, 0.0
	size := before.Bounds()
	if e.CaptureWidth > 0 && (size.Dx() != e.CaptureWidth || size.Dy() != e.CaptureHeight) {
		return "NOT_MEASURED", "dimensions differ from pinned scene context"
	}
	if e.Seen == "yes" && (!image.Pt(int(e.X), int(e.Y)).In(size)) {
		return "NOT_MEASURED", "expected visible center outside image"
	}
	for y := size.Min.Y; y < size.Max.Y; y++ {
		for x := size.Min.X; x < size.Max.X; x++ {
			r0, g0, b0, a0 := before.At(x, y).RGBA()
			r1, g1, b1, a1 := after.At(x, y).RGBA()
			if a0 != 0xffff || a1 != 0xffff {
				return "NOT_MEASURED", "nonopaque capture"
			}
			if r0 == r1 && g0 == g1 && b0 == b1 {
				continue
			}
			changed++
			if r1 < r0 || g1 < g0 || b1 < b0 {
				darker++
			}
			px, py := float64(x)+0.5, float64(y)+0.5
			sumX, sumY = sumX+px, sumY+py
			if math.Hypot(px-e.X, py-e.Y) > reach {
				outside++
			}
		}
	}
	ok := true
	detail := fmt.Sprintf("%d pixels changed, %d outside the disc, %d darker", changed, outside, darker)
	switch e.Seen {
	case "no":
		ok = changed == 0
	case "open":
		if outside != 0 || darker != 0 {
			return "FAIL", detail
		}
		return "OBSERVED", detail + "; partial occlusion needs independent inspection"
	case "yes":
		area := math.Pi / 4 * e.Narrow * e.Wide
		most := math.Pi * reach * reach
		ok = outside == 0 && darker == 0 && float64(changed) >= area/2 && float64(changed) <= most+4
		if changed > 0 {
			shift := math.Hypot(sumX/float64(changed)-e.X, sumY/float64(changed)-e.Y)
			red, green, blue, _ := after.At(int(e.X), int(e.Y)).RGBA()
			white := min(red, green, blue) >= 0xfa00
			ok = ok && shift < 0.75 && white
			detail += fmt.Sprintf("; area %.1f, center %.2f pixels off, white middle %t", area, shift, white)
		}
	default:
		return "NOT_MEASURED", "unknown expectation"
	}
	if !ok {
		return "FAIL", detail
	}
	return "PASS", detail
}

func main() {
	if len(os.Args) != 3 {
		missing("usage: solar-disc-check <off folder> <on folder>")
	}
	off, err := filepath.EvalSymlinks(os.Args[1])
	if err != nil {
		missing("%v", err)
	}
	on, err := filepath.EvalSymlinks(os.Args[2])
	if err != nil {
		missing("%v", err)
	}
	off, err = filepath.Abs(off)
	if err != nil {
		missing("%v", err)
	}
	on, err = filepath.Abs(on)
	if err != nil {
		missing("%v", err)
	}
	if strings.EqualFold(off, on) {
		missing("two distinct capture folders required")
	}
	table := read(filepath.Join(off, "solar-disc-expected.csv"), 1<<20)
	if !bytes.Equal(table, read(filepath.Join(on, "solar-disc-expected.csv"), 1<<20)) {
		missing("different views, suns or window sizes")
	}
	rows, err := parseExpectations(table)
	if err != nil {
		missing("%v", err)
	}
	failed, absent := false, false
	for _, e := range rows {
		status, detail := compare(e, load(off, e.Name), load(on, e.Name))
		fmt.Printf("%s %s (%s): %s\n", status, e.Name, e.Seen, detail)
		failed = failed || status == "FAIL"
		absent = absent || status == "NOT_MEASURED"
	}
	if failed {
		os.Exit(1)
	}
	if absent {
		os.Exit(2)
	}
}
