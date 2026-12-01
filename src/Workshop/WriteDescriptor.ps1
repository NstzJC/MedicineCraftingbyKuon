param([Parameter(Mandatory)][string]$Destination, [Parameter(Mandatory)][string]$Stage)
$ErrorActionPreference = 'Stop'
$packageDir = [IO.Path]::GetDirectoryName([IO.Path]::GetFullPath($Destination))
$buildDir = [IO.Path]::GetDirectoryName($packageDir)
$template = [IO.File]::ReadAllText((Join-Path $PSScriptRoot 'workshop.vdf.in'))
$stagePath = (Get-Item -LiteralPath $Stage).FullName
if ([IO.Path]::GetDirectoryName($stagePath) -ne $buildDir -or [IO.Path]::GetFileName($stagePath) -notmatch '^\.workshop-content-[\da-f-]{36}$') {
    throw "Unexpected Workshop stage: $stagePath"
}
$manifest = [xml][IO.File]::ReadAllText((Join-Path $stagePath 'manifest.xml'))
$version = [string]$manifest.Mod.ModVersion
$readme = [IO.File]::ReadAllText((Join-Path $PSScriptRoot '../../README.md'))
foreach ($pattern in '\u5f53\u524d\u7248\u672c\u4e3a\s*`([\d.]+)`', 'Version\s+`([\d.]+)`') {
    if ([regex]::Match($readme, $pattern).Groups[1].Value -cne $version) {
        throw "README version does not match manifest $version."
    }
}
$descriptor = $template.Replace('@PACKAGE@', $packageDir.Replace('\','/'))
$descriptor = $descriptor.Replace('@VERSION@', $version)

# SteamCMD writes the assigned item ID into this file after the first upload.
if ([IO.File]::Exists($Destination)) {
    $previous = [IO.File]::ReadAllText($Destination)
    $id = [regex]::Match($previous, '"publishedfileid"\s+"([1-9]\d*)"')
    if ($id.Success) { $descriptor = $descriptor.Replace('"publishedfileid" "0"', $id.Value) }
}
# Promote the complete directory and metadata together. Scratch files stay outside the upload root.
$content = Join-Path $packageDir 'content'
$prior = Join-Path $buildDir ('.workshop-previous-' + [guid]::NewGuid())
$pending = Join-Path $buildDir ('.workshop-descriptor-' + [guid]::NewGuid())
if ($previous -cne $descriptor) {
    [IO.File]::WriteAllText($pending, $descriptor, [Text.UTF8Encoding]::new($false))
}
if ([IO.Directory]::Exists($content)) {
    if ((Get-Item -LiteralPath $content).Attributes -band [IO.FileAttributes]::ReparsePoint) { throw "Unexpected linked content directory: $content" }
    [IO.Directory]::Move($content, $prior)
}
$promoted = $false
try {
    [IO.Directory]::Move($stagePath, $content)
    $promoted = $true
    if ([IO.File]::Exists($pending)) {
        if ([IO.File]::Exists($Destination)) { [IO.File]::Replace($pending, $Destination, [NullString]::Value) }
        else { [IO.File]::Move($pending, $Destination) }
    }
}
catch {
    if ($promoted) { [IO.Directory]::Move($content, $stagePath) }
    if ([IO.Directory]::Exists($prior) -and ![IO.Directory]::Exists($content)) { [IO.Directory]::Move($prior, $content) }
    throw
}
finally { if ([IO.File]::Exists($pending)) { [IO.File]::Delete($pending) } }
if ([IO.Directory]::Exists($prior)) {
    # The prior directory was moved from this project's generated content directory.
    [IO.Directory]::Delete($prior, $true)
}
