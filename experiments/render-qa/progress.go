package main

import (
	"crypto/sha256"
	"encoding/json"
	"errors"
	"fmt"
	"math"
	"strings"
)

// A progression trial compares one candidate scene against the last accepted
// one, under one pinned recipe, camera and NASA reference. This file only
// judges receipts: it never parses a recipe, flies, renders, reloads a scene
// or writes a file. Every verdict keeps the baseline; promotion is the root's.
const trialVersion = 1

// Replay executors that already exist and are bounded, with their fixed tick
// rate. "drone-recipe" is DroneRecipe.Replay (src/PlanetaryExpeditions/Ingenuity).
// A rover or camera move enters here once it has such a replay, not before.
var executors = map[string]int{"drone-recipe": 120}

// 20 recipe steps of at most 16 s at 120 ticks/s; 30 s of video at 30 fps.
const maxTicks, maxCaptures, maxSide = 20 * 16 * 120, 900, 8192

// Scene is one SceneReloader revision and the exact bytes it applied.
type Scene struct {
	Revision int
	Content  Evidence
}

// Bounds is what a replay may do and must return.
type Bounds struct {
	Executor                                                   string
	TicksPerSecond, MaxTicks, Captures, Width, Height, Repeats int
}

// Criterion names one error metric against the reference; lower is better.
type Criterion struct {
	Metric, Unit, Comparator string
	MinGain                  float64
}

// Trial is declared before anything runs. Recipe is the existing recipe file,
// pinned by bytes and left unparsed here.
type Trial struct {
	Version                                      int
	ID, Author                                   string
	Recipe, Camera, Reference, Mask, Calibration Evidence
	Replay                                       Bounds
	Baseline, Candidate                          Scene
	Accept                                       Criterion
}

type Frame struct {
	Tick, Width, Height int
	SHA256              string
}

// Replay is the capture receipt of one run of the executor.
type Replay struct {
	Executor              string
	Revision              int
	Scene, Recipe, Camera string
	TicksPerSecond, Ticks int
	Landed                bool
	Frames                []Frame
}

// Measurement is acceptance evidence from someone other than the author.
// Kind "measured" is the only one that counts; a screenshot or an opinion is
// "advisory" whatever it shows.
type Measurement struct {
	Kind, Measurer, Metric, Unit, Comparator, Reference, Mask, Calibration string
	BaselineFrames, CandidateFrames                                        []string
	Baseline, Candidate                                                    *float64
}

// Observation is everything that came back. Trial is the digest of the
// envelope the receipts were produced for.
type Observation struct {
	Version             int
	Trial               string
	Baseline, Candidate []Replay
	Measurement         *Measurement
}

// Verdict: ROLLBACK rejects the candidate, NOT_MEASURED holds it for missing
// evidence, ELIGIBLE hands it to the root. Retain is the baseline in all three.
type Verdict struct {
	Version                    int
	Trial, TrialSHA256, Status string
	Retain                     Scene
	Proposed                   *Scene   `json:",omitempty"`
	Reasons                    []string `json:",omitempty"`
}

func pinned(e Evidence) bool { return safePath(e.Ref) && digest.MatchString(e.SHA256) }

func (t Trial) digest() string {
	b, _ := json.Marshal(t)
	return fmt.Sprintf("%x", sha256.Sum256(b))
}

func (t Trial) validate() error {
	b, a := t.Replay, t.Accept
	switch {
	case t.Version != trialVersion:
		return errors.New("unknown trial version")
	case !id.MatchString(t.ID) || !id.MatchString(t.Author):
		return errors.New("invalid trial or author id")
	case !pinned(t.Recipe) || !pinned(t.Camera) || !pinned(t.Reference) || !pinned(t.Mask) || !pinned(t.Calibration) || !pinned(t.Baseline.Content) || !pinned(t.Candidate.Content):
		return errors.New("invalid source reference or digest")
	case executors[b.Executor] == 0 || executors[b.Executor] != b.TicksPerSecond:
		return errors.New("unknown replay executor or tick rate")
	case b.MaxTicks < 1 || b.MaxTicks > maxTicks || b.Captures < 1 || b.Captures > maxCaptures || b.Width < 1 || b.Width > maxSide || b.Height < 1 || b.Height > maxSide || b.Repeats < 2 || b.Repeats > 4:
		return errors.New("replay outside supported bounds")
	case t.Baseline.Revision < 1 || t.Candidate.Revision < 1 || t.Baseline.Revision == t.Candidate.Revision || t.Baseline.Content.SHA256 == t.Candidate.Content.SHA256:
		return errors.New("candidate is not a distinct scene revision")
	case !id.MatchString(a.Metric) || strings.TrimSpace(a.Unit) == "" || !digest.MatchString(a.Comparator) || math.IsNaN(a.MinGain) || math.IsInf(a.MinGain, 0) || a.MinGain <= 0:
		return errors.New("invalid acceptance criterion")
	}
	return nil
}

