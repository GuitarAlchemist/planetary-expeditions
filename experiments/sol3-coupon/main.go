// Command sol3-coupon turns one folder of coupon captures into a receipt: what
// was drawn, how the coarser levels differ from the 1 mm picture, and GPU time.
package main

import (
	"bytes"
	"crypto/sha256"
	"encoding/hex"
	"encoding/json"
	"flag"
	"fmt"
	"image"
	"image/png"
	"math"
	"os"
	"os/exec"
	"path/filepath"
	"regexp"
	"runtime/debug"
	"sort"
	"strconv"
	"strings"
)

type shot struct {
	Name        string             `json:"name"`
	SHA256      string             `json:"sha256"`
	Triangles   int                `json:"ground_triangles,omitempty"`
	GPU         map[string]float64 `json:"gpu_ms,omitempty"`
	Against     map[string]float64 `json:"against_1mm,omitempty"`
	AgainstOff  map[string]float64 `json:"against_material_off,omitempty"`
	AgainstGrid map[string]float64 `json:"against_grid,omitempty"`
	img         image.Image
}

func must[T any](v T, err error) T {
	if err != nil {
		fmt.Fprintln(os.Stderr, "refused:", err)
		os.Exit(1)
	}
	return v
}

func git(args ...string) string {
	return strings.TrimSpace(string(must(exec.Command("git", args...).Output())))
}

func digest(path string) string {
	s := sha256.Sum256(must(os.ReadFile(path)))
	return hex.EncodeToString(s[:])
}

func load(root, name string) *shot {
	dir := filepath.Join(root, name)
	raw := must(os.ReadFile(filepath.Join(dir, "01-applied.png")))
	s := &shot{Name: name, SHA256: digest(filepath.Join(dir, "01-applied.png")), img: must(png.Decode(bytes.NewReader(raw)))}
	if m := regexp.MustCompile(`ground_triangles=(\d+)`).FindSubmatch(must(os.ReadFile(filepath.Join(dir, "log.txt")))); m != nil {
		s.Triangles = must(strconv.Atoi(string(m[1])))
	}
	var total []float64
	for i, line := range strings.Fields(string(must(os.ReadFile(filepath.Join(dir, "gpu.csv"))))) {
		if i > 30 { // the header, then a warm-up that includes the capture
			f := strings.Split(line, ",")
			total = append(total, must(strconv.ParseFloat(f[len(f)-1], 64)))
		}
	}
	if len(total) >= 60 {
		sort.Float64s(total)
		s.GPU = map[string]float64{"frames": float64(len(total)), "p50": total[len(total)/2], "p95": total[len(total)*95/100]}
	}
	return s
}

func grey(m image.Image, x, y int) float64 {
	r, g, b, _ := m.At(x, y).RGBA()
	return (0.2126*float64(r) + 0.7152*float64(g) + 0.0722*float64(b)) / 257
}

// compare looks at ground pixels only: those unlike the empty top-right corner.
// Fine contrast is the RMS step between neighbouring pixels.
func compare(fine, coarse image.Image) map[string]float64 {
	b := fine.Bounds()
	if b != coarse.Bounds() {
		must(0, fmt.Errorf("pictures of different sizes"))
	}
	empty := fine.At(b.Max.X-1, 0)
	var n, diff, a2, c2, only float64
	for y := 140; y < b.Max.Y; y++ { // below the labels
		for x := 1; x < b.Max.X; x++ {
			inFine, inCoarse := fine.At(x, y) != empty, coarse.At(x, y) != empty
			if inFine != inCoarse {
				only++
			}
			if !inFine || !inCoarse || fine.At(x-1, y) == empty || coarse.At(x-1, y) == empty {
				continue
			}
			n++
			f, c := grey(fine, x, y), grey(coarse, x, y)
			diff += math.Abs(f - c)
			a2 += math.Pow(f-grey(fine, x-1, y), 2)
			c2 += math.Pow(c-grey(coarse, x-1, y), 2)
		}
	}
	return map[string]float64{"ground_pixels": n, "mean_abs_difference_of_255": diff / n, "fine_contrast_ratio": math.Sqrt(c2 / a2), "ground_in_one_picture_only_pixels": only}
}

// shapeShots pairs each view without and with the material. Only ground may
// change: empty background and label pixels must be the same in both.
func shapeShots(root string) (all []*shot) {
	for _, view := range []string{"rover", "close"} {
		for _, step := range []string{"1", "2"} {
			off, on := load(root, view+"-"+step+"-off"), load(root, view+"-"+step+"-on")
			b := off.img.Bounds()
			empty, outside, changed := off.img.At(b.Max.X-1, 0), 0.0, 0.0
			for y := range b.Max.Y {
				for x := range b.Max.X {
					o, n := off.img.At(x, y), on.img.At(x, y)
					_, g, _, _ := o.RGBA()
					if o == n {
						continue
					}
					changed++
					if o == empty || n == empty || g>>8 > 200 { // the labels are the only bright yellow
						outside++
					}
				}
			}
			c := compare(off.img, on.img)
			delete(c, "ground_in_one_picture_only_pixels")
			c["changed_pixels"], c["changed_pixels_outside_ground"] = changed, outside
			on.AgainstOff = c
			all = append(all, off, on)
		}
		all = append(all, load(root, view+"-1-mask"))
	}
	return all
}

// stereoShots pairs each view on the 1 mm grid with the surface from the points.
func stereoShots(root string) (all []*shot) {
	for _, view := range []string{"rover", "close", "side"} {
		grid, surface := load(root, view+"-grid"), load(root, view+"-stereo")
		surface.AgainstGrid = compare(grid.img, surface.img)
		all = append(all, grid, surface, load(root, view+"-provenance"))
	}
	return all
}

