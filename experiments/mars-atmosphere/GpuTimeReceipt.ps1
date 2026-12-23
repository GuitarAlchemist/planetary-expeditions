# Parse one run's timestamp receipt. File identity is the run key; frame_id is the local row key.
# Reject incomplete or incompatible evidence instead of deriving a metric from a partial join.
function Read-GpuTimeRows([string]$Csv, [int]$WarmupFrames=120, [int]$MinimumFrames=200) {
    $rows=@(Import-Csv -LiteralPath $Csv)
    if ($rows.Count -eq 0) { throw "NOT_MEASURED: empty timestamps: $Csv" }
    $expected=0
    $culture=[Globalization.CultureInfo]::InvariantCulture
    $usable=@(
        foreach ($row in $rows) {
            if ($row.PSObject.Properties.Name -notcontains 'frame_id' -or $row.PSObject.Properties.Name -notcontains 'shadow_ms' -or $row.PSObject.Properties.Name -notcontains 'picture_ms' -or $row.PSObject.Properties.Name -notcontains 'gpu_ms') { throw 'NOT_MEASURED: incompatible timestamp schema' }
            $id=0
            if (![int]::TryParse($row.frame_id,[ref]$id) -or $id -ne $expected) { throw "NOT_MEASURED: expected frame $expected but received $($row.frame_id)" }
            $expected++
            $values=@(foreach ($field in 'shadow_ms','picture_ms','gpu_ms') {
                $number=0.0
                if (![double]::TryParse($row.$field,[Globalization.NumberStyles]::Float,$culture,[ref]$number) -or ![double]::IsFinite($number) -or $number -lt 0) { throw "NOT_MEASURED: invalid $field at frame $id" }
                $number
            })
            if ([Math]::Abs($values[0]+$values[1]-$values[2]) -gt 0.000002) { throw "NOT_MEASURED: inconsistent GPU total at frame $id" }
            if ($id -ge $WarmupFrames) { [pscustomobject]@{ FrameId=$id; ShadowMs=$values[0]; PictureMs=$values[1]; GpuMs=$values[2] } }
        }
    )
    if ($usable.Count -lt $MinimumFrames) { throw "NOT_MEASURED: only $($usable.Count) usable frames in $Csv" }
    $usable
}
