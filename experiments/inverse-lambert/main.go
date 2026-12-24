// Command inverse-lambert recovers the albedo and slopes of a synthetic matte
// surface from its brightness under known lights, or says that it cannot.
package main

import (
	"fmt"
	"os"
)

const notice = `Synthetic readings only. NASA RGB pictures do not give this: their exposure,
processing and skylight are unknown and the soil is not matte. No PBR or Mars
albedo claim is made.`

func main() {
	fmt.Println(notice)
	truth := Surface{0.40, 0.20, -0.10}
	zenith, east, north := unit(0, 0, 1), unit(1, 0, 1), unit(0, 1, 1)
	heldOut := unit(-1, 1, 2)
	fmt.Printf("\ntruth     rho %.6f  p %+.6f  q %+.6f\n\n", truth.Rho, truth.P, truth.Q)

	for _, c := range []struct {
		name   string
		lights []Vec
	}{
		{"one light", []Vec{zenith}},
		{"same light three times", []Vec{zenith, zenith, zenith}},
		{"two lights", []Vec{zenith, east}},
		{"three coplanar lights", []Vec{zenith, east, unit(-1, 0, 2)}},
		{"two lit, one facing away", []Vec{zenith, east, unit(-2, 1, 0.2)}},
		{"three independent lights", []Vec{zenith, east, north}},
	} {
		y := make([]float64, len(c.lights))
		for i, l := range c.lights {
			y[i] = truth.Brightness(l)
		}
		r, err := Solve(c.lights, y, 0)
		if err != nil {
			fmt.Fprintln(os.Stderr, err)
			os.Exit(1)
		}
		fmt.Printf("%-26s %-15s lit %d  rank %d  conditioning %.4f\n", c.name, r.Verdict, r.Lit, r.Rank, r.Conditioning)
		if r.Verdict != Identified {
			fmt.Printf("%28s%s\n", "", r.Reason)
			continue
		}
		s, flat := r.Surface, Surface{Rho: y[0]}
		want := truth.Brightness(heldOut)
		fmt.Printf("\nrecovered rho %.6f  p %+.6f  q %+.6f  (%d starts agree within %.1e)\n", s.Rho, s.P, s.Q, r.Agreeing, r.Spread)
		fmt.Printf("held-out light: truth %.9f, recovered %.9f, flat guess %.9f (%+.2f %%)\n",
			want, s.Brightness(heldOut), flat.Brightness(heldOut), 100*(flat.Brightness(heldOut)/want-1))
	}
}
