package main

import (
	"crypto/sha256"
	"encoding/binary"
	"encoding/json"
	"encoding/xml"
	"errors"
	"fmt"
	"io"
	"math"
	"net/http"
	"os"
	"path/filepath"
	"regexp"
	"sort"
	"strings"
	"time"
)

const (
	base    = "https://pds-geosciences.wustl.edu/m2020/urn-nasa-pds-mars2020_mastcamz_photometry/data/sol0063/"
	product = "zl1_0063_0672518756_943iof_n0032046zcam03117_034085a03_photometry"
	doi     = "10.17189/v5ac-jg94"
	budget  = int64(150_000_000)
	// Fixed before inspecting I/F: center-lower 128x128 rectangle; 4px sampling stride.
	x         = 640
	y         = 768
	side      = 128
	stride    = 4
	width     = 1648
	height    = 1200
	bandCount = 107
	offset    = 59328
	fileSize  = offset + bandCount*width*height*4
)

var quoted = regexp.MustCompile(`"([^"]+)"`)

type label struct {
	ID      string `xml:"Identification_Area>logical_identifier"`
	Version string `xml:"Identification_Area>version_id"`
	File    string `xml:"File_Area_Observational>File>file_name"`
	Array   struct {
		Offset      int64  `xml:"offset"`
		Order       string `xml:"axis_index_order"`
		Description string `xml:"description"`
		Type        string `xml:"Element_Array>data_type"`
		Axes        []struct {
			Name     string `xml:"axis_name"`
			Elements int    `xml:"elements"`
			Sequence int    `xml:"sequence_number"`
		} `xml:"Axis_Array"`
	} `xml:"File_Area_Observational>Array_3D_Image"`
}
type layout struct {
	names, ids []string
	labelHash  string
}

func parseLabel(data []byte) (layout, error) {
	var l label
	if err := xml.Unmarshal(data, &l); err != nil {
		return layout{}, err
	}
	if l.ID != "urn:nasa:pds:mars2020_mastcamz_photometry:data:"+product || l.Version != "1.0" || l.File != product+".img" || l.Array.Offset != offset || l.Array.Type != "IEEE754MSBSingle" || l.Array.Order != "Last Index Fastest" || len(l.Array.Axes) != 3 {
		return layout{}, errors.New("unexpected label identity/layout")
	}
	for i, n := range []string{"Band", "Line", "Sample"} {
		a := l.Array.Axes[i]
		if a.Name != n || a.Sequence != i+1 || a.Elements != []int{bandCount, height, width}[i] {
			return layout{}, errors.New("unexpected BSQ axes")
		}
	}
	get := func(key, next string) []string {
		d := l.Array.Description
		a := strings.Index(d, key)
		b := strings.Index(d, next)
		if a < 0 || b <= a {
			return nil
		}
		ms := quoted.FindAllStringSubmatch(d[a:b], -1)
		out := make([]string, len(ms))
		for i, m := range ms {
			out[i] = m[1]
		}
		return out
	}
	names := get("FILTERS_AND_TYPE =", "LOCAL_TRUE_SOLAR_TIME =")
	ids := get("BANDS =", "FILTERS_AND_TYPE =")
	if len(names) != bandCount || len(ids) != bandCount {
		return layout{}, errors.New("invalid band table")
	}
	return layout{names, ids, fmt.Sprintf("%x", sha256.Sum256(data))}, nil
}
func (l layout) band(name string) (int, error) {
	found := -1
	for i, n := range l.names {
		if n == name {
			if found >= 0 {
				return 0, errors.New("duplicate band")
			}
			found = i
		}
	}
	if found < 0 {
		return 0, fmt.Errorf("missing %s", name)
	}
	return found, nil
}

type receipt struct {
	Name       string
	Band       int
	SourceID   string
	Start, End int64
	SHA256     string
}
type rangeReader struct {
	client   *http.Client
	url, dir string
	consumed int64
	receipts []receipt
}

