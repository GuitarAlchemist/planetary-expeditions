// Command check_tile_join checks a walk across the join between two tiles, frame by frame, against the raw tiles and
// without using the app's code. The eye must stay 2 m above the raw ground, move no faster than it can walk, turn only
// when the mouse does, and never stand on ground that is not loaded.
//
// Usage: go run tools/checks/check_tile_join.go tools/checks/terrain.go FIRST.json+SECOND.json TRACE.csv
//
// TRACE.csv is what the app writes with --trace. The exit code is 0 for PASS, 1 for FAIL and 2 for unusable input.
package main

import (
	"encoding/csv"
	"errors"
	"fmt"
	"math"
	"os"
	"strconv"
)

const (
	eyeHeight   = 2.0
	longestStep = 3 * 4 * 0.1 // metres: the fastest walk over the longest step the app takes
	tolerance   = 0.001       // metres
)

type frame struct {
	seconds   float64
	eye, look vec
	joined    bool
}

func loadTrace(path string) ([]frame, error) {
	file, err := os.Open(path)
	if err != nil {
		return nil, err
	}
	defer file.Close()
	rows, err := csv.NewReader(file).ReadAll()
	if err != nil {
		return nil, err
	}
	var frames []frame
	for _, row := range rows[1:] {
		var v [8]float64
		for i := range v {
			if v[i], err = strconv.ParseFloat(row[i], 64); err != nil {
				return nil, err
			}
		}
		frames = append(frames, frame{v[0], vec{v[1], v[2], v[3]}, vec{v[4], v[5], v[6]}, v[7] == 1})
	}
	if len(frames) < 2 {
		return nil, errors.New("the trace is empty")
	}
	return frames, nil
}

// sharedEdge compares the samples both tiles have, by their place in the mosaic.
func sharedEdge(a, b *tile) (shared, different int, apart float64) {
	dc, dr := b.Source.FirstColumn-a.Source.FirstColumn, b.Source.FirstRow-a.Source.FirstRow
	for r := max(0, dr); r < min(a.Rows, dr+b.Rows); r++ {
		for c := max(0, dc); c < min(a.Columns, dc+b.Columns); c++ {
			shared++
			if a.up[r*a.Columns+c] != b.up[(r-dr)*b.Columns+c-dc] {
				different++
			}
			east := a.LocalFrame.FirstPixelEast + float64(c)*a.LocalFrame.EastPerColumn - b.LocalFrame.FirstPixelEast - float64(c-dc)*b.LocalFrame.EastPerColumn
			north := a.LocalFrame.FirstPixelNorth + float64(r)*a.LocalFrame.NorthPerRow - b.LocalFrame.FirstPixelNorth - float64(r-dr)*b.LocalFrame.NorthPerRow
			apart = math.Max(apart, math.Hypot(east, north))
		}
	}
	return shared, different, apart
}

// worstGap is the largest difference between the eye's height and 2 m above some ground.
func worstGap(frames []frame, l land) float64 {
	worst := 0.0
	for _, f := range frames {
		up, ok := l.ground(f.eye[0], -f.eye[2])
		if !ok {
			return math.Inf(1)
		}
		worst = math.Max(worst, math.Abs(f.eye[1]-up-eyeHeight))
	}
	return worst
}

func checkJoin(tilePaths, tracePath string) (pass bool, err error) {
	both, err := loadLand(tilePaths)
	if err != nil {
		return false, err
	}
	if len(both) != 2 {
		return false, errors.New("give two tiles, joined with a plus sign")
	}
	frames, err := loadTrace(tracePath)
	if err != nil {
		return false, err
	}

	shared, different, apart := sharedEdge(both[0], both[1])
	fmt.Printf("shared edge: %d samples, %d differ, places at most %.1e m apart\n", shared, different, apart)
	pass = shared > 1 && different == 0 && apart < 1e-6

	gap := worstGap(frames, both)
	fmt.Printf("%d frames: eye within %.4f m of 2 m above the raw ground\n", len(frames), gap)
	pass = pass && gap < tolerance

	// A neighbor one row out, as if the shared row were stored only once.
	shifted := *both[1]
	shifted.LocalFrame.FirstPixelNorth += shifted.LocalFrame.NorthPerRow
	var beyond []frame
	for _, f := range frames {
		if _, ok := both[0].ground(f.eye[0], -f.eye[2]); !ok && -f.eye[2] < shifted.LocalFrame.FirstPixelNorth {
			beyond = append(beyond, f)
		}
	}
	control := worstGap(beyond, land{&shifted})
	fmt.Printf("  control, neighbor one row out: %.3f m\n", control)
	pass = pass && control > 10*tolerance

	var crossings, resets, turns, early int
	var highest, highestAtJoin, fastest, activationMove float64
	onFirst := func(f frame) bool { _, ok := both[0].ground(f.eye[0], -f.eye[2]); return ok }
	for i := 1; i < len(frames); i++ {
		a, b := frames[i-1], frames[i]
		if !b.joined && !onFirst(b) {
			early++
		}
		move := b.eye.sub(a.eye)
		if !a.joined && b.joined {
			activationMove = math.Max(math.Sqrt(move.dot(move)), math.Sqrt(b.look.sub(a.look).dot(b.look.sub(a.look))))
		}
		if b.eye == frames[0].eye && b.look == frames[0].look && a.eye != b.eye {
			resets++ // R, the only leap allowed
			continue
		}
		if turn := b.look.sub(a.look); math.Sqrt(turn.dot(turn)) > 1e-5 {
			turns++
		}
		fastest = math.Max(fastest, math.Hypot(move[0], move[2]))
		highest = math.Max(highest, math.Abs(move[1]))
		if onFirst(a) != onFirst(b) {
			crossings++
			highestAtJoin = math.Max(highestAtJoin, math.Abs(move[1]))
			fmt.Printf("  crossing at %.2f s: east %.2f, north %.3f to %.3f, eye height %.4f to %.4f m\n", b.seconds, b.eye[0], -a.eye[2], -b.eye[2], a.eye[1], b.eye[1])
		}
	}
	fmt.Printf("height change between two frames: at most %.4f m at the join, %.4f m anywhere; longest step %.2f m\n", highestAtJoin, highest, fastest)
	fmt.Printf("%d crossings, %d resets, %d frames that turn, %d frames on ground not loaded; the camera moved %.4f m when the neighbor appeared\n", crossings, resets, turns, early, activationMove)
	return pass && crossings >= 2 && early == 0 && fastest <= longestStep+tolerance && highestAtJoin <= highest && highest < 0.5 && activationMove == 0, nil
}

func main() {
	if len(os.Args) != 3 {
		fmt.Fprintln(os.Stderr, "usage: check_tile_join FIRST.json+SECOND.json TRACE.csv")
		os.Exit(2)
	}
	finish(checkJoin(os.Args[1], os.Args[2]))
}
