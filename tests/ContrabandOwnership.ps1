#requires -Version 7.0
param([Parameter(Mandatory)][string]$GameRoot,[Parameter(Mandatory)][string]$ModFolder,
    [ValidateSet('Run','Write','Read')][string]$Phase='Run',[string]$StateFile)
$ErrorActionPreference = 'Stop'
if ($Phase -eq 'Run') {
    $file = [IO.Path]::GetTempFileName()
    try {
        foreach ($step in 'Write','Read') {
            & pwsh -NoProfile -File $PSCommandPath -GameRoot $GameRoot -ModFolder $ModFolder -Phase $step -StateFile $file
            if ($LASTEXITCODE) { throw "Ownership probe failed in phase $step" }
        }
    } finally { Remove-Item -LiteralPath $file }
    return
}
. (Join-Path $PSScriptRoot 'ItemHarness.ps1') -GameRoot $GameRoot -ModFolder $ModFolder -SaveRoundTrip
$mod.GetType('MedicineCraftingbyKuon.Entry').GetField('Enabled',$static).SetValue($null,$true)
$record='PE_PHARMA_CONTRABAND_PROJECTION_V1'
$probe=$mod.GetType('MedicineCraftingbyKuon.CertificationContraband',$true)
function Rank($item) { return [ContrabandHelper]::GetContrabandLevelInInt($item) }
function Certify($item) { CallBrand Stamp @($item,'pastel',$true,$true) }
function Fresh([int]$prior) {
    $item=Item 'black_injector' 2
    $item.name='dose'
    if ($prior) { [ContrabandHelper]::InitContrabandItem($item,$prior) }
    $null=CallBrand MarkOutput @($item)
    return $item
}
function ForeignFeature($item) {
    $feature=[ItemFeature]::new('contrabandMarkUp')
    $feature.identifier='external-convention'
    $feature.SetPublicDisplay('external') | Out-Null
    $item.itemFeatures.Add($feature)
    return $feature
}
if ($Phase -eq 'Write') {
    $none=Fresh 0
    $low=Fresh 1
    $equal=Fresh 3
    $high=Fresh 4
    Check ((Rank $none) -eq 3 -and (Rank $low) -eq 3 -and (Rank $equal) -eq 3 -and (Rank $high) -eq 4) 'Pending rank is at least three; external critical remains critical'
    Check (!$equal.state.dict.ContainsKey($record) -and !$high.state.dict.ContainsKey($record)) 'Equal and stronger independent restrictions are never claimed'
    Check (!(CallStacking CanStack @($none,$low)) -and !(CallStacking CanStack @($none,$equal))) 'Equal visible doses with different future legal restrictions cannot merge'
    $foreign=ForeignFeature $low
    $tag=$low.state.dict[$record]
    CallBrand Restore @($low)
    Check ([object]::ReferenceEquals($tag,$low.state.dict[$record])) 'Repeated projection keeps the original lower-rank record'
    $part=Item 'black_injector' 1
    CallStacking Split @($low,$part)
    Check ((Rank $part) -eq 3 -and $part.state.IsTag($record) -and ![object]::ReferenceEquals($part.state.dict[$record],$tag)) 'Split carries independent copies of restriction and owner record'
    Certify $part
    Check ((Rank $part) -eq 1 -and (Rank $low) -eq 3) 'Certification of a split child restores only its external rank'
    $undo=CallBrand Checkpoint @($low)
    Certify $low
    Check ((Rank $low) -eq 1 -and !$low.state.dict.ContainsKey($record) -and $low.itemFeatures.Contains($foreign)) 'Certification leaves previous low rank and the external pricing feature intact'
    $undo.Invoke()
    Check ((Rank $low) -eq 3 -and $low.state.IsTag($record) -and $low.itemFeatures.Contains($foreign)) 'Machine rollback restores the pending legal state, its record and the external feature'
    [ContrabandHelper]::InitContrabandItem($none,4)
    Certify $none
    Check ((Rank $none) -eq 4 -and !$none.state.dict.ContainsKey($record)) 'A later stronger external rank survives certification'
    $legacy=Fresh 0
    $legacy.state.dict.Remove($record) | Out-Null
    $legacy.modifiedState.dict.Remove($record) | Out-Null
    CallBrand Restore @($legacy)
    Certify $legacy
    Check ((Rank $legacy) -eq 3) 'An unmarked historical pending injector has ambiguous ownership and keeps its legal restriction'
    foreach ($partialRank in 0,4) {
        $partial=Item 'black_injector'
        $partial.SetGameItemType('CONTRABAND')
        if ($partialRank) {
            $null=$partial.ModifyTag('CONTRABAND_LEVEL',[Action[TagState]]{param($tag) $null=$tag.Enable().SetString('CONTRABAND_LEVEL_CRITICAL').SetInt(40)})
        }
        Check (![ContrabandHelper]::IsContraband($partial)) 'A type-only or level-only fixture initially lacks the native enforcement flag'
        CallBrand MarkOutput @($partial)
        $expected=[Math]::Max(3,$partialRank)
        Check ((Rank $partial) -eq $expected -and !$partial.state.dict.ContainsKey($record)) "Partial external state enforces the minimum rank without claiming ownership ($partialRank)"
        Certify $partial
        Check ((Rank $partial) -eq $expected) 'Certification preserves repaired external restrictions of ambiguous provenance'
        if ($partialRank) { Check ($partial.GetTagReadonly('CONTRABAND_LEVEL').GetInt() -eq 40) 'Repair keeps the integer payload of a stronger external restriction' }
    }
    foreach ($r in 2,4) {
        $loose=Item 'unlicensed_phagimycin_pill'
        [ContrabandHelper]::InitContrabandItem($loose,$r)
        CallBrand Restore @($loose)
        $external=ForeignFeature $loose
        CallBrand Stamp @($loose,'carmicheal',$false,$false)
        $expected=if ($r -eq 2) {0} else {4}
        Check ($loose.identifier -ceq 'phagimycin_pill' -and (Rank $loose) -eq $expected -and $loose.itemFeatures.Contains($external)) "Loose-pill conversion recognizes native medium and preserves a foreign higher rank ($r)"
    }
    # Marshal the native SaveItemNode key/value payload. A second process rebuilds it with OnAfterDeserialize.
    $node=[SaveItemNode]::new()
    $node.itemState=$low.state
    $node.OnBeforeSerialize()
    $keys=[SaveItemNode].GetField('_keys',$inst).GetValue($node)
    $values=[SaveItemNode].GetField('_values',$inst).GetValue($node)
    $fields=[TagState].GetFields($inst)
    $payload=@(for($i=0;$i -lt $keys.Count;$i++) {
        $row=[ordered]@{key=$keys[$i];fields=[ordered]@{}}
        foreach($f in $fields) {$row.fields[$f.Name]=$f.GetValue($values[$i])}
        $row
    })
    @{types=$low.itemTypes;tags=$payload} | ConvertTo-Json -Depth 8 | Set-Content -LiteralPath $StateFile
    Check ($keys.Contains($record)) 'Native save serialization includes the optional owner record while pending'
} else {
    $data=Get-Content -LiteralPath $StateFile -Raw | ConvertFrom-Json -AsHashtable
    $node=[SaveItemNode]::new()
    $keys=[SaveItemNode].GetField('_keys',$inst).GetValue($node)
    $values=[SaveItemNode].GetField('_values',$inst).GetValue($node)
    foreach ($row in $data.tags) {
        $keys.Add($row.key)
        $tag=[Runtime.Serialization.FormatterServices]::GetUninitializedObject([TagState])
        foreach($f in [TagState].GetFields($inst)) {
            $value=[Management.Automation.LanguagePrimitives]::ConvertTo($row.fields[$f.Name],$f.FieldType)
            $f.SetValue($tag,$value)
        }
        $values.Add($tag)
    }
    $node.OnAfterDeserialize()
    $item=Item 'black_injector'
    $item.state=$node.itemState
    $item.itemTypes.Clear()
    foreach($type in $data.types) {$item.itemTypes.Add($type)}
    $item.ValidateShapeState()
    CallBrand Restore @($item)
    Check ((Rank $item) -eq 3 -and $item.state.IsTag($record)) 'A fresh process restores the pending legal state from native saved tags'
    Certify $item
    $node.itemState=$item.state
    $node.OnBeforeSerialize()
    Check ((Rank $item) -eq 1 -and !$keys.Contains($record)) 'Post-restart certification restores the outside low rank and omits the spent marker from native save data'
}
