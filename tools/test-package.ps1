#requires -Version 7.0
# Exercise the real scripts with a disposable assembly. No game files or deployment.
param([string]$Tag = "")

$ErrorActionPreference = "Stop"
$root = Split-Path $PSScriptRoot -Parent
$temp = New-Item -ItemType Directory -Path (Join-Path ([IO.Path]::GetTempPath()) ([IO.Path]::GetRandomFileName()))

function Assert-Rejected([string]$reason, [scriptblock]$action) {
    try { & $action }
    catch {
        if ($_.Exception.Message -notlike "*$reason*") { throw }
        Write-Host "Rejected as expected: $_"
        return
    }
    throw "Expected rejection: $reason"
}

function Test-ChangedZip([string]$reason, [scriptblock]$change) {
    Copy-Item -LiteralPath $original -Destination $zip -Force
    $archive = [IO.Compression.ZipFile]::Open($zip, "Update")
    try { & $change $archive }
    finally { $archive.Dispose() }
    # A correct outer checksum must not hide a bad layout or payload.
    $hash = (Get-FileHash -LiteralPath $zip).Hash.ToLowerInvariant()
    [IO.File]::WriteAllText("$zip.sha256", "$hash  $name`n")
    Assert-Rejected $reason { & ./tools/verify-package.ps1 -Zip $zip }
}

Push-Location $temp.FullName
try {
    Copy-Item "$PSScriptRoot/package.ps1", "$PSScriptRoot/verify-package.ps1" -Destination (New-Item tools -ItemType Directory)
    Copy-Item "$root/mod" -Recurse
    Copy-Item "$root/README.md"
    Set-Content mod/unwanted.pdb "never include me"
    $project = [xml](Get-Content "$root/RogueMinimap.csproj" -Raw)
    $version = $project.SelectSingleNode("/Project/PropertyGroup/Version").InnerText
    @"
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <TargetFramework>netstandard2.1</TargetFramework>
    <Version>$version</Version>
    <AppendTargetFrameworkToOutputPath>false</AppendTargetFrameworkToOutputPath>
  </PropertyGroup>
  <Target Name="NoDeploy" BeforeTargets="Build">
    <Error Condition="'`$(DeployMod)' != 'false'" Text="Packaging must disable deployment." />
  </Target>
</Project>
"@ | Set-Content RogueMinimap.csproj
    $fixture = 'namespace RogueMinimap { public class RogueMinimapMod { public const string Version = "{0}"; } }'
    Set-Content Fixture.cs $fixture.Replace('{0}', $version)
    $name = "RogueMinimap-$version.zip"
    $zip = Join-Path $temp.FullName "dist/$name"
    $original = Join-Path $temp.FullName "original.zip"
    if (!$Tag) { $Tag = "v$version" }
    & ./tools/package.ps1 -Tag $Tag
    Copy-Item -LiteralPath $zip -Destination $original
    (Get-Item README.md).LastWriteTimeUtc = [datetime]"2001-02-03"
    & ./tools/package.ps1 -Tag "v$version"
    if ((Get-FileHash $zip).Hash -cne (Get-FileHash $original).Hash) { throw "Non-reproducible ZIP" }

    Assert-Rejected "matching v<version>" { & ./tools/package.ps1 -Tag "v$version-extra" }
    Assert-Rejected "version mismatch" { & ./tools/verify-package.ps1 -Zip $zip -Tag "v$version-extra" }
    # A zero-width space is legal in a Git tag and ignored by PowerShell's
    # culture-sensitive string comparisons. It still changes the asset path.
    $inexact = "v$version$([char]0x200b)"
    Assert-Rejected "matching v<version>" { & ./tools/package.ps1 -Tag $inexact }
    Assert-Rejected "version mismatch" { & ./tools/verify-package.ps1 -Zip $zip -Tag $inexact }
    Assert-Rejected "matching v<version>" { & ./tools/package.ps1 -Tag 'v1.1.0;Write-Output(invalid)' }
    Set-Content "$zip.sha256" "wrong"
    Assert-Rejected "checksum" { & ./tools/verify-package.ps1 -Zip $zip }
    Test-ChangedZip "Missing entries" { param($z) $z.GetEntry("RogueMinimap/RogueMinimap.dll").Delete() }
    foreach ($extra in "RogueMinimap/README.md", "RogueMinimap/debug.pdb", "../README.md", "Other/file") {
        Test-ChangedZip "Unexpected or duplicate" { param($z) $null = $z.CreateEntry($extra) }
    }
    Test-ChangedZip "Content mismatch" {
        param($z)
        $stream = $z.GetEntry("RogueMinimap/RogueMinimap.rgmod").Open()
        try { $stream.WriteByte(0) }
        finally { $stream.Dispose() }
    }
    Set-Content Fixture.cs $fixture.Replace('{0}', 'stale')
    Assert-Rejected "entry point" { & ./tools/package.ps1 -Tag "v$version" }
    Set-Content Fixture.cs "public class Fixture {}"
    Assert-Rejected "entry point" { & ./tools/package.ps1 -Tag "v$version" }
    Write-Host "Package tests passed."
}
finally {
    Pop-Location
    Remove-Item -LiteralPath $temp.FullName -Recurse -Force
}
