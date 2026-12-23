-- In-memory facts, not a weighted realism score. The launcher supplies a pinned input file.
SET autoload_known_extensions = false;
SET autoinstall_known_extensions = false;
SET threads = 2;
SET memory_limit = '128MB';
CREATE TABLE bundle AS SELECT * FROM read_json(getvariable('bundle'), format='unstructured', columns={
    schema:'VARCHAR',
    sources:'STRUCT(kind VARCHAR, name VARCHAR, status VARCHAR, sha256 VARCHAR, reason VARCHAR)[]',
    experiments:'STRUCT(id VARCHAR, kind VARCHAR, revision VARCHAR, plan_sha256 VARCHAR, report_sha256 VARCHAR, source_status VARCHAR, reported_status VARCHAR, required_ids VARCHAR[], required_checks STRUCT(check_id VARCHAR,kind VARCHAR,minimum_overlap_pixels BIGINT)[])[]',
    checks:'STRUCT(experiment_id VARCHAR, check_id VARCHAR, kind VARCHAR, status VARCHAR, changed_rgb_pixels BIGINT, mask_pixels BIGINT, inside_changed_rgb_pixels BIGINT, outside_changed_rgb_pixels BIGINT, total_pixels BIGINT, minimum_overlap_pixels BIGINT, unoccluded_mask_pixels BIGINT, overlap_pixels BIGINT, probe_inside_changed_rgb_pixels BIGINT, probe_outside_mismatch_pixels BIGINT, beauty_outside_mask_pixels BIGINT)[]',
    metrics:'STRUCT(experiment_id VARCHAR, context_key VARCHAR, axis VARCHAR, metric VARCHAR, unit VARCHAR, variant VARCHAR, repeat_id VARCHAR, value DOUBLE, evidence_sha256 VARCHAR)[]',
    annotations:'STRUCT(id VARCHAR, kind VARCHAR, claim VARCHAR, truth_value VARCHAR, certainty VARCHAR, confidence DOUBLE, author VARCHAR, path VARCHAR, line_start INTEGER, line_end INTEGER, evidence VARCHAR, source_sha256 VARCHAR)[]',
    opinions:'STRUCT(id VARCHAR, context_key VARCHAR, reviewer VARCHAR, opinion VARCHAR, confidence VARCHAR, observation VARCHAR, temporal_motion VARCHAR, source_sha256 VARCHAR)[]'
});
SET enable_external_access=false;
CREATE VIEW sources AS SELECT unnest(sources, recursive:=true) FROM bundle;
CREATE VIEW experiments AS SELECT unnest(experiments, recursive:=true) FROM bundle;
CREATE VIEW checks AS SELECT unnest(checks, recursive:=true) FROM bundle;
CREATE VIEW measurements AS SELECT unnest(metrics, recursive:=true) FROM bundle;
CREATE VIEW annotations AS SELECT unnest(annotations, recursive:=true) FROM bundle;
CREATE VIEW opinions AS SELECT unnest(opinions, recursive:=true) FROM bundle;
CREATE VIEW required AS SELECT id AS experiment_id, unnest(required_checks, recursive:=true) FROM experiments;
CREATE VIEW facts AS SELECT r.experiment_id,r.check_id,r.kind AS expected_kind,
    CASE WHEN count(c.check_id)=1 AND bool_or(c.kind=r.kind AND c.kind IN ('exact','masked','occlusion') AND
              (c.status='FAIL' OR (c.kind='exact' AND c.changed_rgb_pixels>0) OR (c.kind='masked' AND c.outside_changed_rgb_pixels>0) OR (c.kind='occlusion' AND (c.inside_changed_rgb_pixels>0 OR c.probe_inside_changed_rgb_pixels>0 OR c.probe_outside_mismatch_pixels>0 OR c.beauty_outside_mask_pixels>0)))) THEN 'FAIL'
         WHEN count(c.check_id)=1 AND bool_and(c.kind=r.kind AND c.status='PASS' AND c.total_pixels>0 AND c.changed_rgb_pixels>=0 AND c.mask_pixels>=0 AND c.inside_changed_rgb_pixels>=0 AND c.outside_changed_rgb_pixels>=0 AND
              ((c.kind='exact' AND c.changed_rgb_pixels=0 AND c.mask_pixels=0 AND c.inside_changed_rgb_pixels=0 AND c.outside_changed_rgb_pixels=0) OR
               (c.kind='masked' AND c.changed_rgb_pixels>0 AND c.changed_rgb_pixels=c.inside_changed_rgb_pixels+c.outside_changed_rgb_pixels AND c.inside_changed_rgb_pixels<=c.mask_pixels AND c.mask_pixels>0 AND c.mask_pixels<c.total_pixels AND c.outside_changed_rgb_pixels=0) OR
               (c.kind='occlusion' AND r.minimum_overlap_pixels>0 AND c.minimum_overlap_pixels=r.minimum_overlap_pixels AND c.overlap_pixels>=r.minimum_overlap_pixels AND c.overlap_pixels<=c.mask_pixels AND c.overlap_pixels<=c.unoccluded_mask_pixels AND c.unoccluded_mask_pixels<c.total_pixels AND c.mask_pixels<c.total_pixels AND c.inside_changed_rgb_pixels=0 AND c.probe_inside_changed_rgb_pixels=0 AND c.probe_outside_mismatch_pixels=0 AND c.beauty_outside_mask_pixels=0 AND c.changed_rgb_pixels=c.outside_changed_rgb_pixels AND c.outside_changed_rgb_pixels>0 AND c.outside_changed_rgb_pixels<=c.total_pixels-c.mask_pixels))) THEN 'PASS'
         ELSE 'NOT_MEASURED' END AS status,
    CASE WHEN count(c.check_id)=0 THEN 'missing'
         WHEN count(c.check_id)>1 THEN 'duplicate'
         WHEN bool_or(c.kind<>r.kind) THEN 'kind differs from required plan'
         ELSE NULL END AS gap
