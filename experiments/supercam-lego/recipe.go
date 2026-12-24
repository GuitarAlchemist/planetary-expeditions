package main

import (
	"errors"
	"fmt"
	"image"
	"math"
	"math/rand/v2"
)

const (
	levels  = 7   // Haar levels 1..7: 2 to 128 pixels
	window  = 256 // pixels
	nearEnd = 1760
	farFrom = 2080 // holdout starts here; the gap is wider than any operator
	localR  = 64   // half width of the local mean, pixels
	glintLn = 0.35 // a facet glint is this much brighter (ln) than its surroundings
	shadeLn = 0.70 // a cavity shadow is this much darker (ln) than the region median
)

// Band is the contrast at one physical size, as RMS of ln(display luminance).
type Band struct {
	ScaleMM float64 `json:"scale_mm"`
	RMS     float64 `json:"rms_ln_display"`
	P25     float64 `json:"window_p25"`
	P75     float64 `json:"window_p75"`
	XoverY  float64 `json:"horizontal_over_vertical"`
}

type Patches struct {
	Count        int     `json:"count"`
	PerCM2       float64 `json:"per_cm2"`
	AreaFraction float64 `json:"area_fraction"`
	MedianMM     float64 `json:"median_equivalent_diameter_mm"`
	P90MM        float64 `json:"p90_equivalent_diameter_mm"`
	ContrastLn   float64 `json:"mean_contrast_ln_display"`
}

// Observed is what the display pixels say. No field here is a material property.
type Observed struct {
	Windows      int     `json:"windows"`
	AreaCM2      float64 `json:"area_cm2"`
	Grain        []Band  `json:"grain"`
	Facets       Patches `json:"facet_glints"`
	Cavities     Patches `json:"cavity_shadows"`
	WarmCut      float64 `json:"warm_cut_ln_r_over_b"`
	WarmFraction float64 `json:"warm_coating_candidate_fraction"`
}

type region struct{ x0, x1 int }

var (
	calibration = region{0, nearEnd}
	holdout     = region{farFrom, 1 << 30}
)

func (r region) has(p *picture, i int) bool {
	return p.Valid[i] && i%p.W >= r.x0 && i%p.W < r.x1
}

// checkWindow refuses any window that leaves the clean rock.
func checkWindow(valid sums, w, h int, r image.Rectangle) error {
	if !r.In(image.Rect(0, 0, w, h)) {
		return errors.New("window leaves the picture")
	}
	if int(valid.box(r.Min.X, r.Min.Y, r.Max.X, r.Max.Y)+0.5) != r.Dx()*r.Dy() {
		return errors.New("window touches annotation, caption, scale bar or rim")
	}
	return nil
}

func (p *picture) validSums() sums {
	return newSums(p.W, p.H, func(i int) float64 {
		if p.Valid[i] {
			return 1
		}
		return 0
	})
}

func (r region) windows(p *picture) []image.Rectangle {
	v := p.validSums()
	var out []image.Rectangle
	for y := 0; y+window <= p.H; y += window {
		for x := r.x0; x+window <= min(r.x1, p.W); x += window {
			if q := image.Rect(x, y, x+window, y+window); checkWindow(v, p.W, p.H, q) == nil {
				out = append(out, q)
			}
		}
	}
	return out
}

// haar gives the RMS of the horizontal and vertical Haar differences of one
// window, level by level, averaged over block origins (a single origin would
// make the result depend on where the window starts).
func haar(t sums, r image.Rectangle) (hx, hy [levels]float64) {
	for l := range levels {
		size := 2 << l
		half, step := size/2, max(1, size/8)
		n, k := 0.0, 1/float64(size*half)
		for y := r.Min.Y; y+size <= r.Max.Y; y += step {
			for x := r.Min.X; x+size <= r.Max.X; x += step {
				dx := (t.box(x+half, y, x+size, y+size) - t.box(x, y, x+half, y+size)) * k / 2
				dy := (t.box(x, y+half, x+size, y+size) - t.box(x, y, x+size, y+half)) * k / 2
				hx[l] += dx * dx
				hy[l] += dy * dy
				n++
			}
		}
		hx[l], hy[l] = math.Sqrt(hx[l]/n), math.Sqrt(hy[l]/n)
	}
	return
}