// side lists what is wrong with one scene's replays, without a prefix.
func (t Trial) side(s Scene, runs []Replay) []string {
	if len(runs) == 0 {
		return []string{"NOT_REPLAYED"}
	}
	var out []string
	add := func(r string) {
		for _, x := range out {
			if x == r {
				return
			}
		}
		out = append(out, r)
	}
	b := t.Replay
	if len(runs) != b.Repeats {
		add("REPLAY_COUNT")
	}
	for _, r := range runs {
		if r.Executor != b.Executor {
			add("EXECUTOR")
		}
		if r.Revision != s.Revision || r.Scene != s.Content.SHA256 {
			add("SCENE")
		}
		if r.Recipe != t.Recipe.SHA256 {
			add("RECIPE")
		}
		if r.Camera != t.Camera.SHA256 {
			add("CAMERA")
		}
		if r.TicksPerSecond != b.TicksPerSecond || r.Ticks < 1 || r.Ticks > b.MaxTicks || !r.Landed {
			add("UNBOUNDED_REPLAY")
		}
		if len(r.Frames) != b.Captures {
			add("FRAMES")
		}
		last := 0
		for _, f := range r.Frames {
			if f.Width != b.Width || f.Height != b.Height || !digest.MatchString(f.SHA256) || f.Tick < last || f.Tick > r.Ticks {
				add("FRAMES")
			}
			last = f.Tick
		}
		if r.Ticks != runs[0].Ticks || !sameFrames(r.Frames, runs[0].Frames) {
			add("NONDETERMINISTIC")
		}
	}
	return out
}

func sameFrames(a, b []Frame) bool {
	if len(a) != len(b) {
		return false
	}
	for i := range a {
		if a[i] != b[i] {
			return false
		}
	}
	return true
}

// A side that was not replayed is already held; there is nothing to contradict.
func sameDigests(runs []Replay, want []string) bool {
	if len(runs) == 0 {
		return true
	}
	if len(runs[0].Frames) != len(want) {
		return false
	}
	for i, f := range runs[0].Frames {
		if f.SHA256 != want[i] {
			return false
		}
	}
	return true
}

// evaluate reads the pinned bytes under root and nothing else. A problem with
// the candidate, or evidence that contradicts the receipts, is a rollback;
// anything that merely prevents measuring is NOT_MEASURED.
func evaluate(t Trial, root string, o Observation) (Verdict, error) {
	if err := t.validate(); err != nil {
		return Verdict{}, err
	}
	sum := t.digest()
	v := Verdict{Version: trialVersion, Trial: t.ID, TrialSHA256: sum, Retain: t.Baseline}
	var reject, hold []string

	for _, p := range []struct {
		name string
		e    Evidence
	}{{"recipe", t.Recipe}, {"camera", t.Camera}, {"reference", t.Reference}, {"mask", t.Mask}, {"calibration", t.Calibration}, {"baseline", t.Baseline.Content}} {
		if e := p.e; !checkEvidence(root, &e) {
			hold = append(hold, "SOURCE_UNVERIFIED:"+p.name)
		}
	}
	if e := t.Candidate.Content; !checkEvidence(root, &e) {
		reject = append(reject, "CANDIDATE_UNVERIFIED")
	}

	if o.Version != trialVersion || o.Trial != sum {
		reject = append(reject, "UNMATCHED_EVIDENCE:trial")
	}
	base, cand := t.side(t.Baseline, o.Baseline), t.side(t.Candidate, o.Candidate)
	for _, r := range base {
		hold = append(hold, "BASELINE_"+r)
	}
	for _, r := range cand {
		if r == "NOT_REPLAYED" {
			hold = append(hold, "CANDIDATE_"+r)
		} else {
			reject = append(reject, "CANDIDATE_"+r)
		}
	}
	if len(base) == 0 && len(cand) == 0 {
		for i, f := range o.Baseline[0].Frames {
			if f.Tick != o.Candidate[0].Frames[i].Tick {
				reject = append(reject, "CANDIDATE_FRAMES_MISALIGNED")
				break
			}
		}
	}

	a := t.Accept
	switch m := o.Measurement; {
	case m == nil:
		hold = append(hold, "NO_ACCEPTANCE_EVIDENCE")
	case m.Kind != "measured":
		hold = append(hold, "ADVISORY_ONLY")
	case !id.MatchString(m.Measurer) || m.Measurer == t.Author:
		hold = append(hold, "NOT_INDEPENDENT")
	default:
		unmatched := len(reject)
		for _, c := range []struct {
			name string
			ok   bool
		}{
			{"metric", m.Metric == a.Metric && m.Unit == a.Unit},
			{"comparator", m.Comparator == a.Comparator},
			{"reference", m.Reference == t.Reference.SHA256},
			{"mask", m.Mask == t.Mask.SHA256},
			{"calibration", m.Calibration == t.Calibration.SHA256},
			{"frames", sameDigests(o.Baseline, m.BaselineFrames) && sameDigests(o.Candidate, m.CandidateFrames)},
		} {
			if !c.ok {
				reject = append(reject, "UNMATCHED_EVIDENCE:"+c.name)
			}
		}
		if len(reject) != unmatched {
			break
		}
		if m.Baseline == nil || m.Candidate == nil || !(*m.Baseline >= 0) || !(*m.Candidate >= 0) || math.IsInf(*m.Baseline, 0) || math.IsInf(*m.Candidate, 0) {
			hold = append(hold, "INVALID_MEASUREMENT")
		} else if *m.Baseline-*m.Candidate < a.MinGain {
			reject = append(reject, "NO_MEASURED_GAIN")
		}
	}

	switch {
	case len(reject) > 0:
		v.Status, v.Reasons = "ROLLBACK", append(reject, hold...)
	case len(hold) > 0:
		v.Status, v.Reasons = "NOT_MEASURED", hold
	default:
		c := t.Candidate
		v.Status, v.Proposed = "ELIGIBLE", &c
	}
	return v, nil
}
