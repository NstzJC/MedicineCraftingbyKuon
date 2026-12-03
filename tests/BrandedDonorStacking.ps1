#requires -Version 7.0
param([Parameter(Mandatory)][string]$GameRoot, [Parameter(Mandatory)][string]$ModFolder,
    [ValidateSet('Run','Write','Read')][string]$Phase='Run', [string]$StateFile)
$ErrorActionPreference='Stop'
if ($Phase -eq 'Run') {
    $file=[IO.Path]::GetTempFileName()
    try {
        foreach ($step in 'Write','Read') {
            & pwsh -NoProfile -File $PSCommandPath -GameRoot $GameRoot -ModFolder $ModFolder -Phase $step -StateFile $file
            if ($LASTEXITCODE) { throw "Branded donor test failed during $step" }
        }
    } finally { Remove-Item -LiteralPath $file }
    return
}
. (Join-Path $PSScriptRoot 'ItemHarness.ps1') -GameRoot $GameRoot -ModFolder $ModFolder -SaveRoundTrip
$null=[Reflection.Assembly]::LoadFrom((Join-Path $m '0Harmony.dll'))
$entry=$mod.GetType('MedicineCraftingbyKuon.Entry').GetField('Enabled',$static)
$entry.SetValue($null,$true)
$mark='PE_PHARMA_EXTRACTED_V2'
$donor=$mod.GetType('MedicineCraftingbyKuon.IsotopeDonors',$true).GetMethod('Company',$static)

# Use the two shipping postfixes on the real aggregate and split operations. Only the
# renderer and the directory's scanner factory are stand-ins in this headless fixture.
foreach ($pair in @(@('MayStack','CertificateStackProtection'),@('GetSplitItem','SplitMedicineBatch'))) {
    $hook=$mod.GetType('MedicineCraftingbyKuon.'+$pair[1]).GetMethod('Postfix',$static)
    $info=[HarmonyLib.PatchInfo]::new()
    $null=$info.GetType().GetMethod('AddPostfixes',$inst).Invoke($info,@('tests.branded-donors',[HarmonyLib.HarmonyMethod[]]@([HarmonyLib.HarmonyMethod]::new($hook))))
    $null=[HarmonyLib.Harmony].Assembly.GetType('HarmonyLib.PatchFunctions').GetMethod('UpdateWrapper',$static).Invoke($null,@([GameItem].GetMethod($pair[0],$inst),$info))
}
function Scanner([int]$quantity) {
    $item=Item 'chem_scanner' $quantity
    $null=$item.ModifyTag('manufacturer',[Action[TagState]]{param($tag) $null=$tag.Enable().SetString('carmicheal')})
    $item.unitValue=23
    $item.mayStackItemFunc={param($a,$b) $true}
    return $item
}
$directory=[Runtime.Serialization.FormatterServices]::GetUninitializedObject([ModItemDirectory])
$factories=[Collections.Generic.Dictionary[string,Func[GameItem]]]::new()
$factories.Add('chem_scanner',[Func[GameItem]]{ Scanner 1 })
[ModItemDirectory].GetProperty('factoryDictionary',$inst).SetValue($directory,$factories)
$directories=[DirectoryMaster].GetProperty('directories',$static).GetValue($null)
$directories[[GameItem]]=[Collections.Generic.List[object]]::new()
$directories[[GameItem]].Add($directory)
[OverlayHandler]::current=[Runtime.Serialization.FormatterServices]::GetUninitializedObject([OverlayHandler])

