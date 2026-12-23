package main

import (
	"encoding/json"
	"os"
	"path/filepath"
	"strings"
	"testing"
	"time"
)

var start = time.Unix(1800000000, 0).UTC()

func TestMissingUsageAndDeviceAreNotFree(t *testing.T) {
	var u Usage
	for _, raw := range []string{`{"Tokens":2}`, `{"Turns":1,"Tokens":null}`, `{"Turns":null,"Seconds":0}`} {
		if e := json.Unmarshal([]byte(raw), &u); e == nil {
			t.Fatal("accepted incomplete usage:", raw)
		}
	}
	r, l := fixture(t)
	r.Missions[0].Device = ""
	if r.validate(l) == nil {
		t.Fatal("missing device interpreted as a CPU lane")
	}
}

func TestExplorationNeedsFreshEvidence(t *testing.T) {
	r, l := fixture(t)
	// A synthetic evidence reference is a unit fixture only, never a NASA observation.
	m := r.Missions[2]
	r.Missions = []Mission{m}
	if d := decide(t, r, l); d.Status != "NOT_MEASURED" {
		t.Fatal(d)
	}
	r.Missions[0].Evidence = &Evidence{Ref: "fixture.png", SHA256: strings.Repeat("c", 64)}
	if d := decide(t, r, l); d.Status != "PROPOSED" || d.Mission != "wind-ripples" || !strings.Contains(d.Prompt, `"Kind":"exploration"`) {
		t.Fatal(d)
	}
}

