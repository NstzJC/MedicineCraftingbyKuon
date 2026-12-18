# Run inside a fresh process so the in-memory game assembly uses the existing localization and scene stand-ins.
param([string]$GameRoot, [string]$ModFolder)
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'ItemHarness.ps1') -GameRoot $GameRoot -ModFolder $ModFolder
$id = 'MedicineCraftingbyKuon'
$mod.GetType("$id.Entry").GetField('Enabled',$static).SetValue($null,$true)
$mod.GetType("$id.ChemistryRegistry").GetMethod('PrepareDoseIngredients',$static).Invoke($null,@())
$store = [PlayerStore]::Instance
$store.networkUpgrade = [Collections.Generic.Dictionary[string,NetworkUpgrade]]::new()
$mod.GetType("$id.ChemistUpgrades").GetMethod('RegisterUpgrades',$static).Invoke($null,@())
$tierIV = $store.networkUpgrade['PE_RETIRED_CHEMIST_IV']
$tierIV.state = 2
$parts = 'CURRENT_PART_FANTA','CURRENT_PART_PE_IMMUNIVAX','CURRENT_PART_MICROBE','CURRENT_PART_NIGHTMARE_EXTRACT','CURRENT_PART_SYNAPREST'
$bottle = Item 'mini_bottle'
$null = $bottle.EnableTag('LIQUID_CONTAINER_TAG')
$prefix = $mod.GetType("$id.SynaprestReaction").GetMethod('Prefix',$static)
function Check-Reaction([int[]]$start, [int[]]$expected, [bool]$reacted, [string]$message) {
    for ($i=0; $i -lt $parts.Count; $i++) {
        $null = $bottle.state.GetTag($parts[$i]).Enable().SetInt($start[$i])
    }
    $null = $bottle.state.GetTag('CURRENT_PART_WATER').Enable().SetInt(250)
    $bottle.ValidateShapeState()
    $reactionArgs = [object[]]@($bottle,$false)
    for ($tick = 0; $tick -lt 10; $tick++) { $prefix.Invoke($null,$reactionArgs) }
    $actual = foreach ($part in $parts) { $bottle.state.GetTag($part).GetInt() }
    Check ($reactionArgs[1] -eq $reacted -and ($actual -join ',') -ceq ($expected -join ',') -and
        $bottle.state.GetTag('CURRENT_PART_WATER').GetInt() -eq 250) $message
}
Check-Reaction @(1000,1000,1000,1000,0) @(0,0,0,0,2000) $true 'One millilitre of each reagent makes two millilitres of Synaprest'
Check-Reaction @(3000,2500,4000,2000,250) @(1000,500,2000,0,4250) $true 'Multiple doses preserve surplus reagents, existing product and unrelated liquid'
Check-Reaction @(1000,1000,0,1000,4000) @(1000,1000,0,1000,4000) $false 'A missing reagent leaves the bottle untouched'
$tierIV.state = 0
Check-Reaction @(1000,1000,1000,1000,0) @(0,0,0,0,2000) $true 'Synaprest reacts before the tier IV handbook page'
