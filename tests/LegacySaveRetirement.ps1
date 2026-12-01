#requires -Version 7.0
param(
    [Parameter(Mandatory)][string]$LegacySave,
    [string]$GameRoot = $env:PROBABLY_STOLEN_DIR,
    [string]$ModFolder = (Join-Path $PSScriptRoot '../src/bin/Release/MedicineCraftingbyKuon-Workshop/content')
)
$ErrorActionPreference = 'Stop'
$slot=(Resolve-Path -LiteralPath $LegacySave).Path
$before=(Get-FileHash -LiteralPath $slot).Hash
$project=(Resolve-Path -LiteralPath (Join-Path $PSScriptRoot '..')).Path
$game=(Resolve-Path -LiteralPath $GameRoot).Path
$candidate=(Resolve-Path -LiteralPath $ModFolder).Path
$work=[IO.Directory]::CreateTempSubdirectory('medicine-retirement-').FullName
try {
    # The two partial migration hooks are erased by C# when their implementation
    # is omitted. Build the same shipping project after removing the one directory.
    $checkout=Join-Path $work 'retired'
    $src=Join-Path $checkout 'src'
    [void][IO.Directory]::CreateDirectory($src)
    foreach ($file in 'LICENSE','LICENSING.md') {
        Copy-Item -LiteralPath (Join-Path $project $file) -Destination $checkout
    }
    foreach ($entry in Get-ChildItem -LiteralPath (Join-Path $project 'src')) {
        if ($entry.Name -in 'bin','obj','Compatibility') {continue}
        Copy-Item -LiteralPath $entry.FullName -Destination $src -Recurse
    }
    $compat=Join-Path $src 'Compatibility'
    [void][IO.Directory]::CreateDirectory($compat)
    foreach ($entry in Get-ChildItem -LiteralPath (Join-Path $project 'src/Compatibility')) {
        if($entry.Name -ne 'LegacySaves') {Copy-Item -LiteralPath $entry.FullName -Destination $compat -Recurse}
    }
    & dotnet build (Join-Path $src 'MedicineCraftingbyKuon.csproj') -c Release "-p:GameRoot=$game" --nologo
    if ($LASTEXITCODE) { throw 'Release without the legacy-save reader failed to compile' }
    # The game's Mono scanner uses the Windows path length limit. A package
    # directly below the temporary directory keeps even the sprite atlas paths readable.
    $retired=Join-Path $work 'pkg'
    Copy-Item -LiteralPath (Join-Path $src 'bin/Release/MedicineCraftingbyKuon-Workshop/content') -Destination $retired -Recurse
    Write-Output ('Release sent to the drill: '+(Get-FileHash -LiteralPath (Join-Path $candidate 'MedicineCraftingbyKuon.dll')).Hash)
    $privateSlot=Join-Path $work 'old.es3'
    Copy-Item -LiteralPath $slot -Destination $privateSlot
    function Run-Slot([string]$mode,[string]$file,[string]$package,[switch]$legacy) {
        $kind = if ($legacy) { 'Workshop candidate' } else { 'retired test package' }
        Write-Output "Round-trip: $mode on $kind"
        & pwsh -NoProfile -File (Join-Path $PSScriptRoot 'SlotRoundTrip.ps1') -GameRoot $game -ModFolder $package -SlotCopy $file -Scenario $mode -WithMigration:$legacy
        if ($LASTEXITCODE) { throw "Slot round-trip failed for $mode" }
    }
    Run-Slot Historical $privateSlot $candidate -legacy
    Run-Slot Migrated $privateSlot $retired
    Run-Slot Current (Join-Path $work 'workshop-current.es3') $candidate -legacy
    Run-Slot Vanilla (Join-Path $work 'workshop-vanilla.es3') $candidate -legacy
    Run-Slot Current (Join-Path $work 'current.es3') $retired
    Run-Slot Vanilla (Join-Path $work 'vanilla.es3') $retired
    foreach ($suite in 'StartupAndSprites','CertificationDisplayAndDose','WaterQuality') {
        $result=@(& pwsh -NoProfile -File (Join-Path $PSScriptRoot "$suite.ps1") -GameRoot $game -ModFolder $retired 2>&1)
        if ($LASTEXITCODE) {
            $result | Write-Output
            throw "$suite failed on the retired package, exit $LASTEXITCODE"
        }
        Write-Output "OK  $suite passed on the physically retired release"
    }
    if ((Get-FileHash -LiteralPath $slot).Hash -ne $before) { throw 'Original slot changed during the drill' }
    Write-Output 'OK  Retirement drill completed on private slot copies'
} finally {
    $actual=[IO.Path]::GetFullPath($work)
    if([IO.Path]::GetDirectoryName($actual) -eq [IO.Path]::TrimEndingDirectorySeparator([IO.Path]::GetTempPath()) -and
        [IO.Path]::GetFileName($actual).StartsWith('medicine-retirement-')) {
        Remove-Item -LiteralPath $actual -Recurse -Force
    }
}
