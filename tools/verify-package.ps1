#requires -Version 7.0
# Check a local release against the checkout and its freshly built DLL.
param([Parameter(Mandatory)][string]$Zip, [string]$Tag = "")

$ErrorActionPreference = "Stop"
$root = Split-Path $PSScriptRoot -Parent
$zipPath = (Get-Item -LiteralPath $Zip).FullName
$name = Split-Path $zipPath -Leaf
$hash = (Get-FileHash -LiteralPath $zipPath -Algorithm SHA256).Hash.ToLowerInvariant()
$ordinal = [StringComparer]::Ordinal
if (!$ordinal.Equals([IO.File]::ReadAllText("$zipPath.sha256"), "$hash  $name`n")) {
    throw "Invalid SHA-256 checksum or filename."
}

$manifest = Get-Content (Join-Path $root "mod/RogueMinimap.rgmod") -Raw | ConvertFrom-Json
$version = $manifest.Version
$dll = Join-Path $root "bin/Release/RogueMinimap.dll"
$assembly = [Reflection.AssemblyName]::GetAssemblyName($dll)
if (!$ordinal.Equals($manifest.Name, "RogueMinimap") -or !$ordinal.Equals($assembly.Name, "RogueMinimap") -or
    $version -isnot [string] -or !$ordinal.Equals($version, $assembly.Version.ToString(3)) -or
    !$ordinal.Equals($name, "RogueMinimap-$version.zip") -or ($Tag -and !$ordinal.Equals($Tag, "v$version"))) {
    throw "Mod name or version mismatch between manifest, DLL, ZIP or tag."
}

# Inspect the version logged by the mod without loading the DLL or its game dependencies.
function Get-ModEntryVersion {
    $stream = [IO.File]::OpenRead($dll)
    try {
        $pe = [Reflection.PortableExecutable.PEReader]::new($stream)
        $metadata = [Reflection.Metadata.PEReaderExtensions]::GetMetadataReader($pe)
        foreach ($handle in $metadata.TypeDefinitions) {
            $type = $metadata.GetTypeDefinition($handle)
            if (!$ordinal.Equals($metadata.GetString($type.Namespace), "RogueMinimap") -or
                !$ordinal.Equals($metadata.GetString($type.Name), "RogueMinimapMod")) { continue }
            foreach ($fieldHandle in $type.GetFields()) {
                $field = $metadata.GetFieldDefinition($fieldHandle)
                if (!$ordinal.Equals($metadata.GetString($field.Name), "Version") -or
                    $field.GetDefaultValue().IsNil) { continue }
                $constant = $metadata.GetConstant($field.GetDefaultValue())
                if ($constant.TypeCode -eq [Reflection.Metadata.ConstantTypeCode]::String) {
                    return [Text.Encoding]::Unicode.GetString($metadata.GetBlobBytes($constant.Value))
                }
            }
        }
    }
    finally {
        if ($pe) { $pe.Dispose() }
        $stream.Dispose()
    }
}
if (!$ordinal.Equals((Get-ModEntryVersion), $version)) {
    throw "Missing or mismatched mod entry point version."
}

$expected = [Collections.Generic.Dictionary[string,string]]::new([StringComparer]::Ordinal)
$expected.Add("RogueMinimap/RogueMinimap.dll", $dll)
$expected.Add("RogueMinimap/README.md", (Join-Path $root "README.md"))
foreach ($file in "RogueMinimap.rgmod", "ModIcon.png", "ModPreview.png") {
    $expected.Add("RogueMinimap/$file", (Join-Path $root "mod/$file"))
}

$archive = [IO.Compression.ZipFile]::OpenRead($zipPath)
try {
    foreach ($entry in $archive.Entries) {
        $path = $expected[$entry.FullName]
        if (!$path -or !$expected.Remove($entry.FullName)) {
            throw "Unexpected or duplicate entry: $($entry.FullName)"
        }
        if (!$entry.Length -or $entry.Length -ne (Get-Item -LiteralPath $path).Length) {
            throw "Wrong file size: $($entry.FullName)"
        }
        $stream = $entry.Open()
        try { $actual = Get-FileHash -InputStream $stream -Algorithm SHA256 }
        finally { $stream.Dispose() }
        if ($actual.Hash -cne (Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash) {
            throw "Content mismatch: $($entry.FullName)"
        }
    }
    if ($expected.Count) { throw "Missing entries: $($expected.Keys -join ', ')" }
}
finally { $archive.Dispose() }
Write-Host "Verified $name ($hash)"
