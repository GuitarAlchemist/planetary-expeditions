package main

import (
	"crypto/sha256"
	"encoding/json"
	"fmt"
	"os"
	"path/filepath"
	"strings"
	"testing"
)

// Every byte below is a synthetic unit fixture: no NASA image, no rendered
// frame and no real scene is involved in these tests.
type trialCase struct {
	t    Trial
	root string
	o    Observation
}

func sum(s string) string { return fmt.Sprintf("%x", sha256.Sum256([]byte(s))) }

func newCase(tb testing.TB) *trialCase {
	tb.Helper()
	root := tb.TempDir()
	pin := func(name string) Evidence {
		if e := os.WriteFile(filepath.Join(root, name), []byte("fixture "+name), 0o600); e != nil {
			tb.Fatal(e)
		}
		return Evidence{Ref: name, SHA256: sum("fixture " + name)}
	}
	t := Trial{
		Version: 1, ID: "sol4-rocks", Author: "leaf-terrain",
		Recipe: pin("jezero.yaml"), Camera: pin("camera.json"), Reference: pin("nasa-left.png"), Mask: pin("mask.png"), Calibration: pin("cahvor.json"),
		Replay:    Bounds{Executor: "drone-recipe", TicksPerSecond: 120, MaxTicks: 2880, Captures: 1, Width: 1280, Height: 720, Repeats: 2},
		Baseline:  Scene{Revision: 3, Content: pin("scene-3.json")},
		Candidate: Scene{Revision: 4, Content: pin("scene-4.json")},
		Accept:    Criterion{Metric: "masked-edge-error", Unit: "px", Comparator: sum("comparator"), MinGain: 0.5},
	}
	runs := func(s Scene, frame string) []Replay {
		var out []Replay
		for i := 0; i < 2; i++ {
			out = append(out, Replay{Executor: "drone-recipe", Revision: s.Revision, Scene: s.Content.SHA256, Recipe: t.Recipe.SHA256, Camera: t.Camera.SHA256,
				TicksPerSecond: 120, Ticks: 1410, Landed: true, Frames: []Frame{{Tick: 960, Width: 1280, Height: 720, SHA256: sum(frame)}}})
		}
		return out
	}
	before, after := 4.0, 2.5
	return &trialCase{t, root, Observation{
		Version: 1, Trial: t.digest(), Baseline: runs(t.Baseline, "frame-3"), Candidate: runs(t.Candidate, "frame-4"),
		Measurement: &Measurement{Kind: "measured", Measurer: "qa-stereo", Metric: "masked-edge-error", Unit: "px", Comparator: sum("comparator"),
			Reference: t.Reference.SHA256, Mask: t.Mask.SHA256, Calibration: t.Calibration.SHA256,
			BaselineFrames: []string{sum("frame-3")}, CandidateFrames: []string{sum("frame-4")}, Baseline: &before, Candidate: &after},
	}}
}

// judge requires that whatever the verdict, the baseline is what stays active.
func (c *trialCase) judge(tb testing.TB) Verdict {
	tb.Helper()
	v, e := evaluate(c.t, c.root, c.o)
	if e != nil {
		tb.Fatal(e)
	}
	if v.Retain != c.t.Baseline || v.TrialSHA256 != c.t.digest() {
		tb.Fatal("baseline not retained:", v)
	}
	return v
}

func (c *trialCase) expect(tb testing.TB, status, reason string) {
	tb.Helper()
	v := c.judge(tb)
	found := false
	for _, r := range v.Reasons {
		found = found || r == reason
	}
	if v.Status != status || !found || v.Proposed != nil {
		tb.Fatalf("want %s %s, got %+v", status, reason, v)
	}
}

func TestMatchedEvidenceIsEligibleButNeverPromoted(t *testing.T) {
	c := newCase(t)
	v := c.judge(t)
	if v.Status != "ELIGIBLE" || v.Proposed == nil || *v.Proposed != c.t.Candidate || len(v.Reasons) != 0 {
		t.Fatal(v)
	}
	a, _ := json.Marshal(v)
	b, _ := json.Marshal(c.judge(t))
	if string(a) != string(b) {
		t.Fatal("same envelope and receipts gave two verdicts")
	}
}

