# Loaded by the game integration harness when the candidate includes the 2026 save adapter.
# Tag slots excerpted from the November 28 pre-load ES3 backup, decoded by the native save node.
$savedNodes = Get-Content (Join-Path $PSScriptRoot 'November28SaveNodes.json') -Raw | ConvertFrom-Json -AsHashtable
$fixtureDirectories=[Collections.Generic.List[object]]::new()
function Released-Injector {
    $directory=[Runtime.Serialization.FormatterServices]::GetUninitializedObject([ModItemDirectory])
    $fixtureDirectories.Add($directory)
    $factories=[Collections.Generic.Dictionary[string,Func[GameItem]]]::new()
    [ModItemDirectory].GetProperty('factoryDictionary',$inst).SetValue($directory,$factories)
    $null=$mod.GetType('MedicineCraftingbyKuon.ItemFactories').GetMethod('Register',$static).Invoke($null,@($directory))
    $factories['large_purple_injector']=[Func[GameItem]]{ Item 'large_purple_injector' }
    $all=[DirectoryMaster].GetProperty('directories',$static).GetValue($null)
    $prior=$all[[GameItem]]
    try {
        $all[[GameItem]]=[Collections.Generic.List[object]]::new()
        $all[[GameItem]].Add($directory)
        return $directory.Create('PE_immunivax')
    } finally {
        if ($null -ne $prior) { $all[[GameItem]]=$prior } else { $null=$all.Remove([GameItem]) }
    }
}
foreach ($saved in $savedNodes) {
    $node = [SaveItemNode]::new()
    $keys = [Collections.Generic.List[string]]::new()
    $values = [Collections.Generic.List[TagState]]::new()
    for ($i = 0; $i -lt $saved._keys.Count; $i++) {
        $keys.Add($saved._keys[$i])
        $tag = [Runtime.Serialization.FormatterServices]::GetUninitializedObject([TagState])
        foreach ($pair in $saved._values[$i].GetEnumerator()) {
            $field = [TagState].GetField($pair.Key,$inst)
            $field.SetValue($tag,[Convert]::ChangeType($pair.Value,$field.FieldType))
        }
        $values.Add($tag)
    }
    [SaveItemNode].GetField('_keys',$inst).SetValue($node,$keys)
    [SaveItemNode].GetField('_values',$inst).SetValue($node,$values)
    $node.OnAfterDeserialize()
    $restored = if($saved.identifier -ceq 'PE_immunivax'){Released-Injector}else{Item $saved.identifier}
    # DecodeNodesInternal restores each view from its own clone before any late projection.
    $restored.state = $node.itemState.Clone()
    $restored.modifiedState = $node.itemState.Clone()
    $data = $restored.state
    if ($saved.identifier -eq 'PE_network_registration_chip') {
        Check ($data.GetTag('PE_REGISTRATION_CHARGES').GetLong() -eq 8 -and $data.GetTag('PE_REGISTRATION_PROGRESS').GetInt() -eq 50) 'November 28 chip retains eight charges and fifty points'
    } elseif ($saved.identifier -eq 'PE_pharma_certifier_2026_11_07') {
        Check ($certifierAdapter.GetMethod('Stock',$static).Invoke($null,@($restored,'carmicheal')) -eq 10 -and
            $certifierAdapter.GetMethod('Stock',$static).Invoke($null,@($restored,'pastel')) -eq 210) 'November 28 machine restores both issuer stocks'
    } else {
        $lateMedicine.Invoke($null,@($restored))
        Check ((CallBrand 'Status' @($restored)).ToString() -ceq 'Correct' -and
            (CallBrand 'Original' @($restored)) -eq ($saved.identifier -ne 'PE_immunivax') -and
            (CallBrand 'CanExtract' @($restored)) -eq ($saved.identifier -eq 'black_injector')) "November 28 credentials, source and extraction flag for $($saved.identifier)"
        foreach ($key in $keys | Where-Object { $_.StartsWith('CURRENT_PART_') }) {
            Check ($restored.GetTagReadonly($key).GetInt() -eq $saved._values[$keys.IndexOf($key)].valueInt) "November 28 liquid quantity $key"
        }
    }
}
$legacyBlack=Item 'black_injector'
$legacyBlack.SetGameItemType('NARCOTIC')
$lateMedicine.Invoke($null,@($legacyBlack))
Check ($legacyBlack.IsGameItemType('NARCOTIC') -and $legacyBlack.IsTag('NARCOTIC')) 'An isolated black injector retains its independent NARCOTIC classification'

