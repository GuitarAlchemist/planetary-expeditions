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
    Invoke-DotNet run --project experiments/walk-camera --no-build -c $Configuration -- --rock-indirect-check
    Invoke-DotNet run --project $appProject --no-build -c $Configuration -- --observed-zone-selftest
    # Independent native-patch saddle, NoData and context guards; real CTX fixture is local-only.
    Invoke-DotNet run --project experiments/walk-camera --no-build -c $Configuration -- --ridge
    # Synthetic coupon: holes, provenance, levels and refusals; the real Sol 3 tile is local-only.
    Invoke-DotNet run --project experiments/walk-camera --no-build -c $Configuration -- --coupon
    # Synthetic measured sector in ordinary terrain: drawn-triangle contact, whole-step tests and a walk; real data is local-only.
    Invoke-DotNet run --project experiments/walk-camera --no-build -c $Configuration -- --sector
    # Made-up triangles, gaps, numbers that are not finite and random walks: nobody walks where the ground is steeper than the limit.
    Invoke-DotNet run --project experiments/slope-stop-check --no-build -c $Configuration
    # Made-up ground: refusals, brightness from a picture, seams and the slope stop; measured data is local-only.
    Invoke-DotNet run --project experiments/place-walk-check --no-build -c $Configuration
    Invoke-DotNet run --project experiments/walk-camera --no-build -c $Configuration -- --beauty
    Invoke-DotNet run --project experiments/walk-camera --no-build -c $Configuration -- --margin
    Invoke-DotNet run --project experiments/explore-check --no-build -c $Configuration
    # Made-up square seen by a camera in the air: refusals, no ground to stand on, limits and seams; measured data is local-only.
    Invoke-DotNet run --project experiments/camera-place-check --no-build -c $Configuration
    # The list of places: its keys, its limits, its low camera; the measured places are local-only.
    Invoke-DotNet run --project experiments/sites-check --no-build -c $Configuration
    # Its real shaders, compiled beside the renderer with made-up settings: every map read must be the one bound, and the wrong ones refused.
    Invoke-DotNet run --project experiments/sites-check --no-build -c $Configuration -- --shaders $shaders
    # The script that opens the list, with a stand-in for dotnet: nothing left over from an earlier run reaches the app.
    & ./scripts/Test-StartSites.ps1
    # Made-up rocks: the rover, the drone and the walker stop, climb or go around; the NASA models and measured rocks are local-only.
    Invoke-DotNet run --project experiments/solid-rocks --no-build -c $Configuration
    Invoke-DotNet run --project experiments/demo-dsl --no-build -c $Configuration
    Invoke-DotNet run --project experiments/msaa-check --no-build -c $Configuration
    Invoke-DotNet run --project experiments/pipeline-cache --no-build -c $Configuration
    Invoke-DotNet run --project experiments/temporal-contract --no-build -c $Configuration
    # Synthetic learned material: CPU validation and SPIR-V compilation only.
    Invoke-DotNet run --project experiments/temporal-contract --no-build -c $Configuration -- --neural-coupon
    # CPU and shader compilation only; --gpu remains an explicit local witness.
    Invoke-DotNet run --project experiments/hybrid-contact-gate --no-build -c $Configuration
    dotnet run --project experiments/real-text-check --no-build -c $Configuration
    if ($LASTEXITCODE -eq 3) { Write-Warning "NOT_MEASURED: installed font unavailable." }
    elseif ($LASTEXITCODE -ne 0) { throw "Real text CPU checks failed." }
    & ./experiments/mars-atmosphere/Test-GpuTimeReceipt.ps1
    & ./experiments/jezero-pilot/Test-VisualTimingReceipt.ps1 -OutDir (Join-Path ([IO.Path]::GetTempPath()) ("planetary-visual-timing-" + [guid]::NewGuid().ToString("N")))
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
            go -C ../terrain-zones test -count=1 -v ./...
            if ($LASTEXITCODE -ne 0) { throw 'Terrain zoning contract tests failed.' }
            go -C ../lean-contact-contract test -count=1 -v ./...
            if ($LASTEXITCODE -ne 0) { throw 'Exact contact specification tests failed.' }
            go -C ../photo-decomposition test -count=1 -v ./...
            if ($LASTEXITCODE -ne 0) { throw 'Reversible scale decomposition tests failed.' }
            go -C ../stereo-depth-witness test -count=1 -v ./...
            if ($LASTEXITCODE -ne 0) { throw 'Synthetic stereo contract tests failed.' }
            # Offline by default: the two tests that need the NASA pictures skip unless SUPERCAM_DIR is set.
            go -C ../supercam-lego test -count=1 -v ./...
            if ($LASTEXITCODE -ne 0) { throw 'SuperCam brick tests failed.' }
            go -C ../sol3-coupon vet ./...
            if ($LASTEXITCODE -ne 0) { throw 'Sol 3 coupon receipt tool does not build.' }
        } finally {
            $env:GOTOOLCHAIN = $previousToolchain
            $env:GOPROXY = $previousProxy
            Pop-Location
        }
    } else {
        Write-Warning 'NOT_MEASURED: render-scope, solar-disc, render-qa, ray-oracle, terrain-zones, exact contact, photo-decomposition and stereo CPU tests require locally installed Go 1.22+.'
    }
    # The Lego reconstruction graph is a deterministic CPU-only F# recipe gate.
    Invoke-DotNet fsi experiments/photo-decomposition/lego-reconstruction.fsx
    # Optional local CAHVOR math witness: never downloads data or dependencies.
    # Actual NASA browse rectification requires versioned local input images.
    if (Get-Command python -ErrorAction SilentlyContinue) {
        python -c "import numpy; from PIL import Image" 2>$null
        if ($LASTEXITCODE -eq 0) {
            python experiments/stereo-depth-witness/test-actual-cahvor-witness.py
            if ($LASTEXITCODE -ne 0) { throw 'CAHVOR synthetic camera tests failed.' }
            python experiments/stereo-depth-witness/test-matcher-science.py
            if ($LASTEXITCODE -ne 0) { throw 'Stereo matcher/science synthetic controls failed.' }
            python experiments/stereo-depth-witness/compare-jpl-xyr.py --self-test
            if ($LASTEXITCODE -ne 0) { throw 'JPL XYR parser/geometry synthetic controls failed.' }
            python experiments/stereo-depth-witness/compare-jpl-uvw.py --self-test
            if ($LASTEXITCODE -ne 0) { throw 'JPL UVW synthetic controls failed.' }
            python experiments/stereo-depth-witness/solar-material-proxy.py --self-test
            if ($LASTEXITCODE -ne 0) { throw 'SITE solar/incidence synthetic controls failed.' }
            python experiments/stereo-depth-witness/sol3-scale-recipe.py --self-test
            if ($LASTEXITCODE -ne 0) { throw 'Local plane-scale synthetic controls failed.' }
            python experiments/photo-decomposition/world-portability.py --self-test
            if ($LASTEXITCODE -ne 0) { throw 'Native geometry portability synthetic controls failed.' }
            python experiments/photo-decomposition/test-spectrum-tile.py
            if ($LASTEXITCODE -ne 0) { throw 'Spectral tile synthetic controls failed.' }
        } else {
            Write-Warning 'NOT_MEASURED: CAHVOR Python camera tests require installed NumPy and Pillow.'
            # This optional dependency probe was handled; do not leak its exit code to the calling CI shell.
            # Actual Python test failures above still throw.
            $global:LASTEXITCODE = 0
        }
    } else {
        Write-Warning 'NOT_MEASURED: CAHVOR Python camera tests require Python, NumPy and Pillow.'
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