func TestMissingSource(t *testing.T) {
	for name, reason := range map[string]string{"jezero.yaml": "recipe", "camera.json": "camera", "nasa-left.png": "reference", "mask.png": "mask", "cahvor.json": "calibration", "scene-3.json": "baseline"} {
		c := newCase(t)
		os.Remove(filepath.Join(c.root, name))
		c.expect(t, "NOT_MEASURED", "SOURCE_UNVERIFIED:"+reason)
	}
	c := newCase(t)
	os.Remove(filepath.Join(c.root, "scene-4.json"))
	c.expect(t, "ROLLBACK", "CANDIDATE_UNVERIFIED")
	c = newCase(t)
	c.root = ""
	c.expect(t, "ROLLBACK", "CANDIDATE_UNVERIFIED")
}

func TestInvalidOrMismatchedHash(t *testing.T) {
	for name, edit := range map[string]func(*Trial){
		"short digest":     func(x *Trial) { x.Candidate.Content.SHA256 = "abc" },
		"uppercase digest": func(x *Trial) { x.Mask.SHA256 = strings.ToUpper(x.Mask.SHA256) },
		"missing digest":   func(x *Trial) { x.Calibration.SHA256 = "" },
		"escaping path":    func(x *Trial) { x.Reference.Ref = "../nasa-left.png" },
		"same content":     func(x *Trial) { x.Candidate.Content = x.Baseline.Content },
		"same revision":    func(x *Trial) { x.Candidate.Revision = x.Baseline.Revision },
	} {
		c := newCase(t)
		edit(&c.t)
		if _, e := evaluate(c.t, c.root, c.o); e == nil {
			t.Fatal("accepted envelope with", name)
		}
	}
	// Well-formed digests that the bytes on disk no longer match.
	c := newCase(t)
	os.WriteFile(filepath.Join(c.root, "scene-4.json"), []byte("edited after pinning"), 0o600)
	c.expect(t, "ROLLBACK", "CANDIDATE_UNVERIFIED")
	c = newCase(t)
	os.WriteFile(filepath.Join(c.root, "mask.png"), []byte("another mask"), 0o600)
	c.expect(t, "NOT_MEASURED", "SOURCE_UNVERIFIED:mask")
	c = newCase(t)
	c.t.Candidate.Content.SHA256 = sum("some other scene")
	c.o.Trial = c.t.digest()
	c.expect(t, "ROLLBACK", "CANDIDATE_UNVERIFIED")
}

func TestNonComparableCameraRecipeOrFrames(t *testing.T) {
	other := sum("other")
	for _, k := range []struct {
		status, reason string
		edit           func(*trialCase)
	}{
		{"ROLLBACK", "CANDIDATE_CAMERA", func(c *trialCase) { c.o.Candidate[1].Camera = other }},
		{"ROLLBACK", "CANDIDATE_RECIPE", func(c *trialCase) { c.o.Candidate[0].Recipe = other }},
		{"ROLLBACK", "CANDIDATE_SCENE", func(c *trialCase) { c.o.Candidate[0].Scene = c.t.Baseline.Content.SHA256 }},
		{"ROLLBACK", "CANDIDATE_SCENE", func(c *trialCase) { c.o.Candidate[0].Revision = 9 }},
		{"ROLLBACK", "CANDIDATE_FRAMES", func(c *trialCase) { c.o.Candidate[0].Frames[0].Width = 1920 }},
		{"ROLLBACK", "CANDIDATE_FRAMES", func(c *trialCase) { c.o.Candidate[0].Frames = nil }},
		{"ROLLBACK", "CANDIDATE_FRAMES", func(c *trialCase) { c.o.Candidate[0].Frames[0].SHA256 = "not-a-digest" }},
		{"ROLLBACK", "CANDIDATE_FRAMES_MISALIGNED", func(c *trialCase) { c.o.Candidate[0].Frames[0].Tick, c.o.Candidate[1].Frames[0].Tick = 840, 840 }},
		{"ROLLBACK", "CANDIDATE_EXECUTOR", func(c *trialCase) { c.o.Candidate[0].Executor = "shell" }},
		{"ROLLBACK", "CANDIDATE_UNBOUNDED_REPLAY", func(c *trialCase) { c.o.Candidate[0].Ticks, c.o.Candidate[1].Ticks = 2881, 2881 }},
		{"ROLLBACK", "CANDIDATE_UNBOUNDED_REPLAY", func(c *trialCase) { c.o.Candidate[0].Landed = false }},
		{"ROLLBACK", "CANDIDATE_UNBOUNDED_REPLAY", func(c *trialCase) { c.o.Candidate[1].TicksPerSecond = 60 }},
		{"NOT_MEASURED", "BASELINE_CAMERA", func(c *trialCase) { c.o.Baseline[0].Camera = other }},
		{"NOT_MEASURED", "BASELINE_RECIPE", func(c *trialCase) { c.o.Baseline[1].Recipe = other }},
		{"NOT_MEASURED", "BASELINE_FRAMES", func(c *trialCase) { c.o.Baseline[0].Frames[0].Height = 1080 }},
	} {
		c := newCase(t)
		k.edit(c)
		c.expect(t, k.status, k.reason)
	}
}