func grain(lum []float64, w, h int, at []image.Rectangle, mm float64) []Band {
	t := newSums(w, h, func(i int) float64 { return lum[i] })
	all := make([][3][]float64, levels)
	for _, r := range at {
		hx, hy := haar(t, r)
		for l := range levels {
			all[l][0] = append(all[l][0], math.Sqrt((hx[l]*hx[l]+hy[l]*hy[l])/2))
			all[l][1] = append(all[l][1], hx[l])
			all[l][2] = append(all[l][2], hy[l])
		}
	}
	out := make([]Band, levels)
	for l := range out {
		a := all[l]
		out[l] = Band{float64(int(2)<<l) * mm, quantile(a[0], .5), quantile(a[0], .25), quantile(a[0], .75),
			quantile(a[1], .5) / max(quantile(a[2], .5), 1e-12)}
	}
	return out
}

// patches groups marked pixels and sizes the groups.
func patches(w, h int, mark []bool, contrast func(int) float64, areaPx, mm, minMM float64) Patches {
	seen := make([]bool, len(mark))
	var d []float64
	var kept, sum float64
	for i, m := range mark {
		if !m || seen[i] {
			continue
		}
		g := flood(w, h, []int{i}, seen, func(j int) bool { return mark[j] })
		if e := 2 * math.Sqrt(float64(len(g))/math.Pi) * mm; e >= minMM {
			d = append(d, e)
			kept += float64(len(g))
			for _, j := range g {
				sum += contrast(j)
			}
		}
	}
	return Patches{len(d), float64(len(d)) / (areaPx * mm * mm / 100), kept / areaPx, quantile(d, .5), quantile(d, .9), sum / max(kept, 1)}
}

// observe measures one region. warmCut is NaN when the region sets its own
// cut (calibration) and the frozen calibration value for the holdout.
func observe(p *picture, r region, mm, warmCut float64) (Observed, error) {
	if !finite(mm) || mm <= 0 {
		return Observed{}, errors.New("NOT_MEASURED: invalid nominal pixel scale")
	}
	at := r.windows(p)
	if len(at) < 6 {
		return Observed{}, fmt.Errorf("only %d clean windows", len(at))
	}
	var lum, warm []float64
	for i := range p.Valid {
		if r.has(p, i) {
			lum = append(lum, p.Lum[i])
			warm = append(warm, p.Warm[i])
		}
	}
	area, mid := float64(len(lum)), quantile(lum, .5)
	if math.IsNaN(warmCut) {
		warmCut = otsu(warm)
	}
	o := Observed{Windows: len(at), AreaCM2: area * mm * mm / 100, Grain: grain(p.Lum, p.W, p.H, at, mm), WarmCut: warmCut}
	for _, c := range warm {
		if c > warmCut {
			o.WarmFraction += 1 / area
		}
	}
	in := newSums(p.W, p.H, func(i int) float64 {
		if r.has(p, i) {
			return 1
		}
		return 0
	})
	v := newSums(p.W, p.H, func(i int) float64 {
		if r.has(p, i) {
			return p.Lum[i]
		}
		return 0
	})
	local := func(i int) float64 {
		x0, y0 := max(0, i%p.W-localR), max(0, i/p.W-localR)
		x1, y1 := min(p.W, i%p.W+localR+1), min(p.H, i/p.W+localR+1)
		return p.Lum[i] - v.box(x0, y0, x1, y1)/in.box(x0, y0, x1, y1)
	}
	bright, dark := make([]bool, len(p.Lum)), make([]bool, len(p.Lum))
	for i := range p.Lum {
		if r.has(p, i) {
			dark[i] = p.Lum[i] < mid-shadeLn
			// Glints are neutral, so warm bright grains are left out.
			bright[i] = p.Warm[i] < warmCut && local(i) > glintLn
		}
	}
	o.Facets = patches(p.W, p.H, bright, local, area, mm, 0.1)
	o.Cavities = patches(p.W, p.H, dark, func(i int) float64 { return p.Lum[i] - mid }, area, mm, 0.5)
	return o, nil
}

