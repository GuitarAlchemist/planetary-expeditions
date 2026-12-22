# PROTOTYPE, to throw away (MARS-MC-01). CPU only: measures the twelve variants and scores them. No window, no GPU.
param([string]$Out="$PSScriptRoot/../../artifacts/gravel-prototype")
$ErrorActionPreference='Stop'
$Out=(New-Item -ItemType Directory -Force $Out).FullName
dotnet run --project $PSScriptRoot -c Release -- $Out; if($LASTEXITCODE){throw 'The measurement failed.'}
Add-Type -AssemblyName System.Drawing
$sheet=[Drawing.Image]::FromFile("$Out/sheet.bmp"); $sheet.Save("$Out/sheet.png",[Drawing.Imaging.ImageFormat]::Png); $sheet.Dispose(); Remove-Item "$Out/sheet.bmp"
Push-Location $Out
try{ Get-Content "$PSScriptRoot/score.sql" -Raw | duckdb -bail | Tee-Object scores.txt; if($LASTEXITCODE){throw 'The scoring failed.'} }finally{ Pop-Location }
