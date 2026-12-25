package main

import (
	"encoding/json"
	"errors"
	"fmt"
	"math"
	"os"
	"path/filepath"
)

type StageBundle struct {
	Schema, NearSHA256, RegionalSHA256, TransitionSHA256                                    string
	NearColumns, NearRows, RegionalColumns, RegionalRows, NativeTriangles, ModeledTriangles int
}

func crop(g Grid, c0, c1, r0, r1 int) (Grid, []byte, error) {
	if c0 < 0 || r0 < 0 || c1 >= g.Columns || r1 >= g.Rows || c0 >= c1 || r0 >= r1 {
		return Grid{}, nil, errors.New("invalid crop")
	}
	p := g.post(c0, r0)
	out := Grid{Description: g.Description}
	out.Columns = c1 - c0 + 1
	out.Rows = r1 - r0 + 1
	out.LocalFrame.FirstPixelEast = p.E
	out.LocalFrame.FirstPixelNorth = p.N
	out.Source.FirstColumn += c0
	out.Source.FirstRow += r0
	out.Values = make([]float32, 0, out.Columns*out.Rows)
	raw := make([]byte, 4*out.Columns*out.Rows)
	for r := r0; r <= r1; r++ {
		for c := c0; c <= c1; c++ {
			v := g.Values[r*g.Columns+c]
			if v == g.NoData || !finite(float64(v)) {
				return Grid{}, nil, errors.New("crop has unknown native post")
			}
			le.PutUint32(raw[4*len(out.Values):], math.Float32bits(v))
			out.Values = append(out.Values, v)
		}
	}
	out.SHA256 = digest(raw)
	return out, raw, nil
}
func writeJSON(path string, data any) (string, error) {
	b, e := json.MarshalIndent(data, "", "  ")
	if e != nil {
		return "", e
	}
	b = append(b, '\n')
	return digest(b), os.WriteFile(path, b, 0600)
}
func saveBundle(dir string, ctx, a, b Grid, r Route) error {
	receipt, err := auditTransition(ctx, a, b, r)
	if err != nil {
		return err
	}
	s := receipt.Strip
	// HiRISE crop preserves the shared native row, exact near-west edge and all strip breakpoints.
	joined := Grid{a.Description, append(append([]float32(nil), a.Values...), b.Values[b.Columns:]...)}
	joined.Rows = a.Rows + b.Rows - 1
	nearMaxE := s.InnerEast
	nearMinN, nearMaxN := s.Rows[0].North, s.Rows[len(s.Rows)-1].North
	farMinE := s.OuterEast
	farMinN, farMaxN := nearMinN, nearMaxN
	for _, p := range receipt.RouteEN {
		if p.E >= s.InnerEast {
			nearMaxE = math.Max(nearMaxE, p.E)
			nearMinN = math.Min(nearMinN, p.N)
			nearMaxN = math.Max(nearMaxN, p.N)
		}
		if p.E <= s.OuterEast {
			farMinE = math.Min(farMinE, p.E)
			farMinN = math.Min(farMinN, p.N)
			farMaxN = math.Max(farMaxN, p.N)
		}
	}
	xc, yr := joined.local(Point{nearMaxE + 30, nearMinN - 15})
	_, top := joined.local(Point{s.InnerEast, nearMaxN + 15})
	near, nearRaw, err := crop(joined, 0, int(math.Ceil(xc)), int(math.Floor(top)), int(math.Ceil(yr)))
	if err != nil {
		return err
	}
	xc, yr = ctx.local(Point{farMinE - 60, farMinN - 60})
	ec, top := ctx.local(Point{s.OuterEast, farMaxN + 60})
	regional, regionalRaw, err := crop(ctx, int(math.Floor(xc)), int(math.Round(ec)), int(math.Floor(top)), int(math.Ceil(yr)))
	if err != nil {
		return err
	}
	if near.Columns*near.Rows > 150000 || regional.Columns*regional.Rows > 20000 {
		return errors.New("bounded corridor crop exceeded budget")
	}
	if err = os.Mkdir(dir, 0700); err != nil {
		return err
	}
	for _, x := range []struct {
		name string
		g    Grid
		raw  []byte
	}{{"near", near, nearRaw}, {"regional", regional, regionalRaw}} {
		if err = os.WriteFile(filepath.Join(dir, x.name+".f32"), x.raw, 0600); err != nil {
			return err
		}
		if _, err = writeJSON(filepath.Join(dir, x.name+".json"), x.g.Description); err != nil {
			return err
		}
	}
	sha, err := writeJSON(filepath.Join(dir, "transition.json"), receipt)
	if err != nil {
		return err
	}
	bundle := StageBundle{"planetary.regional-expedition-bundle.v1", near.SHA256, regional.SHA256, sha, near.Columns, near.Rows, regional.Columns, regional.Rows, 2 * ((near.Columns-1)*(near.Rows-1) + (regional.Columns-1)*(regional.Rows-1)), 2 * (len(s.Rows) - 1)}
	if _, err = writeJSON(filepath.Join(dir, "bundle.json"), bundle); err != nil {
		return err
	}
	fmt.Printf("BUNDLE %dx%d native near + %dx%d native regional, %d native / %d modeled triangles\n", bundle.NearColumns, bundle.NearRows, bundle.RegionalColumns, bundle.RegionalRows, bundle.NativeTriangles, bundle.ModeledTriangles)
	return nil
}

// Full native context for visual-only far pass. No heights changed, no near
// fill or blend, no collision. Runtime controls select its coarse display stride.
func saveNativeBackdrop(dir string, ctx Grid) error {
	g, raw, err := crop(ctx, 0, ctx.Columns-1, 0, ctx.Rows-1)
	if err != nil {
		return err
	}
	g.VisualOnly = json.RawMessage(`{"use":"raw native CTX display-only; no height blending, curvature or collision"}`)
	if err = os.Mkdir(dir, 0700); err != nil {
		return err
	}
	if err = os.WriteFile(filepath.Join(dir, "backdrop.f32"), raw, 0600); err != nil {
		return err
	}
	if _, err = writeJSON(filepath.Join(dir, "backdrop.json"), g.Description); err != nil {
		return err
	}
	fmt.Printf("NATIVE VISUAL-ONLY BACKDROP %dx%d sha=%s, never ground\n", g.Columns, g.Rows, g.SHA256)
	return nil
}
