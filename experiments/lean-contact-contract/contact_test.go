package contract

import (
	"fmt"
	"math"
	"testing"
)

type visibilityFn func(uint64, int64, bool, bool) uint64

// Independent expression of the exact specification: clamp by cases,
// then compare the rational fade and raster by ordinary ordering.
func checkVisibility(f visibilityFn) error {
	levels := []uint64{0, 1, Denominator / 7, Denominator / 4, Denominator / 2,
		3 * Denominator / 4, Denominator - 1, Denominator}
	depths := []int64{math.MinInt64, -1, 0, 1, FadeStartMM, FadeStartMM + 1,
		17_500, FadeEndMM - 1, FadeEndMM, FadeEndMM + 1, math.MaxInt64}
	for _, r := range levels {
		for _, d := range depths {
			for _, eligible := range []bool{false, true} {
				for _, hit := range []bool{false, true} {
					got := f(r, d, eligible, hit)
					want := r
					if eligible && hit && d > 0 && d < FadeEndMM && Fade(d) < r {
						want = Fade(d)
					}
					if got != want || got > r {
						return fmt.Errorf("r=%d d=%d eligible=%t hit=%t got=%d want=%d",
							r, d, eligible, hit, got, want)
					}
				}
			}
		}
		previous := f(r, 1, true, true)
		for d := int64(2); d <= 21_000; d++ {
			got := f(r, d, true, true)
			want := r
			if d < FadeEndMM && Fade(d) < r {
				want = Fade(d)
			}
			if got != want || got < previous || got > r {
				return fmt.Errorf("depth sweep: r=%d d=%d previous=%d got=%d want=%d",
					r, d, previous, got, want)
			}
			previous = got
		}
	}
	return nil
}

func TestExactFade(t *testing.T) {
	if Denominator != 125_000_000_000 || Fade(math.MinInt64) != 0 ||
		Fade(15_000) != 0 || Fade(17_500) != Denominator/2 ||
		Fade(20_000) != Denominator || Fade(math.MaxInt64) != Denominator {
		t.Fatal("fade endpoints, midpoint or domain failed")
	}
	l := uint64(fadeSpan)
	previous := uint64(0)
	for x := uint64(0); x <= l; x++ {
		n := Fade(FadeStartMM + int64(x))
		// Independent complement factorization of the exact rational cubic.
		complement := (l - x) * (l - x) * (l + 2*x)
		if n > Denominator || n < previous || n+complement != Denominator {
			t.Fatalf("exact fade invariant at %d: %d", x, n)
		}
		previous = n
	}
}

func TestVisibility(t *testing.T) {
	if err := checkVisibility(Visibility); err != nil {
		t.Fatal(err)
	}
}

func TestInvalidRaster(t *testing.T) {
	defer func() {
		if recover() == nil {
			t.Error("invalid raster ratio accepted")
		}
	}()
	Visibility(Denominator+1, 17_500, true, true)
}

func TestMutantsRejected(t *testing.T) {
	cases := map[string]visibilityFn{
		"max instead of min": func(r uint64, d int64, e, hit bool) uint64 {
			if e && hit && d > 0 && d < FadeEndMM && r > 0 {
				return max(r, Fade(d))
			}
			return Visibility(r, d, e, hit)
		},
		"miss means fully lit": func(r uint64, d int64, e, hit bool) uint64 {
			if !hit {
				return Denominator
			}
			return Visibility(r, d, e, hit)
		},
		"always occlude": func(r uint64, d int64, e, hit bool) uint64 {
			if e && hit && d > 0 && d < FadeEndMM {
				return 0
			}
			return Visibility(r, d, e, hit)
		},
	}
	for name, mutant := range cases {
		t.Run(name, func(t *testing.T) {
			err := checkVisibility(mutant)
			if err == nil {
				t.Fatal("mutant survived")
			}
			t.Log("counterexample:", err)
		})
	}
}