// otsu splits a histogram where the two sides differ most.
func otsu(v []float64) float64 {
	lo, hi := quantile(v, .001), quantile(v, .999)
	const n = 256
	var h [n]float64
	total := 0.0
	for _, x := range v {
		b := min(n-1, max(0, int((x-lo)/(hi-lo)*n)))
		h[b]++
		total += float64(b)
	}
	best, cut, w0, s0, all := -1.0, 0, 0.0, 0.0, float64(len(v))
	for b := range n - 1 {
		w0 += h[b]
		s0 += float64(b) * h[b]
		if w0 == 0 || w0 == all {
			continue
		}
		d := s0/w0 - (total-s0)/(all-w0)
		if g := w0 * (all - w0) * d * d; g > best {
			best, cut = g, b+1
		}
	}
	return lo + float64(cut)/n*(hi-lo)
}

// Brick is one procedural layer, in ln(display luminance).
type Brick struct {
	Kind    string  `json:"kind"`
	ScaleMM float64 `json:"scale_mm"`
	Gain    float64 `json:"gain_ln_display"`
	Cover   float64 `json:"cover,omitempty"`
}

const tileSize = 1024

// noise is seamless noise of about one Haar size, with zero mean and unit RMS.
func noise(rng *rand.Rand, level int) []float64 {
	f := make([]float64, tileSize*tileSize)
	for i := range f {
		f[i] = rng.NormFloat64()
	}
	r := (1 << level) / 4
	fine := blur(blur(f, r), r)
	wide := blur(blur(fine, max(1, 2*r)), max(1, 2*r))
	m, s := 0.0, 0.0
	for i := range fine {
		fine[i] -= wide[i]
		m += fine[i]
	}
	m /= float64(len(fine))
	for i := range fine {
		fine[i] -= m
		s += fine[i] * fine[i]
	}
	s = math.Sqrt(s / float64(len(fine)))
	for i := range fine {
		fine[i] /= s
	}
	return fine
}

// blur is a wrapping box mean of half width r, along rows then columns.
func blur(f []float64, r int) []float64 {
	n := tileSize
	for range 2 {
		g := make([]float64, len(f))
		for y := range n {
			sum := 0.0
			for k := -r; k <= r; k++ {
				sum += f[y*n+(k+n)%n]
			}
			for x := range n {
				g[x*n+y] = sum / float64(2*r+1) // transposed
				sum += f[y*n+(x+r+1)%n] - f[y*n+(x-r+n)%n]
			}
		}
		f = g
	}
	return f
}

func tileWindows() (out []image.Rectangle) {
	for y := 0; y < tileSize; y += window {
		for x := 0; x < tileSize; x += window {
			out = append(out, image.Rect(x, y, x+window, y+window))
		}
	}
	return
}

func measure(f []float64) (e [levels]float64) {
	for l, b := range grain(f, tileSize, tileSize, tileWindows(), 1) {
		e[l] = b.RMS
	}
	return
}

