package main

import (
	"encoding/json"
	"fmt"
	"os"
)

type report struct {
	Schema, Scope                                                                                                          string
	Scenes, Rays, Shadowed, Clear, Mismatches, ShiftedOriginMismatches, IgnoredOcclusionMismatches, WrongSunSignMismatches int
	FirstMismatch                                                                                                          string `json:",omitempty"`
}

func sweep() report {
	r := report{Schema: "planetary.ray-oracle.v1", Scope: "synthetic bounded CPU samples; not a GPU check or a formal proof"}
	boxes := []box{{v3{-2, -1, 1}, v3{2, 1, 3}}, {v3{3, -4, 2}, v3{5, 0, 5}}, {v3{-4, 2, 3}, v3{-3, 4, 4}}}
	for _, b := range boxes {
		for dx := int64(-2); dx <= 2; dx++ {
			for dy := int64(-2); dy <= 2; dy++ {
				for dz := int64(1); dz <= 3; dz++ {
					light := v3{dx, dy, dz}
					h := footprint(b, light)
					r.Scenes++
					for x := int64(-12); x <= 12; x++ {
						for y := int64(-12); y <= 12; y++ {
							p := xy{x, y}
							want := contains(h, xy{x * dz, y * dz})
							got := rayHit(p, light, b)
							r.Rays++
							if want {
								r.Shadowed++
							} else {
								r.Clear++
							}
							if want != got {
								r.Mismatches++
								if r.FirstMismatch == "" {
									r.FirstMismatch = fmt.Sprintf("box=%v light=%v p=%v ray=%t footprint=%t", b, light, p, got, want)
								}
							}
							// Deliberate, isolated mutants of the ray witness; never used by the application.
							if rayHit(xy{x + 1, y}, light, b) != want {
								r.ShiftedOriginMismatches++
							}
							if false != want {
								r.IgnoredOcclusionMismatches++
							}
							if rayHit(p, v3{-dx, -dy, dz}, b) != want {
								r.WrongSunSignMismatches++
							}
						}
					}
				}
			}
		}
	}
	return r
}
func (r report) healthy() bool {
	return r.Scenes == 225 && r.Rays == 140625 && r.Shadowed > 0 && r.Clear > 0 && r.Clear+r.Shadowed == r.Rays && r.Mismatches == 0 && r.ShiftedOriginMismatches > 0 && r.IgnoredOcclusionMismatches > 0 && r.WrongSunSignMismatches > 0
}
func main() {
	r := sweep()
	e := json.NewEncoder(os.Stdout)
	e.SetIndent("", "  ")
	if err := e.Encode(r); err != nil {
		fmt.Fprintln(os.Stderr, err)
		os.Exit(2)
	}
	if !r.healthy() {
		os.Exit(1)
	}
}
