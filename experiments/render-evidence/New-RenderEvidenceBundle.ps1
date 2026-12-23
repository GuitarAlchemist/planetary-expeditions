# Ingest versioned files into a bounded, portable JSON bundle. DuckDB only aggregates this bundle.
param([Parameter(Mandatory)][string]$Spec,[Parameter(Mandatory)][string]$Output)
$ErrorActionPreference='Stop'
if(Test-Path -LiteralPath $Output){throw 'Refusing to overwrite a bundle.'}
$Spec=(Resolve-Path -LiteralPath $Spec).Path
$sourceRoot=Split-Path -Parent $Spec
$script:roots=@($sourceRoot)
$script:inputCount=0; $script:inputBytes=0L
function Read-Snapshot([string]$Path) {
    if(![IO.Path]::IsPathRooted($Path)){$Path=Join-Path $sourceRoot $Path}
    $resolved=(Resolve-Path -LiteralPath $Path).Path
    if($resolved.StartsWith('\\')){throw 'Network/device paths are not evidence roots.'}
    if(!@($script:roots | Where-Object{$resolved.StartsWith($_.TrimEnd('\','/')+[IO.Path]::DirectorySeparatorChar,[StringComparison]::OrdinalIgnoreCase)}).Count){throw 'Input is outside declared artifact roots.'}
    $item=Get-Item -LiteralPath $resolved
    $cursor=$item
    while($cursor){if(($cursor.Attributes -band [IO.FileAttributes]::ReparsePoint) -ne 0){throw 'Reparse points are not accepted as inputs.'};$cursor=if($cursor -is [IO.FileInfo]){$cursor.Directory}else{$cursor.Parent}}
    $script:inputCount++
    if($script:inputCount -gt 100){throw 'Input count exceeds limit.'}
    if($item.PSIsContainer -or $item.Length -gt 8MB){throw "Invalid input size/type: $Path"}
    $bytes=[IO.File]::ReadAllBytes($item.FullName)
    if($bytes.Length -gt 8MB){throw 'Input grew past limit.'}
    $script:inputBytes+=$bytes.Length; if($script:inputBytes -gt 32MB){throw 'Total input exceeds 32 MiB.'}
    [pscustomobject]@{text=[Text.Encoding]::UTF8.GetString($bytes).TrimStart([char]0xFEFF);sha256=[Convert]::ToHexString([Security.Cryptography.SHA256]::HashData($bytes))}
}
$specData=(Read-Snapshot $Spec).text|ConvertFrom-Json
if($specData.schema -ne 'planetary.render-evidence-input.v1'){throw 'Unsupported evidence input spec.'}
$experimentIds=[Collections.Generic.HashSet[string]]::new([StringComparer]::Ordinal)
foreach($run in @(@($specData.scope_runs)+@($specData.color_runs)+@($specData.geometry_runs) | Where-Object {$null -ne $_})){
    if([string]::IsNullOrWhiteSpace($run.id) -or !$experimentIds.Add($run.id)){throw 'Missing or duplicated experiment identity.'}
}
foreach($root in $specData.allowed_roots){
    if(![IO.Path]::IsPathRooted($root)){$root=Join-Path $sourceRoot $root}
    $r=(Resolve-Path -LiteralPath $root).Path
    if($r.StartsWith('\\') -or !(Get-Item -LiteralPath $r).PSIsContainer){throw 'Expected a local artifact directory.'}
    $script:roots+=$r
}
$experiments=@();$checks=@();$metrics=@();$annotations=@();$opinions=@();$sources=@()
foreach($r in $specData.scope_runs){
    $e=[ordered]@{id=$r.id;kind='scope';revision=$r.revision;plan_sha256=$null;report_sha256=$null;source_status='NOT_MEASURED';reported_status='NOT_MEASURED';required_ids=@();required_checks=@()}
    try{
        $p=Read-Snapshot $r.plan;$plan=$p.text|ConvertFrom-Json
        if($plan.schema -ne 'planetary.render-scope.v1' -or @($plan.required_ids).Count -eq 0){throw 'Invalid required plan.'}
        $expected=@($plan.required_ids); $map=[Collections.Generic.Dictionary[string,string]]::new([StringComparer]::Ordinal)
        foreach($c in $plan.checks){if(!$c.id -or $map.ContainsKey($c.id) -or $c.kind -notin 'exact','masked','occlusion','observed'){throw 'Duplicate/invalid plan check ID or kind.'};$map[$c.id]=$c.kind}
        if(@($expected|Sort-Object -CaseSensitive -Unique).Count -ne $expected.Count -or @($expected|Where-Object {!$_ -or !$map.ContainsKey($_) -or $map[$_] -eq 'observed'}).Count -or @($map.Keys|Where-Object {$map[$_] -ne 'observed' -and $_ -cnotin $expected}).Count){throw 'Required-ID and kind set does not match plan checks.'}
        $e.plan_sha256=$p.sha256;$e.required_ids=$expected;$e.required_checks=@($expected|ForEach-Object{$id=$_;$pc=$plan.checks|Where-Object id -CEQ $id;@{check_id=$id;kind=$map[$id];minimum_overlap_pixels=if($map[$id] -eq 'occlusion'){$pc.occlusion.minimum_overlap_pixels}else{$null}}})
        $receipt=Read-Snapshot $r.report;$report=$receipt.text|ConvertFrom-Json
        $e.report_sha256=$receipt.sha256
        if($report.schema -ne 'planetary.render-scope.v1' -or $report.plan_sha256 -ine $p.sha256){throw 'Report does not match its pinned plan.'}
        $e.source_status='AVAILABLE';$e.reported_status=$report.status
        $reportIds=@($report.checks.id)
        if(@($reportIds|Sort-Object -CaseSensitive -Unique).Count -ne $reportIds.Count -or $reportIds.Count -ne $map.Count -or @($report.checks|Where-Object {!$_.id -or !$map.ContainsKey($_.id) -or $map[$_.id] -cne $_.kind}).Count){$e.source_status='NOT_MEASURED'}
        foreach($c in $report.checks){$checks+=@{experiment_id=$r.id;check_id=$c.id;kind=$c.kind;status=$c.status;changed_rgb_pixels=$c.changed_rgb_pixels;mask_pixels=$c.mask_pixels;inside_changed_rgb_pixels=$c.inside_changed_rgb_pixels;outside_changed_rgb_pixels=$c.outside_changed_rgb_pixels;total_pixels=$c.total_pixels;minimum_overlap_pixels=$c.occlusion.minimum_overlap_pixels;unoccluded_mask_pixels=$c.occlusion.unoccluded_mask_pixels;overlap_pixels=$c.occlusion.overlap_pixels;probe_inside_changed_rgb_pixels=$c.occlusion.probe_inside_changed_rgb_pixels;probe_outside_mismatch_pixels=$c.occlusion.probe_outside_mismatch_pixels;beauty_outside_mask_pixels=$c.occlusion.beauty_outside_mask_pixels}}
        $sources+=@{kind='scope';name=$r.id;status=$e.source_status;sha256=$receipt.sha256;reason=if($e.source_status -ne 'AVAILABLE'){'Report check IDs or kinds differ from plan'}else{$null}}
    }catch{$sources+=@{kind='scope';name=$r.id;status='NOT_MEASURED';sha256=$e.report_sha256;reason=$_.Exception.Message}}
    $experiments+=$e
}
# Observation-only runs have no required promotion gates. They are never PASS.
foreach($r in $specData.color_runs){
    $e=[ordered]@{id=$r.id;kind='observation';revision=$r.revision;plan_sha256=$null;report_sha256=$null;source_status='NOT_MEASURED';reported_status='NOT_MEASURED';required_ids=@();required_checks=@()}
    try {
        $p=Read-Snapshot $r.plan;$plan=$p.text|ConvertFrom-Json
        if($plan.schema -ne 'planetary.render-color.v1' -or !@($plan.required_scenes).Count){throw 'Invalid color plan.'}
        $e.plan_sha256=$p.sha256;$receipt=Read-Snapshot $r.report;$report=$receipt.text|ConvertFrom-Json;$e.report_sha256=$receipt.sha256
        if($report.schema -ne 'planetary.render-color.v1' -or $report.plan_sha256 -ine $p.sha256){throw 'Color report does not match its pinned plan.'}
        $expected=@($plan.required_scenes|Sort-Object -CaseSensitive);$actual=@($report.scenes.id|Sort-Object -CaseSensitive)
        if(($expected -join "`n") -cne ($actual -join "`n") -or @($expected|Sort-Object -CaseSensitive -Unique).Count -ne $expected.Count){throw 'Required color scenes missing or duplicated.'}
        $e.source_status='AVAILABLE';$e.reported_status=if($report.status -eq 'OBSERVED' -and @($report.scenes|Where-Object {$_.status -ne 'OBSERVED'}).Count -eq 0){'OBSERVED'}else{'NOT_MEASURED'}
        # Keep source/scene context separate. Do not combine different light/camera conditions.
        foreach($scene in $report.scenes|Where-Object status -eq 'OBSERVED'){
            foreach($g in $scene.groups){foreach($m in @(@('median_L','L_x100',$g.median_patch_oklab.L_x100),@('median_chroma','chroma_x100',$g.median_patch_oklab.chroma_x100),@('MAD_L','L_x100',$g.median_abs_deviation_L_x100))){
                $metrics+=@{experiment_id=$r.id;context_key=$scene.context;axis='display_color';metric="$($g.group)/$($m[0])";unit=$m[1];variant=$scene.id;repeat_id=$scene.image_sha256;value=$m[2];evidence_sha256=$receipt.sha256}
            }}
            if($null -ne $scene.rock_minus_soil_L_x100){$metrics+=@{experiment_id=$r.id;context_key=$scene.context;axis='display_color';metric='rock_minus_soil_L';unit='L_x100';variant=$scene.id;repeat_id=$scene.image_sha256;value=$scene.rock_minus_soil_L_x100;evidence_sha256=$receipt.sha256}}
        }
        $sources+=@{kind='color';name=$r.id;status='AVAILABLE';sha256=$receipt.sha256;reason=$null}
    } catch {$sources+=@{kind='color';name=$r.id;status='NOT_MEASURED';sha256=$e.report_sha256;reason=$_.Exception.Message}}
    $experiments+=$e
}
# Rock geometry comes from the CPU shape/volume diagnostics, not an image judgment or a promotion gate.
foreach($r in $specData.geometry_runs){
    $e=[ordered]@{id=$r.id;kind='geometry-observation';revision=$r.revision;plan_sha256=$null;report_sha256=$null;source_status='NOT_MEASURED';reported_status='NOT_MEASURED';required_ids=@();required_checks=@()}
    try {
        $receipt=Read-Snapshot $r.report;$g=$receipt.text|ConvertFrom-Json;$e.report_sha256=$receipt.sha256
        if($g.schema -ne 'planetary.rock-geometry.v1' -or $g.status -ne 'OBSERVED' -or ($g.observations -isnot [array]) -or $g.observations.Count -eq 0){throw 'Invalid rock geometry observation.'}
        $seen=[Collections.Generic.HashSet[string]]::new([StringComparer]::Ordinal);$rows=@()
        foreach($m in $g.observations){
            if($m.axis -ne 'rock-geometry' -or $m.unit -notin 'fraction','ratio','count' -or [string]::IsNullOrWhiteSpace($m.context_key) -or [string]::IsNullOrWhiteSpace($m.metric) -or [string]::IsNullOrWhiteSpace($m.variant) -or $null -eq $m.value -or $m.value -is [string] -or $m.value -is [bool] -or ![double]::IsFinite([double]$m.value) -or [double]$m.value -lt 0 -or ($m.unit -eq 'fraction' -and [double]$m.value -gt 1) -or ($m.unit -eq 'count' -and [math]::Floor([double]$m.value) -ne [double]$m.value)){throw 'Malformed rock geometry metric.'}
            $key=@($m.context_key,$m.metric,$m.unit,$m.variant)|ConvertTo-Json -Compress
            if(!$seen.Add($key)){throw 'Duplicate rock geometry metric.'}
            $rows+=@{experiment_id=$r.id;context_key=$m.context_key;axis=$m.axis;metric=$m.metric;unit=$m.unit;variant=$m.variant;repeat_id=$receipt.sha256;value=$m.value;evidence_sha256=$receipt.sha256}
        }
        $metrics+=$rows;$e.source_status='AVAILABLE';$e.reported_status='OBSERVED';$sources+=@{kind='geometry';name=$r.id;status='AVAILABLE';sha256=$receipt.sha256;reason=$null}
    }catch{$sources+=@{kind='geometry';name=$r.id;status='NOT_MEASURED';sha256=$e.report_sha256;reason=$_.Exception.Message}}
    $experiments+=$e
}
foreach($path in $specData.metric_files){
    try{$s=Read-Snapshot $path;$rows=$s.text|ConvertFrom-Json
        if(@($rows|Where-Object {$_.axis -eq 'rock-geometry' -or $_.experiment_id -in @($specData.geometry_runs.id)}).Count){throw 'Geometry observations must come from their typed receipt, not a generic metric file.'}
        foreach($m in $rows){$metrics+=@{experiment_id=$m.experiment_id;context_key=$m.context_key;axis=$m.axis;metric=$m.metric;unit=$m.unit;variant=$m.variant;repeat_id=$m.repeat_id;value=$m.value;evidence_sha256=$m.evidence_sha256}}
        $sources+=@{kind='metrics';name=(Split-Path -Leaf $path);status='AVAILABLE';sha256=$s.sha256;reason=$null}
    }catch{$sources+=@{kind='metrics';name=(Split-Path -Leaf $path);status='NOT_MEASURED';sha256=$null;reason=$_.Exception.Message}}
}
foreach($path in $specData.annotation_files){
    try{$s=Read-Snapshot $path;$rows=@($s.text -split '\r?\n'|Where-Object {$_ -ne ''}|ForEach-Object{$_|ConvertFrom-Json})
        if(!$rows.Count -or @($rows|Where-Object {$_.schema_version -ne 2}).Count){throw 'Invalid IX annotation stream.'}
        foreach($a in $rows){$annotations+=@{id=$a.id;kind=$a.kind;claim=$a.claim;truth_value=$a.truth_value;certainty=$a.certainty;confidence=$a.confidence;author=$a.source.author;path=$a.location.path;line_start=$a.location.line_start;line_end=$a.location.line_end;evidence=$a.source.evidence;source_sha256=$s.sha256}}
        $sources+=@{kind='annotations';name=(Split-Path -Leaf $path);status='AVAILABLE';sha256=$s.sha256;reason=$null}
    }catch{$sources+=@{kind='annotations';name=(Split-Path -Leaf $path);status='NOT_MEASURED';sha256=$null;reason=$_.Exception.Message}}
}
foreach($path in $specData.opinion_files){
    try{$s=Read-Snapshot $path;$o=$s.text|ConvertFrom-Json
        if($o.advisoryOnly -ne $true -or !$o.pairs){throw 'Expected advisory-only review.'}
        foreach($pair in $o.pairs){$opinions+=@{id=$pair.id;context_key=$o.source;reviewer=$o.reviewerType;opinion=$pair.opinion;confidence=$pair.confidence;observation=$pair.observation;temporal_motion=$o.temporalMotion;source_sha256=$s.sha256}}
        $sources+=@{kind='opinions';name=(Split-Path -Leaf $path);status='AVAILABLE';sha256=$s.sha256;reason=$null}
    }catch{$sources+=@{kind='opinions';name=(Split-Path -Leaf $path);status='NOT_MEASURED';sha256=$null;reason=$_.Exception.Message}}
}
@{schema='planetary.render-evidence.v1';experiments=$experiments;checks=$checks;metrics=$metrics;annotations=$annotations;opinions=$opinions;sources=$sources}|ConvertTo-Json -Depth 16|Set-Content -LiteralPath $Output