$oldDose = Released-Injector
$null = $oldDose.EnableTag('CHEMICAL_PRODUCT_TAG')
Set-Purity $oldDose 45
$lateMedicine.Invoke($null,@($oldDose))
$lateMedicine.Invoke($null,@($oldDose))
Check ($oldDose.identifier -ceq 'large_purple_injector' -and
    $oldDose.GetTagReadonly('CURRENT_PART_PE_IMMUNIVAX').GetInt() -eq 1800 -and
    $oldDose.GetTagReadonly('CURRENT_PART_STARCH').GetInt() -eq 2200) 'Old Immunivax with missing composition keeps its saved 45% dose'

$previousShop=$shopInstance.GetValue($null)
$logField=$entry.GetType().GetField('log',$static)
$previousLog=$logField.GetValue($null)
$shopInstance.SetValue($null,$shop)
try {
    $corrupt = Item 'pink_injector'
    $corrupt.uniqueId = 890
    CallItemAdapter 'Set' @($corrupt,'ACTIVATE_INGREDIENT_TAG','dream_cap_extract')
    $null=$corrupt.ModifyTag('CURRENT_PART_DREAM_CAP_EXTRACT',[Action[TagState]]{param($t) $null=$t.Enable().SetInt(1)},$true)
    $null=$corrupt.ModifyTag('CURRENT_PART_PE_OXYMO',[Action[TagState]]{param($t) $null=$t.Enable().SetInt([int]::MaxValue)})
    $hirelingDoses.Add($corrupt)
    $entry.GetType().GetField('log',$static).SetValue($null,[ModLog]::new($package.Manifest))
    $neighbor=Item 'salve'
    $neighbor.uniqueId=891
    $null=$neighbor.EnableTag('CHEM_ITEM_TAG')
    [ChemicalHelper]::SetChemContentUL($neighbor,'pe_salve',5000)
    $hirelingDoses.Add($neighbor)
    $restoreStore.Invoke($null,@())
    $restoreStore.Invoke($null,@())
    $session=$mod.GetType('MedicineCraftingbyKuon.SessionItems')
    $session.GetMethod('FinishGrades',$static).Invoke($null,@())
    $session.GetMethod('RefreshLanguage',$static).Invoke($null,@($shop))
    Check ($corrupt.GetTagReadonly('ACTIVATE_INGREDIENT_TAG').GetString() -ceq 'dream_cap_extract' -and
        $corrupt.GetTagReadonly('CURRENT_PART_DREAM_CAP_EXTRACT').GetInt() -eq 1 -and
        $corrupt.GetTagReadonly('CURRENT_PART_PE_OXYMO').GetInt() -eq [int]::MaxValue -and
        !$corrupt.IsTag('CHEMICAL_PRODUCT_PURITY_TAG') -and $corrupt.itemFeatures.Count -eq 0) 'Unreadable historical pink dose survives repeated restoration, deferred grading and language changes'
    Check ([ChemicalProductHelper]::GetPurity($neighbor) -eq 100 -and
        $null -ne [ChemicalProductHelper]::GetChemicalFeature($neighbor)) 'A damaged historical dose does not block its healthy neighbor'
} finally {
    $shopInstance.SetValue($null,$previousShop)
    $logField.SetValue($null,$previousLog)
}
& (Join-Path $PSScriptRoot 'CheckSlotReceipts.ps1')
