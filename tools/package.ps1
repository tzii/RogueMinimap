#requires -Version 7.0
param([string]$GameDir = "", [string]$Tag = "")

$ErrorActionPreference = "Stop"
$root = Resolve-Path (Join-Path $PSScriptRoot "..")
Push-Location $root
try {
    $manifest = Get-Content -LiteralPath mod/RogueMinimap.rgmod -Raw | ConvertFrom-Json
    $version = $manifest.Version
    if ($version -isnot [string] -or $version -cnotmatch '\A[0-9]+\.[0-9]+\.[0-9]+\z' -or
        ($Tag -and !$Tag.Equals("v$version", [StringComparison]::Ordinal))) {
        throw "Expected a numeric major.minor.patch version and matching v<version> tag."
    }

    $buildArgs = @("build", "RogueMinimap.csproj", "-c", "Release", "-p:DeployMod=false",
                   "-p:ContinuousIntegrationBuild=true")
    if ($GameDir) { $buildArgs += "-p:GameDir=$GameDir" }
    & dotnet @buildArgs
    if ($LASTEXITCODE -ne 0) { throw "Build failed." }

    # Never glob the build or mod directory. Fixed order, timestamps and stored
    # bytes keep the archive independent of file mtimes and deflater versions.
    $files = @("bin/Release/RogueMinimap.dll", "mod/RogueMinimap.rgmod",
               "mod/ModIcon.png", "mod/ModPreview.png", "README.md")
    $dist = [IO.Directory]::CreateDirectory((Join-Path $root "dist"))
    $name = "RogueMinimap-$version.zip"
    $temp = $dist.CreateSubdirectory([IO.Path]::GetRandomFileName())
    try {
        $zip = Join-Path $temp.FullName $name
        $archive = [IO.Compression.ZipFile]::Open($zip, 'Create')
        try {
            foreach ($file in $files) {
                $entry = $archive.CreateEntry("RogueMinimap/$(Split-Path $file -Leaf)", 'NoCompression')
                $entry.LastWriteTime = [DateTimeOffset]::new(1980, 1, 1, 0, 0, 0, [TimeSpan]::Zero)
                $entry.ExternalAttributes = 0
                $stream = $entry.Open()
                try { $stream.Write([IO.File]::ReadAllBytes((Join-Path $root $file))) }
                finally { $stream.Dispose() }
            }
        }
        finally { $archive.Dispose() }

        $hash = (Get-FileHash -LiteralPath $zip -Algorithm SHA256).Hash.ToLowerInvariant()
        [IO.File]::WriteAllText("$zip.sha256", "$hash  $name`n")
        & "$PSScriptRoot/verify-package.ps1" -Zip $zip -Tag $Tag
        Move-Item -LiteralPath $zip, "$zip.sha256" -Destination $dist.FullName -Force
        Write-Host "Packaged $($dist.FullName)/$name and $name.sha256"
    }
    finally {
        Remove-Item -LiteralPath $zip, "$zip.sha256" -Force -ErrorAction SilentlyContinue
        $temp.Delete()
    }
}
finally {
    Pop-Location
}
