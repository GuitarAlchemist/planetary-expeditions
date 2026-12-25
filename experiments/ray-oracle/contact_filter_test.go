package main

import (
	"encoding/json"
	"math"
	"testing"
)

// This is a ground-plane sampling model (no raster depth bias, GPU or PCF driver).
// The integer oracle predicts direct-Sun visibility exactly at every ray point.
// The model emulates a linear comparison sampler followed by either nine equal
// taps or a nine-tap binomial filter. Grid shifts test unresolved contacts, not frame time.
type contactStats struct {
	BoxWidthTexels                            float64
	Light                                     string
	Points, Interior, Exterior                int
	EqualMeanError, WeightedMeanError         float64
	EqualInteriorLeak, WeightedInteriorLeak   float64
	EqualExteriorDark, WeightedExteriorDark   float64
	EqualMeanPhaseSpan, WeightedMeanPhaseSpan float64
	EqualMaxPhaseSpan, WeightedMaxPhaseSpan   float64
}

func floorDiv(n int64, d int64) int64 {
	q := n / d
	if n%d < 0 {
		q--
	}
	return q
}

func compareContact(t *testing.T, size int64, light v3, norm int64, name string) contactStats {
	const pitch int64 = 24
	// Receiver coordinates u,v map onto a sun-orthographic plane using X=u*norm,
	// Y=v*light.z. One shadow texel spans pitch*light.z world units.
	b := box{v3{-size * light.z / 2, -size * light.z / 2, 1}, v3{size * light.z / 2, size * light.z / 2, size * light.z}}
	hull := footprint(b, light)
	truth := func(u, v int64) float64 {
		p := xy{u * norm, v * light.z}
		hit := rayHit(p, light, b)
		if hit != contains(hull, xy{p.x * light.z, p.y * light.z}) {
			t.Fatal("ray/projection disagreement")
		}
		if hit {
			return 0
		}
		return 1
	}
	// Bilinear compare result of four neighboring texel centers.
	sample := func(u, v, pu, pv int64) float64 {
		x0, y0 := floorDiv(u-pu, pitch)*pitch+pu, floorDiv(v-pv, pitch)*pitch+pv
		x, y := float64(u-x0)/float64(pitch), float64(v-y0)/float64(pitch)
		return (1-x)*(1-y)*truth(x0, y0) + x*(1-y)*truth(x0+pitch, y0) + (1-x)*y*truth(x0, y0+pitch) + x*y*truth(x0+pitch, y0+pitch)
	}
	s := contactStats{BoxWidthTexels: float64(size) / float64(pitch), Light: name}
	for u := int64(-size*3 - pitch); u <= size*3+pitch; u += 6 {
		for v := int64(-size - pitch); v <= size+pitch; v += 6 {
			target := truth(u, v)
			interior := target == 0
			exterior := target == 1
			// Ignore near-boundary samples for core and exterior classification, but
			// keep them in total error and phase sensitivity counts.
			for du := int64(-6); du <= 6; du += 6 {
				for dv := int64(-6); dv <= 6; dv += 6 {
					interior = interior && truth(u+du, v+dv) == 0
					exterior = exterior && truth(u+du, v+dv) == 1
				}
			}
			var ea, wa float64
			elo, ehi, wlo, whi := 1.0, 0.0, 1.0, 0.0
			for pu := int64(0); pu < pitch; pu += 6 {
				for pv := int64(0); pv < pitch; pv += 6 {
					var equal, weighted float64
					for x := int64(-1); x <= 1; x++ {
						for y := int64(-1); y <= 1; y++ {
							val := sample(u+x*pitch, v+y*pitch, pu, pv)
							weight := 1.
							if x == 0 {
								weight *= 2
							}
							if y == 0 {
								weight *= 2
							}
							equal += val / 9
							weighted += weight * val / 16
						}
					}
					if equal < 0 || equal > 1.000000001 || weighted < 0 || weighted > 1.000000001 {
						t.Fatal("invalid visibility")
					}
					ea += math.Abs(equal - target)
					wa += math.Abs(weighted - target)
					elo, ehi = math.Min(elo, equal), math.Max(ehi, equal)
					wlo, whi = math.Min(wlo, weighted), math.Max(whi, weighted)
				}
			}
			ea /= 16
			wa /= 16
			s.Points++
			s.EqualMeanError += ea
			s.WeightedMeanError += wa
			if interior {
				s.Interior++
				s.EqualInteriorLeak += ea
				s.WeightedInteriorLeak += wa
			}
			if exterior {
				s.Exterior++
				s.EqualExteriorDark += ea
				s.WeightedExteriorDark += wa
			}
			s.EqualMeanPhaseSpan += ehi - elo
			s.WeightedMeanPhaseSpan += whi - wlo
			s.EqualMaxPhaseSpan = math.Max(s.EqualMaxPhaseSpan, ehi-elo)
			s.WeightedMaxPhaseSpan = math.Max(s.WeightedMaxPhaseSpan, whi-wlo)
		}
	}
	s.EqualMeanError /= float64(s.Points)
	s.WeightedMeanError /= float64(s.Points)
	s.EqualMeanPhaseSpan /= float64(s.Points)
	s.WeightedMeanPhaseSpan /= float64(s.Points)
	if s.Interior > 0 {
		s.EqualInteriorLeak /= float64(s.Interior)
		s.WeightedInteriorLeak /= float64(s.Interior)
	}
	if s.Exterior > 0 {
		s.EqualExteriorDark /= float64(s.Exterior)
		s.WeightedExteriorDark /= float64(s.Exterior)
	}
	return s
}

func TestContactFilterModel(t *testing.T) {
	var measured, improved, phaseRegressed int
	for _, size := range []int64{12, 24, 48, 72} {
		for _, f := range []struct {
			light v3
			norm  int64
			name  string
		}{{v3{0, 0, 1}, 1, "vertical"}, {v3{4, 0, 3}, 5, "36.87deg"}} {
			s := compareContact(t, size, f.light, f.norm, f.name)
			measured++
			if s.WeightedMeanError < s.EqualMeanError {
				improved++
			}
			if s.WeightedMaxPhaseSpan > s.EqualMaxPhaseSpan+1e-9 {
				phaseRegressed++
			}
			if s.Points == 0 || s.Exterior == 0 {
				t.Fatal("empty fixture")
			}
			raw, err := json.Marshal(s)
			if err != nil {
				t.Fatal(err)
			}
			t.Log(string(raw))
		}
	}
	// The experiment is a known counterexample to promotion by static error alone.
	// A green test proves the witness detects a trade-off, not that the candidate passes.
	if measured != 8 || improved != 8 || phaseRegressed < 1 {
		t.Fatalf("expected measured trade-off, fixtures=%d static_gain=%d phase_regressions=%d", measured, improved, phaseRegressed)
	}
	t.Logf("HOLD: %d/%d static gains, %d/%d worst-phase regressions", improved, measured, phaseRegressed, measured)
}