// build turns a calibration measurement into bricks. It sees nothing else.
func build(c Observed, mm float64, seed uint64) ([]Brick, error) {
	if err := checkBands(c); err != nil {
		return nil, err
	}
	if c.Facets.Count <= 0 || !finite(c.Facets.MedianMM) || c.Facets.MedianMM <= 0 ||
		!finite(c.Facets.AreaFraction) || c.Facets.AreaFraction <= 0 || c.Facets.AreaFraction >= 1 ||
		!finite(c.Facets.ContrastLn) || c.Facets.ContrastLn <= 0 {
		return nil, errors.New("NOT_MEASURED: no supported bright-patch brick")
	}
	b := glintBrick(c, mm, seed)
	if b.Kind != "facet_glint" || !finite(b.ScaleMM) || b.ScaleMM <= 0 {
		return nil, errors.New("NOT_MEASURED: no usable bright-patch scale")
	}
	base := measure(render([]Brick{b}, mm, seed))
	resp := responses(seed)
	var want, a [levels]float64
	for l := range levels {
		want[l] = max(0, c.Grain[l].RMS*c.Grain[l].RMS-base[l]*base[l])
		// Every second size only: Haar levels are broad, and with all seven
		// bricks some come out at zero because their neighbours stand in.
		if l%2 == 0 {
			a[l] = want[l] + 1e-9
		}
	}
	// Neighbouring bricks leak into each other's Haar level, so solve the
	// powers together; the multiplicative step keeps every power positive.
	for range 3000 {
		var fit [levels]float64
		for k := range levels {
			for l := range levels {
				fit[k] += resp[k][l] * a[l]
			}
		}
		for l := range levels {
			up, down := 0.0, 0.0
			for k := range levels {
				w := 1 / max(want[k]*want[k], 1e-12) // relative error per level
				up += w * resp[k][l] * want[k]
				down += w * resp[k][l] * fit[k]
			}
			if a[l] > 0 {
				if !finite(up) || !finite(down) || !(down > 0) {
					return nil, errors.New("NOT_MEASURED: unsupported power-fit step")
				}
				a[l] *= up / down
			}
		}
	}
	out := []Brick{}
	for l := 0; l < levels; l += 2 {
		if !finite(a[l]) || a[l] < 0 {
			return nil, errors.New("NOT_MEASURED: nonfinite brick power")
		}
		out = append(out, Brick{"grain", float64(int(2)<<l) * mm, math.Sqrt(a[l]), 0})
	}
	return append(out, b), nil
}

// responses[k][l] is the power a unit brick of level l+1 puts in Haar level k+1.
func responses(seed uint64) (resp [levels][levels]float64) {
	for l := range levels {
		e := measure(noise(layerRNG(seed, l), l+1))
		for k := range levels {
			resp[k][l] = e[k] * e[k]
		}
	}
	return
}

func layerRNG(seed uint64, layer int) *rand.Rand { return rand.New(rand.NewPCG(seed, uint64(layer))) }

func levelOf(b Brick, mm float64) int { return int(math.Round(math.Log2(b.ScaleMM / mm))) }

// glintBrick picks the noise size whose brightest `cover` share has the
// patch size measured on the calibration rock.
func glintBrick(c Observed, mm float64, seed uint64) Brick {
	best, bestGap := Brick{}, math.Inf(1)
	for l := 1; l <= levels; l++ {
		b := Brick{"facet_glint", float64(int(1)<<l) * mm, c.Facets.ContrastLn, c.Facets.AreaFraction}
		f := render([]Brick{b}, mm, seed)
		mark := make([]bool, len(f))
		for i := range f {
			mark[i] = f[i] > 0
		}
		got := patches(tileSize, tileSize, mark, func(int) float64 { return 0 }, float64(len(f)), mm, 0.1)
		if got.Count > 0 {
			if gap := math.Abs(math.Log(got.MedianMM / c.Facets.MedianMM)); gap < bestGap {
				best, bestGap = b, gap
			}
		}
	}
	return best
}

func render(bricks []Brick, mm float64, seed uint64) []float64 {
	out := make([]float64, tileSize*tileSize)
	for _, b := range bricks {
		l := levelOf(b, mm)
		if b.Kind == "facet_glint" {
			f := noise(layerRNG(seed, 100+l), l)
			cut := quantile(f, 1-b.Cover)
			for i := range f {
				if f[i] > cut {
					out[i] += b.Gain
				}
			}
			continue
		}
		for i, v := range noise(layerRNG(seed, l-1), l) {
			out[i] += b.Gain * v
		}
	}
	return out
}