// codeTree is the Git tree of the source as it is on disk now, committed or
// not. It works in a copy of the index, so nothing gets staged.
func codeTree() string {
	index := filepath.Join(must(os.MkdirTemp("", "code-tree")), "index")
	run := func(args ...string) string {
		c := exec.Command("git", args...)
		c.Env = append(os.Environ(), "GIT_INDEX_FILE="+index)
		c.Dir = git("rev-parse", "--show-toplevel")
		return strings.TrimSpace(string(must(c.Output())))
	}
	run("read-tree", "HEAD")
	run("add", "--", "src", "experiments", "scripts", "PlanetaryExpeditions.slnx")
	return run("write-tree")
}

func main() {
	root := flag.String("captures", "", "folder written by Capture.ps1")
	exe := flag.String("exe", "", "the executable that drew them")
	source := flag.String("source", "", "the coupon source folder")
	maskPath := flag.String("mask", "", "compare this exported mask with the photo instead, and write to -captures")
	reference := flag.String("reference", "", "folder with the Sol 3 photo, for -mask")
	shape := flag.Bool("shape", false, "the captures show the shape mask and material")
	meshes := flag.String("witness", "", "check the exported meshes in this folder against the raw points instead, and write to -captures")
	points := flag.String("points", "", "folder with the Sol 3 stereo points, for -witness")
	stereo := flag.String("stereo", "", "folder with the stereo points: the captures show the surface made from them")
	witnessed := flag.String("witnessed", "", "folder with witness.json for that surface")
	flag.Parse()
	if *meshes != "" {
		witnessCheck(*meshes, *points, *source, *root)
		return
	}
	if *maskPath != "" {
		photoCheck(*maskPath, *reference, *source, *root)
		return
	}
	r := map[string]any{"schema": "planetary-sol3-coupon-receipt/1", "mandate": "MARS-LEGO-VULKAN-02", "status": "HOLD",
		"source_id": "mars2020-sol3-lego-seed-garden-dense/1",
		"source_sha256": map[string]string{
			"terrain-tile.npz": digest(filepath.Join(*source, "terrain-tile.npz")), "receipt.json": digest(filepath.Join(*source, "receipt.json"))},
		"source_counts": map[string]int{"observed": 585321, "inferred": 65140},
		"grid_mm":       1, "scale": "true size, no exaggeration",
		"app_sha256": digest(strings.TrimSuffix(*exe, filepath.Ext(*exe)) + ".dll"),
		"limits": []string{
			"Observed heights are the highest point in each 1 mm bin of one stereo view, not a survey. Inferred heights are made up.",
			"Hidden rock backs and overhangs are curtains between neighbouring samples.",
			"Colour, sky and sun are assumed. No SuperCam brick, texture or shader is used.",
			"GPU times come from one machine at idle clocks: compare levels, do not quote them as performance.",
			"Rights to the source are unresolved: captures and this receipt's inputs stay local.",
		}}
	r["commit"] = git("rev-parse", "HEAD")
	r["code_tree"] = codeTree()
	r["uncommitted_changes"] = git("status", "--porcelain") != ""
	var shots []*shot
	if *shape {
		r["mandate"] = "MARS-LEGO-SHAPE-03"
		shots = shapeShots(*root)
		r["material"] = "ILLUSTRATIVE: colours, dust and grain are assumed; no PBR value is measured"
		if check := filepath.Join(filepath.Dir(*root), "shape03", "photo-check.json"); must(os.Stat(check)) != nil {
			r["photo_check"] = json.RawMessage(must(os.ReadFile(check)))
		}
	}
	views := []string{"rover", "close"}
	again := []string{"provenance-1", "again-4", "again-2", "again-1", "stock-now"}
	if *shape || *stereo != "" {
		views, again = nil, again[4:]
	}
	if *stereo != "" {
		r["mandate"] = "MARS-LEGO-DEMO-04"
		shots = stereoShots(*root)
		r["material"] = "ILLUSTRATIVE: colours, dust and grain are assumed; no PBR value is measured"
		r["points_sha256"] = digest(filepath.Join(*stereo, "xyr.IMG"))
		r["witness"] = json.RawMessage(must(os.ReadFile(filepath.Join(*witnessed, "witness.json"))))
		r["limits"] = []string{
			"One viewpoint. The backs of stones were not seen and are not drawn: from the side the surface has open gaps.",
			"Small gaps inside a seen surface are closed with made-up triangles, amber in the provenance picture.",
			"The points are NASA's filtered product, not raw matches. The witness uses the same points, so it is not an accuracy check.",
			"Colour, sky and sun are assumed.",
			"GPU times come from one machine at changing clocks: do not quote them as performance.",
			"Rights to the source are unresolved: captures and this receipt's inputs stay local.",
		}
	}
	for _, view := range views {
		fine := load(*root, view+"-1")
		shots = append(shots, fine)
		for _, step := range []string{"2", "4"} {
			s := load(*root, view+"-"+step)
			s.Against = compare(fine.img, s.img)
			shots = append(shots, s)
		}
	}
	for _, n := range again {
		shots = append(shots, load(*root, n))
	}
	r["captures"] = shots
	r["stock_picture_unchanged"] = "NOT_MEASURED"
	if _, err := os.Stat(filepath.Join(*root, "stock-before")); err == nil {
		r["stock_picture_unchanged"] = load(*root, "stock-before").SHA256 == shots[len(shots)-1].SHA256
	}
	if i, ok := debug.ReadBuildInfo(); ok {
		r["receipt_tool"] = i.GoVersion
	}
	out := must(json.MarshalIndent(r, "", "  "))
	must(0, os.WriteFile(filepath.Join(*root, "receipt.json"), append(out, '\n'), 0o644))
	fmt.Println(string(out))
}