func boundedRange(client *http.Client, url string, start, end, total, remaining int64) ([]byte, error) {
	size := end - start + 1
	if start < 0 || end >= total || size <= 0 || size > remaining {
		return nil, errors.New("range exceeds bound")
	}
	req, err := http.NewRequest(http.MethodGet, url, nil)
	if err != nil {
		return nil, err
	}
	req.Header.Set("Range", fmt.Sprintf("bytes=%d-%d", start, end))
	req.Header.Set("Accept-Encoding", "identity")
	res, err := client.Do(req)
	if err != nil {
		return nil, err
	}
	defer res.Body.Close()
	expected := fmt.Sprintf("bytes %d-%d/%d", start, end, total)
	if res.StatusCode != http.StatusPartialContent || res.Header.Get("Content-Range") != expected || res.ContentLength != size || (res.Header.Get("Content-Encoding") != "" && res.Header.Get("Content-Encoding") != "identity") {
		return nil, fmt.Errorf("refused before body: status=%d range=%q length=%d", res.StatusCode, res.Header.Get("Content-Range"), res.ContentLength)
	}
	data, err := io.ReadAll(io.LimitReader(res.Body, size))
	if err != nil {
		return nil, err
	}
	if int64(len(data)) != size {
		return nil, errors.New("truncated range")
	}
	return data, nil
}
func (r *rangeReader) plane(l layout, name string) ([]float64, error) {
	b, err := l.band(name)
	if err != nil {
		return nil, err
	}
	start := int64(offset + (b*width*height+y*width+x)*4)
	end := start + int64(((side-1)*width+side)*4) - 1
	size := end - start + 1
	if r.consumed+size > budget {
		return nil, errors.New("download budget exhausted")
	}
	path := filepath.Join(r.dir, fmt.Sprintf("band-%03d.bin", b+1))
	data, err := os.ReadFile(path)
	if os.IsNotExist(err) {
		data, err = boundedRange(r.client, r.url, start, end, fileSize, budget-r.consumed)
		if err != nil {
			return nil, err
		}
		if err = os.WriteFile(path, data, 0600); err != nil {
			return nil, err
		}
	}
	if err != nil {
		return nil, err
	}
	if int64(len(data)) != size {
		return nil, errors.New("wrong stored range length")
	}
	r.consumed += size
	r.receipts = append(r.receipts, receipt{name, b + 1, l.ids[b], start, end, fmt.Sprintf("%x", sha256.Sum256(data))})
	out := make([]float64, 0, (side/stride)*(side/stride))
	for dy := 0; dy < side; dy += stride {
		for dx := 0; dx < side; dx += stride {
			k := (dy*width + dx) * 4
			out = append(out, float64(math.Float32frombits(binary.BigEndian.Uint32(data[k:k+4]))))
		}
	}
	return out, nil
}

type geo struct{ Inc, Em, Phase [7]float64 }

func finite(a float64) bool  { return !math.IsNaN(a) && !math.IsInf(a, 0) }
func cosd(a float64) float64 { return math.Cos(a * math.Pi / 180) }
func valid(g geo, mask float64) bool {
	if mask != 0 {
		return false
	}
	for j := range g.Inc {
		a, e, p := g.Inc[j], g.Em[j], g.Phase[j]
		if !finite(a) || !finite(e) || !finite(p) || a <= 0 || a >= 90 || e <= 0 || e >= 90 || p <= 0 || p > 180 || cosd(a) <= .1 || cosd(e) <= .1 {
			return false
		}
	}
	return true
}
func median(v []float64) float64 {
	v = append([]float64(nil), v...)
	sort.Float64s(v)
	n := len(v)
	if n%2 != 0 {
		return v[n/2]
	}
	return (v[n/2-1] + v[n/2]) / 2
}

type partition struct {
	Train, Holdout         []int
	MedianInc, MedianPhase [7]float64
	GeometryPixels         int
}