func fixture(t *testing.T) (Registry, Ledger) {
	t.Helper()
	var r Registry
	var l Ledger
	if e := read("registry.json", &r); e != nil {
		t.Fatal(e)
	}
	if e := read("ledger.json", &l); e != nil {
		t.Fatal(e)
	}
	l.Attempts = []Attempt{}
	return r, l
}
func decide(t *testing.T, r Registry, l Ledger) Decision {
	t.Helper()
	x, e := plan(r, l, start, start.Add(time.Hour))
	if e != nil {
		t.Fatal(e)
	}
	return x
}
func attempt(m Mission) Attempt {
	return Attempt{Mission: m.ID, Domain: m.Domain, Owner: m.Owner, Worktree: m.Worktree, Scope: m.Scope, Device: m.Device, SHA256: strings.Repeat("a", 64), Status: "active"}
}
func TestReproduciblePrompt(t *testing.T) {
	r, l := fixture(t)
	a := decide(t, r, l)
	r.Missions[0], r.Missions[2] = r.Missions[2], r.Missions[0]
	b := decide(t, r, l)
	if a.Status != "PROPOSED" || a.Mission != "deimos-seam" || a.Prompt != b.Prompt || !strings.Contains(a.Prompt, "UNKNOWN") {
		t.Fatal(a, b)
	}
	s := strings.Split(a.Prompt, "\nBRIEF_JSON=")
	if len(s) != 2 || !json.Valid([]byte(s[1])) {
		t.Fatal("brief must remain data")
	}
}
func TestDeadline(t *testing.T) {
	r, l := fixture(t)
	a, e := plan(r, l, start, start)
	if e != nil || a.Status != "DEADLINE" {
		t.Fatal(a, e)
	}
	a, e = plan(r, l, start, start.Add(3*time.Second))
	if e != nil || !strings.Contains(a.Prompt, start.Add(3*time.Second).Format(time.RFC3339)) {
		t.Fatal(a, e)
	}
}
func TestConflicts(t *testing.T) {
	for _, k := range []string{"domain", "owner", "tree", "scope", "gpu"} {
		t.Run(k, func(t *testing.T) {
			r, l := fixture(t)
			m, n := &r.Missions[0], &r.Missions[1]
			n.Device = "cpu"
			switch k {
			case "domain":
				n.Domain = m.Domain
			case "owner":
				n.Owner = m.Owner
			case "tree":
				n.Worktree = m.Worktree
			case "scope":
				n.Scope = []string{strings.ToUpper(m.Scope[0]) + "/MoonGround.cs"}
			case "gpu":
				n.Device = "gpu"
			}
			l.Attempts = []Attempt{attempt(*n)}
			d := decide(t, r, l)
			reason := "ACTIVE_CONFLICT"
			if k == "gpu" {
				reason = "GPU_BUSY"
			}
			if !strings.Contains(strings.Join(d.Skipped, " "), "deimos-seam:"+reason) {
				t.Fatal(d)
			}
		})
	}
}
func TestFreeParallelLane(t *testing.T) {
	r, l := fixture(t)
	r.Missions[1].Device = "cpu"
	l.Attempts = []Attempt{attempt(r.Missions[0])}
	d := decide(t, r, l)
	if d.Mission != "rock-texture" {
		t.Fatal(d)
	}
	l.Attempts = append(l.Attempts, attempt(r.Missions[1]))
	if d := decide(t, r, l); d.Status != "CAPACITY" {
		t.Fatal(d)
	}
}
func TestNoWorkAndMissingAreDistinct(t *testing.T) {
	r, l := fixture(t)
	r.Missions = r.Missions[2:]
	if d := decide(t, r, l); d.Status != "NOT_MEASURED" {
		t.Fatal(d)
	}
	r.Missions = []Mission{}
	if d := decide(t, r, l); d.Status != "NO_WORK" {
		t.Fatal(d)
	}
	r.Missions = nil
	if _, e := plan(r, l, start, start.Add(time.Minute)); e == nil {
		t.Fatal("omitted missions accepted")
	}
}
func TestAttempts(t *testing.T) {
	r, l := fixture(t)
	r.Missions = r.Missions[:1]
	m := r.Missions[0]
	a := attempt(m)
	a.Status = "closed"
	n := 10
	a.Usage = &Usage{Turns: 1, Seconds: 3, Tokens: &n}
	a.SHA256 = m.Evidence.SHA256
	l.Attempts = []Attempt{a}
	if d := decide(t, r, l); d.Skipped[0] != "deimos-seam:UNCHANGED_EVIDENCE" {
		t.Fatal(d)
	}
	r.Missions[0].Evidence.SHA256 = strings.Repeat("b", 64)
	if d := decide(t, r, l); d.Status != "PROPOSED" {
		t.Fatal(d)
	}
	a.SHA256 = strings.Repeat("c", 64)
	l.Attempts = append(l.Attempts, a)
	if d := decide(t, r, l); d.Skipped[0] != "deimos-seam:VARIANT_BUDGET" {
		t.Fatal(d)
	}
}
func TestBudgetCeilings(t *testing.T) {
	for _, set := range []func(*Limits){func(p *Limits) { p.Active++ }, func(p *Limits) { p.GPU++ }, func(p *Limits) { p.Variants++ }, func(p *Limits) { p.Turns++ }, func(p *Limits) { p.Tokens++ }, func(p *Limits) { p.Seconds++ }, func(p *Limits) { p.Turns = 0 }} {
		r, l := fixture(t)
		set(&r.Policy)
		if _, e := plan(r, l, start, start.Add(time.Hour)); e == nil {
			t.Fatal("invalid budget passed")
		}
	}
}
func TestFailClosedInput(t *testing.T) {
	r, l := fixture(t)
	l.Attempts = nil
	if r.validate(l) == nil {
		t.Fatal("missing attempts")
	}
	l.Attempts = []Attempt{attempt(r.Missions[0]), attempt(r.Missions[0])}
	if r.validate(l) == nil {
		t.Fatal("conflicting active ledger")
	}
	dir := t.TempDir()
	p := filepath.Join(dir, "ledger.json")
	for _, s := range []string{"{}{}", "{\"bogus\":true}", "not-json"} {
		if e := os.WriteFile(p, []byte(s), 0600); e != nil {
			t.Fatal(e)
		}
		if read(p, &l) == nil {
			t.Fatal(s)
		}
	}
	if read(filepath.Join(dir, "missing"), &l) == nil {
		t.Fatal("missing file")
	}
}
func TestArtifactBytesAndUsage(t *testing.T) {
	dir := t.TempDir()
	if err := os.WriteFile(filepath.Join(dir, "x"), []byte("hi"), 0600); err != nil {
		t.Fatal(err)
	}
	e := &Evidence{Ref: "x", SHA256: "8f434346648f6b96df89dda901c5176b10a6d83961dd3c1ac88b59b2dc327aa4"}
	if !checkEvidence(dir, e) {
		t.Fatal("valid bytes")
	}
	e.SHA256 = strings.Repeat("a", 64)
	if checkEvidence(dir, e) {
		t.Fatal("wrong hash")
	}
	e.Ref = "../x"
	if checkEvidence(dir, e) {
		t.Fatal("escaped path")
	}
	r, l := fixture(t)
	r.Missions = r.Missions[:1]
	a := attempt(r.Missions[0])
	a.Status = "closed"
	l.Attempts = []Attempt{a}
	if d := decide(t, r, l); d.Status != "NOT_MEASURED" || !strings.Contains(d.Skipped[0], "USAGE_UNKNOWN") {
		t.Fatal(d)
	}
	n := 30000
	l.Attempts[0].Usage = &Usage{Turns: 1, Seconds: 10, Tokens: &n}
	if d := decide(t, r, l); !strings.Contains(d.Skipped[0], "SPENT_BUDGET") {
		t.Fatal(d)
	}
}
