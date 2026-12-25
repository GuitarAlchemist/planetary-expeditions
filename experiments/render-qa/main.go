package main

import (
	"crypto/sha256"
	"encoding/json"
	"errors"
	"flag"
	"fmt"
	"io"
	"os"
	"path/filepath"
	"time"
)

func read(path string, dst any) error {
	f, err := os.Open(path)
	if err != nil {
		return err
	}
	defer f.Close()
	d := json.NewDecoder(f)
	d.DisallowUnknownFields()
	if err := d.Decode(dst); err != nil {
		return err
	}
	var extra any
	if err := d.Decode(&extra); err != io.EOF {
		return errors.New("trailing or malformed JSON")
	}
	return nil
}

// Resolve only the explicitly configured evidence directory. A bad or missing
// artifact is not an executable instruction and never makes a leaf eligible.
func checkEvidence(root string, e *Evidence) bool {
	if e == nil || root == "" || !safePath(e.Ref) {
		return false
	}
	base, err := filepath.EvalSymlinks(root)
	if err != nil {
		return false
	}
	path, err := filepath.EvalSymlinks(filepath.Join(base, filepath.FromSlash(e.Ref)))
	if err != nil {
		return false
	}
	rel, err := filepath.Rel(base, path)
	if err != nil || !filepath.IsLocal(rel) {
		return false
	}
	f, err := os.Open(path)
	if err != nil {
		return false
	}
	defer f.Close()
	st, err := f.Stat()
	if err != nil || !st.Mode().IsRegular() {
		return false
	}
	h := sha256.New()
	_, err = io.Copy(h, f)
	return err == nil && fmt.Sprintf("%x", h.Sum(nil)) == e.SHA256
}
func run() error {
	root := flag.String("evidence-root", "", "explicit worktree containing referenced artifacts")
	rp := flag.String("registry", "registry.json", "reviewed mission registry")
	lp := flag.String("ledger", "ledger.json", "root-owned attempt snapshot")
	at := flag.String("at", "", "explicit planning time RFC3339")
	end := flag.String("deadline", "", "session deadline RFC3339")
	tp := flag.String("trial", "", "progression trial envelope; with -observation, judge it instead of planning")
	op := flag.String("observation", "", "replay receipts and acceptance evidence for -trial")
	dp := flag.String("demo", "", "judge a pinned regional demo manifest")
	flag.Parse()
	if flag.NArg() != 0 {
		return errors.New("unexpected arguments")
	}
	if *dp != "" {
		if *tp != "" || *op != "" {
			return errors.New("demo and progression modes are exclusive")
		}
		b, e := boundedDemoFile(*dp, 1<<20)
		if e != nil {
			return e
		}
		var p DemoPlan
		if e = strictDemo(b, &p); e != nil {
			return e
		}
		report, e := evaluateDemo(p, *root)
		if e != nil {
			return e
		}
		enc := json.NewEncoder(os.Stdout)
		enc.SetIndent("", "  ")
		return enc.Encode(report)
	}
	if *tp != "" || *op != "" {
		var t Trial
		var o Observation
		if e := read(*tp, &t); e != nil {
			return e
		}
		if e := read(*op, &o); e != nil {
			return e
		}
		v, e := evaluate(t, *root, o)
		if e != nil {
			return e
		}
		enc := json.NewEncoder(os.Stdout)
		enc.SetIndent("", "  ")
		return enc.Encode(v)
	}
	now, e := time.Parse(time.RFC3339, *at)
	if e != nil {
		return e
	}
	until, e := time.Parse(time.RFC3339, *end)
	if e != nil {
		return e
	}
	var r Registry
	var l Ledger
	if e := read(*rp, &r); e != nil {
		return e
	}
	if e := read(*lp, &l); e != nil {
		return e
	}
	if err := r.validate(l); err != nil {
		return err
	}
	for i := range r.Missions {
		if !checkEvidence(*root, r.Missions[i].Evidence) {
			r.Missions[i].Evidence = nil
		}
	}
	result, e := plan(r, l, now, until)
	if e != nil {
		return e
	}
	enc := json.NewEncoder(os.Stdout)
	enc.SetIndent("", "  ")
	return enc.Encode(result)
}
func main() {
	if err := run(); err != nil {
		fmt.Fprintln(os.Stderr, "INVALID_INPUT:", err)
		os.Exit(2)
	}
}