FROM required r LEFT JOIN checks c USING(experiment_id,check_id)
GROUP BY ALL;
CREATE VIEW verdicts AS SELECT e.id,coalesce(e.kind,'scope') AS kind,e.revision,e.plan_sha256,e.report_sha256,e.source_status,
    CASE WHEN e.kind='geometry-observation' THEN CASE WHEN e.source_status='AVAILABLE' AND e.reported_status='OBSERVED' AND coalesce(regexp_full_match(e.report_sha256,'[0-9A-Fa-f]{64}'),false) THEN 'OBSERVED' ELSE 'NOT_MEASURED' END
         WHEN e.kind='observation' THEN CASE WHEN e.source_status='AVAILABLE' AND e.reported_status='OBSERVED'
              AND coalesce(regexp_full_match(e.plan_sha256,'[0-9A-Fa-f]{64}'),false)
              AND coalesce(regexp_full_match(e.report_sha256,'[0-9A-Fa-f]{64}'),false) THEN 'OBSERVED' ELSE 'NOT_MEASURED' END
         WHEN count(f.check_id) FILTER (WHERE f.status='FAIL')>0 THEN 'FAIL'
         WHEN coalesce(e.source_status,'NOT_MEASURED')<>'AVAILABLE' OR NOT coalesce(regexp_full_match(e.plan_sha256, '[0-9A-Fa-f]{64}'),false) OR NOT coalesce(regexp_full_match(e.report_sha256, '[0-9A-Fa-f]{64}'),false) OR count(f.check_id)=0 OR count(f.check_id)<>len(e.required_ids) OR NOT list_sort(list(f.check_id ORDER BY f.check_id) FILTER (WHERE f.check_id IS NOT NULL))=list_sort(e.required_ids)
              OR count(f.check_id) FILTER (WHERE f.status<>'PASS')>0 OR coalesce(e.reported_status,'NOT_MEASURED')<>'PASS'
         THEN 'NOT_MEASURED' ELSE 'PASS' END AS status,
    count(f.check_id) FILTER (WHERE f.status='PASS') AS passing,
    count(f.check_id) FILTER (WHERE f.status='FAIL') AS failing,
    count(f.check_id) FILTER (WHERE f.status='NOT_MEASURED') AS missing
FROM experiments e LEFT JOIN facts f ON e.id=f.experiment_id GROUP BY e.id,e.kind,e.revision,e.plan_sha256,e.report_sha256,e.source_status,e.reported_status,e.required_ids;
-- Same scoped measurements, same units; no arithmetic across axes.
CREATE VIEW valid_measurements AS SELECT * FROM measurements
WHERE isfinite(value) AND regexp_full_match(evidence_sha256, '[0-9A-Fa-f]{64}') AND trim(context_key)<>'' AND trim(axis)<>'' AND trim(metric)<>'' AND trim(unit)<>'' AND trim(variant)<>'' AND trim(repeat_id)<>'' AND (SELECT count(*) FROM experiments e WHERE e.id=measurements.experiment_id)=1 AND EXISTS (SELECT 1 FROM experiments e WHERE e.id=measurements.experiment_id AND (e.kind IS DISTINCT FROM 'geometry-observation' OR (e.source_status='AVAILABLE' AND e.report_sha256=measurements.evidence_sha256 AND measurements.axis='rock-geometry')))
QUALIFY count(*) OVER (PARTITION BY experiment_id,context_key,axis,metric,unit,variant,repeat_id)=1;
CREATE VIEW metric_summary AS SELECT experiment_id,context_key,axis,metric,unit,variant,
    count(*) AS samples, min(value) AS minimum, median(value) AS median, max(value) AS maximum
FROM valid_measurements
GROUP BY ALL;
SELECT to_json(struct_pack(schema:='planetary.render-evidence-report.v1',
 sources:=(SELECT list(s ORDER BY kind,name) FROM sources s),
 verdicts:=(SELECT list(v ORDER BY id) FROM verdicts v),
 required_facts:=(SELECT list(f ORDER BY experiment_id,check_id) FROM facts f),
 metric_summary:=(SELECT list(m ORDER BY experiment_id,context_key,axis,metric,unit,variant) FROM metric_summary m),
 metric_coverage:=struct_pack(declared:=(SELECT count(*) FROM measurements),usable:=(SELECT count(*) FROM valid_measurements)),
 annotations:=(SELECT list(a ORDER BY id) FROM annotations a),
 opinions:=(SELECT list(o ORDER BY id) FROM opinions o))) AS report;
