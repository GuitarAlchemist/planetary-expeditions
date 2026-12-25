param([string]$LocalFeed)
$ErrorActionPreference = 'Stop'
$env:DOTNET_CLI_TELEMETRY_OPTOUT='1'
$env:DOTNET_CLI_USE_MSBUILD_SERVER='0'
Push-Location $PSScriptRoot
try {
    $restore=@('restore','LegoGraph.TypeProvider.fsproj','--locked-mode')
    if ($LocalFeed) { $restore+=@('--source',(Resolve-Path -LiteralPath $LocalFeed).Path) }
    & dotnet @restore
    if ($LASTEXITCODE -ne 0) { throw 'Provider restore failed' }
    dotnet build LegoGraph.TypeProvider.fsproj --no-restore -c Release -m:1
    if ($LASTEXITCODE -ne 0) { throw 'Provider build failed' }
    dotnet fsi positive.fsx
    if ($LASTEXITCODE -ne 0) { throw 'Typed positive consumer failed' }
    foreach ($case in @(
        @{Path='wrong-port.fsx'; Pattern='FS0193|FS0001'; Expected='NodeRef<WorldGeometryPort>'},
        @{Path='wrong-material.fsx'; Pattern='FS0193|FS0001'; Expected='NodeRef<IntrinsicMaterialPort>'},
        @{Path='wrong-spectral.fsx'; Pattern='FS0193|FS0001'; Expected='NodeRef<IntrinsicMaterialPort>'},
        @{Path='wrong-contrast.fsx'; Pattern='FS0193|FS0001'; Expected='NodeRef<IntrinsicMaterialPort>'},
        @{Path='invalid-graph.fsx'; Pattern='FS3033'; Expected='Lego graph: incompatible typed port'}
    )) {
        $out=dotnet fsi $case.Path 2>&1 | Out-String
        $code=$LASTEXITCODE
        if ($code -eq 0 -or $out -notmatch $case.Pattern -or $out -notmatch [regex]::Escape($case.Expected)) {
            throw "Unexpected negative result ($code): $($case.Path) $out"
        }
        Write-Output "PASS compile-time rejection: $($case.Path)"
    }
}
finally { Pop-Location }