if ($Phase -eq 'Write') {
    $stack=Scanner 3
    $fresh=Scanner 2
    Check ($donor.Invoke($null,@($fresh)) -ceq 'carmicheal') 'Eligible branded spectrometers have a donor company before extraction'
    Check ($stack.MayStack($fresh)) 'Native permission stands for two unextracted scanner stacks'
    $null=$stack.EnableTag($mark)
    Check (!$stack.MayStack($fresh) -and !$fresh.MayStack($stack)) 'Native MayStack rejects mixing extracted and fresh scanners in either direction'
    $entry.SetValue($null,$false)
    Check ($stack.MayStack($fresh)) 'Disabled MOD leaves the native stack decision unchanged'
    $reference=Scanner 2
    $null=$reference.EnableTag('FOREIGN_PARENT_TRAIT')
    $reference.unitValue=75
    $nativeChild=$reference.GetSplitItem(1)
    $entry.SetValue($null,$true)
    $null=$stack.EnableTag('FOREIGN_PARENT_TRAIT')
    $stack.unitValue=75
    $child=$stack.GetSplitItem(1)
    Check ($stack.unitCount -eq 2 -and $child.unitCount -eq 1 -and $stack.IsTag($mark) -and $child.IsTag($mark)) 'Native splitting conserves units and marks both portions as spent'
    Check ($null -eq $donor.Invoke($null,@($stack)) -and $null -eq $donor.Invoke($null,@($child))) 'Both portions stay ineligible for extraction'
    Check (![object]::ReferenceEquals($stack.state.dict[$mark],$child.state.dict[$mark])) 'The saved markers on split scanners are independently mutable'
    Check ($child.IsTag('FOREIGN_PARENT_TRAIT') -eq $nativeChild.IsTag('FOREIGN_PARENT_TRAIT') -and $child.unitValue -eq $nativeChild.unitValue -and !$child.state.IsTag('PE_PHARMA_ORIGIN_V2')) 'Nonmedicine children retain native price and unrelated traits without acquiring medicine credentials'
    Check ($stack.MayStack($child)) 'Spent portions can merge when the host allows it'
    $child.mayStackItemFunc={param($a,$b) $false}
    Check (!$stack.MayStack($child)) 'A native veto survives even for two spent stacks'
    $plain=$fresh.GetSplitItem(1)
    Check (!$plain.state.dict.ContainsKey($mark) -and !$fresh.state.dict.ContainsKey($mark)) 'Ordinary splits leave both formerly unmarked inventories unmarked'

    $guards=$mod.GetType('MedicineCraftingbyKuon.StorePatches')
    $guards.GetProperty('SplitFailed',$static).SetValue($null,$true)
    $limit=$mod.GetType('MedicineCraftingbyKuon.InventoryTransferGuard').GetMethod('Limit',$static)
    $slot=[Runtime.Serialization.FormatterServices]::GetUninitializedObject([SlotMarker])
    $slot.item=$stack
    Check ($limit.Invoke($null,@(1,$slot)) -eq 0 -and $limit.Invoke($null,@(2,$slot)) -eq 2) 'Split-hook failure protects spent partial splits and permits whole stack moves'
    $fresh.unitCount=3
    $slot.item=$fresh
    Check ($limit.Invoke($null,@(1,$slot)) -eq 1) 'An unmarked nonmedicine can still split during a split-hook failure'

    # Serialize the host's actual key/value payload, including all tags, into this
    # temporary test file. Read reconstructs it in a fresh process via OnAfterDeserialize.
    $payload=foreach ($part in $stack,$child,$plain) {
        $node=[SaveItemNode]::new()
        $node.itemState=$part.state
        $node.OnBeforeSerialize()
        $keys=[SaveItemNode].GetField('_keys',$inst).GetValue($node)
        $values=[SaveItemNode].GetField('_values',$inst).GetValue($node)
        $rows=for($i=0;$i -lt $keys.Count;$i++) {
            $fields=[ordered]@{}
            foreach ($field in [TagState].GetFields($inst)) { $fields[$field.Name]=$field.GetValue($values[$i]) }
            @{key=$keys[$i];fields=$fields}
        }
        @{quantity=$part.unitCount;tags=@($rows)}
    }
    ConvertTo-Json -InputObject @($payload) -Depth 8 | Set-Content -LiteralPath $StateFile
} else {
    $restored=foreach ($data in (Get-Content -Raw -LiteralPath $StateFile | ConvertFrom-Json -AsHashtable)) {
        $node=[SaveItemNode]::new()
        $keys=[SaveItemNode].GetField('_keys',$inst).GetValue($node)
        $values=[SaveItemNode].GetField('_values',$inst).GetValue($node)
        foreach ($row in $data.tags) {
            $tag=[Runtime.Serialization.FormatterServices]::GetUninitializedObject([TagState])
            foreach ($field in [TagState].GetFields($inst)) {
                $field.SetValue($tag,[Management.Automation.LanguagePrimitives]::ConvertTo($row.fields[$field.Name],$field.FieldType))
            }
            $keys.Add($row.key)
            $values.Add($tag)
        }
        $node.OnAfterDeserialize()
        $item=Scanner $data.quantity
        $item.state=$node.itemState
        $item.ValidateShapeState()
        $item
    }
    $a,$b,$fresh=$restored
    Check ($a.IsTag($mark) -and $b.IsTag($mark) -and !$fresh.IsTag($mark) -and $a.unitCount+$b.unitCount -eq 3) 'Restart retains both spent portions and the unspent control'
    Check ($null -eq $donor.Invoke($null,@($a.PSObject.BaseObject)) -and $null -eq $donor.Invoke($null,@($b.PSObject.BaseObject)) -and $donor.Invoke($null,@($fresh.PSObject.BaseObject)) -ceq 'carmicheal') 'Only the unspent control retains a donor company after reload'
    Check ($a.MayStack($b) -and !$a.MayStack($fresh) -and !$fresh.MayStack($b)) 'Restored scanner stacks still obey the native stack check'
}
