#requires -Version 7.0
param(
    [Parameter(Mandatory)][string]$LegacySave,
    [string]$GameRoot=$env:PROBABLY_STOLEN_DIR,
    [string]$ModFolder=(Join-Path $PSScriptRoot '../src/bin/Release/MedicineCraftingbyKuon-Workshop/content'),
    [string]$PublishedModFolder
)
$ErrorActionPreference='Stop'
$slot=(Resolve-Path -LiteralPath $LegacySave).Path
$originalHash=(Get-FileHash -LiteralPath $slot).Hash
$game=(Resolve-Path -LiteralPath $GameRoot).Path
$project=(Resolve-Path -LiteralPath (Join-Path $PSScriptRoot '..')).Path
if (!$PublishedModFolder) {
    $apps=[IO.Directory]::GetParent([IO.Directory]::GetParent($game).FullName).FullName
    $PublishedModFolder=Join-Path $apps 'workshop/content/4348910/3847108241'
}
# ClaimSeed must run the original writer. A current Workshop subscription may have replaced it.
$writer=Join-Path $PublishedModFolder 'MedicineCraftingbyKuon.dll'
$hint="Pass -PublishedModFolder pointing to a 2026.11.29.2 folder with the legacy claim writer. Checked $writer"
if (!(Test-Path -LiteralPath $writer -PathType Leaf)) { throw $hint }
$published=(Resolve-Path -LiteralPath $PublishedModFolder).Path
$null=[Reflection.Assembly]::LoadFrom((Join-Path $game 'Probably Stolen_Data/Managed/Unity.Burst.Cecil.dll'))
$module=[Mono.Cecil.ModuleDefinition]::ReadModule((Resolve-Path -LiteralPath $writer).Path)
try {
    $claims=$module.GetType('MedicineCraftingbyKuon.CertificationClaims')
    $feedback=$module.GetType('MedicineCraftingbyKuon.CertificateFeedback')
    if ($claims.Methods.Name -cnotcontains 'Queue' -or $feedback.Fields.Name -cnotcontains 'RefundSale') { throw $hint }
} finally { $module.Dispose() }
$work=[IO.Directory]::CreateTempSubdirectory('medicine-retirement-').FullName
function Build-Retired([string]$name,[string[]]$removed) {
    $checkout=Join-Path $work $name
    $src=Join-Path $checkout 'src'
    [void][IO.Directory]::CreateDirectory($src)
    foreach($file in 'LICENSE','LICENSING.md','README.md') {
        Copy-Item -LiteralPath (Join-Path $project $file) -Destination $checkout
    }
    foreach($entry in Get-ChildItem -LiteralPath (Join-Path $project 'src')) {
        if($entry.Name -notin 'bin','obj','Compatibility'){Copy-Item -LiteralPath $entry.FullName -Destination $src -Recurse}
    }
    $compat=[IO.Directory]::CreateDirectory((Join-Path $src 'Compatibility')).FullName
    foreach($entry in Get-ChildItem -LiteralPath (Join-Path $project 'src/Compatibility')) {
        if($entry.Name -notin $removed){Copy-Item -LiteralPath $entry.FullName -Destination $compat -Recurse}
    }
    $result=@(& dotnet build (Join-Path $src 'MedicineCraftingbyKuon.csproj') -c Release "-p:GameRoot=$game" --nologo 2>&1)
    if($LASTEXITCODE){throw ($result -join [Environment]::NewLine)}
    $pkg=Join-Path $work ('pkg-'+$name)
    Copy-Item -LiteralPath (Join-Path $src 'bin/Release/MedicineCraftingbyKuon-Workshop/content') -Destination $pkg -Recurse
    Write-Host "OK  Built $name with no $($removed -join ', '): $((Get-FileHash -LiteralPath (Join-Path $pkg 'MedicineCraftingbyKuon.dll')).Hash)"
    return $pkg
}
function Run-Native([string]$package,[string]$scenario) {
    & pwsh -NoProfile -File (Join-Path $PSScriptRoot 'ManagedSlotProbe.ps1') -GameRoot $game -ModFolder $package -PrivateRoot $work -Scenario $scenario @args
    if($LASTEXITCODE){throw "Managed host $scenario failed on $package"}
}
function Run-Nodes([string]$mode,[string]$file,[string]$package,[bool]$withSaves) {
    & pwsh -NoProfile -File (Join-Path $PSScriptRoot 'SlotRoundTrip.ps1') -GameRoot $game -ModFolder $package -SlotCopy $file -Scenario $mode -WithMigration:$withSaves
    if($LASTEXITCODE){throw "Inventory mechanic and cross-reference assertions failed for $mode"}
}
try {
    $candidate=Join-Path $work 'candidate'
    Copy-Item -LiteralPath (Resolve-Path $ModFolder).Path -Destination $candidate -Recurse
    $dll=Join-Path $candidate 'MedicineCraftingbyKuon.dll'
    Write-Output "Candidate $((Get-FileHash -LiteralPath $dll).Hash); original slot $originalHash"
    $variants=[ordered]@{
        noSaves=(Build-Retired 's' @('LegacySaves'))
        noConfig=(Build-Retired 'c' @('LegacyConfig'))
        neither=(Build-Retired 'sc' @('LegacySaves','LegacyConfig'))
    }
    $private=Join-Path $work 'save_1.es3'
    Copy-Item -LiteralPath $slot -Destination $private
    Run-Native $candidate Historical
    $canonical=Join-Path $work 'historical-canonical.es3'
    Copy-Item -LiteralPath $private -Destination $canonical
    Run-Native $candidate Historical -SaveNextGuideCover Vanilla
    Run-Native $candidate Historical -ExpectedGuideCover Vanilla -SaveNextGuideCover Foreign
    Run-Native $candidate Historical -ExpectedGuideCover Foreign
    foreach($package in $variants.Values) {
        Copy-Item -LiteralPath $canonical -Destination $private -Force
        Run-Native $package Historical
    }
    Copy-Item -LiteralPath $slot -Destination $private -Force
    Run-Native $candidate WithoutGuideSeed
    Run-Native $candidate Historical
    Run-Native $candidate Historical
    Run-Native $variants.neither Historical
    Run-Native $published ClaimSeed
    Run-Native $published PublishedCold
    Run-Native $candidate MigratedCold
    foreach($package in $variants.Values) { Run-Native $package MigratedCold }
    foreach($package in @($candidate)+@($variants.Values)) {
        Run-Native $package NormalWrite
        Run-Native $package NormalRead
        Run-Native $package CurrentWrite
        Run-Native $package CurrentRead
    }
    $nodes=Join-Path $work 'old-nodes.es3'
    Copy-Item -LiteralPath $slot -Destination $nodes
    Run-Nodes Historical $nodes $candidate $true
    Run-Nodes Migrated $nodes $variants.neither $false
    foreach($mode in 'Current','Vanilla') {
        Run-Nodes $mode (Join-Path $work ("candidate-"+$mode+".es3")) $candidate $true
        Run-Nodes $mode (Join-Path $work ("retired-"+$mode+".es3")) $variants.neither $false
    }
    foreach($suite in 'StartupAndSprites','CertificationDisplayAndDose','WaterQuality') {
        $result=@(& pwsh -NoProfile -File (Join-Path $PSScriptRoot "$suite.ps1") -GameRoot $game -ModFolder $variants.neither 2>&1)
        if($LASTEXITCODE){throw ($result -join [Environment]::NewLine)}
        Write-Output "OK  $suite passed on the package without either compatibility module"
    }
    foreach($package in $variants.noConfig,$variants.neither) {
        & pwsh -NoProfile -File (Join-Path $PSScriptRoot 'WaterQuality.ps1') -GameRoot $game -ModFolder $package -Audit Config
        if($LASTEXITCODE){throw 'Canonical animation config failed a cold restart after physical legacy-config retirement'}
    }
    Run-Native $candidate NormalWrite -WithRetiredBottle
    Run-Native $candidate NormalRead -WithRetiredBottle
    Run-Native $variants.neither NormalRead -WithRetiredBottle
} finally {
    $after=(Get-FileHash -LiteralPath $slot).Hash
    Write-Output "Original slot before=$originalHash after=$after"
    $actual=[IO.DirectoryInfo]::new([IO.Path]::GetFullPath($work))
    if($actual.Parent.FullName -eq [IO.Path]::TrimEndingDirectorySeparator([IO.Path]::GetTempPath()) -and $actual.Name.StartsWith('medicine-retirement-')){
        Remove-Item -LiteralPath $actual.FullName -Recurse -Force
    }
    if ($originalHash -ne $after){throw 'Original historical slot changed'}
}
