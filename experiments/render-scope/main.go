package main

import (
	"bytes"
	"crypto/sha256"
	"encoding/json"
	"fmt"
	"io"
	"os"
	"path/filepath"
)

func run(args []string, output io.Writer) int {
	report := Report{Schema: schema, Status: "NOT_MEASURED", Checks: []Result{}}
	if len(args) != 1 {
		report.Reason = "usage: render-scope <plan.json>"
	} else {
		path, err := filepath.Abs(args[0])
		if err != nil {
			report.Reason = err.Error()
		} else if file, err := os.Open(path); err != nil {
			report.Reason = err.Error()
		} else {
			defer file.Close()
			var p Plan
			raw, readErr := io.ReadAll(io.LimitReader(file, (1<<20)+1))
			d := json.NewDecoder(bytes.NewReader(raw))
			d.DisallowUnknownFields()
			if readErr != nil || len(raw) > 1<<20 {
				report.Reason = "invalid or oversized plan"
			} else if err := d.Decode(&p); err != nil {
				report.Reason = err.Error()
			} else if err := d.Decode(new(any)); err != io.EOF {
				report.Reason = "trailing plan content"
			} else {
				report = Compare(filepath.Dir(path), p)
				report.PlanSHA256 = fmt.Sprintf("%x", sha256.Sum256(raw))
			}
		}
	}
	enc := json.NewEncoder(output)
	enc.SetIndent("", "  ")
	if err := enc.Encode(report); err != nil {
		fmt.Fprintln(os.Stderr, err)
		return 2
	}
	switch report.Status {
	case "PASS":
		return 0
	case "FAIL":
		return 1
	default:
		return 2
	}
}
func main() {
	if len(os.Args) > 1 && os.Args[1] == "color" {
		os.Exit(runColor(os.Args[2:], os.Stdout))
	}
	os.Exit(run(os.Args[1:], os.Stdout))
}
