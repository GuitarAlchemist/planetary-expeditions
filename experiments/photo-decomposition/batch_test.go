package main

import (
	"bytes"
	"encoding/json"
	"fmt"
	"image"
	"image/color"
	"image/jpeg"
	"image/png"
	"os"
	"path/filepath"
	"strings"
	"testing"
)

func localPhoto(id, file, sha string, w, h int) BatchPhoto {
	source := "synthetic-" + id
	return BatchPhoto{ID: id, SourceID: source, URL: "https://mars.nasa.gov/mars2020/multimedia/raw-images/" + source, File: file, SHA256: sha, Camera: "synthetic", ClassCandidate: "unknown", Sol: 1, Width: w, Height: h}
}
func syntheticBatchImage(w, h int) *image.NRGBA {
	im := image.NewNRGBA(image.Rect(0, 0, w, h))
	for y := 0; y < h; y++ {
		for x := 0; x < w; x++ {
			im.SetNRGBA(x, y, color.NRGBA{uint8(x * 3), uint8(y * 5), uint8(x * y), 255})
		}
	}
	return im
}
func TestBatchJPEGUsesExistingRGB8Decode(t *testing.T) {
	im := syntheticBatchImage(65, 69)
	var b bytes.Buffer
	if e := jpeg.Encode(&b, im, &jpeg.Options{Quality: 91}); e != nil {
		t.Fatal(e)
	}
	r, e := decodeBatchPhoto(b.Bytes(), localPhoto("jpeg", "a.jpg", hash(b.Bytes()), 65, 69))
	if e != nil {
		t.Fatal(e)
	}
	decoded, e := jpeg.Decode(bytes.NewReader(b.Bytes()))
	if e != nil || !identical(r, fromImage(decoded)) {
		t.Fatal("RGB8 conversion changed")
	}
}
func TestBatchBricksCoverPixelGridAtEveryScale(t *testing.T) {
	r := fromImage(syntheticBatchImage(137, 77))
	p := localPhoto("tiles", "source.png", strings.Repeat("a", 64), r.W, r.H)
	for n, b := range decompose(r) {
		meta, bricks := brickInventory(p, b, n, p.SHA256)
		cover := make([]int, r.W*r.H)
		for _, tile := range bricks {
			x, y, w, h := tile.Rect[0], tile.Rect[1], tile.Rect[2], tile.Rect[3]
			if tile.SourceID != p.SourceID || tile.CoefficientsSHA256 != meta.SHA256 || tile.MetricSupport != "UNKNOWN" || tile.PhysicalSeedStatus != "NOT_MEASURED" || tile.SupportRadiusPx != supportRadius[n] {
				t.Fatal(tile)
			}
			if tile.Support[0] > x || tile.Support[1] > y || tile.Support[0]+tile.Support[2] < x+w || tile.Support[1]+tile.Support[3] < y+h {
				t.Fatal("wrong support")
			}
			for yy := y; yy < y+h; yy++ {
				for xx := x; xx < x+w; xx++ {
					cover[yy*r.W+xx]++
				}
			}
		}
		for _, v := range cover {
			if v != 1 {
				t.Fatal("hole or overlap in pixel bricks")
			}
		}
	}
}
func TestBatchInventoryExactRecompositionAndRefusal(t *testing.T) {
	root := t.TempDir()
	im := syntheticBatchImage(65, 69)
	var p0, p1, p2 bytes.Buffer
	png.Encode(&p0, im)
	(&png.Encoder{CompressionLevel: png.BestSpeed}).Encode(&p1, im)
	jpeg.Encode(&p2, im, nil)
	for n, b := range map[string][]byte{"one.png": p0.Bytes(), "two.png": p1.Bytes(), "three.jpg": p2.Bytes()} {
		if e := os.WriteFile(filepath.Join(root, n), b, 0600); e != nil {
			t.Fatal(e)
		}
	}
	a := localPhoto("one", "one.png", hash(p0.Bytes()), 65, 69)
	b := localPhoto("byte-dup", "one.png", a.SHA256, 65, 69)
	c := localPhoto("pixel-dup", "two.png", hash(p1.Bytes()), 65, 69)
	d := localPhoto("jpeg", "three.jpg", hash(p2.Bytes()), 65, 69)
	bad := localPhoto("bad", "one.png", strings.Repeat("a", 64), 65, 69)
	escape := localPhoto("escape", "../outside.png", a.SHA256, 65, 69)
	conflict := localPhoto("conflict", "two.png", hash(p1.Bytes()), 65, 69)
	conflict.SourceID = a.SourceID
	conflict.URL = a.URL
	manifest := BatchPlan{Schema: batchSchema, ArchiveURL: "https://mars.nasa.gov/mars2020/multimedia/raw-images/index.cfm", Photos: []BatchPhoto{a, b, c, d, bad, escape, conflict}}
	raw, _ := json.Marshal(manifest)
	mp := filepath.Join(root, "manifest.json")
	os.WriteFile(mp, raw, 0600)
	out := filepath.Join(root, "out")
	report, e := runBatch(mp, root, out)
	if e != nil || report.Decomposed != 2 || report.Rejected != 3 || report.Duplicates != 2 || report.PhysicalSeedsAdmitted != 0 || report.ArchiveCoverage != "UNKNOWN" || report.PhysicalCoverage != "UNKNOWN" || report.Status != "PARTIAL" {
		t.Fatal(report, e)
	}
	for _, x := range report.Entries {
		if x.Status == "DIAGNOSTIC_ONLY" {
			if x.DecodedRGB8SHA256 != x.RecomposedRGB8SHA256 || x.ChangedPixels != 0 || x.PhysicalSeedStatus != "NOT_MEASURED" || x.BricksSHA256 == "" {
				t.Fatal(x)
			}
			dir := filepath.Join(out, x.Photo.ID)
			if e := recomposeSaved(dir, filepath.Join(dir, "independent.png")); e != nil {
				t.Fatal(e)
			}
			bb, _ := os.ReadFile(filepath.Join(dir, "bricks.json"))
			if hash(bb) != x.BricksSHA256 {
				t.Fatal("brick catalog digest mismatch")
			}
		}
	}
	if _, e = runBatch(mp, root, out); e == nil {
		t.Fatal("existing output overwritten")
	}
}
func TestBatchBoundsAndTransparency(t *testing.T) {
	im := syntheticBatchImage(64, 64)
	im.SetNRGBA(1, 1, color.NRGBA{10, 20, 30, 100})
	var b bytes.Buffer
	png.Encode(&b, im)
	p := localPhoto("alpha", "a.png", hash(b.Bytes()), 64, 64)
	if _, e := decodeBatchPhoto(b.Bytes(), p); e == nil {
		t.Fatal("alpha admitted")
	}
	p.Width = 4097
	if validatePhoto(p) == nil {
		t.Fatal("unbounded width admitted")
	}
	p.Width = 4000
	p.Height = 4000
	if validatePhoto(p) == nil {
		t.Fatal("pixel budget ignored")
	}
	var rows []BatchPhoto
	for i := 0; i < maxBatchPhotos+1; i++ {
		rows = append(rows, localPhoto(fmt.Sprintf("p%d", i), "a.png", strings.Repeat("a", 64), 64, 64))
	}
	root := t.TempDir()
	m, _ := json.Marshal(BatchPlan{Schema: batchSchema, ArchiveURL: "https://mars.nasa.gov/mars2020/multimedia/raw-images/index.cfm", Photos: rows})
	mp := filepath.Join(root, "too-many.json")
	os.WriteFile(mp, m, 0600)
	if _, e := runBatch(mp, root, filepath.Join(root, "out")); e == nil {
		t.Fatal("unbounded manifest admitted")
	}
}

// Manual semantic hypotheses are provenance only: no pixel brick or metric
// evidence can depend on a human class label.
func TestBatchCandidateLabelsCannotPromoteBricks(t *testing.T) {
	r := fromImage(syntheticBatchImage(65, 69))
	p := localPhoto("label", "source.png", strings.Repeat("a", 64), r.W, r.H)
	for n, b := range decompose(r) {
		meta, bricks := brickInventory(p, b, n, p.SHA256)
		expected, _ := json.Marshal([]any{meta, bricks})
		for _, label := range []string{"terrain-candidate", "rover-dominant-candidate", "flat-field-or-sky-candidate"} {
			q := p
			q.ClassCandidate = label
			actualMeta, actualBricks := brickInventory(q, b, n, q.SHA256)
			actual, _ := json.Marshal([]any{actualMeta, actualBricks})
			if !bytes.Equal(expected, actual) {
				t.Fatal("candidate label leaked into extracted pixel bricks", label)
			}
		}
	}
	p.ClassCandidate = "measured-physical-rock"
	if validatePhoto(p) == nil {
		t.Fatal("unqualified physical label accepted")
	}
}