func split(gs []geo) (partition, error) {
	if len(gs) == 0 {
		return partition{}, errors.New("no valid geometry")
	}
	var p partition
	p.GeometryPixels = len(gs)
	var inds [7]int
	for j := 0; j < 7; j++ {
		inds[j] = j
		var a, b []float64
		for _, g := range gs {
			a = append(a, g.Inc[j])
			b = append(b, g.Phase[j])
		}
		p.MedianInc[j] = median(a)
		p.MedianPhase[j] = median(b)
	}
	high := 0
	for j := 1; j < 7; j++ {
		if p.MedianPhase[j] > p.MedianPhase[high] {
			high = j
		}
	}
	sort.SliceStable(inds[:], func(i, j int) bool { return p.MedianInc[inds[i]] < p.MedianInc[inds[j]] })
	m := inds[3]
	if m == high {
		m = inds[2]
	}
	p.Holdout = []int{high, m}
	for j := 0; j < 7; j++ {
		if j != high && j != m {
			p.Train = append(p.Train, j)
		}
	}
	return p, nil
}
func terms(g geo, j int) (float64, float64) {
	a, e := cosd(g.Inc[j]), cosd(g.Em[j])
	return a, 2 * a / (a + e)
}
func rankRatio(g geo, tr []int) float64 {
	var a, b, c float64
	for _, j := range tr {
		u, v := terms(g, j)
		a += u * u
		b += u * v
		c += v * v
	}
	d := math.Hypot(a-c, 2*b)
	lo, hi := (a+c-d)/2, (a+c+d)/2
	if lo <= 0 || hi <= 0 {
		return 0
	}
	return math.Sqrt(lo / hi)
}

type sample struct {
	G geo
	I [7]float64
}

