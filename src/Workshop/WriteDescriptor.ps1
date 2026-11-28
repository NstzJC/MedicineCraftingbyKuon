param([Parameter(Mandatory)][string]$Destination)
$ErrorActionPreference = 'Stop'
$packageDir = [IO.Path]::GetDirectoryName([IO.Path]::GetFullPath($Destination))
$template = [IO.File]::ReadAllText((Join-Path $PSScriptRoot 'workshop.vdf.in'))
$manifest = [xml][IO.File]::ReadAllText((Join-Path $packageDir 'content/manifest.xml'))
function Escape-VdfText([string]$value) {
    $value.Replace('\','\\').Replace('"','\"').Replace("`r",'').Replace("`n",'\n')
}
$descriptor = $template.Replace('@PACKAGE@', $packageDir.Replace('\','/'))
$descriptor = $descriptor.Replace('@TITLE@', (Escape-VdfText $manifest.Mod.Name))
$descriptor = $descriptor.Replace('@DESCRIPTION@', (Escape-VdfText $manifest.Mod.Description))

# SteamCMD writes the assigned item ID into this file after the first upload.
if ([IO.File]::Exists($Destination)) {
    $previous = [IO.File]::ReadAllText($Destination)
    $id = [regex]::Match($previous, '"publishedfileid"\s+"([1-9]\d*)"')
    if ($id.Success) { $descriptor = $descriptor.Replace('"publishedfileid" "0"', $id.Value) }
    if ($previous -ceq $descriptor) { return }
}
[IO.File]::WriteAllText($Destination, $descriptor, [Text.UTF8Encoding]::new($false))