func TestRollbackPreservesBaseline(t *testing.T) {
	c := newCase(t)
	want, _ := json.Marshal(c.t)
	c.o.Candidate[0].Camera = sum("other")
	c.o.Measurement = nil
	v := c.judge(t)
	got, _ := json.Marshal(c.t)
	if v.Status != "ROLLBACK" || v.Proposed != nil || v.Retain.Revision != 3 || v.Retain.Content.SHA256 != sum("fixture scene-3.json") || string(got) != string(want) {
		t.Fatal(v)
	}
	// The judge only reads: both scenes' bytes are still the pinned ones.
	if b, s := c.t.Baseline.Content, c.t.Candidate.Content; !checkEvidence(c.root, &b) || !checkEvidence(c.root, &s) {
		t.Fatal("evaluation changed scene bytes")
	}
	raw, _ := json.Marshal(v)
	if strings.Contains(string(raw), "Proposed") {
		t.Fatal("rollback verdict names a scene to promote:", string(raw))
	}
}

func TestRepeatedDeterministicReplay(t *testing.T) {
	for _, k := range []struct {
		status, reason string
		edit           func(*trialCase)
	}{
		{"ROLLBACK", "CANDIDATE_NONDETERMINISTIC", func(c *trialCase) { c.o.Candidate[1].Frames[0].SHA256 = sum("flicker") }},
		{"ROLLBACK", "CANDIDATE_NONDETERMINISTIC", func(c *trialCase) { c.o.Candidate[1].Ticks = 1409 }},
		{"ROLLBACK", "CANDIDATE_NONDETERMINISTIC", func(c *trialCase) { c.o.Candidate[1].Frames[0].Tick = 961 }},
		{"ROLLBACK", "CANDIDATE_REPLAY_COUNT", func(c *trialCase) { c.o.Candidate = c.o.Candidate[:1] }},
		{"NOT_MEASURED", "CANDIDATE_NOT_REPLAYED", func(c *trialCase) { c.o.Candidate = nil }},
		{"NOT_MEASURED", "BASELINE_NONDETERMINISTIC", func(c *trialCase) { c.o.Baseline[1].Frames[0].SHA256 = sum("flicker") }},
		{"NOT_MEASURED", "BASELINE_REPLAY_COUNT", func(c *trialCase) { c.o.Baseline = c.o.Baseline[:1] }},
		{"NOT_MEASURED", "BASELINE_NOT_REPLAYED", func(c *trialCase) { c.o.Baseline = nil }},
	} {
		c := newCase(t)
		k.edit(c)
		c.expect(t, k.status, k.reason)
	}
}

