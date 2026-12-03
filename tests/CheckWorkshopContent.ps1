#requires -Version 7.0
param([string]$Package = (Join-Path $PSScriptRoot '../src/bin/Release/MedicineCraftingbyKuon-Workshop'))
$ErrorActionPreference = 'Stop'
$project = Join-Path $PSScriptRoot '../src/MedicineCraftingbyKuon.csproj'
$inventory = & dotnet msbuild $project -nologo -p:Configuration=Release -getItem:Content -getProperty:TargetPath
if ($LASTEXITCODE) { throw 'MSBuild could not evaluate the release inventory' }
$build = $inventory | Out-String | ConvertFrom-Json
$expected = [Collections.Generic.Dictionary[string,string]]::new([StringComparer]::Ordinal)
foreach ($file in $build.Items.Content) { $expected.Add($file.Link.Replace('\','/'), $file.FullPath) }
$expected.Add([IO.Path]::GetFileName($build.Properties.TargetPath), $build.Properties.TargetPath)

$dir = (Resolve-Path -LiteralPath (Join-Path $Package 'content')).Path
$files = @(Get-ChildItem -LiteralPath $dir -Recurse -File -Force | Sort-Object FullName)
$book = Get-Content -LiteralPath (Join-Path $dir 'Books/certification_guide.json') -Raw -Encoding UTF8 | ConvertFrom-Json
if ($book.item.sprite -cne 'guide_cover' -or !(Test-Path -LiteralPath (Join-Path $dir 'Textures/Items/guide_cover.png') -PathType Leaf)) {
    throw 'The guide item must reference its packaged cover by its bare item texture key'
}
$sprites = Get-ChildItem -File -LiteralPath (Join-Path $dir 'Textures/Items'), (Join-Path $dir 'Textures/Paper') |
    Where-Object Extension -in '.png','.jpg','.jpeg' | ForEach-Object BaseName
$elements = @($book.chrome) + @($book.templates.elements) + @($book.pages.elements)
foreach ($key in @($book.background) + @($elements.sprite) + @($elements.hoverSprite)) {
    if ($key -clike 'MedicineCraftingbyKuon:*' -and $sprites -cnotcontains $key.Split(':')[1]) {
        throw "Guide references a missing packaged sprite: $key"
    }
}
if ($files.Count -ne $expected.Count) { throw "Expected $($expected.Count) files under content, found $($files.Count)" }
foreach ($file in $files) {
    $key = [IO.Path]::GetRelativePath($dir, $file.FullName).Replace('\','/')
    if (!$expected.ContainsKey($key)) { throw "Unexpected package file: $key" }
    $hash = (Get-FileHash -LiteralPath $file.FullName).Hash
    if ($hash -cne (Get-FileHash -LiteralPath $expected[$key]).Hash) { throw "Source and package differ: $key" }
    [pscustomobject]@{ Path=$key; Bytes=$file.Length; SHA256=$hash.ToLowerInvariant() }
}
if ((Get-FileHash -LiteralPath (Join-Path $Package 'preview.gif')).Hash -ne
    (Get-FileHash -LiteralPath (Join-Path $PSScriptRoot '../src/Workshop/preview.gif')).Hash) {
    throw 'Workshop preview differs from the source GIF'
}
