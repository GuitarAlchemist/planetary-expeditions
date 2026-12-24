package main

import (
	"math"
	"math/bits"
	"math/cmplx"
	"math/rand"
	"sort"
	"testing"
)

// fft works in place on a power-of-two length. The inverse is not scaled.
func fft(a []complex128, inverse bool) {
	n, sign := len(a), -2*math.Pi
	if inverse {
		sign = -sign
	}
	shift := 64 - bits.TrailingZeros(uint(n))
	for i := range a {
		if j := int(bits.Reverse64(uint64(i)) >> shift); i < j {
			a[i], a[j] = a[j], a[i]
		}
	}
	for size := 2; size <= n; size *= 2 {
		for k := 0; k < size/2; k++ {
			turn := cmplx.Rect(1, sign*float64(k)/float64(size))
			for i := k; i < n; i += size {
				u, v := a[i], a[i+size/2]*turn
				a[i], a[i+size/2] = u+v, u-v
			}
		}
	}
}

func fft2(z []complex128, n int, inverse bool) []complex128 {
	out, column := append([]complex128(nil), z...), make([]complex128, n)
	for y := 0; y < n; y++ {
		fft(out[y*n:(y+1)*n], inverse)
	}
	for x := 0; x < n; x++ {
		for y := range column {
			column[y] = out[y*n+x]
		}
		fft(column, inverse)
		for y := range column {
			out[y*n+x] = column[y]
		}
	}
	return out
}

func toComplex(z []float64) []complex128 {
	out := make([]complex128, len(z))
	for i, v := range z {
		out[i] = complex(v, 0)
	}
	return out
}

// scramble keeps every amplitude and takes the phases of real white noise. Real
// noise already has the mirror (Hermitian) symmetry a real result needs, also in
// the bins that are their own mirror. The mean is kept. It returns the largest
// imaginary part left over, which must be rounding only.
func scramble(spectrum []complex128, n int, rng *rand.Rand) (z []float64, imaginary float64) {
	white := make([]float64, n*n)
	for i := range white {
		white[i] = rng.NormFloat64()
	}
	f := fft2(toComplex(white), n, false)
	for i := range f {
		f[i] *= complex(cmplx.Abs(spectrum[i])/cmplx.Abs(f[i]), 0)
	}
	f[0] = spectrum[0]
	f = fft2(f, n, true)
	z = make([]float64, n*n)
	for i, v := range f {
		z[i] = real(v) / float64(n*n)
		imaginary = max(imaginary, math.Abs(imag(v))/float64(n*n))
	}
	return z, imaginary
}

func highest(t []float64) (m float64) {
	for _, v := range t {
		if v > m { // false for NaN
			m = v
		}
	}
	return m
}

func spread(v []float64) [5]float64 {
	sort.Float64s(v)
	var q [5]float64
	for i := range q {
		q[i] = v[i*(len(v)-1)/4]
	}
	return q
}

// The noise has the scene's exact power spectrum but no rocks. It must fail the
// check the scene passes. Two scenes: as measured, and without the slope, whose
// power would otherwise swamp that of the rocks. Two thresholds: 3 mm, and a
// fifth of the highest top-hat (3 mm in the scene), so that noise is not let off
// only because it is lower.
func TestNoiseWithTheSameSpectrumFails(t *testing.T) {
	const n, seeds = 256, 200
	for name, f := range map[string]func(x, y float64) float64{"slope and rocks": scene, "rocks only": rocks} {
		g := observed(n, 1, f)
		r := g.Radius(element)
		spectrum := fft2(toComplex(g.Z), n, false)
		// Rounding is judged against the largest amplitude other than the mean.
		scale := 0.0
		for _, v := range spectrum[1:] {
			scale = max(scale, cmplx.Abs(v))
		}
		hat := TopHat(g, r, false)
		for _, limit := range []float64{3, highest(hat) / 5} {
			if err := checkTwoRocks(Shapes(hat, n, n, 1, limit), 1); err != nil {
				t.Fatalf("%s: the scene itself fails: %v", name, err)
			}
		}
		var counts, relativeCounts, tops []float64
		passes, relativePasses, oneRock, worstImaginary, worstSpectrum := 0, 0, 0, 0.0, 0.0
		for seed := int64(1); seed <= seeds; seed++ {
			z, imaginary := scramble(spectrum, n, rand.New(rand.NewSource(seed)))
			worstImaginary = max(worstImaginary, imaginary)
			for i, v := range fft2(toComplex(z), n, false) {
				worstSpectrum = max(worstSpectrum, math.Abs(cmplx.Abs(v)-cmplx.Abs(spectrum[i]))/scale)
			}
			noise := g
			noise.Z = z
			hat := TopHat(noise, r, false)
			if known(hat) != (n-4*r)*(n-4*r) {
				t.Fatal("noise and scene are not measured on the same places")
			}
			shapes := Shapes(hat, n, n, 1, 3)
			if checkTwoRocks(shapes, 1) == nil {
				passes++
			}
			for _, s := range shapes {
				if matches(s, 12, 9, 1) || matches(s, 24, 15, 1) {
					oneRock++
					break
				}
			}
			top := highest(hat)
			relative := Shapes(hat, n, n, 1, top/5)
			// Heights are put on the scene's scale, so only shape can fail here.
			for i := range relative {
				relative[i].Height *= 15 / top
			}
			if checkTwoRocks(relative, 1) == nil {
				relativePasses++
			}
			counts, relativeCounts, tops = append(counts, float64(len(shapes))), append(relativeCounts, float64(len(relative))), append(tops, top)
		}
		if worstImaginary > 1e-9 || worstSpectrum > 1e-9 {
			t.Errorf("%s: imaginary part %g mm, spectrum error %g", name, worstImaginary, worstSpectrum)
		}
		if passes != 0 || relativePasses != 0 {
			t.Errorf("%s: noise passes %d and %d times of %d", name, passes, relativePasses, seeds)
		}
		t.Logf("%s, %d seeds, coverage %.1f%% as for the scene: pass at 3 mm %d, at a fifth of the top %d; seeds with even one shape like a rock %d",
			name, seeds, 100*float64(known(hat))/float64(n*n), passes, relativePasses, oneRock)
		t.Logf("  least, quarter, middle, three quarters, most: shapes at 3 mm %v; at a fifth %v; highest top-hat %.1f mm (scene %.1f)",
			spread(counts), spread(relativeCounts), spread(tops), highest(hat))
		t.Logf("  largest imaginary part %.1e mm, largest spectrum error %.1e of the peak", worstImaginary, worstSpectrum)
	}
}