func TestAttractiveScreenshotDoesNotPromote(t *testing.T) {
	zero, huge := 0.0, 99.0
	for _, k := range []struct {
		status, reason string
		edit           func(*trialCase)
	}{
		// Valid, repeatable candidate frames and nothing else.
		{"NOT_MEASURED", "NO_ACCEPTANCE_EVIDENCE", func(c *trialCase) { c.o.Measurement = nil }},
		// A reviewer liked it, and even attached flattering numbers.
		{"NOT_MEASURED", "ADVISORY_ONLY", func(c *trialCase) { c.o.Measurement.Kind = "advisory" }},
		{"NOT_MEASURED", "ADVISORY_ONLY", func(c *trialCase) { c.o.Measurement.Kind = "" }},
		// The author measured their own candidate.
		{"NOT_MEASURED", "NOT_INDEPENDENT", func(c *trialCase) { c.o.Measurement.Measurer = "leaf-terrain" }},
		{"NOT_MEASURED", "NOT_INDEPENDENT", func(c *trialCase) { c.o.Measurement.Measurer = "" }},
		{"NOT_MEASURED", "INVALID_MEASUREMENT", func(c *trialCase) { c.o.Measurement.Candidate = nil }},
		// A real measurement of something else.
		{"ROLLBACK", "UNMATCHED_EVIDENCE:frames", func(c *trialCase) { c.o.Measurement.CandidateFrames = []string{sum("prettier frame")} }},
		{"ROLLBACK", "UNMATCHED_EVIDENCE:frames", func(c *trialCase) { c.o.Measurement.BaselineFrames = nil }},
		{"ROLLBACK", "UNMATCHED_EVIDENCE:reference", func(c *trialCase) { c.o.Measurement.Reference = sum("right eye") }},
		{"ROLLBACK", "UNMATCHED_EVIDENCE:mask", func(c *trialCase) { c.o.Measurement.Mask = "" }},
		{"ROLLBACK", "UNMATCHED_EVIDENCE:calibration", func(c *trialCase) { c.o.Measurement.Calibration = sum("other camera") }},
		{"ROLLBACK", "UNMATCHED_EVIDENCE:comparator", func(c *trialCase) { c.o.Measurement.Comparator = sum("new comparator") }},
		{"ROLLBACK", "UNMATCHED_EVIDENCE:metric", func(c *trialCase) { c.o.Measurement.Unit = "percent" }},
		{"ROLLBACK", "UNMATCHED_EVIDENCE:trial", func(c *trialCase) { c.o.Trial = sum("another envelope") }},
		{"ROLLBACK", "UNMATCHED_EVIDENCE:trial", func(c *trialCase) { c.t.Accept.MinGain = 0.1 }},
		// Measured, matched, and not better by the declared margin.
		{"ROLLBACK", "NO_MEASURED_GAIN", func(c *trialCase) { c.o.Measurement.Candidate = &huge }},
		{"ROLLBACK", "NO_MEASURED_GAIN", func(c *trialCase) { c.o.Measurement.Baseline = &zero; c.o.Measurement.Candidate = &zero }},
	} {
		c := newCase(t)
		k.edit(c)
		c.expect(t, k.status, k.reason)
	}
}

func TestEnvelopeIsVersionedAndBounded(t *testing.T) {
	for name, edit := range map[string]func(*Trial){
		"future version":    func(x *Trial) { x.Version = 2 },
		"free executor":     func(x *Trial) { x.Replay.Executor = "powershell" },
		"wrong tick rate":   func(x *Trial) { x.Replay.TicksPerSecond = 60 },
		"no tick bound":     func(x *Trial) { x.Replay.MaxTicks = 0 },
		"oversized replay":  func(x *Trial) { x.Replay.MaxTicks = maxTicks + 1 },
		"no capture":        func(x *Trial) { x.Replay.Captures = 0 },
		"single replay":     func(x *Trial) { x.Replay.Repeats = 1 },
		"no author":         func(x *Trial) { x.Author = "" },
		"no margin":         func(x *Trial) { x.Accept.MinGain = 0 },
		"no comparator pin": func(x *Trial) { x.Accept.Comparator = "" },
	} {
		c := newCase(t)
		edit(&c.t)
		if _, e := evaluate(c.t, c.root, c.o); e == nil {
			t.Fatal("accepted envelope with", name)
		}
	}
	// The envelope round-trips through the planner's strict reader; a stray field does not.
	c := newCase(t)
	raw, _ := json.Marshal(c.t)
	path := filepath.Join(c.root, "trial.json")
	os.WriteFile(path, raw, 0o600)
	var back Trial
	if e := read(path, &back); e != nil || back.digest() != c.t.digest() {
		t.Fatal("envelope did not round-trip:", e)
	}
	os.WriteFile(path, []byte(strings.Replace(string(raw), `{"Version":1`, `{"Version":1,"Promote":true`, 1)), 0o600)
	if read(path, &back) == nil {
		t.Fatal("accepted an unknown envelope field")
	}
}
