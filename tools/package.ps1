# Builds the mod and zips it as dist\RogueMinimap-<version>.zip, ready to drop into
# <game>\Modded\Mods\ (the zip contains the RogueMinimap folder).
#   powershell -ExecutionPolicy Bypass -File tools\package.ps1 [-GameDir ...]
param([string]$GameDir = "")

$ErrorActionPreference = "Stop"
$root = Resolve-Path (Join-Path $PSScriptRoot "..")
Push-Location $root
try {
    $buildArgs = @("build", "-c", "Release", "-p:DeployMod=false")
    if ($GameDir) { $buildArgs += "-p:GameDir=$GameDir" }
    & dotnet @buildArgs
    if ($LASTEXITCODE -ne 0) { throw "Build failed." }

    $manifest = Get-Content "mod\RogueMinimap.rgmod" -Raw | ConvertFrom-Json
    $version = $manifest.Version

    $stage = Join-Path $root "dist\stage\RogueMinimap"
    if (Test-Path (Join-Path $root "dist\stage")) { Remove-Item (Join-Path $root "dist\stage") -Recurse -Force }
    New-Item -ItemType Directory $stage | Out-Null
    Copy-Item "bin\Release\RogueMinimap.dll" $stage
    Copy-Item "mod\*" $stage
    Copy-Item "README.md" $stage

    $zip = Join-Path $root "dist\RogueMinimap-$version.zip"
    if (Test-Path $zip) { Remove-Item $zip }
    Compress-Archive -Path $stage -DestinationPath $zip
    Remove-Item (Join-Path $root "dist\stage") -Recurse -Force
    Write-Output "Packaged $zip"
}
finally {
    Pop-Location
}
