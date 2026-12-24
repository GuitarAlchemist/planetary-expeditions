package contract

// This executable specification represents a visibility r as r/Denominator
// and depth in millimetres. It is exact arithmetic, not the Vulkan float
// implementation and not a formal proof.
const (
	FadeStartMM int64  = 15_000
	FadeEndMM   int64  = 20_000
	fadeSpan           = FadeEndMM - FadeStartMM
	Denominator uint64 = uint64(fadeSpan * fadeSpan * fadeSpan)
)

// Fade is smoothstep(15,20,d) on an exact rational grid. Clamp before
// multiplication so even an extreme signed depth cannot overflow.
func Fade(depthMM int64) uint64 {
	if depthMM <= FadeStartMM {
		return 0
	}
	if depthMM >= FadeEndMM {
		return Denominator
	}
	t := uint64(depthMM - FadeStartMM)
	l := uint64(fadeSpan)
	return t * t * (3*l - 2*t)
}

// Visibility models direct sunlight only. eligible stands for a primary
// receiver with positive solar elevation and a supported ray path. For an
// invalid/out-of-range depth or miss, raster visibility is authoritative.
// No hit means no evidence of extra occlusion, not full sunlight.
//
// Precondition: 0 <= raster <= Denominator. This model rejects all ratios
// outside that domain instead of silently restricting an invalid input.
func Visibility(raster uint64, depthMM int64, eligible, hit bool) uint64 {
	if raster > Denominator {
		panic("raster visibility outside [0,1]")
	}
	if !eligible || !hit || depthMM <= 0 || depthMM >= FadeEndMM || raster == 0 {
		return raster
	}
	return min(raster, Fade(depthMM))
}
