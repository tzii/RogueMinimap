# Visual self-test: starts the Modded build with -rogueminimap-selftest, which draws the
# minimap over the main menu with a synthetic stage, saves screenshots, and quits.
# Audio is muted during the test and no options are written.
#
#   powershell -ExecutionPolicy Bypass -File tools\selftest.ps1 [-GameDir ...] [-OutDir ...]
param(
    [string]$GameDir = "X:\Games\Rogue-Genesia-AnkerGames\Rogue Genesia\Modded",
    [string]$OutDir = (Join-Path $PSScriptRoot "..\selftest-output"),
    [int]$TimeoutSeconds = 120
)

$ErrorActionPreference = "Stop"
$exe = Join-Path $GameDir "Rogue Genesia.exe"
if (-not (Test-Path $exe)) { throw "Game not found: $exe" }

$OutDir = [System.IO.Path]::GetFullPath($OutDir)
if (Test-Path $OutDir) { Remove-Item $OutDir -Recurse -Force }
New-Item -ItemType Directory $OutDir | Out-Null
$log = Join-Path $OutDir "game.log"

$p = Start-Process -FilePath $exe -ArgumentList @("-logFile", "`"$log`"", "-rogueminimap-selftest", "`"$OutDir`"") `
    -WorkingDirectory (Split-Path $GameDir) -PassThru
if (-not $p.WaitForExit($TimeoutSeconds * 1000)) {
    Stop-Process -Id $p.Id -Force
    Write-Warning "Game did not quit within $TimeoutSeconds s; stopped it."
}

Select-String -Path $log -Pattern "\[RogueMinimap\]" | ForEach-Object { $_.Line }
Get-ChildItem $OutDir -Filter *.png | ForEach-Object { $_.FullName }
