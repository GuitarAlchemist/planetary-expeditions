# The same entry point on a fresh GitHub runner and on a developer machine.
[CmdletBinding()]
param(
    [ValidateSet('Debug','Release')][string]$Configuration = 'Release',
    [switch]$ColdRestore
)

$ErrorActionPreference = 'Stop'
$env:DOTNET_CLI_TELEMETRY_OPTOUT = '1'
$env:DOTNET_CLI_USE_MSBUILD_SERVER = '0'

function Invoke-DotNet {
    dotnet @args
    if ($LASTEXITCODE -ne 0) { throw "dotnet $($args -join ' ') failed (exit $LASTEXITCODE)." }
}

Push-Location (Split-Path -Parent $PSScriptRoot)
try {
    Invoke-DotNet --version
    if ($ColdRestore) {
        $packages = Join-Path ([IO.Path]::GetTempPath()) ("planetary-nuget-" + [guid]::NewGuid().ToString('N'))
        Invoke-DotNet restore PlanetaryExpeditions.slnx --locked-mode --no-http-cache --packages $packages '-m:1'
    } else {
        Invoke-DotNet restore PlanetaryExpeditions.slnx --locked-mode '-m:1'
    }
    Invoke-DotNet build PlanetaryExpeditions.slnx --no-restore -c $Configuration '-m:1'
    # Read the actual output beside the renderer, not a second copy compiled from the source folder.
    $appProject = 'src/PlanetaryExpeditions/PlanetaryExpeditions.csproj'
    $appOutput = dotnet msbuild $appProject -nologo -getProperty:TargetDir "-p:Configuration=$Configuration"
    if ($LASTEXITCODE -ne 0) { throw "Could not resolve app output for $Configuration." }
    $shaders = Join-Path ($appOutput.Trim()) 'shaders'
    Invoke-DotNet run --project experiments/shader-check --no-build -c $Configuration -- $shaders
    Invoke-DotNet run --project experiments/scene-reload --no-build -c $Configuration
    Invoke-DotNet run --project experiments/walk-camera --no-build -c $Configuration
    Invoke-DotNet run --project $appProject --no-build -c $Configuration -- --observed-zone-selftest
    Invoke-DotNet run --project experiments/explore-check --no-build -c $Configuration
    Invoke-DotNet run --project experiments/demo-dsl --no-build -c $Configuration
    Invoke-DotNet run --project experiments/msaa-check --no-build -c $Configuration
    dotnet run --project experiments/real-text-check --no-build -c $Configuration
    if ($LASTEXITCODE -eq 3) { Write-Warning "NOT_MEASURED: installed font unavailable." }
    elseif ($LASTEXITCODE -ne 0) { throw "Real text CPU checks failed." }
    & ./experiments/mars-atmosphere/Test-GpuTimeReceipt.ps1
    if (Get-Command go -ErrorAction SilentlyContinue) {
        Push-Location ./experiments/render-scope
        $previousToolchain = $env:GOTOOLCHAIN
        $previousProxy = $env:GOPROXY
        try {
            $env:GOTOOLCHAIN = 'local'
            $env:GOPROXY = 'off'
            go test -count=1 -v ./...
            if ($LASTEXITCODE -ne 0) { throw 'Render scope comparator tests failed.' }
            go test -count=1 -v ../solar-disc/check.go ../solar-disc/check_test.go
            if ($LASTEXITCODE -ne 0) { throw 'Solar disc oracle tests failed.' }
            go -C ../render-qa test -count=1 ./...
            if ($LASTEXITCODE -ne 0) { throw 'Render QA routing tests failed.' }
            go -C ../ray-oracle test -count=1 -v ./...
            if ($LASTEXITCODE -ne 0) { throw 'CPU ray oracle tests failed.' }
        } finally {
            $env:GOTOOLCHAIN = $previousToolchain
            $env:GOPROXY = $previousProxy
            Pop-Location
        }
    } else {
        Write-Warning 'NOT_MEASURED: render-scope, solar-disc, render-qa and ray-oracle CPU tests require locally installed Go 1.22+.'
    }
    if (Get-Command duckdb -ErrorAction SilentlyContinue) {
        & ./experiments/render-evidence/Test-RenderEvidence.ps1
    } else {
        Write-Warning 'NOT_MEASURED: evidence projection CPU tests require the locally installed DuckDB CLI.'
    }
}
finally {
    Pop-Location
}
