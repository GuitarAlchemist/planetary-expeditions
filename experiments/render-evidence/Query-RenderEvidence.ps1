# Materialize one bounded input in memory, not an application database.
param([Parameter(Mandatory)][string]$Bundle,[Parameter(Mandatory)][string]$Output)
$ErrorActionPreference='Stop'
$path=(Resolve-Path -LiteralPath $Bundle).Path
if((Get-Item -LiteralPath $path).Length -gt 8MB){throw 'Evidence bundle exceeds 8 MiB.'}
if(Test-Path -LiteralPath $Output){throw 'Refusing to overwrite an evidence report.'}
$bytes=[IO.File]::ReadAllBytes($path)
if($bytes.Length -gt 8MB){throw 'Evidence grew past limit.'}
$sha=[Convert]::ToHexString([Security.Cryptography.SHA256]::HashData($bytes))
$doc=[Text.Encoding]::UTF8.GetString($bytes).TrimStart([char]0xFEFF)|ConvertFrom-Json
if($doc.schema -ne 'planetary.render-evidence.v1'){throw 'Unsupported evidence schema.'}
$ids=@($doc.experiments.id)
if($ids.Count -eq 0 -or @($ids|Sort-Object -Unique).Count -ne $ids.Count -or @($ids|Where-Object {![string]$_}).Count -gt 0){throw 'Missing or duplicate experiment IDs.'}
# DuckDB reads the exact same bytes we validated and hashed, not a mutable source file.
$tempRoot=[IO.Directory]::CreateTempSubdirectory('planetary-evidence-query-').FullName
try {
    $snapshot=Join-Path $tempRoot 'bundle.json'
    [IO.File]::WriteAllBytes($snapshot,$bytes)
    $prefix="SET VARIABLE bundle='"+$snapshot.Replace("'","''")+"';"
    $sql=$prefix+(Get-Content -LiteralPath (Join-Path $PSScriptRoot 'evidence.sql') -Raw)
    $duck=(Get-Command duckdb -ErrorAction Stop).Source
    $raw=& $duck ':memory:' '-noheader' '-list' '-c' $sql
    if($LASTEXITCODE){throw "DuckDB query failed ($LASTEXITCODE)"}
    $report=($raw -join "`n")|ConvertFrom-Json
    if($report.schema -ne 'planetary.render-evidence-report.v1'){throw 'Missing report.'}
} finally {
    $actual=(Resolve-Path -LiteralPath $tempRoot).Path
    $parent=(Resolve-Path -LiteralPath ([IO.Path]::GetTempPath())).Path.TrimEnd('\','/')
    if($actual.StartsWith($parent+[IO.Path]::DirectorySeparatorChar,[StringComparison]::OrdinalIgnoreCase) -and (Split-Path -Leaf $actual).StartsWith('planetary-evidence-query-')){Remove-Item -LiteralPath $actual -Recurse -Force}else{throw 'Unexpected DuckDB snapshot path.'}
}
$report|Add-Member -NotePropertyName bundle_sha256 -NotePropertyValue $sha
$report|ConvertTo-Json -Depth 15|Set-Content -LiteralPath $Output
$report.verdicts|Format-Table id,status,passing,failing,missing
