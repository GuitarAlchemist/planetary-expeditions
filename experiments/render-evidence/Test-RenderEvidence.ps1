param()
$ErrorActionPreference='Stop'
$root=[IO.Directory]::CreateTempSubdirectory('planetary-evidence-').FullName
try {
    $sha='A'*64
    $base=@{schema='planetary.render-evidence.v1';sources=@();experiments=@();checks=@();metrics=@();annotations=@();opinions=@()}
    function Exp($id,$status='PASS',$source='AVAILABLE',$kind='exact') {@{id=$id;revision='fixture';plan_sha256=$sha;report_sha256=$sha;source_status=$source;reported_status=$status;required_ids=@('required');required_checks=@(@{check_id='required';kind=$kind})}}
    function Fact($id,$kind='exact',$status='PASS',$change=0,$mask=0,$outside=0){@{experiment_id=$id;check_id='required';kind=$kind;status=$status;changed_rgb_pixels=$change;mask_pixels=$mask;inside_changed_rgb_pixels=if($kind -eq 'masked'){$change-$outside}else{0};outside_changed_rgb_pixels=$outside;total_pixels=12}}
    $base.experiments=@((Exp 'good'),(Exp 'missing'),(Exp 'mutant'),(Exp 'duplicate'),(Exp 'advisory'),(Exp 'source-missing' 'PASS' 'NOT_MEASURED'),(Exp 'masked' 'PASS' 'AVAILABLE' 'masked'),(Exp 'impossible-mask' 'PASS' 'AVAILABLE' 'masked'),(Exp 'wrong-kind' 'PASS' 'AVAILABLE' 'masked'))
    $base.checks=@((Fact 'good'),(Fact 'mutant' 'exact' 'PASS' 1),(Fact 'duplicate'),(Fact 'duplicate'),(Fact 'advisory' 'observed' 'OBSERVED'),(Fact 'source-missing'),(Fact 'masked' 'masked' 'PASS' 3 4 0),(Fact 'impossible-mask' 'masked' 'PASS' 6 4 0),(Fact 'wrong-kind'))
    # An occlusion check must have independently overlapping masks and a visible outside control.
    foreach($id in 'occ-good','occ-leak','occ-no-overlap','occ-lowered-minimum'){
        $e=Exp $id 'PASS' 'AVAILABLE' 'occlusion';$e.required_checks[0].minimum_overlap_pixels=2;$base.experiments+=@($e)
        $fact=Fact $id 'occlusion' 'PASS' 1 4 1
        $fact.minimum_overlap_pixels=if($id -eq 'occ-lowered-minimum'){1}else{2}
        $fact.unoccluded_mask_pixels=4;$fact.overlap_pixels=if($id -eq 'occ-no-overlap'){0}else{2}
        $fact.probe_inside_changed_rgb_pixels=if($id -eq 'occ-leak'){1}else{0}
        $fact.probe_outside_mismatch_pixels=0;$fact.beauty_outside_mask_pixels=0;$base.checks+=@($fact)
    }
    function Metric($unit,$repeat,$value){@{experiment_id='good';context_key='one camera';axis='gpu';metric='duration';unit=$unit;variant='on';repeat_id=$repeat;value=$value;evidence_sha256=$sha}}
    $base.metrics=@((Metric 'ms' 'one' 1),(Metric 'ms' 'two' 2),(Metric 's' 'three' 9),(Metric 'ms' 'duplicate' 30),(Metric 'ms' 'duplicate' 40),(Metric 'ms' '' 2))
    $base.opinions=@(@{id='favorable';context_key='mutant';reviewer='fixture';opinion='looks better';confidence='high';source_sha256=$sha})
    $base.annotations=@(@{id='hypothesis';kind='hypothesis';claim='looks realistic';certainty='uncertain';source_sha256=$sha})
    $bundle=Join-Path $root 'bundle.json';$out=Join-Path $root 'report.json'
    $base|ConvertTo-Json -Depth 12|Set-Content -LiteralPath $bundle
    & (Join-Path $PSScriptRoot 'Query-RenderEvidence.ps1') -Bundle $bundle -Output $out
    $r=Get-Content -LiteralPath $out -Raw|ConvertFrom-Json
    $expect=@{good='PASS';missing='NOT_MEASURED';mutant='FAIL';duplicate='NOT_MEASURED';advisory='NOT_MEASURED';'source-missing'='NOT_MEASURED';masked='PASS';'impossible-mask'='NOT_MEASURED';'wrong-kind'='NOT_MEASURED';'occ-good'='PASS';'occ-leak'='FAIL';'occ-no-overlap'='NOT_MEASURED';'occ-lowered-minimum'='NOT_MEASURED'}
    foreach($v in $r.verdicts){if($v.status -ne $expect[$v.id]){throw "Wrong $($v.id) result: $($v.status)"}}
    if(@($r.verdicts).Count -ne $expect.Count){throw 'Missing verdicts'}
    if($r.metric_coverage.declared -ne 6 -or $r.metric_coverage.usable -ne 3 -or @($r.metric_summary).Count -ne 2){throw 'Metrics with different units or duplicates were pooled.'}
    if(@($r.opinions).Count -ne 1 -or @($r.annotations).Count -ne 1){throw 'Independent evidence layers missing.'}
    'PASS render evidence: 13 status controls, duplicate metrics excluded and incompatible units separate, opinions cannot approve a failed check.'
    # The source importer rejects a report reused with a changed plan.
    $p=@{schema='planetary.render-scope.v1';required_ids=@('required');checks=@(@{id='required';kind='exact'})}
    $p|ConvertTo-Json -Depth 8|Set-Content (Join-Path $root 'plan.json')
    $report=@{schema='planetary.render-scope.v1';plan_sha256=$sha;status='PASS';checks=@(@{id='required';kind='exact';status='PASS';total_pixels=12;changed_rgb_pixels=0})}
    $report|ConvertTo-Json -Depth 8|Set-Content (Join-Path $root 'wrong.json')
    $spec=@{schema='planetary.render-evidence-input.v1';scope_runs=@(@{id='mismatch';revision='fixture';plan='plan.json';report='wrong.json'})}
    $sp=Join-Path $root 'spec.json';$spec|ConvertTo-Json -Depth 8|Set-Content $sp
    $import=Join-Path $root 'import.json';$reportOut=Join-Path $root 'import-report.json'
    & (Join-Path $PSScriptRoot 'New-RenderEvidenceBundle.ps1') -Spec $sp -Output $import
    & (Join-Path $PSScriptRoot 'Query-RenderEvidence.ps1') -Bundle $import -Output $reportOut
    $i=Get-Content $reportOut -Raw|ConvertFrom-Json
    if($i.verdicts[0].status -ne 'NOT_MEASURED' -or $i.sources[0].status -ne 'NOT_MEASURED'){throw 'An incompatible plan/report passed.'}
    'PASS render evidence: incompatible plan/report hash refuses promotion.'
    # Same SHA, but the observed check tries to weaken masked to exact.
    $p.checks[0].kind='masked';$p|ConvertTo-Json -Depth 8|Set-Content (Join-Path $root 'masked-plan.json')
    $report.plan_sha256=(Get-FileHash (Join-Path $root 'masked-plan.json')).Hash
    $report|ConvertTo-Json -Depth 8|Set-Content (Join-Path $root 'wrong-kind.json')
    $spec.scope_runs=@(@{id='wrong-kind';revision='fixture';plan='masked-plan.json';report='wrong-kind.json'})
    $sp2=Join-Path $root 'spec2.json';$spec|ConvertTo-Json -Depth 8|Set-Content $sp2
    $import2=Join-Path $root 'import2.json';$out2=Join-Path $root 'import-report2.json'
    & (Join-Path $PSScriptRoot 'New-RenderEvidenceBundle.ps1') -Spec $sp2 -Output $import2
    & (Join-Path $PSScriptRoot 'Query-RenderEvidence.ps1') -Bundle $import2 -Output $out2
    $i=Get-Content $out2 -Raw|ConvertFrom-Json
    if($i.verdicts[0].status -ne 'NOT_MEASURED' -or $i.sources[0].status -ne 'NOT_MEASURED'){throw 'A changed check kind passed.'}
    'PASS render evidence: correct plan hash cannot hide a required kind substitution.'
    $colorPlan=@{schema='planetary.render-color.v1';required_scenes=@('fixture')}
    $cp=Join-Path $root 'color-plan.json';$colorPlan|ConvertTo-Json|Set-Content $cp
    $color=@{schema='planetary.render-color.v1';status='OBSERVED';plan_sha256=(Get-FileHash $cp).Hash;scenes=@(@{id='fixture';status='OBSERVED';context='same view';image_sha256=$sha;groups=@(@{group='soil';median_patch_oklab=@{L_x100=50;chroma_x100=4};median_abs_deviation_L_x100=2})})}
    $cr=Join-Path $root 'color-report.json';$color|ConvertTo-Json -Depth 10|Set-Content $cr
    $s3=@{schema='planetary.render-evidence-input.v1';color_runs=@(@{id='color';revision='fixture';plan='color-plan.json';report='color-report.json'})}
    $sp3=Join-Path $root 'spec3.json';$s3|ConvertTo-Json -Depth 8|Set-Content $sp3
    $import3=Join-Path $root 'import3.json';$out3=Join-Path $root 'import-report3.json'
    & (Join-Path $PSScriptRoot 'New-RenderEvidenceBundle.ps1') -Spec $sp3 -Output $import3
    & (Join-Path $PSScriptRoot 'Query-RenderEvidence.ps1') -Bundle $import3 -Output $out3
    $i=Get-Content $out3 -Raw|ConvertFrom-Json
    if($i.verdicts[0].status -ne 'OBSERVED' -or $i.verdicts[0].passing -ne 0 -or $i.metric_coverage.usable -ne 3){throw 'Color observation became a pass or disappeared.'}
    'PASS render evidence: display-color runs are OBSERVED, not deterministic approvals.'
    $geo=@{schema='planetary.rock-geometry.v1';status='OBSERVED';observations=@(@{context_key='layout-test';axis='rock-geometry';metric='silhouette';unit='fraction';variant='single';value=.1},@{context_key='layout-test';axis='rock-geometry';metric='silhouette';unit='fraction';variant='families';value=.2})}
    $geo|ConvertTo-Json -Depth 8|Set-Content (Join-Path $root 'geometry.json')
    $geo.observations[1].value=2; $geo|ConvertTo-Json -Depth 8|Set-Content (Join-Path $root 'invalid-geometry.json')
    $geo.observations[1].value=.2;$geo.observations[1].variant='single';$geo|ConvertTo-Json -Depth 8|Set-Content (Join-Path $root 'duplicate-geometry.json')
    @{schema='planetary.rock-geometry.v1';status='OBSERVED';observations=$null}|ConvertTo-Json|Set-Content (Join-Path $root 'null-geometry.json')
    $geo.observations[1].variant='families';$geo.observations[0].context_key=' ';$geo|ConvertTo-Json -Depth 8|Set-Content (Join-Path $root 'blank-geometry.json')
    @(@{experiment_id='rock';context_key='layout-test';axis='rock-geometry';metric='forged';unit='count';variant='single';repeat_id='fake';value=42;evidence_sha256=$sha})|ConvertTo-Json -Depth 8 -AsArray|Set-Content (Join-Path $root 'forged-geometry-metric.json')
    $s4=@{schema='planetary.render-evidence-input.v1';geometry_runs=@(@{id='rock';revision='fixture';report='geometry.json'},@{id='invalid';revision='fixture';report='invalid-geometry.json'},@{id='duplicate';revision='fixture';report='duplicate-geometry.json'},@{id='null';revision='fixture';report='null-geometry.json'},@{id='blank';revision='fixture';report='blank-geometry.json'});metric_files=@('forged-geometry-metric.json')}
    $sp4=Join-Path $root 'spec4.json';$s4|ConvertTo-Json -Depth 8|Set-Content $sp4
    $import4=Join-Path $root 'import4.json';$out4=Join-Path $root 'import-report4.json'
    & (Join-Path $PSScriptRoot 'New-RenderEvidenceBundle.ps1') -Spec $sp4 -Output $import4
    & (Join-Path $PSScriptRoot 'Query-RenderEvidence.ps1') -Bundle $import4 -Output $out4
    $i=Get-Content $out4 -Raw|ConvertFrom-Json
    if(($i.verdicts|Where-Object id -eq 'rock').status -ne 'OBSERVED' -or ($i.verdicts|Where-Object id -eq 'invalid').status -ne 'NOT_MEASURED' -or ($i.verdicts|Where-Object id -eq 'duplicate').status -ne 'NOT_MEASURED' -or ($i.verdicts|Where-Object id -eq 'null').status -ne 'NOT_MEASURED' -or ($i.verdicts|Where-Object id -eq 'blank').status -ne 'NOT_MEASURED' -or ($i.sources|Where-Object name -eq 'forged-geometry-metric.json').status -ne 'NOT_MEASURED' -or $i.metric_coverage.usable -ne 2){throw 'Geometry observations or missing evidence mishandled.'}
    'PASS render evidence: rock geometry observations remain advisory; malformed fractions and duplicate metrics are refused.'
} finally {
    $actual=(Resolve-Path -LiteralPath $root).Path
    $parent=(Resolve-Path -LiteralPath ([IO.Path]::GetTempPath())).Path.TrimEnd('\','/')
    if($actual.StartsWith($parent+[IO.Path]::DirectorySeparatorChar,[StringComparison]::OrdinalIgnoreCase) -and (Split-Path -Leaf $actual).StartsWith('planetary-evidence-')){
        Remove-Item -LiteralPath $actual -Recurse -Force
    }else{throw "Unexpected test directory: $actual"}
}
