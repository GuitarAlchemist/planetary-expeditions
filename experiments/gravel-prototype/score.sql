-- PROTOTYPE, to throw away (MARS-MC-01). Run by Run.ps1, in the folder that holds stones.csv.
-- Finalists are chosen from the training stones only. The held-out ones, the scene's own, are looked at afterwards.
CREATE TABLE stones AS FROM 'stones.csv';
CREATE TABLE variants AS FROM 'variants.csv';

CREATE VIEW measured AS
WITH counts AS (SELECT split, variant, corners, count(*) AS n FROM stones GROUP BY ALL),
     commonest AS (SELECT split, variant, max(n) / sum(n) AS same_count FROM counts GROUP BY ALL)
SELECT split, variant,
       avg((corners = 5)::INT) AS five, any_value(same_count) AS same_count,
       avg(outline_diff) AS outline, avg(look_diff) AS look,
       avg((sharpest_deg < 60)::INT) AS spiky, avg(area) AS area, max(reach) AS reach
FROM stones JOIN commonest USING (split, variant) GROUP BY split, variant;

-- Gates against today's gravel (variant 0): no more spikes, the same mean size within 3 %, inside the shader's search radius.
-- Score: each term is a z-score over the twelve, all with the same weight.
CREATE VIEW scored AS
SELECT m.*, m.area / t.area AS size,
       m.spiky <= t.spiky + 0.01 AND abs(m.area / t.area - 1) <= 0.03 AND m.reach < 2 AS allowed,
       ((m.outline - avg(m.outline) OVER w) / stddev(m.outline) OVER w) + ((m.look - avg(m.look) OVER w) / stddev(m.look) OVER w)
     - ((m.five - avg(m.five) OVER w) / stddev(m.five) OVER w) - ((m.same_count - avg(m.same_count) OVER w) / stddev(m.same_count) OVER w) AS score
FROM measured m JOIN measured t ON t.split = m.split AND t.variant = 0
WHERE m.variant > 0 WINDOW w AS (PARTITION BY m.split);

CREATE TABLE finalists AS SELECT variant FROM scored WHERE split = 'train' AND allowed ORDER BY score DESC, variant LIMIT 2;

.print TODAY (variant 0)
SELECT split, round(100*five,1) AS five_pct, round(100*same_count,1) AS same_count_pct, round(100*outline,1) AS outline_pct, round(look,4) AS look, round(100*spiky,1) AS spiky_pct, round(reach,2) AS reach FROM measured WHERE variant = 0 ORDER BY split DESC;
.print TRAINING
SELECT variant, fewest||'-'||most AS sides, jitter, stretch, spread, flat, tilt, round(100*five,1) AS five_pct, round(100*same_count,1) AS same_count_pct, round(100*outline,1) AS outline_pct, round(look,4) AS look, round(100*spiky,1) AS spiky_pct, round(size,3) AS size, round(reach,2) AS reach, allowed, round(score,2) AS score
FROM scored JOIN variants USING (variant) WHERE split = 'train' ORDER BY allowed DESC, score DESC;
.print HELD OUT, the scene's own stones
SELECT variant, variant IN (FROM finalists) AS finalist, round(100*five,1) AS five_pct, round(100*same_count,1) AS same_count_pct, round(100*outline,1) AS outline_pct, round(look,4) AS look, round(100*spiky,1) AS spiky_pct, round(size,3) AS size, round(reach,2) AS reach, allowed, round(score,2) AS score
FROM scored WHERE split = 'held-out' ORDER BY allowed DESC, score DESC;
.print AGREEMENT between the two rankings
SELECT round(corr(a.score, b.score),3) AS score_correlation FROM scored a JOIN scored b USING (variant) WHERE a.split = 'train' AND b.split = 'held-out';
COPY finalists TO 'finalists.csv';