func model(g geo, j int, mix float64) float64 { u, v := terms(g, j); return (1-mix)*u + mix*v }
func amplitude(s sample, tr []int, mix float64) float64 {
	var a, b float64
	for _, j := range tr {
		v := model(s.G, j, mix)
		a += v * s.I[j]
		b += v * v
	}
	return a / b
}
func fit(ss []sample, tr []int) (float64, float64) {
	best, bestErr := 0., math.Inf(1)
	for k := 0; k <= 100; k++ {
		m := float64(k) / 100
		loss := 0.
		for _, s := range ss {
			a := amplitude(s, tr, m)
			for _, j := range tr {
				d := math.Log(a * model(s.G, j, m) / s.I[j])
				loss += d * d
			}
		}
		if loss < bestErr {
			best, bestErr = m, loss
		}
	}
	return best, bestErr / float64(len(ss)*len(tr))
}
func errorsAt(ss []sample, tr []int, j int, mix float64) float64 {
	v := make([]float64, len(ss))
	for k, s := range ss {
		v[k] = math.Abs(math.Log(amplitude(s, tr, mix) * model(s.G, j, mix) / s.I[j]))
	}
	return median(v)
}
func writeJSON(path string, v any) error {
	data, err := json.MarshalIndent(v, "", "  ")
	if err != nil {
		return err
	}
	return os.WriteFile(path, append(data, '\n'), 0600)
}
func run(dir string) error {
	labelData, err := os.ReadFile(filepath.Join(dir, "source.xml"))
	if err != nil {
		return err
	}
	if len(labelData) > 30000 {
		return errors.New("label budget exceeded")
	}
	l, err := parseLabel(labelData)
	if err != nil {
		return err
	}
	r := rangeReader{client: &http.Client{Timeout: 40 * time.Second, CheckRedirect: func(_ *http.Request, _ []*http.Request) error { return http.ErrUseLastResponse }}, url: base + product + ".img", dir: dir, consumed: int64(len(labelData))}
	mask, err := r.plane(l, "NAN")
	if err != nil {
		return err
	}
	em, err := r.plane(l, "EMI")
	if err != nil {
		return err
	}
	g := make([]geo, len(mask))
	for j := 0; j < 7; j++ {
		inc, err := r.plane(l, fmt.Sprintf("INC%d", j+1))
		if err != nil {
			return err
		}
		phase, err := r.plane(l, fmt.Sprintf("PHA%d", j+1))
		if err != nil {
			return err
		}
		for k := range g {
			g[k].Inc[j] = inc[k]
			g[k].Phase[j] = phase[k]
			g[k].Em[j] = em[k]
		}
	}
	var gs []geo
	var indexes []int
	for k, v := range g {
		if valid(v, mask[k]) {
			gs = append(gs, v)
			indexes = append(indexes, k)
		}
	}
	p, err := split(gs)
	if err != nil {
		return err
	}
	if err = writeJSON(filepath.Join(dir, "geometry-partition.json"), struct {
		Partition      partition
		GeometryRanges []receipt
		LabelSHA256    string
	}{p, r.receipts, l.labelHash}); err != nil {
		return err
	}
	// Never read any I/F until partition is sealed to disk. Train fit is distinct from scoring.
	var train []sample
	var chosen []int
	for k, gg := range gs {
		if rankRatio(gg, p.Train) >= .02 {
			train = append(train, sample{G: gg})
			chosen = append(chosen, indexes[k])
		}
	}
	if len(train) < 20 {
		return fmt.Errorf("HOLD: geometry rank admitted only %d pixels", len(train))
	}
	for _, j := range p.Train {
		v, err := r.plane(l, fmt.Sprintf("L1_800_iof_%d", j+1))
		if err != nil {
			return err
		}
		for k, idx := range chosen {
			train[k].I[j] = v[idx]
		}
	}
	var admitted []sample
	var ids []int
	for k, s := range train {
		ok := true
		for _, j := range p.Train {
			if !finite(s.I[j]) || s.I[j] <= 0 {
				ok = false
			}
		}
		if ok {
			admitted = append(admitted, s)
			ids = append(ids, chosen[k])
		}
	}
	if len(admitted) < 20 {
		return fmt.Errorf("HOLD: only %d valid train pixels", len(admitted))
	}
	mix, loss := fit(admitted, p.Train)
	// Fit parameters were chosen without any held I/F; freeze prior to fetching holdout.
	if err = writeJSON(filepath.Join(dir, "fit.json"), struct {
		Mix, Loss   float64
		TrainPixels int
		Partition   partition
	}{mix, loss, len(admitted), p}); err != nil {
		return err
	}
	for _, j := range p.Holdout {
		v, err := r.plane(l, fmt.Sprintf("L1_800_iof_%d", j+1))
		if err != nil {
			return err
		}
		for k, idx := range ids {
			admitted[k].I[j] = v[idx]
		}
	}
	var scored []sample
	for _, s := range admitted {
		ok := true
		for _, j := range p.Holdout {
			if !finite(s.I[j]) || s.I[j] <= 0 {
				ok = false
			}
		}
		if ok {
			scored = append(scored, s)
		}
	}
	if len(scored) < 20 {
		return errors.New("HOLD: insufficient complete heldout I/F")
	}
	type score struct {
		Illumination   int
		Lambert, Mixed float64
	}
	var scores []score
	numericalPass := true
	for _, j := range p.Holdout {
		a, b := errorsAt(scored, p.Train, j, 0), errorsAt(scored, p.Train, j, mix)
		scores = append(scores, score{j + 1, a, b})
		if b > .10 || b > .75*a {
			numericalPass = false
		}
	}
	result := struct {
		Product, DOI, LabelSHA256, Status, Reason                         string
		ROI                                                               [4]int
		Stride, GeometrySamples, RankSamples, TrainSamples, ScoredSamples int
		Bytes                                                             int64
		Mix, TrainLoss                                                    float64
		NumericalThresholdPass                                            bool
		Partition                                                         partition
		Scores                                                            []score
		Ranges                                                            []receipt
	}{"urn:nasa:pds:mars2020_mastcamz_photometry:data:" + product + "::1.0", doi, l.labelHash, "HOLD", "Independent cast-shadow mask and atmospheric correction unavailable; ROI not a validated material family", [4]int{x, y, side, side}, stride, len(gs), len(train), len(admitted), len(scored), r.consumed, mix, loss, numericalPass, p, scores, r.receipts}
	if err = writeJSON(filepath.Join(dir, "result.json"), result); err != nil {
		return err
	}
	fmt.Printf("HOLD: geometry=%d rank=%d train=%d scored=%d mix=%.2f scores=%+v bytes=%d\n", len(gs), len(train), len(admitted), len(scored), mix, scores, r.consumed)
	return nil
}
func main() {
	if len(os.Args) == 3 && os.Args[1] == "--shadow-validation" {
		if err := shadowValidation(os.Args[2]); err != nil {
			fmt.Fprintln(os.Stderr, err)
			os.Exit(1)
		}
		return
	}
	if len(os.Args) == 3 && os.Args[1] == "--geometry-check" {
		if err := inspectGeometry(os.Args[2]); err != nil {
			fmt.Fprintln(os.Stderr, err)
			os.Exit(1)
		}
		return
	}
	if len(os.Args) != 2 {
		fmt.Fprintln(os.Stderr, "usage: vanzyl-seven-suns <cache-directory>")
		os.Exit(2)
	}
	if err := run(os.Args[1]); err != nil {
		fmt.Fprintln(os.Stderr, err)
		os.Exit(1)
	}
}
