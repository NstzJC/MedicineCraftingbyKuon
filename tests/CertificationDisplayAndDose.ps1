#requires -Version 7.0
# Simulate owned game items in a fresh process, without rendering their inventory sprites.
param([string]$ModFolder, [string]$GameRoot = $env:PROBABLY_STOLEN_DIR)
$ErrorActionPreference = 'Stop'
if (!$GameRoot) { throw 'Set PROBABLY_STOLEN_DIR or pass -GameRoot with the game installation directory.' }
if (!$ModFolder) { $ModFolder = Join-Path $PSScriptRoot '../src/bin/MedicineCraftingbyKuon' }
. (Join-Path $PSScriptRoot 'ItemHarness.ps1') -GameRoot $GameRoot -ModFolder $ModFolder -SaveRoundTrip
function HeaderLabel($item) {
    $builder = [RichTextBuilder]::new(120)
    $null = $medicineTooltip.Invoke($null,@($builder,$item))
    $lines = @([RichTextBuilder].GetField('slices',$inst).GetValue($builder) | ForEach-Object text | Where-Object { $_ })
    if (!$lines.Count) { return '' }
    if ($lines.Count -ne 3 -or $lines[0] -cnotlike '当前认证状态：*' -or
        $lines[1] -cnotlike '来源：*' -or $lines[2] -cnotlike '*标志性同位素') {
        throw "Unexpected certification rows: $lines"
    }
    return $lines[0].Substring('当前认证状态：'.Length)
}
function Display($drug,$label,$origin,$issuer) {
    $public = if ($issuer) { '已认证' } else { '未认证' }
    $labels = @($drug.itemFeatures | Where-Object {
        !$_.GetPublicHidden() -and $_.GetBaseCurrentDisplay() -in '已认证','未认证'
    })
    Check ($labels.Count -eq 1 -and $labels[0].GetBaseCurrentDisplay() -ceq $public) "One native public label: $public"
    Check ((HeaderLabel $drug) -ceq $label) "Certification label $label"
    Check ((CallBrand 'Original' @($drug)) -eq ($origin -ceq '原厂')) "Origin $origin"
    Check (($drug.IsTag('manufacturer') -eq [bool]$issuer) -and (!$issuer -or $drug.GetTagReadonly('manufacturer').GetString() -ceq $issuer)) "manufacturer [$issuer]"
}
$pill=Item 'unlicensed_phagimycin_pill'
$pill.name='无证噬菌霉素片'
$pill.unitValue=5
CallBrand 'Factory' @($pill)
Check ($pill.name -ceq '无证噬菌霉素片' -and $pill.unitValue -eq 5 -and $pill.GetTagReadonly('manufacturer').GetString() -ceq 'spacer') 'Loose retail pills retain their native name, base price and manufacturer'
Check ([ContrabandHelper]::IsContraband($pill) -and $pill.itemTypes.Contains('CONTRABAND') -and $pill.GetTagReadonly('CONTRABAND_LEVEL').GetString() -ceq 'CONTRABAND_LEVEL_MID') 'Retail loose pills retain the native medium contraband status'
Check ((CallBrand 'Status' @($pill)).ToString() -ceq 'Pending' -and !(CallBrand 'CanExtract' @($pill))) 'Loose stock has no credentials and cannot supply branded isotope'
foreach ($tag in 'PE_PHARMA_BRAND_STAMP','PE_PHARMA_ISOTOPE_V2','PE_PHARMA_NETWORK_V2') {CallItemAdapter 'Set' @($pill,$tag,'carmicheal')}
CallItemAdapter 'Set' @($pill,'PE_PHARMA_ORIGIN_V2','original')
CallItemAdapter 'Set' @($pill,'PE_PHARMA_BASE_NAME','噬菌霉素片')
$pill.name='噬菌霉素片'
[ContrabandHelper]::RemoveContrabandStatus($pill)
$entry = [Activator]::CreateInstance($mod.GetType('MedicineCraftingbyKuon.Entry'))
$package = [LoadedMod]::new()
$package.Manifest = [ModManifest]::new()
$package.Manifest.ID = 'MedicineCraftingbyKuon'
$package.FolderPath = (Resolve-Path $ModFolder).Path
$package.Assembly = $mod
$package.IsEnabled = $true
[ModLoader].GetField('mods',$static).GetValue($null).Add($package)
$entry.GetType().GetField('log',$static).SetValue($null,[ModLog]::new($package.Manifest))
$entry.OnEnable()
$mod.GetType("MedicineCraftingbyKuon.ChemistryRegistry").GetMethod("EnsureChemistrySynced",$static).Invoke($null,@())
CallBrand 'Restore' @($pill)
Check ($pill.name -ceq '噬菌霉素片' -and [ContrabandHelper]::IsContraband($pill) -and !(CallBrand 'CanExtract' @($pill))) 'Loading a loose pill preserves its saved name and restores its status and extraction exclusion'
CallBrand 'Stamp' @($pill,'carmicheal',$false,$false)
Check ($pill.identifier -ceq 'phagimycin_pill' -and ![ContrabandHelper]::IsContraband($pill) -and (CallBrand 'Status' @($pill)).ToString() -ceq 'Poor' -and !(CallBrand 'CanExtract' @($pill))) 'Stamping converts the pill without granting ghost isotope or network credentials'
$crafted=Item 'unlicensed_phagimycin_pill'
$crafted.name='无证噬菌霉素片'
CallBrand 'MarkOutput' @($crafted)
Check ($crafted.name -ceq '无证噬菌霉素片' -and [ContrabandHelper]::IsContraband($crafted) -and $crafted.unitValue -eq 25) 'Crafted loose pills keep their native display name and pending production value'
function OriginLine($item) {
    $builder = [RichTextBuilder]::new(120)
    $null=$medicineTooltip.Invoke($null,@($builder,$item))
    return (([RichTextBuilder].GetField('slices',$inst).GetValue($builder) | ForEach-Object text) -like '来源：*') -join ''
}
function CheckExtractionLabel($item, [string]$label, [string]$color) {
    $builder = [RichTextBuilder]::new(120)
    $null = $medicineTooltip.Invoke($null,@($builder,$item))
    $text = @([RichTextBuilder].GetField('slices',$inst).GetValue($builder) | Where-Object { $_.text })
    $mark = @($text | Where-Object { $_.text -like '*标志性同位素' })
    Check ($mark.Count -eq 1 -and $mark[0].text -ceq $label -and $mark[0].color.ToString() -ceq $color -and
        $text[[array]::IndexOf($text,$mark[0])-1].text -like '来源：*') "$($item.identifier) shows $label ($color) next to its origin"
}
$nativeDose = Item 'large_purple_injector'
CallBrand 'Restore' @($nativeDose)
CheckExtractionLabel $nativeDose '未提取标志性同位素' 'LightGreen'
CheckExtractionLabel $crafted '不可提取标志性同位素' 'LightGray'
Check ((OriginLine $nativeDose) -ceq '来源：原厂' -and (CallBrand 'CanExtract' @($nativeDose))) 'Native genuine Immunivax is factory-made and supplies isotope'
Check ((OriginLine $crafted) -ceq '来源：非原厂' -and (OriginLine $pill) -ceq '来源：非原厂') 'Crafted and circulated medicine show the same non-factory origin even after stamping'
$recalled = [InsInjectorHelper]::RECALLED_PREFIX[0].ToString() + '1234'
foreach ($case in @(@('ISSUE_LABEL',''),@('ISSUE_COLOR',''),@('ISSUE_SERIAL',''),@('ISSUE_SERIAL','9999999'),@('ISSUE_SERIAL',($recalled+'0')))) {
    $dose = Item 'large_purple_injector'
    CallBrand 'Factory' @($dose)
    $null = $dose.EnableTag($case[0])
    CallItemAdapter 'Set' @($dose,'INJECTOR_SERIAL',$case[1])
    CallBrand 'Restore' @($dose)
    Check ((OriginLine $dose) -ceq '来源：非原厂' -and !(CallBrand 'CanExtract' @($dose))) "Saved counterfeit Immunivax with $($case[0]) / '$($case[1])' is non-factory"
    CallBrand 'Stamp' @($dose,'carmicheal',$true,$true)
    Check ((OriginLine $dose) -ceq '来源：非原厂') 'Completing certification keeps counterfeit provenance'
}
foreach ($issue in 'ISSUE_INDICATOR','ISSUE_BODY','ISSUE_SERIAL') {
    $dose = Item 'large_purple_injector'
    $null = $dose.EnableTag($issue)
    CallItemAdapter 'Set' @($dose,'INJECTOR_SERIAL',$recalled)
    CallBrand 'Restore' @($dose)
    Check ((OriginLine $dose) -ceq '来源：原厂') "Expired, damaged or recalled originals retain their provenance ($issue)"
}
$hook = $mod.GetType('MedicineCraftingbyKuon.CounterfeitImmunivaxOrigin').GetMethod('Postfix',$static)
$null = $nativeDose.EnableTag('ISSUE_COLOR')
$hook.Invoke($null,@($nativeDose))
Check ((OriginLine $nativeDose) -ceq '来源：非原厂' -and !(CallBrand 'CanExtract' @($nativeDose))) 'The native counterfeit initializer records non-factory origin after base-item creation'
CheckExtractionLabel $nativeDose '不可提取标志性同位素' 'LightGray'
$immunivax = $mod.GetType('MedicineCraftingbyKuon.Immunivax')
$nativeFactoryHook = $immunivax.GetMethod('Postfix',$static)
$scanFilter = [MedsItemDirectory].GetNestedType('<>c',$inst).GetMethod('<ChemScanner>b__25_2',$inst)
$scanHandler = [MedsItemDirectory].GetNestedType('<>c',$inst).GetField('<>9',$static).GetValue($null)
$lateMedicine = $mod.GetType('MedicineCraftingbyKuon.SessionItems').GetMethod('ReprojectItem',$static)
$medicalBuyer = [StoreClient]::new()
$medicalBuyer.clientBuyingTagList.Add('MEDICAL')
foreach ($counterfeit in $false,$true) {
    $npc=Item 'large_purple_injector'
    $null=$npc.EnableTag('INS_INJECTOR_TAG')
    CallItemAdapter 'Set' @($npc,'INJECTOR_SERIAL','1234567')
    if ($counterfeit) { $null=$npc.EnableTag('ISSUE_LABEL') }
    $activate=[Action[GameItem,GameInventory,SlotMarker]]{param($i,$slot,$marker)}
    $npc.onActivateSlotItemFunc=$activate
    $nativeFactoryHook.Invoke($null,@($npc))
    Check ($scanFilter.Invoke($scanHandler,@($null,$npc)) -and $npc.IsTag('CHEM_ITEM_TAG') -and $npc.IsTag('CHEMICAL_PRODUCT_TAG') -and
        $npc.GetTagReadonly('ACTIVATE_INGREDIENT_TAG').GetString() -ceq 'pe_immunivax' -and [ChemicalHelper]::GetTotalVolume($npc) -eq 4000 -and
        [ChemicalProductHelper]::GetPurity($npc) -eq 60 -and
        [ChemicalProductHelper]::GetChemicalFeature($npc).realCondition.identifier -ceq 'street_standard') "The native scanner and buyer see the NPC dose's measured purity (counterfeit=$counterfeit)"
    Check ($npc.IsTag('INS_INJECTOR_TAG') -and $npc.GetTagReadonly('INJECTOR_SERIAL').GetString() -eq '1234567' -and
        [object]::ReferenceEquals($npc.onActivateSlotItemFunc,$activate) -and (CallBrand 'Original' @($npc)) -eq !$counterfeit) 'Composition preserves the native activation, inspection and origin'
}
$oldNpc=Item 'large_purple_injector'
$decoding=[SaveManager].GetField('<IsDecoding>k__BackingField',$static)
$decoding.SetValue($null,$true)
try { $nativeFactoryHook.Invoke($null,@($oldNpc)) } finally { $decoding.SetValue($null,$false) }
Check (!$oldNpc.IsTag('CHEMICAL_PRODUCT_TAG')) 'The native factory waits for saved data before deciding whether a profile is missing'
if ($oldNpc.onLoaded) { $oldNpc.onLoaded.Invoke($oldNpc) }
Check (!$oldNpc.IsTag('CHEMICAL_PRODUCT_TAG')) 'The item load callback waits for the store to restore saved features'
$oldNpc.SetGameItemType('MEDICAL')
$oldPink = Item 'pink_injector'
$oldPink.SetGameItemType('MEDICAL')
$newStock = [GameItem[]]@($oldNpc,$oldPink)
foreach ($item in $newStock) { $item.RemoveAllFeature() } # PlayerStore.LoadGame now restores only the old saved features.
$genuineFeature = [ItemFeature]::new('CATEGORY_GENUINE_INJECTOR')
$genuineFeature.identifier = 'genuine_injector'
$oldNpc.AddItemFeature($genuineFeature)
foreach ($medicine in $newStock) { $lateMedicine.Invoke($null,@($medicine)) }
Check ($medicalBuyer.IsClientBuyingThisItem($oldNpc) -and $medicalBuyer.IsClientBuyingThisItem($oldPink) -and
    [ChemicalProductHelper]::GetPurity($oldPink) -eq 70 -and $null -ne [ChemicalProductHelper]::GetChemicalFeature($oldPink) -and
    [object]::ReferenceEquals($genuineFeature,$oldNpc.FindItemFeatureByCategory('CATEGORY_GENUINE_INJECTOR'))) 'After the saved feature list replaces the factory features, both original syringes can be sold and retain their inspection data'

foreach ($savedGrade in $false,$true) {
    [ChemicalProductHelper]::InitChemicalProduct($oldNpc,'pe_immunivax') # Stock previously saved with 2026.11.28.5.
    if (!$savedGrade) { $oldNpc.RemoveFeatureByCategory('CATEGORY_CHEMICAL_PURITY') }
    foreach ($medicine in $newStock) { $lateMedicine.Invoke($null,@($medicine)) }
    Check ($oldNpc.IsTag('CHEMICAL_PRODUCT_TAG') -and [ChemicalProductHelper]::GetChemicalFeature($oldNpc).realCondition.identifier -ceq 'street_standard' -and
        $medicalBuyer.IsClientBuyingThisItem($oldNpc) -and [ChemicalHelper]::GetTotalVolume($oldNpc) -eq 4000) "Legacy stock migrates with or without a saved grade (saved=$savedGrade)"
}
[ChemicalProductHelper]::InitChemicalProduct($oldNpc,'pe_immunivax')
[ChemicalProductHelper]::SetPurityFeature($oldNpc,[ItemConditionList]::CreateStreetStandard(),[ItemConditionList]::CreateLabPure())
$savedLabel = [ChemicalProductHelper]::GetChemicalFeature($oldNpc)
$null=$oldNpc.DisableTag('CHEMICAL_PRODUCT_PURITY_TAG')
foreach ($medicine in $newStock) { $lateMedicine.Invoke($null,@($medicine)) }
Check ($oldNpc.IsTag('CHEMICAL_PRODUCT_TAG') -and [object]::ReferenceEquals($savedLabel,[ChemicalProductHelper]::GetChemicalFeature($oldNpc)) -and
    $savedLabel.fakeCondition.identifier -ceq 'lab_pure' -and [ChemicalProductHelper]::GetPurity($oldNpc) -eq 60) 'Repairing a missing numeric purity preserves the saved label and grade'
[ChemicalHelper]::SetChemContentUL($oldNpc,'pe_immunivax',1357)
[ChemicalProductHelper]::GradeProduct($oldNpc)
$grade=[ChemicalProductHelper]::GetChemicalFeature($oldNpc)
$purity=[ChemicalProductHelper]::GetPurity($oldNpc)
foreach ($medicine in $newStock) { $lateMedicine.Invoke($null,@($medicine)) }
Check ($oldNpc.GetTagReadonly('CURRENT_PART_PE_IMMUNIVAX').GetInt() -eq 1357 -and
    [ChemicalProductHelper]::GetPurity($oldNpc) -eq $purity -and [object]::ReferenceEquals($grade,[ChemicalProductHelper]::GetChemicalFeature($oldNpc))) 'Loading again keeps the existing amounts, purity and feature'

# LoadGame decodes soldInvJSON separately. Exercise the same store lookup the shutter uses.
$shop = [Runtime.Serialization.FormatterServices]::GetUninitializedObject([EmporiumEntry])
# The scene singleton is live for Unity's null check; this probe only calls managed inventory methods.
[UnityEngine.Object].GetField('m_CachedPtr',$inst).SetValue($shop,[IntPtr]1)
$soldBag = [Runtime.Serialization.FormatterServices]::GetUninitializedObject([GameGridInventory])
$soldDoses = [Collections.Generic.List[GameItem]]::new()
[GameGridInventory].GetField('items',$inst).SetValue($soldBag,$soldDoses)
[EmporiumEntry].GetField('<soldElement>k__BackingField',$inst).SetValue($shop,$soldBag)
$shop.hirelingInv = [Runtime.Serialization.FormatterServices]::GetUninitializedObject([GameGridInventory])
$hirelingDoses = [Collections.Generic.List[GameItem]]::new()
[GameGridInventory].GetField('items',$inst).SetValue($shop.hirelingInv,$hirelingDoses)
$inertDose = Item 'unlicensed_phagimycin_pill'
$null = $inertDose.EnableTag('CHEM_ITEM_TAG')
[ChemicalHelper]::SetChemContentUL($inertDose,'starch',1000)
$hirelingDoses.Add($inertDose)
$shopInstance = [EmporiumEntry].GetField('<Instance>k__BackingField',$static)
$shopInstance.SetValue($null,$shop)
$normalLoad = [ModHook].GetField('OnGameLoadedNormal',$static).GetValue($null)
$lateHooks = [ModHook].GetField('OnGameLoadedLate',$static).GetValue($null).GetInvocationList()
$restoreStore = $mod.GetType('MedicineCraftingbyKuon.SessionItems').GetMethod('ReprojectAllManagedItems',$static)
Check ($lateHooks.Count -eq 1 -and $lateHooks[0].Method.Name -ceq 'OnSessionReady') 'One late callback coordinates chemistry and inventory restoration'
$gradeDifference = [ChemicalFeedbackHelper].GetMethod('GetPurityGradeDifference',$static)
$feedbackLevel = [ChemicalFeedbackHelper].GetMethod('GetItemFeedbackLevel',$static)
try {
    foreach ($case in @(@('phagimycin_pill',600),@('unlicensed_phagimycin_pill',780),@('phagimycin_pill',710))) {
        $soldDose = Item $case[0]
        $soldDose.uniqueId = 800 + $soldDoses.Count
        $null = $soldDose.EnableTag('CHEM_ITEM_TAG')
        [ChemicalHelper]::SetChemContentUL($soldDose,'pe_antibiotic',$case[1])
        [ChemicalHelper]::SetChemContentUL($soldDose,'starch',(1000 - $case[1]))
        [ChemicalProductHelper]::InitChemicalProduct($soldDose,'pe_antibiotic')
        $soldDose.RemoveAllFeature()
        $soldDoses.Add($soldDose)
    }
    [ChemicalProductHelper]::SetPurityFeature($soldDoses[2],[ItemConditionList]::CreateStreetStandard(),[ItemConditionList]::CreateLabPure())
    $soldLabel = [ChemicalProductHelper]::GetChemicalFeature($soldDoses[2])
    $savedFeatures = [Collections.Generic.List[ItemFeature]]::new()
    $savedFeatures.Add($soldLabel)
    $orphan=[ItemFeature]::new('PE_PHARMA_BRAND_AUTHENTICITY')
    $orphan.identifier='PE_PHARMA_PRINT_ONLY'
    $orphan.parentItemUniqueId=998877
    $orphan.isDisabled=$true
    $orphan.SetExposed($true)
    $savedFeatures.Add($orphan)
    [PlayerStore]::Instance.savedItemFeatureList = $savedFeatures
    $normalLoad.Invoke()
    $savedFeatures.Clear()
    $soldDoses[2].RemoveAllFeature()
    $restoreStore.Invoke($null,@())
    $restoreStore.Invoke($null,@())
    $unattached=[ModHelper]::GetModData('MedicineCraftingbyKuon','unattached_item_features_v1_998877_0') | ConvertFrom-Json
    Check ($unattached.isFeatureExposed -and $unattached.isDisabled -and $unattached.parentItemUniqueId -eq 998877 -and
        ![ModHelper]::HasModData('MedicineCraftingbyKuon','unattached_item_features_v1_998877_1')) 'An orphan inspection retains its private serialized flags once without attaching to a neighbor'
    $mod.GetType('MedicineCraftingbyKuon.SessionItems').GetMethod('FinishGrades',$static).Invoke($null,@())
    $mod.GetType('MedicineCraftingbyKuon.SessionItems').GetMethod('RefreshLanguage',$static).Invoke($null,@($shop))
    Check ([ChemicalProductHelper]::GetPurity($inertDose) -eq 0 -and $inertDose.GetTagReadonly('CURRENT_PART_STARCH').GetInt() -eq 1000 -and
        $null -ne [ChemicalProductHelper]::GetChemicalFeature($inertDose)) 'A hireling pill with 1000 uL of filler and no product tag keeps its zero-active composition'
    for ($i=0; $i -lt $soldDoses.Count; $i++) {
        $sale = [SoldItem]::new()
        $sale.itemUniqueId = $soldDoses[$i].uniqueId
        $returned = $sale.GetGameItem()
        $difference = $gradeDifference.Invoke($null,@($returned))
        $level = $feedbackLevel.Invoke($null,@($returned))
        $activeUL = @(600,780,710)[$i]
        Check ([object]::ReferenceEquals($returned,$soldDoses[$i]) -and
            [ChemicalHelper]::GetTotalVolume($returned) -eq 1000 -and $returned.GetTagReadonly('CURRENT_PART_PE_ANTIBIOTIC').GetInt() -eq $activeUL -and
            [ChemicalProductHelper]::GetPurity($returned) -eq ($activeUL / 10) -and
            @($returned.itemFeatures | Where-Object category -ceq 'CATEGORY_CHEMICAL_PURITY').Count -eq 1 -and
            $level -is [int] -and $difference -eq $(if ($i -eq 2) { [ChemicalProductHelper]::GetGradeDifference('lab_pure','street_standard') } else { 0 })) "Shutter feedback reads the sold $($returned.identifier) at $($activeUL / 10)% after repeated restoration"
    }
    Check ([object]::ReferenceEquals($soldLabel,[ChemicalProductHelper]::GetChemicalFeature($soldDoses[2]))) 'Sold stock retains its saved counterfeit label when the native loader discards its feature list'
} finally { $shopInstance.SetValue($null,$null) }

$supplies=$mod.GetType('MedicineCraftingbyKuon.CertificationSupplies')
$black = $mod.GetType('MedicineCraftingbyKuon.SynaprestPurity')
$blackRecipe = $mod.GetType('MedicineCraftingbyKuon.RecipeSpec').GetMethod('Find',$static).Invoke($null,@('black_injector'))
$syringe = Item 'black_injector' 2
$vendor = Item 'black_injector'
$null = $vendor.DisableTag('IS_OWNED_TAG')
$ordinary = Item 'ordinary'
$samples = [GameItem[]]@($vendor,$ordinary,$syringe)
foreach ($medicine in $samples) { $lateMedicine.Invoke($null,@($medicine)) }
Check ($null -ne $syringe.canActivateSlotItemFunc -and $syringe.IsTag('CHEMICAL_PRODUCT_TAG') -and
    $null -ne $vendor.canActivateSlotItemFunc -and $vendor.IsTag('CHEMICAL_PRODUCT_TAG') -and
    !$ordinary.IsTag('CHEMICAL_PRODUCT_TAG')) 'Loading restores owned and vendor doses; activation still checks ownership'

function Set-Purity($item,[double]$value) {
    $null = $item.state.GetTag('CHEMICAL_PRODUCT_PURITY_TAG').Enable().SetDouble($value)
    $item.ValidateShapeState()
}
foreach ($case in @(
    @('phagimycin_pill','pe_antibiotic',1000,99,990),
    @('unlicensed_phagimycin_pill','pe_antibiotic',1000,72.25,723),
    @('salve','pe_salve',5000,0,0),
    @('black_injector','synaprest',4000,100,4000),
    @('large_purple_injector','pe_immunivax',4000,10,400),
    @('pink_injector','pe_oxymo',4000,99,3960))) {
    $id,$ingredient,$volume,$saved,$active = $case
    $dose = Item $id
    if ($id -ne 'pink_injector') { $null = $dose.EnableTag('CHEMICAL_PRODUCT_TAG') }
    Set-Purity $dose $saved
    [ChemicalProductHelper]::SetPurityFeature($dose,[ItemConditionList]::CreateLabPure())
    $oneDose = [GameItem[]]@($dose)
    foreach ($medicine in $oneDose) { $lateMedicine.Invoke($null,@($medicine)) }
    foreach ($medicine in $oneDose) { $lateMedicine.Invoke($null,@($medicine)) }
    $grade = [ChemicalProductHelper]::GetChemicalFeature($dose)
    Check ($dose.GetTagReadonly([Liquid]::GetCurrentPartFromId($ingredient)).GetInt() -eq $active -and
        $dose.GetTagReadonly('CURRENT_PART_STARCH').GetInt() -eq ($volume-$active) -and
        [ChemicalHelper]::GetTotalVolume($dose) -eq $volume -and
        [Math]::Abs([ChemicalProductHelper]::GetPurity($dose) - 100.0*$active/$volume) -lt 1e-8 -and
        ($grade.realCondition.identifier -ceq 'lab_pure') -eq ($active/$volume -ge 0.99)) "Empty $id restores $saved% to $active uL and grades the reconstructed dose"
}
$measuredPill = Item 'phagimycin_pill'
$null = $measuredPill.EnableTag('CHEM_ITEM_TAG')
[ChemicalHelper]::SetChemContentUL($measuredPill,'pe_antibiotic',780)
[ChemicalHelper]::SetChemContentUL($measuredPill,'starch',220)
Set-Purity $measuredPill 99
[ChemicalProductHelper]::SetPurityFeature($measuredPill,[ItemConditionList]::CreateLabPure(),[ItemConditionList]::CreateJunkGrade())
$exposedLabel = [ChemicalProductHelper]::GetChemicalFeature($measuredPill)
$exposedLabel.SetExposed($true)
$lateMedicine.Invoke($null,@($measuredPill))
Check ([ChemicalProductHelper]::GetPurity($measuredPill) -eq 78 -and $exposedLabel.realCondition.identifier -ceq 'street_standard' -and
    $exposedLabel.fakeCondition.identifier -ceq 'junk_grade' -and $exposedLabel.IsExposed() -and
    $measuredPill.GetTagReadonly('CURRENT_PART_PE_ANTIBIOTIC').GetInt() -eq 780 -and
    $measuredPill.GetTagReadonly('CURRENT_PART_STARCH').GetInt() -eq 220) 'Existing ingredients correct stale purity and real grade while preserving the printed label and its exposure'
foreach ($invalid in -1,101,[double]::NaN,[double]::PositiveInfinity) {
    foreach ($id in 'phagimycin_pill','pink_injector') {
        $dose = Item $id
        Set-Purity $dose $invalid
        $lateMedicine.Invoke($null,@($dose))
        $purity = [ChemicalProductHelper]::GetPurity($dose)
        Check ($purity -ge 60 -and $purity -le 80 -and ($id -ne 'pink_injector' -or $purity -eq 70)) "$id uses its stock default when saved purity is $invalid"
    }
}
$craftedDose = Item 'large_purple_injector' 2
CallBrand 'MarkOutput' @($craftedDose)
$null = $craftedDose.EnableTag('CHEMICAL_PRODUCT_TAG')
CallItemAdapter 'Set' @($craftedDose,'ACTIVATE_INGREDIENT_TAG','pe_immunivax')
foreach ($case in @(@($craftedDose,$immunivax.GetMethod('IsEffective',$static),60.0),
                    @($syringe,$black.GetMethod('HasEffectivePurity',$static),30.0))) {
    $sample,$effective,$limit = $case
    foreach ($badPurity in ($limit - 0.01),[double]::NaN,[double]::PositiveInfinity,[double]::NegativeInfinity) {
        Set-Purity $sample $badPurity
        Check (!$effective.Invoke($null,@($sample))) "$($sample.identifier) rejects purity $badPurity"
    }
    Set-Purity $sample $limit
    Check ($effective.Invoke($null,@($sample))) "$($sample.identifier) accepts purity exactly $limit"
}
$ingredient = $blackRecipe.Ingredient
try {
    CallItemAdapter 'Set' @($syringe,'ACTIVATE_INGREDIENT_TAG','different_ingredient')
    Check (!$black.GetMethod('HasRecipeComposition',$static).Invoke($null,@($syringe))) 'Black injector composition follows the current recipe ingredient'
} finally { CallItemAdapter 'Set' @($syringe,'ACTIVATE_INGREDIENT_TAG',$ingredient) }
$firstCan = $syringe.canActivateSlotItemFunc
$measured = 100.0 * $syringe.GetTagReadonly('CURRENT_PART_SYNAPREST').GetInt() / [ChemicalHelper]::GetTotalVolume($syringe)
foreach ($medicine in $samples) { $lateMedicine.Invoke($null,@($medicine)) }
Check ([object]::ReferenceEquals($firstCan,$syringe.canActivateSlotItemFunc) -and [ChemicalProductHelper]::GetPurity($syringe) -eq $measured) 'A second load repairs the stale numeric purity from the existing mixture and preserves the installed controls'

$calls = [Collections.Generic.List[string]]::new()
$bind = $black.GetMethod('Postfix',$static)
$otherDose = Item 'black_injector'
$otherDose.canActivateSlotItemFunc = [Func[GameItem,GameInventory,SlotMarker,bool]]{ $calls.Add('can'); return $true }
$otherDose.mayActivateSlotItemFunc = [Func[GameItem,GameInventory,SlotMarker,bool]]{ $calls.Add('may'); return $false }
$otherDose.onActivateSlotItemFunc = [Action[GameItem,GameInventory,SlotMarker]]{ $calls.Add('use') }
$bind.Invoke($null,@($otherDose))
$oldCan = $otherDose.canActivateSlotItemFunc
$oldAction = $otherDose.onActivateSlotItemFunc
$oldMay = $otherDose.mayActivateSlotItemFunc
$otherDose.canActivateSlotItemFunc = [Func[GameItem,GameInventory,SlotMarker,bool]]{
    param($i,$bag,$slot)
    $calls.Add('extension')
    return $oldCan.Invoke($i,$bag,$slot)
}
$bind.Invoke($null,@($otherDose))
Check ([object]::ReferenceEquals($oldMay,$otherDose.mayActivateSlotItemFunc) -and [object]::ReferenceEquals($oldAction,$otherDose.onActivateSlotItemFunc)) 'Rebinding one changed predicate preserves the other two delegate identities'
$otherDose.onActivateSlotItemFunc = [Action[GameItem,GameInventory,SlotMarker]]{
    param($i,$bag,$slot)
    $calls.Add('extension-use')
    $oldAction.Invoke($i,$bag,$slot)
}
$bind.Invoke($null,@($otherDose))
$allow = $otherDose.canActivateSlotItemFunc.Invoke($ordinary,$null,$null)
$may = $otherDose.mayActivateSlotItemFunc.Invoke($ordinary,$null,$null)
$otherDose.onActivateSlotItemFunc.Invoke($ordinary,$null,$null)
Check ($allow -and !$may -and ($calls -join ',') -ceq 'extension,can,may,extension-use,use') 'An external wrapper that chains an older guard forwards each ordinary-item callback exactly once'

$player = [PlayerStore]::Instance
$health = [Runtime.Serialization.FormatterServices]::GetUninitializedObject([HealthData])
$player.healthData = $health
$player.startingPerks = [Collections.Generic.List[StartingPerk]]::new()
$sentinel = [Runtime.Serialization.FormatterServices]::GetUninitializedObject([StartingPerk])
$sentinel.id = 'sentinel'
$player.startingPerks.Add($sentinel)
$invField = [GameItem].GetField('<parentInventory>k__BackingField',$inst)
$immuneCan = $immunivax.GetMethod('CanUse',$static)
Check (!$immuneCan.Invoke($null,@($craftedDose))) 'An effective dose still requires an inventory'
$null = $craftedDose.DisableTag('IS_OWNED_TAG')
$testInventory = [Runtime.Serialization.FormatterServices]::GetUninitializedObject([GameGridInventory])
$invField.SetValue($craftedDose,$testInventory)
Check (!$immuneCan.Invoke($null,@($craftedDose))) 'An effective merchant dose cannot be consumed'
$invField.SetValue($craftedDose,$null)
$null = $craftedDose.EnableTag('IS_OWNED_TAG')
$invField.SetValue($craftedDose,$testInventory)
$craftedDose.unitCount = 0
Check (!$immuneCan.Invoke($null,@($craftedDose))) 'An empty stack cannot treat the player'
$craftedDose.unitCount = 2
Check ($immuneCan.Invoke($null,@($craftedDose))) 'An owned effective dose is usable by a sentinel'
$health.daysSinceSentinelInjection = 11
$immunivax.GetMethod('Activate',$static).Invoke($null,@($craftedDose))
Check ($craftedDose.unitCount -eq 1 -and $health.daysSinceSentinelInjection -eq 0) 'Using crafted Immunivax resets the injury timer and consumes one unit'
$restoreInjector = $immunivax.GetMethod('RestoreActions',$static)
$injectorId = 'CATEGORY_GENUINE_INJECTOR'
foreach ($purity in 60,59.99,0,100) {
    Set-Purity $craftedDose $purity
    $craftedDose.RemoveFeatureByCategory($injectorId)
    $basePrice = $craftedDose.GetRefreshedValue()
    $restoreInjector.Invoke($null,@($craftedDose))
    $restoreInjector.Invoke($null,@($craftedDose))
    $expected = if ($purity -ge 60) { 'genuineInjector' } else { 'unusableInjector' }
    $feature = $craftedDose.FindItemFeatureByID($injectorId)
    Check ($feature.realCondition.identifier -ceq $expected -and $feature.fakeCondition.identifier -ceq $expected -and
        $feature.GetPublicHidden() -and !$feature.isExposable -and !$feature.realCondition.HasOnActivateAction() -and
        $feature.realCondition.modValueDisplay -eq 0 -and $feature.realCondition.compareValue -eq 0 -and
        $craftedDose.GetRefreshedValue() -eq $basePrice -and
        @($craftedDose.itemFeatures | Where-Object identifier -eq $injectorId).Count -eq 1) "Vanilla treatment at $purity% stays separate from inspection and price"
}
CallItemAdapter 'Set' @($craftedDose,'ACTIVATE_INGREDIENT_TAG','starch')
$restoreInjector.Invoke($null,@($craftedDose))
Check ($craftedDose.FindItemFeatureByID($injectorId).realCondition.identifier -ceq 'unusableInjector') 'Wrong ingredient cannot heal a vanilla sentinel'
$invField.SetValue($syringe,$testInventory)
Check (!$syringe.canActivateSlotItemFunc.Invoke($syringe,$testInventory,$null)) 'A valid black injector is unavailable without an addiction'
$addiction = [Runtime.Serialization.FormatterServices]::GetUninitializedObject([StartingPerk])
$addiction.id = 'nicotine_addiction'
$player.startingPerks.Add($addiction)
Check ($syringe.canActivateSlotItemFunc.Invoke($syringe,$testInventory,$null) -and
    $syringe.mayActivateSlotItemFunc.Invoke($syringe,$testInventory,$null)) 'Both interaction checks accept a qualifying owned black injector'
$syringe.onActivateSlotItemFunc.Invoke($syringe,$testInventory,$null)
Check ([AddictionTreatmentProbe]::Calls -eq 1 -and $syringe.unitCount -eq 1) 'Repeated binding still requests exactly one treatment and consumes exactly one dose'
$player.healthData = $null
$player.startingPerks = $null

# Supply grid geometry without constructing Unity render objects. Placement itself uses game methods.
function New-GiftGrid([int]$width,[int]$height) {
    $bag = [Runtime.Serialization.FormatterServices]::GetUninitializedObject([GameGridInventory])
    [GameGridInventory].GetField('items',$inst).SetValue($bag,[Collections.Generic.List[GameItem]]::new())
    $board = [GridShapeBuilder]::new().SetDataFill($width,$height,0).SetDataOutside(1).Build()
    [GameGridInventory].GetField('<inventoryShape>k__BackingField',$inst).SetValue($bag,$board)
    return $bag
}
$priorUI = [UISettings]::current
[UISettings]::current = [Runtime.Serialization.FormatterServices]::GetUninitializedObject([UISettings])
[UISettings]::current.gridSize = 16
try {
    $bag = New-GiftGrid 2 1
    $nested = New-GiftGrid 1 1
    $gift = Item 'gift'
    $shape = [GridShapeBuilder]::new().SetDataFill(1,2).Build()
    $null = $gift.SetShape($shape)
    [GameItem].GetField('<modifiedShape>k__BackingField',$inst).SetValue($gift,$shape)
    $choose = $mod.GetType('MedicineCraftingbyKuon.SupplyCounterAdapter').GetMethod('SelectGiftSlot',$static)
    $native = $bag.TryFindOneValidInventorySlot($gift)
    Check ($null -ne $native -and [object]::ReferenceEquals($native,$choose.Invoke($null,@($bag,$gift,$native)))) 'A valid native direct placement is retained'
    $suggestion = [SlotMarker]::new()
    $suggestion.inventory = $nested
    $suggestion.numTransfer = 1
    $choice = $choose.Invoke($null,@($bag,$gift,$suggestion))
    Check ($choice.inventory -eq $bag -and $choice.targetItem -eq $null -and $choice.itemGridShape.orientation -eq 1) 'A nested suggestion falls back to the first fitting rotation of the direct inventory'
    $suggestion.inventory = $bag
    $suggestion.targetItem = $ordinary
    $choice = $choose.Invoke($null,@($bag,$gift,$suggestion))
    Check ($choice.targetItem -eq $null -and $choice.numTransfer -eq 1) 'A stack suggestion falls back to empty direct cells'
    Check ($null -eq $choose.Invoke($null,@($nested,$gift,$suggestion)) -and $null -eq $choose.Invoke($null,@($bag,$gift,$null))) 'No fitting cells or no native slot leaves delivery pending'
} finally { [UISettings]::current = $priorUI }
$readout=$mod.GetType('MedicineCraftingbyKuon.ChipReadout')
function ScreenReading($item) {
    $count=$supplies.GetMethod('Count',$static).Invoke($null,@($item))
    $readout.GetMethod('Reading',$static).Invoke($null,@($count))
}
foreach ($case in @(@('PE_pharma_certifier',2,'MID'),@('PE_carmicheal_certificate_master',3,'HIGH'),@('PE_ashvins_certificate_master',3,'HIGH'),@('PE_pastel_certificate_master',3,'HIGH'))) {
    $eq=Item $case[0]
    $supplies.GetMethod('SetContraband',$static).Invoke($null,@($eq,$case[1]))
    $expectedLevel='CONTRABAND_LEVEL_'+$case[2]
    Check ([ContrabandHelper]::IsContraband($eq) -and $eq.GetTagReadonly('CONTRABAND_LEVEL').GetString() -ceq $expectedLevel) "Native contraband grade for $($case[0]) is $($case[2])"
    [ContrabandHelper]::RemoveContrabandStatus($eq)
    $lateMedicine.Invoke($null,@($eq))
    Check ([ContrabandHelper]::IsContraband($eq) -and $eq.GetTagReadonly('CONTRABAND_LEVEL').GetString() -ceq $expectedLevel) "Saved equipment recovers its contraband grade ($($case[0]))"
}
# LoadGame may put both a translated snapshot and the wrong brand feature back on an item.
foreach ($case in @(
    @('PE_centrifuge','离心机','pe_centrifuge'), @('PE_pharma_certifier','药品认证机','pe_pharma_certifier'),
    @('PE_carmicheal_certificate_master','卡迈克尔制药认证母版','pe_carmicheal_master_plate'),
    @('PE_ashvins_certificate_master','阿什文医疗母版','pe_ashvins_master_plate'),
    @('PE_pastel_certificate_master','帕斯泰尔公司认证母版','pe_pastel_master_plate'),
    @('PE_network_registration_chip','网络入侵芯片','pe_network_chip'))) {
    $savedItem=Item $case[0]
    $savedItem.name='stale saved name'
    $savedItem.shortDescription='stale saved description'
    $savedItem.SetSprite('','')
    $lateMedicine.Invoke($null,@($savedItem))
    Check ($savedItem.name -ceq $case[1] -and $savedItem.shortDescription -cne 'stale saved description' -and $savedItem.spritePath -ceq $case[2]) "Late projection restores localized text and missing art on $($case[0])"
    $savedItem.SetSprite('foreign_atlas','commissioned_skin')
    $savedItem.name='kept name'
    $null=$savedItem.EnableTag('CUSTOM_NAME_TAG')
    $lateMedicine.Invoke($null,@($savedItem))
    Check ($savedItem.name -ceq 'kept name' -and $savedItem.spriteAtlasPath -ceq 'foreign_atlas' -and
        $savedItem.spritePath -ceq 'commissioned_skin') 'Custom equipment names and unrelated saved sprite keys survive projection'
}
$otherPlate=Item 'other_mod_plate'
$null=$otherPlate.EnableTag('PE_PHARMA_CERTIFICATE_TEMPLATE')
$otherPlate.name='Third-party master'
$otherPlate.shortDescription='Custom instructions'
$lateMedicine.Invoke($null,@($otherPlate))
Check ($otherPlate.name -ceq 'Third-party master' -and $otherPlate.shortDescription -ceq 'Custom instructions') 'A third-party master keeps its authored display'
$dirty=Item 'pink_injector'
$dirty.name='玩家命名'
$dirty.shortDescription='原版说明'
CallBrand 'MarkOutput' @($dirty)
$dirty.RemoveAllFeature()
$badFeature=[ItemFeature]::new('PE_PHARMA_BRAND_AUTHENTICITY')
$badFeature.identifier='PE_PHARMA_CERTIFIED_LABEL'
$dirty.itemFeatures.Add($badFeature)
[ContrabandHelper]::RemoveContrabandStatus($dirty)
foreach ($pass in 1..2) { $lateMedicine.Invoke($null,@($dirty)) }
Check ($dirty.name -ceq '玩家命名' -and $dirty.shortDescription -ceq '原版说明' -and [ContrabandHelper]::IsContraband($dirty) -and
    $null -eq $dirty.FindItemFeatureByID('PE_PHARMA_CERTIFIED_LABEL') -and
    @($dirty.itemFeatures | Where-Object identifier -ceq 'PE_PHARMA_UNCERTIFIED_PRICE').Count -eq 1) 'Core credential tags override stale loaded status without touching a vanilla name or description'
$oldChip=Item 'PE_network_registration_chip'
$supplies.GetMethod('ChipAppearance',$static).Invoke($null,@($oldChip))
Check ($oldChip.getItemSpriteModifierForItemFunc.Method.Name -ceq 'Layers' -and !$oldChip.customText -and
    (ScreenReading $oldChip) -ceq '00') 'A fresh chip shows zero through the native inventory and drag sprite layers'
$null=$oldChip.SetShape([GridShapeBuilder]::new().SetDataFill(2,2).SetPosition(4,7).Build())
$supplies.GetMethod('SetCount',$static).Invoke($null,@($oldChip,[long]8))
$oldChip.customText='8'
$supplies.GetMethod('ChipAppearance',$static).Invoke($null,@($oldChip))
Check ($oldChip.shape.width -eq 2 -and $oldChip.shape.height -eq 2 -and $oldChip.shape.minX -eq 4 -and $oldChip.shape.minY -eq 7) 'Released chip preserves its four-cell footprint and placement'
Check ($oldChip.name -ceq '网络入侵芯片' -and $oldChip.spritePath -ceq 'pe_network_chip' -and $oldChip.useSpriteFromMod -and $oldChip.GetTagReadonly('PE_REGISTRATION_CHARGES').GetLong() -eq 8) 'Chip refresh selects the mod sprite and preserves charges'
Check (!$oldChip.customText -and (ScreenReading $oldChip) -ceq '08') 'Loading an existing chip moves its saved count onto the PCB screen'
$supplies.GetMethod('SetCount',$static).Invoke($null,@($oldChip,[long]12))
Check ((ScreenReading $oldChip) -ceq '12') 'The chip screen shows an exact double-digit count'
$supplies.GetMethod('SetCount',$static).Invoke($null,@($oldChip,[long]999))
Check ((ScreenReading $oldChip) -ceq '999') 'The screen also fits an exact three-digit count'
$supplies.GetMethod('SetCount',$static).Invoke($null,@($oldChip,[long]1017))
Check ((ScreenReading $oldChip) -ceq '999+' -and $oldChip.GetTagReadonly('PE_REGISTRATION_CHARGES').GetLong() -eq 1017) 'Screen overflow keeps the precise saved charge balance'
$pixels=$readout.GetMethod('AtlasPixels',$static).Invoke($null,$null)
Check ($pixels.Length -eq 462 -and $pixels[0].a -eq 0 -and $pixels[34].a -eq 255 -and
    $pixels[429].g -gt $pixels[34].g -and $pixels[8*33+17].a -eq 0) 'The pixel atlas contains a dark inset faceplate, clipped corners and bright matrix glyphs'
$supplies.GetMethod('SetCount',$static).Invoke($null,@($oldChip,[long]0))
Check ((ScreenReading $oldChip) -ceq '00') 'Spending the last registration leaves a visible zero'
Check ($oldChip.shortDescription -ceq '暗网里的紧俏货，来源不明。它本能做成更加惊天动地的事，但是为了你的小命着想，还是低调一些为妙，比如说……装进药品认证机里搞搞药厂的服务器，往他们的数据库里填点正版药品序列号？') 'Existing chips receive the exact new item description'
$drug=Item 'black_injector'
$drug.name='塞纳普斯注射器'
CallBrand 'Restore' @( $drug )
Check ($drug.name -ceq '塞纳普斯注射器') 'Restoring native medicine preserves its display name'
Display $drug '完整认证' '原厂' 'pastel'
CallBrand 'TakeIsotope' @($drug,$false)
Display $drug '联网认证' '原厂' 'pastel'
CallBrand 'MarkOutput' @( $drug )
Display $drug '未认证' '自制' ''
CallBrand 'Stamp' @($drug,'pastel',$false,$false)
Display $drug '仅有厂标' '自制' 'pastel'
CallBrand 'Stamp' @($drug,'pastel',$true,$false)
Display $drug '同位素认证' '自制' 'pastel'
CallBrand 'Stamp' @($drug,'carmicheal',$false,$true)
Display $drug '厂标不符' '自制' 'carmicheal'
CallBrand 'Stamp' @($drug,'carmicheal',$true,$false)
Display $drug '厂标不符、同位素不符' '自制' 'carmicheal'
Check ((CallBrand 'Status' @( $drug )).ToString() -eq 'Wrong') 'Wrong plate remains detectable even with isotope and network records'
CallBrand 'Stamp' @($drug,'pastel',$false,$false)
Display $drug '同位素不符' '自制' 'pastel'
Check ((CallBrand 'Status' @( $drug )).ToString() -eq 'WrongIsotope') 'Right plate with mismatched isotope is detected as WrongIsotope'
$wrongIsoFeature = $drug.FindItemFeatureByID('PE_PHARMA_WRONG_ISOTOPE')
Check ($null -ne $wrongIsoFeature -and $wrongIsoFeature.isExposable -and
    $wrongIsoFeature.GetBaseCurrentDisplay() -ceq '已认证' -and
    $wrongIsoFeature.realCondition.display -ceq '同位素与专利厂牌不符') 'Mismatched isotope hides its true defect behind the certified label'
$inspect = $mod.GetType('MedicineCraftingbyKuon.CertificationInspection').GetMethod('Detects',$static)
$upperChem = [Runtime.Serialization.FormatterServices]::GetUninitializedObject([StoreClient])
$upperChem.clientFaction = 'FACTION_UPPER_LEVEL'
$upperChem.CanExposeChem = $true
$midChem = [StoreClient]::new()
$midChem.clientFaction = 'FACTION_MID_LEVEL'
$midChem.CanExposeChem = $true
$plainBuyer = [Runtime.Serialization.FormatterServices]::GetUninitializedObject([StoreClient])
$plainBuyer.clientFaction = 'FACTION_LOWER_LEVEL'
$plainBuyer.CanExposeChem = $false
Check ($inspect.Invoke($null,@($upperChem,(CallBrand 'Status' @($drug)))) -and
    $inspect.Invoke($null,@($midChem,(CallBrand 'Status' @($drug)))) -and
    !$inspect.Invoke($null,@($plainBuyer,(CallBrand 'Status' @($drug))))) 'Only customers with a chemical analyzer expose mismatched isotope'
$confront = $mod.GetType('MedicineCraftingbyKuon.BrandConfrontation').GetMethod('Prefix',$static)
$clientInstanceType = [PlayerStore].GetField('currentClientInstance',$inst).FieldType
function Check-Confront($client, $feature, [string]$expectedText) {
    $holder = [Runtime.Serialization.FormatterServices]::GetUninitializedObject($clientInstanceType)
    $clientInstanceType.GetField('storeClient',$inst).SetValue($holder,$client)
    [PlayerStore]::Instance.currentClientInstance = $holder
    $dialog = $null
    $argsOut = [object[]]@($feature,$dialog)
    $handled = $confront.Invoke($null,$argsOut)
    Check (!$handled -and $argsOut[1].plainText -ceq $expectedText) "Confrontation text matches: $expectedText"
}
Check-Confront $upperChem $wrongIsoFeature '分析仪测出同位素与专利厂牌不符。这批药我不收。'
Check-Confront $midChem $wrongIsoFeature '分析仪测出同位素与专利厂牌不符。我最多按七成半的无证价收。'
$midChem.clientBuyingTagList.Add('ALL_TYPE_EXCEPT_CONTRABAND')
Check-Confront $midChem $wrongIsoFeature '分析仪测出同位素与专利厂牌不符。这批药我不收。'
$lowerSec = [StoreClient]::new()
$lowerSec.clientFaction = 'FACTION_LOWER_LEVEL'
$lowerSec.isSecurity = $true
$lowerSec.CanExposeChem = $false
$wrongFeature = [ItemFeature]::new('PE_PHARMA_BRAND_AUTHENTICITY')
$wrongFeature.identifier = 'PE_PHARMA_BRAND_MISMATCH'
Check-Confront $lowerSec $wrongFeature '这家厂不生产这种药。'
[PlayerStore]::Instance.currentClientInstance = $null
CallBrand 'Stamp' @($drug,'pastel',$true,$false)
Display $drug '完整认证' '自制' 'pastel'
Check ((CallBrand 'Status' @( $drug )).ToString() -eq 'Correct') 'Re-irradiating with the patent company restores full compliance'
CallBrand 'RemovePrint' @($drug)
Display $drug '缺少厂标（本厂同位素、已联网）' '自制' ''
$record = [SaveItemNode]::new()
$record.itemState = $drug.state.Clone()
$record.OnBeforeSerialize()
$record.OnAfterDeserialize()
$restoredDrug = Item 'black_injector'
$restoredDrug.state = $record.itemState
CallBrand 'Restore' @($restoredDrug)
Display $restoredDrug '缺少厂标（本厂同位素、已联网）' '自制' ''
CallBrand 'Stamp' @($restoredDrug,'carmicheal',$false,$false)
Display $restoredDrug '厂标不符' '自制' 'carmicheal'
CallBrand 'Stamp' @($drug,'carmicheal',$false,$false)
Display $drug '厂标不符' '自制' 'carmicheal'
Check ($drug.name -ceq '塞纳普斯注射器') 'Name survives stamping, exposure and reprint'
foreach ($case in @(
    @('pastel',$false,'本厂同位素'), @('carmicheal',$false,'同位素不符'),
    @('carmicheal',$true,'同位素不符、已联网'), @('',$true,'已联网')
)) {
    $missing = Item 'black_injector'
    CallBrand 'MarkOutput' @($missing)
    if ($case[0]) { CallBrand 'Stamp' @($missing,$case[0],$true,$false) }
    if ($case[1]) { CallBrand 'Stamp' @($missing,'pastel',$false,$true) }
    CallBrand 'RemovePrint' @($missing)
    Check ((HeaderLabel $missing) -ceq "缺少厂标（$($case[2])）") "Missing stamp retains $($case[2])"
}
Check ((HeaderLabel (Item 'salve')) -ceq '') 'Nightingale Salve has no certification rows'
$machine = $mod.GetType('MedicineCraftingbyKuon.CertificateMachine')
$certifierAdapter = $mod.GetType('MedicineCraftingbyKuon.CertifierBatchAdapter')
$plan = $certifierAdapter.GetMethod('Plan',$static)
$stacks = [System.Collections.Generic.List[GameItem]]::new()
foreach ($count in 8,2) {
    $stack = Item 'black_injector' $count
    CallBrand 'MarkOutput' @($stack)
    $stacks.Add($stack)
}
if ($mod.GetType('MedicineCraftingbyKuon.November2026Save')) {
    & (Join-Path $PSScriptRoot '../src/Compatibility/LegacySaves/fixtures/CheckPublishedNodes.ps1')
}
$modeType=$mod.GetType('MedicineCraftingbyKuon.CertificationMode',$true)
function IsotopeCost([int]$mode, [int]$efficiency=0) {
    $rating=$certifierAdapter.GetMethod('Ratings',$static).Invoke($null,@(0,0,$efficiency))
    $perUnit=$rating.GetType().GetField('IrradiationUL',$inst).GetValue($rating)
    $batch = [Activator]::CreateInstance($mod.GetType('MedicineCraftingbyKuon.CertifierBatch'),$true)
    $batch.GetType().GetField('UnitIsotopeUL',$inst).SetValue($batch,$perUnit)
    $batch.GetType().GetField('Mode',$inst).SetValue($batch,[Enum]::ToObject($modeType,$mode))
    $batch.GetType().GetField('Company',$inst).SetValue($batch,'pastel')
    $null = $plan.Invoke($null,@($batch,$stacks,200))
    $batch.GetType().GetProperty('IsotopeCost',$inst).GetValue($batch)
}
foreach ($case in @(@(-200,20),@(0,20),@(4,20),@(5,19),@(9,19),@(50,10),@(74,6),@(75,5),@(300,5))) {
    Check ((IsotopeCost 3 $case[0]) -eq (10*$case[1])) "Ten doses at $($case[0])% efficiency cost $($case[1]) µL each"
}
$stacks[0].unitCount=[int]::MaxValue
Check ((IsotopeCost 1) -eq ((2L+[int]::MaxValue)*20L)) 'The total isotope quote uses 64-bit arithmetic'
$stacks[0].unitCount=8
CallBrand 'Stamp' @($stacks[0],'pastel',$true,$false)
Check ((IsotopeCost 3 50) -eq 20) 'At +50% only the two outstanding doses in a ten-dose mixed batch need 20 µL in total'
foreach ($stack in $stacks) { CallBrand 'Stamp' @($stack,'pastel',$true,$false) }
Check ((IsotopeCost 3) -eq 0) 'Network-only upgrade does not consume isotope'
$guideFile = Join-Path $ModFolder 'Books/certification_guide.json'
$guide = [ModHelper]::ParsePaperBook((Get-Content -LiteralPath $guideFile -Raw -Encoding UTF8))
$guideId = $mod.GetType('MedicineCraftingbyKuon.MedicineCatalog').GetField('GuideItem',$static).GetRawConstantValue()
Check ($guide.item.id -ceq $guideId -and $guide.item.name -ceq '专利药制作及认证指南' -and $guide.item.value -eq 50 -and
    ($guide.pages.name -join '|') -ceq 'chemist_foreword|chemist_foreword_continued|分离、成型与认证|专利药与厂牌|专利药与厂牌（续）|帕斯泰尔公司|同位素与联网登记') 'The guide has its replacement price, the two-page letter and five reference pages in reading order'
$buttons = @($guide.chrome | Where-Object IsButton)
Check (($buttons.action -join '|') -ceq 'close|zoom|flip_left|flip_right') 'All four native paper navigation actions are wired'
$counter = $guide.chrome | Where-Object action -ceq 'page_indicator'
$previous = $buttons | Where-Object action -ceq 'flip_left'
$next = $buttons | Where-Object action -ceq 'flip_right'
Check ($null -ne $counter -and !$counter.wrap -and $counter.w -ge 9 * $counter.fontSize -and
    $previous.x + $previous.w -lt $counter.x -and $counter.x + $counter.w -lt $next.x) 'Double-digit page numbers have a single wide line clear of both arrows'
Add-Type -AssemblyName System.Drawing
$paperKeys = @($guide.background) + @($buttons | ForEach-Object sprite)
Check (($paperKeys | Sort-Object -Unique).Count -eq 5) 'The paper and each navigation icon have distinct sprite keys'
foreach ($key in $paperKeys) {
    Check ($key -cmatch '^MedicineCraftingbyKuon:(guide_[a-z]+)$') "Paper sprite has a local mod key: $key"
    $stream = [IO.File]::OpenRead((Join-Path $ModFolder "Textures/Paper/$($Matches[1]).png"))
    $png = $null
    try {
        $png = [Drawing.Bitmap]::new($stream)
        if ($key -ceq $guide.background) {
            Check ($png.Width -eq $guide.designWidth -and $png.Height -eq $guide.designHeight) 'Paper background matches the guide layout'
        } else {
            Check ($png.Width -eq $png.Height -and $png.GetPixel(0,0).A -eq 0 -and
                $null -ne (0..($png.Width-1) | Where-Object { $png.GetPixel($_,[int]($png.Height/2)).A -gt 0 } | Select-Object -First 1)) "Navigation sprite has a visible glyph on transparency: $key"
        }
    } finally {
        if ($png) { $png.Dispose() }
        $stream.Dispose()
    }
}
$guideType = $mod.GetType("MedicineCraftingbyKuon.PharmaGuide")
$buildEdition = $guideType.GetMethod('Edition',$static)
$ii = $buildEdition.Invoke($null,@($guide,2))
$iii = $buildEdition.Invoke($null,@($ii,3))
$iv = $buildEdition.Invoke($null,@($iii,4))
$expected = @('pill','oxymo','naloxgone','salve','immunivax','blueblood','synaprest')
$opening = @('chemist_foreword','chemist_foreword_continued')
$reference = @('分离、成型与认证','专利药与厂牌','专利药与厂牌（续）','帕斯泰尔公司','同位素与联网登记')
foreach ($pair in @(@($ii,3),@($iii,6),@($iv,7))) {
    $book,$n = $pair
    Check (($book.pages.name -join '|') -ceq (($opening + $reference + $expected[0..($n-1)]) -join '|')) "Guide opens with the letter and machine, plate and registry information before its $n recipes"
}
$catalog = $mod.GetType("MedicineCraftingbyKuon.RecipeSpec")
$salve = $catalog.GetMethod('Find',$static).Invoke($null,@('salve'))
$salveName = $salve.GetType().GetProperty('IngredientName',[Reflection.BindingFlags]'Instance,NonPublic,Public').GetValue($salve)
$salvePage=$iii.pages | Where-Object name -ceq 'salve'
$immunivaxPage=$iii.pages | Where-Object name -ceq 'immunivax'
$pillPage=$ii.pages | Where-Object name -ceq 'pill'
Check ($pillPage.slots['materials'].Contains("至少 2 mL 萃取液。`n加入至少 2 mL 微生物作为催化剂。") -and
    $pillPage.slots['reaction'] -ceq '在40～50℃保温。微生物可重复使用。') 'Phagimycin gives both starting minimums and identifies the reusable catalyst'
Check ($salve.Ingredient -ceq 'pe_salve' -and $salveName -ceq '南丁格尔软膏' -and
    $salvePage.slots['reaction'].Contains($salveName) -and $salvePage.slots['forming'].Contains($salveName)) 'The existing salve ingredient and both manufacturing steps share the full product name'
Check ($immunivaxPage.slots['reaction'] -match '伊缪宁维克' -and $immunivaxPage.slots['forming'] -match '4 mL' -and
    (($immunivaxPage.slots.Values -join '') -notmatch '商购|出售|补购')) 'The tier III Immunivax page teaches synthesis and dosing without promising a vendor supply'
Check ($guide.pages.Count -eq ($opening.Count + $reference.Count) -and [object]::ReferenceEquals($iv,$buildEdition.Invoke($null,@($iv,4)))) 'Building editions preserves the registered book and repeating a refresh is stable'
Check (($buildEdition.Invoke($null,@($iv,2)).pages.name -join '|') -ceq ($ii.pages.name -join '|')) 'Switching to a lower-tier save removes higher-tier pages'
$ui = [Runtime.Serialization.FormatterServices]::GetUninitializedObject([PaperUI])
$layout = $iv.GetTemplate('medicine_recipe')
foreach ($recipe in $iv.pages | Where-Object template -ceq 'medicine_recipe') {
    $elements = @($layout.elements) + @($recipe.elements)
    foreach ($element in $elements | Where-Object slot) {
        $value = if ($element.IsImage) { $ui.ResolveSpriteKey($element,$recipe) } else { $ui.ResolveText($element,$recipe) }
        Check (![string]::IsNullOrWhiteSpace($value) -and $value -ceq $recipe.slots[$element.slot]) "Native reader resolves $($recipe.name) / $($element.slot)"
    }
    $certElements = @($elements | Where-Object id -like 'certification_*')
    Check ($recipe.slots['forming'] -notmatch '母版|认证') "$($recipe.name) keeps certification out of forming instructions"
    if ($recipe.name -eq 'salve') {
        Check ($certElements.Count -eq 0) 'The salve has no empty certification section'
    } elseif ($recipe.name -eq 'blueblood') {
        Check ($certElements.Count -eq 2 -and $recipe.slots['certification'].Contains('阿什文医疗母版进行光学防伪认证和联网等级认证') -and
            $recipe.slots['forming'].Contains('分离“蓝血”并蒸干，每 200 mL') -and $recipe.slots['reaction'].Contains('与等量噬菌霉素混合，在70～90℃保温约 20 秒，得到“蓝血”')) 'The Blue Blood page uses the quoted ingredient name in both chemistry and forming'
    } elseif ($recipe.name -eq 'naloxgone') {
        Check ($certElements.Count -eq 2 -and $recipe.slots['certification'] -ceq '这是卡迈克尔的基础产品，仅需使用母版进行光学防伪认证。' -and
            $recipe.slots['reaction'] -ceq '加入至少 2 mL 碱，在50～60℃保温约 10 秒。') 'The Naloxgone page gives its alkaline temperature window and stamp-only certification'
    } elseif ($recipe.name -eq 'oxymo') {
        Check ($certElements.Count -eq 2 -and $recipe.slots['certification'].Contains('同时进行图案认证和同位素认证') -and
            $recipe.slots['materials'].EndsWith("`n等量的酸。") -and $recipe.slots['reaction'] -ceq '50～60℃，温度在55℃以上时反应速度加快。') 'The Oxymo page separates the acid line and gives the fast temperature and both credentials'
    } else {
        $requirements = if ($recipe.name -eq 'synaprest') { '使用帕斯泰尔母版进行图案认证、同位素认证和联网登记。' } else { '使用卡迈克尔母版进行图案认证和同位素认证。' }
        Check ($certElements.Count -eq 2 -and $certElements[0].text -ceq '产品认证' -and
            $recipe.slots['certification'] -ceq $requirements) "$($recipe.name) lists its master plate and required credentials"
    }
    $icon = $elements | Where-Object id -ceq 'product'
    $name = $elements | Where-Object id -ceq 'product_name'
    $ratio = if ($recipe.name -in 'oxymo','immunivax','synaprest','naloxgone') { 4 } else { 1 }
    Check ($icon.fit -ceq 'fit' -and $icon.w -eq ($ratio * $icon.h) -and $icon.x+$icon.w -lt $name.x -and
        $icon.y+$icon.h/2 -eq $name.y+$name.h/2) "$($recipe.name) has the proper icon aspect and shares its title centerline"
}
$brandPages = @($iv.pages | Where-Object template -ceq 'brand_reference')
Check ($brandPages.Count -eq 3 -and ($brandPages.name -join '|') -ceq ($reference[1..3] -join '|')) 'Carmicheal, Ashvin and Pastel each use the reference table on a separate page'
$thresholds = @{ carmicheal = "+0%`n+25%`n+50%`n+0%"; ashvins = '+50%'; pastel = '+100%' }
foreach ($company in 'carmicheal','ashvins','pastel') {
    $issuers = $brandPages | Where-Object { $_.slots.ContainsKey("${company}_quality") }
    $art = $issuers.elements | Where-Object id -ceq "${company}_art"
    $names = $issuers.elements | Where-Object id -ceq "${company}_use"
    $values = $issuers.elements | Where-Object id -ceq "${company}_quality"
    Check ($values.align -ceq 'right' -and $values.x+$values.w -eq 277 -and
        $ui.ResolveText($values,$issuers) -ceq $thresholds[$company]) "$company thresholds are in order at the common right edge"
    Check ($art.w -eq 48 -and $art.h -eq 48 -and ($art.x+$art.w -lt $names.x -or $art.y+$art.h -lt $names.y) -and
        $names.y -eq $values.y -and $names.h -eq $values.h -and $names.valign -ceq $values.valign -and $names.fontSize -eq $values.fontSize) "$company seal clears the aligned medicine and quality columns"
}
$synaprestPage=$iv.pages | Where-Object name -ceq 'synaprest'
Check ($synaprestPage.slots['materials'] -ceq '芬太、伊缪宁维克、微生物、梦魇帽菇萃取液各 1 份。' -and
    $synaprestPage.slots['reaction'] -ceq '常温混合约 10 秒，得到 2 份塞纳普斯。') 'The Synaprest page gives equal parts of all four reagents and the actual yield'
$edition = $buildEdition.Invoke($null,@($guide,1))
$guideText = ($edition.pages | ForEach-Object {
    $page = $_
    foreach ($element in $page.elements) {
        if ($element.slot) { $page.slots[$element.slot] } else { $element.text }
    }
}) -join ' '
Check ($guideText.Contains('智能提取的功能') -and $guideText.Contains('每攒满100点算力即可') -and !$guideText.Contains('完整认证按母版盖章')) 'The isotope page teaches smart extraction and registry charges and omits the old batch summary'
$equipment = $edition.pages | Where-Object name -ceq '分离、成型与认证'
Check ($equipment.slots['guide_p3_cert_use'].Contains("搞到正版序列号，听说周一的时候博士可能会卖这玩意。`n提取原厂同位素所需性能加成：卡迈克尔 +50%，阿什文 +80%，帕斯泰尔 +120%")) 'The chip rumor and all three extraction requirements appear in the certifier description'
Check ($equipment.slots['guide_p1_trade'].Contains('五成') -and $guideText -notmatch '南丁格尔软膏是普通医疗品') 'The equipment page has the sale terms and the fixed pages omit the salve aside'

function PutInteger($item, $key, [int]$amount) {
    $null = $item.state.GetTag($key).Enable().SetInt($amount)
    $item.ValidateShapeState()
}
function Slot($item) {
    $slot = [Runtime.Serialization.FormatterServices]::GetUninitializedObject([GameSlotInventory])
    [GameSlotInventory].GetField('currentItem',$inst).SetValue($slot,$item)
    return $slot
}
$unit = Item 'PE_pharma_certifier'
$cell = Item 'battery'
$null = $cell.EnableTag('power_source_item')
PutInteger $cell 'power_source_item_max_energy' 200
$logic = [Runtime.Serialization.FormatterServices]::GetUninitializedObject($machine)
$machine.GetField('machine',$inst).SetValue($logic,$unit)
$machine.GetField('battery',$inst).SetValue($logic,(Slot $cell))
$machine.GetField('plate',$inst).SetValue($logic,(Slot $null))
$machine.GetField('chip',$inst).SetValue($logic,(Slot $null))
$mod.GetType('MedicineCraftingbyKuon.Entry').GetField('Enabled',$static).SetValue($null,$true)
$tray = [System.Collections.Generic.List[GameItem]]::new()
$grid = [Runtime.Serialization.FormatterServices]::GetUninitializedObject([GameGridInventory])
[GameGridInventory].GetField('items',$inst).SetValue($grid,$tray)
$machine.GetField('drugs',$inst).SetValue($logic,$grid)
$highlight = $mod.GetType('MedicineCraftingbyKuon.IsotopeHighlights')
$otherHost = [Runtime.Serialization.FormatterServices]::GetUninitializedObject($machine)
$lowWindow = [Runtime.Serialization.FormatterServices]::GetUninitializedObject([PixelWindow])
$highWindow = [Runtime.Serialization.FormatterServices]::GetUninitializedObject([PixelWindow])
$windows = [Collections.Generic.List[PixelWindow]]::new()
function HighlightHost { $highlight.GetMethod('FrontMachine',$static).Invoke($null,(,$windows)) }
foreach ($pair in @(@($lowWindow,$logic),@($highWindow,$otherHost))) {
    $highlight.GetMethod('Register',$static).Invoke($null,$pair)
    $windows.Add($pair[0])
}
$stamp = [PixelWindow].GetProperty('focusStamp').GetSetMethod($true)
$stamp.Invoke($highWindow,@(2L))
Check ([object]::ReferenceEquals((HighlightHost),$otherHost)) 'The most recently focused visible certifier controls donor highlighting'
$stamp.Invoke($lowWindow,@(3L))
Check ([object]::ReferenceEquals((HighlightHost),$logic)) 'Refocusing a different open certifier switches the donor filter'
$null = $windows.Remove($lowWindow)
Check ([object]::ReferenceEquals((HighlightHost),$otherHost)) 'Closing the focused certifier falls back to the remaining one'
$windows.Clear()
Check ($null -eq (HighlightHost)) 'Closing the last certifier clears the highlight context'
$mesh = [UnityEngine.UI.VertexHelper]::new()
try {
    $frameType = $mod.GetType('MedicineCraftingbyKuon.IsotopeFrame')
    $drawSimple = $frameType.GetMethod('Draw',$static,$null,@([UnityEngine.UI.VertexHelper],[UnityEngine.Rect],[UnityEngine.Color32]),$null)
    $drawMask = $frameType.GetMethod('Draw',$static,$null,@([UnityEngine.UI.VertexHelper],[UnityEngine.Rect],[UnityEngine.Color],[UnityEngine.Color],[single],[single],[int],[int],[bool[]]),$null)
    $color = [UnityEngine.Color32]::new(100,220,100,255)
    foreach ($dims in @(@(16,16),@(64,16),@(16,64))) {
        $rect = [UnityEngine.Rect]::new(0,0,$dims[0],$dims[1])
        $drawSimple.Invoke($null,@($mesh,$rect,$color))
        Check ($mesh.currentVertCount -eq 112 -and $mesh.currentIndexCount -eq 360) "The rounded feathered border renders four edges and four arcs on a $($dims -join 'x') footprint"
    }
    $lMask = [bool[]]@($true,$false,$true,$true)
    $cyan = [UnityEngine.Color]::new(0.25,0.85,0.95,0.95)
    $amber = [UnityEngine.Color]::new(1.0,0.70,0.10,0.95)
    $drawMask.Invoke($null,@($mesh,[UnityEngine.Rect]::new(0,0,32,32),$cyan,$amber,[single]1.6,[single]2.4,2,2,$lMask))
    Check ($mesh.currentVertCount -gt 112 -and $mesh.currentIndexCount -gt 360) 'An L-shaped container contour includes both convex arcs and a reflex inner corner'
} finally { $mesh.Dispose() }
function PlanFields($batch, $name) {
    if ($name -eq 'Reason') { return $machine.GetMethod('Reason',$static).Invoke($null,@($batch)) }
    if ($name -eq 'Locked') { return $machine.GetMethod('LockedNames',$static).Invoke($null,@($batch)) }
    if ($name -eq 'IsotopeCost') { return $batch.GetType().GetProperty($name,$inst).GetValue($batch) }
    $batch.GetType().GetField($name,$inst).GetValue($batch)
}
function BatchAdapter { $machine.GetProperty('Operations',$inst).GetValue($logic) }
function ExtractPlan { $certifierAdapter.GetMethod('ExtractionPreview',$inst).Invoke((BatchAdapter),@()) }
function CertPlan([int]$mode=1) { $certifierAdapter.GetMethod('Preview',$inst).Invoke((BatchAdapter),@([Enum]::ToObject($modeType,$mode))) }
function Commit($batch) { $certifierAdapter.GetMethod('Commit',$inst).Invoke((BatchAdapter),(,$batch)) }
function Stock($item,$company) { $certifierAdapter.GetMethod('Stock',$static).Invoke($null,@($item,$company)) }
function SetQuality([int]$quality) { PutInteger $unit ([ModuleHelper]::TOTAL_PERCENTAGE_QUALITY_BONUS_INT) $quality }
function SetPerformance([int]$performance) { PutInteger $unit ([ModuleHelper]::TOTAL_PERCENTAGE_PERFORMANCE_BONUS_INT) $performance }
# The native slider/Apply/save path is covered in AuditConfig. Supply its resulting
# immutable snapshot here to exercise real inventory operations without touching a profile.
$factorSnapshot=$mod.GetType('MedicineCraftingbyKuon.MachineModuleSettings').GetProperty('Current',$static)
$factorType=$mod.GetType('MedicineCraftingbyKuon.ModuleInfluence')
function Use-TestModuleFactors([decimal]$performance,[decimal]$efficiency,[decimal]$quality) {
    $factorSnapshot.SetValue($null,$factorType.GetConstructors($inst)[0].Invoke(@($performance,$efficiency,$quality)))
}
function ChipRows($item) {
    $builder = [RichTextBuilder]::new(120)
    $null = $mod.GetType('MedicineCraftingbyKuon.ItemPresentation').GetMethod('Tooltip',$static).Invoke($null,@($builder,$item))
    $slices = [RichTextBuilder].GetField('slices',$inst).GetValue($builder)
    (($slices | ForEach-Object { if ($_.isNewLine) { "`n" } else { $_.text } }) -join '').TrimEnd() -split "`n"
}
$readerChip = Item 'PE_network_registration_chip'
PutInteger $readerChip 'PE_REGISTRATION_PROGRESS' 90
$supplies.GetMethod('SetCount',$static).Invoke($null,@($readerChip,[long]2))
$rows = @(ChipRows $readerChip)
Check ($rows.Count -eq 4 -and $rows[0] -match '预计每晚破解进度：\s*\+0 点（未装机，基础 50 点）' -and
    $rows[1] -match '机器性能每 \+1%：\s*每晚 \+1 点' -and $rows[2] -match '当前破解进度：\s*90/100\s*\[={9} \]' -and
    $rows[3] -match '已积攒可入侵次数：\s*2 次') 'Loose chip shows four lines including its reference rate, nine of ten bar segments and saved charges'
$socket = Slot $readerChip
[GameSlotInventory].GetField('validateLock',$inst).SetValue($socket,$true)
$machine.GetField('chip',$inst).SetValue($logic,$socket)
$hosts = $machine.GetField('ChipHosts',$static).GetValue($null)
$hosts.Add($socket,$logic)
$parent = [GameItem].GetProperty('parentInventory',$inst)
$parent.SetValue($readerChip,$socket)
PutInteger $cell 'power_source_item_energy' 10
foreach($case in @(@(0,50),@(1,51),@(2,52),@(49,99),@(50,100),@(-50,0))) {
    SetPerformance $case[0]
    Check ((ChipRows $readerChip)[0] -match ("\+" + $case[1] + ' 点$')) "Installed chip forecasts $($case[1]) per normal night at $($case[0])% performance"
}
SetPerformance 50
PutInteger $cell 'power_source_item_energy' 9
Check ((ChipRows $readerChip)[0] -match '\+0 点（供电不足）') 'A chip with insufficient power projects zero gain'
PutInteger $unit ([ModuleHelper]::TOTAL_PERCENTAGE_POWER_BONUS_INT) 10
Check ((ChipRows $readerChip)[0] -match '\+100 点$') 'The forecast uses the discounted actual night cost'
$null=$unit.EnableTag('BROKEN_MACHINE_TAG')
Check ((ChipRows $readerChip)[0] -match '\+0 点（机器未就绪）') 'A broken certifier projects zero gain'
$null=$unit.DisableTag('BROKEN_MACHINE_TAG')
$projected = $machine.GetMethod('ForecastChipNight',$static).Invoke($null,[object[]]@($readerChip,$null))
Check ($supplies.GetMethod('TryCharge',$static).Invoke($null,@($readerChip,$cell,9,$projected)) -and
    (ChipRows $readerChip)[3] -match '3 次$' -and (ChipRows $readerChip)[2] -match '90/100' -and
    (ChipRows $readerChip)[0] -match '供电不足' -and (ScreenReading $readerChip) -ceq '03') 'A paid night updates the chip counter and tooltip together'
PutInteger $cell 'power_source_item_energy' 9
$supplies.GetMethod('SetCount',$static).Invoke($null,@($readerChip,[long]::MaxValue))
Check (!$supplies.GetMethod('TryCharge',$static).Invoke($null,@($readerChip,$cell,9,$projected)) -and
    (ChipRows $readerChip)[0] -match '\+0 点（机器未就绪）' -and
    $readerChip.GetTagReadonly('PE_REGISTRATION_CHARGES').GetLong() -eq [long]::MaxValue -and
    $readerChip.GetTagReadonly('PE_REGISTRATION_PROGRESS').GetInt() -eq 90 -and
    $cell.GetTagReadonly('power_source_item_energy').GetInt() -eq 9) 'A full registration counter blocks an overflowing night without spending power or losing progress'
$supplies.GetMethod('SetCount',$static).Invoke($null,@($readerChip,([long]::MaxValue - 1)))
Check ((ChipRows $readerChip)[0] -match '\+100 点$' -and
    $supplies.GetMethod('TryCharge',$static).Invoke($null,@($readerChip,$cell,9,$projected)) -and
    $readerChip.GetTagReadonly('PE_REGISTRATION_CHARGES').GetLong() -eq [long]::MaxValue -and
    $readerChip.GetTagReadonly('PE_REGISTRATION_PROGRESS').GetInt() -eq 90 -and
    $cell.GetTagReadonly('power_source_item_energy').GetInt() -eq 0) 'Using a registration charge restores the exact-capacity night and debits once'
$supplies.GetMethod('SetCount',$static).Invoke($null,@($readerChip,[long]3))
PutInteger $readerChip 'PE_REGISTRATION_PROGRESS' 0
Check ((ChipRows $readerChip)[2] -match '0/100\s*\[ {10}\]') 'Zero saved progress draws the empty native bar'
$parent.SetValue($readerChip,(Slot $readerChip))
Check ((ChipRows $readerChip)[0] -match '未装机') 'An unrelated slot does not supply machine performance'
$machine.GetField('chip',$inst).SetValue($logic,(Slot $null))
PutInteger $unit ([ModuleHelper]::TOTAL_PERCENTAGE_POWER_BONUS_INT) 0
$pink = Item 'pink_injector' 3
$black = Item 'black_injector' 2
CallBrand 'Restore' @($pink)
CallBrand 'Restore' @($black)
function HighlightAt($item, [int]$performance, [int]$medicineYieldUL=20) {
    $certifierAdapter.GetMethod('CanHighlight',$static).Invoke($null,@($item,$performance,$medicineYieldUL))
}
function NeedsCert($item) {
    $certifierAdapter.GetMethod('NeedsCertificationHighlight',$static).Invoke($null,@($item))
}
$merchant = Item 'phagimycin_pill'
$null = $merchant.DisableTag('IS_OWNED_TAG')
Check (!(HighlightAt $merchant 240) -and !(HighlightAt $crafted 240) -and !(HighlightAt $nativeDose 240)) 'Merchant stock, crafted doses and counterfeits are excluded from donor highlights'
Check (!(NeedsCert $merchant) -and (NeedsCert $crafted) -and !(NeedsCert $pink) -and !(NeedsCert $black)) 'Uncertified owned medicine gets the incomplete highlight while merchant stock and intact originals do not'
$display = Item 'phagimycin_pill'
$null = $display.EnableTag('DISPLAY_ONLY_TAG')
Check (!(HighlightAt $display 240) -and !(NeedsCert $display)) 'Display-only replicas are excluded from both highlight kinds'
$incompleteCheck = Item 'pink_injector'
CallBrand 'MarkOutput' @($incompleteCheck)
Check (NeedsCert $incompleteCheck) 'Pending self-crafted drug needs certification highlight'
CallBrand 'Stamp' @($incompleteCheck,'carmicheal',$false,$false)
Check (NeedsCert $incompleteCheck) 'Poor (print-only) drug needs certification highlight'
CallBrand 'Stamp' @($incompleteCheck,'pastel',$true,$true)
Check (NeedsCert $incompleteCheck) 'Wrong-brand drug needs certification highlight'
CallBrand 'Stamp' @($incompleteCheck,'carmicheal',$false,$false)
Check (NeedsCert $incompleteCheck) 'Wrong-isotope drug needs certification highlight'
CallBrand 'Stamp' @($incompleteCheck,'carmicheal',$true,$true)
Check (!(NeedsCert $incompleteCheck)) 'Fully certified matching drug clears the incomplete highlight'
$nestedBox = Item 'test_pill_box'
$outerBox = Item 'test_tabbed_storage'
$nestedSlot = Slot $pink
$firstPage = Slot $crafted
$secondPage = Slot $nestedBox
function ContainerContent($item,$element) {
    $window = [Runtime.Serialization.FormatterServices]::GetUninitializedObject([PixelWindow])
    [PixelWindow].GetField('<childElement>k__BackingField',$inst).SetValue($window,$element)
    [GameItem].GetField('<contentWindow>k__BackingField',$inst).SetValue($item,$window)
}
$tabsType = [MachineryTabs]
$tabs = [Runtime.Serialization.FormatterServices]::GetUninitializedObject($tabsType)
$pagesField = $tabsType.GetField('tabs',$inst)
$pages = [Activator]::CreateInstance($pagesField.FieldType)
$tabType = $pagesField.FieldType.GetGenericArguments()[0]
foreach ($page in $firstPage,$secondPage) {
    $tab = [Runtime.Serialization.FormatterServices]::GetUninitializedObject($tabType)
    $tabType.GetField('page',$inst).SetValue($tab,$page)
    $pages.Add($tab)
}
$pagesField.SetValue($tabs,$pages)
ContainerContent $nestedBox $nestedSlot
ContainerContent $outerBox $tabs
$scan = $highlight.GetMethod('Scan',$static)
$pageMatches = $highlight.GetMethod('PageMatches',$static)
$matchesByNode = $highlight.GetField('matches',$static).GetValue($null)
$kindType = $mod.GetType('MedicineCraftingbyKuon.HighlightKind')
function HasFlag($value, [string]$flag) { (([int]$value) -band ([int][Enum]::Parse($kindType,$flag))) -ne 0 }
function ScanBox([int]$gate) {
    $highlight.GetField('performance',$static).SetValue($null,$gate)
    $highlight.GetField('medicineYieldUL',$static).SetValue($null,20)
    $matchesByNode.Clear()
    $scan.Invoke($null,@($outerBox))
}
$dualHit = ScanBox 100
Check ((HasFlag $dualHit 'HasDonor') -and (HasFlag $dualHit 'HasNeedsCert') -and
    (HasFlag $matchesByNode[$nestedBox] 'HasDonor') -and !(HasFlag $matchesByNode[$nestedBox] 'HasNeedsCert') -and
    (HasFlag $matchesByNode[$pink] 'Donor') -and (HasFlag $matchesByNode[$crafted] 'NeedsCert') -and
    (HasFlag ($pageMatches.Invoke($null,@($tabs,1))) 'HasDonor') -and
    (HasFlag ($pageMatches.Invoke($null,@($tabs,0))) 'HasNeedsCert')) 'Tabbed container marks donor and incomplete pages separately and combines both on the outer container'
$lowPerfHit = ScanBox 49
Check (!(HasFlag $lowPerfHit 'HasDonor') -and (HasFlag $lowPerfHit 'HasNeedsCert') -and
    ([int]$matchesByNode[$nestedBox] -eq 0)) 'Lowering machine performance clears donor container markers while preserving incomplete drug markers'
[GameSlotInventory].GetField('currentItem',$inst).SetValue($nestedSlot,$null)
[GameSlotInventory].GetField('currentItem',$inst).SetValue($firstPage,$pink)
$movedHit = ScanBox 100
Check ((HasFlag $movedHit 'HasDonor') -and !(HasFlag $movedHit 'HasNeedsCert') -and
    (HasFlag ($pageMatches.Invoke($null,@($tabs,0))) 'HasDonor') -and
    ([int]($pageMatches.Invoke($null,@($tabs,1))) -eq 0) -and
    ([int]$matchesByNode[$nestedBox] -eq 0)) 'Moving the donor between pages clears the previous tab and inner container'
[GameSlotInventory].GetField('currentItem',$inst).SetValue($firstPage,$null)
Check ([int](ScanBox 100) -eq 0) 'Removing the last highlighted drug clears the outer container'
$anchorProbe = Item 'pink_injector'
$rootRect = [Runtime.Serialization.FormatterServices]::GetUninitializedObject([UnityEngine.RectTransform])
$rotRect = [Runtime.Serialization.FormatterServices]::GetUninitializedObject([UnityEngine.RectTransform])
$rootNode = [Runtime.Serialization.FormatterServices]::GetUninitializedObject([TreeNodeRender])
$rotatedNode = [Runtime.Serialization.FormatterServices]::GetUninitializedObject([TreeNodeRender])
[TreeNodeRender].GetField('<rectTransform>k__BackingField',$inst).SetValue($rootNode,$rootRect)
[TreeNodeRender].GetField('<rectTransform>k__BackingField',$inst).SetValue($rotatedNode,$rotRect)
[GameItemElement].GetField('<middle>k__BackingField',$inst).SetValue($anchorProbe,$rootNode)
[GameItemElement].GetField('<rotator>k__BackingField',$inst).SetValue($anchorProbe,$rotatedNode)
$chooseAnchor = $highlight.GetMethod('FrameAnchor',$static)
foreach ($orientation in 0,1,2,3) {
    $shape = [GridShapeBuilder]::new().SetDataFill(4,1).SetOrientation($orientation).Build()
    [GameItem].GetField('<shape>k__BackingField',$inst).SetValue($anchorProbe,$shape)
    if ($orientation -eq 0) { $expectedAnchor = $rootRect } else { $expectedAnchor = $rotRect }
    $actualAnchor = $chooseAnchor.Invoke($null,@($anchorProbe))
    Check ([object]::ReferenceEquals($expectedAnchor,$actualAnchor)) "The syringe marker attaches flush to root/rotator anchor for orientation $orientation"
}
$tray.Add($pink); $tray.Add($black); $tray.Add($drug)
PutInteger $cell 'power_source_item_energy' 200
SetQuality 240
SetPerformance 0
Check ((PlanFields (ExtractPlan) 'Reason') -eq '请提高机器性能后再提取') 'High quality alone cannot unlock either extraction issuer'
SetQuality 0
foreach ($case in @(@(49,0),@(50,3),@(119,3),@(120,5))) {
    SetPerformance $case[0]
    Check ((HighlightAt $pink $case[0]) -eq ($case[0] -ge 50) -and
        (HighlightAt $black $case[0]) -eq ($case[0] -ge 120)) "Donor highlights follow the two extraction gates at +$($case[0])% performance"
    Check ((PlanFields (ExtractPlan) 'Count') -eq $case[1]) "Extraction at +$($case[0])% performance and zero quality processes $($case[1]) originals"
    if ($case[0] -eq 119) {
        Check (((PlanFields (ExtractPlan) 'Locked') -join '') -match '需 120% 性能') 'Mixed batches name performance for the locked issuer'
    }
}
PutInteger $cell 'power_source_item_energy' 11
Check ((PlanFields (ExtractPlan) 'Reason') -match '电量不足') 'Mixed extraction requires a single machine cycle'
PutInteger $cell 'power_source_item_energy' 12
$extractPlan = ExtractPlan
Check ($null -eq (PlanFields $extractPlan 'Reason') -and (PlanFields $extractPlan 'Power') -eq 12) 'Exactly 12 kJ suffices for five mixed-company originals without a plate'
$receipt = $machine.GetMethod('ExtractionAmounts',$static).Invoke($null,@($extractPlan))
Check ($receipt.Contains('卡迈克尔制药 60 µL') -and $receipt.Contains('帕斯泰尔公司 40 µL')) 'Extraction quotes both companies independently of the plate'
foreach ($plateId in 'PE_carmicheal_certificate_master','PE_pastel_certificate_master') {
    $machine.GetField('plate',$inst).SetValue($logic,(Slot (Item $plateId)))
    $mixedIssuers = ExtractPlan
    $gains = PlanFields $mixedIssuers 'ExtractedUL'
    Check ($null -eq (PlanFields $mixedIssuers 'Reason') -and $gains.Count -eq 2 -and
        $gains['carmicheal'] -eq 60 -and $gains['pastel'] -eq 40 -and (PlanFields $mixedIssuers 'Power') -eq 12) "The $plateId plate allows the same mixed batch and credits both issuing companies"
}
$machine.GetField('plate',$inst).SetValue($logic,(Slot $null))
PutInteger $unit ([ModuleHelper]::TOTAL_PERCENTAGE_POWER_BONUS_INT) 50
Check ((PlanFields (ExtractPlan) 'Power') -eq 6) 'Efficiency discounts the entire extraction cycle once'
PutInteger $unit ([ModuleHelper]::TOTAL_PERCENTAGE_POWER_BONUS_INT) 0
PutInteger $cell 'power_source_item_energy' 0
Check (!(Commit $extractPlan)) 'Failed extraction rolls back'
Check ((HighlightAt $pink 240) -and (HighlightAt $black 240)) 'Unpaid extraction leaves both donor highlights eligible'
Check ((CallBrand 'CanExtract' @($pink)) -and (CallBrand 'CanExtract' @($black)) -and (Stock $unit 'carmicheal') -eq 0 -and (Stock $unit 'pastel') -eq 0) 'Unpaid extraction leaves original credentials and stock intact'
PutInteger $cell 'power_source_item_energy' 100
Check (Commit (ExtractPlan)) 'Paid extraction commits both stacks'
Check ((Stock $unit 'carmicheal') -eq 60 -and (Stock $unit 'pastel') -eq 40 -and $cell.GetTagReadonly('power_source_item_energy').GetInt() -eq 88) 'Five doses credit both manufacturers and debit a single 12 kJ cycle'
Check ((PlanFields (ExtractPlan) 'Count') -eq 0 -and $pink.unitCount -eq 3 -and $black.unitCount -eq 2) 'Original stacks survive and cannot be extracted twice'
Display $black '联网认证' '原厂' 'pastel'
CheckExtractionLabel $black '已提取标志性同位素' 'LightGray'
$splitDonor = Item 'black_injector'
CallStacking 'Split' @($black,$splitDonor)
CallBrand 'Stamp' @($splitDonor,'pastel',$true,$false)
CheckExtractionLabel $splitDonor '已提取标志性同位素' 'LightGray'
Check (!(HighlightAt $black 240) -and !(HighlightAt $splitDonor 240) -and
    (CallBrand 'Status' @($splitDonor)).ToString() -ceq 'Correct') 'Paid extraction removes the highlight, including after splitting and completing certification again'
$savedDonor = [SaveItemNode]::new()
$savedDonor.itemState = $splitDonor.state.Clone()
$savedDonor.OnBeforeSerialize()
$savedDonor.OnAfterDeserialize()
$restoredDonor = Item 'black_injector'
$restoredDonor.state = $savedDonor.itemState
CallBrand 'Restore' @($restoredDonor)
CheckExtractionLabel $restoredDonor '已提取标志性同位素' 'LightGray'
Check (!(HighlightAt $restoredDonor 240)) 'Loading a fully certified former donor preserves its spent isotope status'
$tray.Clear()
foreach ($stack in $stacks) { CallBrand 'MarkOutput' @($stack); $tray.Add($stack) }
$master = Item 'PE_pastel_certificate_master'
$machine.GetField('plate',$inst).SetValue($logic,(Slot $master))
Check ((PlanFields (CertPlan) 'Reason') -eq '请提高机器质量后再认证') 'High performance alone cannot certify Synaprest'
Check (((PlanFields (CertPlan) 'Locked') -join '') -match '需 100% 质量') 'The certification button names quality for a locked drug'
SetPerformance 0
SetQuality 200
Check ((PlanFields (CertPlan) 'Reason') -match '不足 200') 'At zero efficiency ten doses require 200 µL'
PutInteger $unit ([ModuleHelper]::TOTAL_PERCENTAGE_POWER_BONUS_INT) -50
$negativePlan=CertPlan
Check ((PlanFields $negativePlan 'Power') -eq 18 -and (PlanFields $negativePlan 'UnitIsotopeUL') -eq 20) 'Negative efficiency increases energy cost without increasing the dose cost'
PutInteger $unit ([ModuleHelper]::TOTAL_PERCENTAGE_POWER_BONUS_INT) 150
Check ((PlanFields (CertPlan) 'Reason') -match '不足 50') 'Other issuer stock cannot cover a shortfall'
$insufficient=CertPlan
Check (!(Commit $insufficient) -and (Stock $unit 'pastel') -eq 40 -and (PlanFields (CertPlan) 'IrradiatedUnits') -eq 10) 'Insufficient issuer stock leaves the entire batch pending'
$master = Item 'PE_carmicheal_certificate_master'
$machine.GetField('plate',$inst).SetValue($logic,(Slot $master))
$certPlan = CertPlan
Check ($null -eq (PlanFields $certPlan 'Reason')) 'Plain plate selects its corporate machine balance'
PutInteger $cell 'power_source_item_energy' 0
Check (!(Commit $certPlan) -and (Stock $unit 'carmicheal') -eq 60) 'Unpaid certification refunds the stock'
PutInteger $cell 'power_source_item_energy' 12
Check (Commit (CertPlan)) 'Ten doses in two stacks are certified'
Check ((Stock $unit 'carmicheal') -eq 10 -and (Stock $unit 'pastel') -eq 40) 'Ten doses at maximum efficiency debit 50 µL only from the plate issuer'
PutInteger $unit ([ModuleHelper]::TOTAL_PERCENTAGE_POWER_BONUS_INT) 0

$plates = $mod.GetType('MedicineCraftingbyKuon.CompanyPlates')
$otherMachine = Item $unit.identifier
Check ((Stock $otherMachine 'carmicheal') -eq 0 -and (Stock $otherMachine 'pastel') -eq 0) 'Each machine has its own isotope balances'
$saved = [SaveItemNode]::new()
$saved.itemState = $unit.state.Clone()
$saved.OnBeforeSerialize()
$saved.OnAfterDeserialize()
$loaded = Item $unit.identifier
$loaded.state = $saved.itemState
Check ((Stock $loaded 'carmicheal') -eq 10 -and (Stock $loaded 'pastel') -eq 40) 'Both balances survive native save-node serialization'
$centrifuge = $mod.GetType('MedicineCraftingbyKuon.Centrifuge')
$ratings = $centrifuge.GetMethod('Ratings',$static).Invoke($null,@(0,240,0))
$bottle = Item 'empty_bottle'
$null = $bottle.EnableTag('LIQUID_CONTAINER_TAG')
$refused = $mod.GetType('MedicineCraftingbyKuon.CentrifugeAdapter').GetMethod('Preview',$static).Invoke($null,@($black,$bottle,$cell,$ratings))
Check (!$refused.GetType().GetProperty('Valid',$inst).GetValue($refused)) 'Centrifuge rejects a finished drug as input'

function CapabilityText([int]$q,[int]$p) { $machine.GetMethod('CapabilityText',$static).Invoke($null,@($q,$p)) -replace '<[^>]+>','' }
Check ((CapabilityText -1 0) -match '可认证的药品：无\n还差 1% 质量即可认证噬菌霉素片') 'Negative quality shows the first reachable drug'
Check ((CapabilityText 24 120) -match '噬菌霉素片、纳洛通\n还差 1% 质量即可认证奥克西莫' -and (CapabilityText 24 120) -notmatch '可提取') 'Next drug still needs quality after both extraction issuers unlock'
$qualityReadout = CapabilityText 50 0
Check ($qualityReadout -match '免疫宁' -and $qualityReadout -match '纳洛通' -and $qualityReadout -match '蓝血' -and
    $qualityReadout -match '还差 50% 质量即可认证塞纳普斯') 'Quality readout follows the actual drug gates'
Check ((CapabilityText 0 49) -match '还差 1% 性能即可提取卡迈克尔制药的认证用标志性同位素') 'First extraction threshold names performance'
Check ((CapabilityText 0 50) -match '还差 30% 性能即可提取阿什文医疗的认证用标志性同位素') 'Ashvin Medical appears after Carmicheal unlocks'
Check ((CapabilityText 0 80) -match '还差 40% 性能即可提取帕斯泰尔公司的认证用标志性同位素') 'Pastel appears after Ashvin Medical unlocks'
Check ((CapabilityText 350 100) -notmatch '质量即可认证' -and (CapabilityText 350 100) -match '还差 20% 性能即可提取帕斯泰尔公司') 'The screenshot case uses performance independently of quality'
Check ((CapabilityText 200 240) -notmatch '还差' -and (CapabilityText 200 240) -match '塞纳普斯') 'Both hints disappear at their respective final thresholds'
$effects = $mod.GetType('MedicineCraftingbyKuon.MachineBonusTooltip')
function BonusRows($item) {
    $builder = [RichTextBuilder]::new(120)
    if ($effects.GetMethod('Prefix',$static).Invoke($null,@($builder,$item))) { return 'vanilla' }
    $slices = [RichTextBuilder].GetField('slices',$inst).GetValue($builder)
    return (($slices | ForEach-Object { if ($_.isNewLine) { "`n" } else { $_.text } }) -join '')
}
$rotor=Item 'PE_centrifuge'
foreach($i in $rotor,$unit){
    $null=$i.state.GetTag([ModuleHelper]::IS_RECEIVING_BONUS_FROM_MODULE_BOOL).Enable().SetBool($true)
    PutInteger $i ([ModuleHelper]::TOTAL_PERCENTAGE_PERFORMANCE_BONUS_INT) 100
    PutInteger $i ([ModuleHelper]::TOTAL_PERCENTAGE_POWER_BONUS_INT) 224
    PutInteger $i ([ModuleHelper]::TOTAL_PERCENTAGE_QUALITY_BONUS_INT) 49
}
$rows=BonusRows $rotor
Check ($rows -match '性能 +\+100% +单次上限 20→40 mL\n效率 +\+224% +每次耗电 12→1 kJ\n质量 +\+49% +最低粒径 180→131') 'Centrifuge native tooltip pairs each nonzero stat with its actual effect on the same row'
$rows=BonusRows $unit
Check ($rows -match '性能 +\+100% +每晚破解进度积攒 \+100 点\n效率 +\+224% +每批认证耗电 1 kJ，每晚破解耗电 −90%，辐照每件消耗同位素 −75%\n质量 +\+49% +可认证 3/6 种药品') 'Above-cap efficiency shows the separate energy and irradiation floors'
SetPerformance 480
SetQuality 240
PutInteger $unit ([ModuleHelper]::TOTAL_PERCENTAGE_POWER_BONUS_INT) 64
$rows=BonusRows $unit
Check ($rows -match '性能 +\+480% +每晚破解进度积攒 \+480 点\n效率 +\+64% +每批认证耗电 5 kJ，每晚破解耗电 −60%，辐照每件消耗同位素 −60%\n质量 +\+240% +可认证 6/6 种药品') 'Screenshot module combination renders the requested three rows'
$night=$machine.GetMethod('NightRatings',$inst).Invoke($logic,@())
$batch=CertPlan
Check ((PlanFields $batch 'Power') -eq 5 -and (PlanFields $batch 'UnitIsotopeUL') -eq 8 -and
    (PlanFields $night 'NightPower') -eq 4 -and (PlanFields $night 'NightGain') -eq 530) 'Screenshot readout agrees with the batch plan and nightly operation'
PutInteger $unit ([ModuleHelper]::TOTAL_PERCENTAGE_POWER_BONUS_INT) 1
Check ((BonusRows $unit).Contains('每批认证耗电 12 kJ，每晚破解耗电 0%，辐照每件消耗同位素 0%')) 'A small efficiency bonus that changes no costs shows unsigned zero'
SetPerformance -200
SetQuality -1
PutInteger $unit ([ModuleHelper]::TOTAL_PERCENTAGE_POWER_BONUS_INT) -50
$rows=BonusRows $unit
Check ($rows -match '性能 +-200% +每晚破解进度积攒 −50 点\n效率 +-50% +每批认证耗电 18 kJ，每晚破解耗电 \+50%，辐照每件消耗同位素 0%\n质量 +-1% +可认证 0/6 种药品') 'Negative modules respect the progress floor and increase only actual energy costs'
Check ((BonusRows (Item 'desequencer')) -ceq 'vanilla') 'Vanilla machines keep their original tooltip path'
SetQuality 200
SetPerformance 0
PutInteger $unit ([ModuleHelper]::TOTAL_PERCENTAGE_POWER_BONUS_INT) 0
Check ((BonusRows $unit) -notmatch '性能|效率' -and (BonusRows $unit) -match '质量 +\+200% +可认证 6/6 种药品') 'Zero bonuses do not create duplicate or empty stat rows'
$external = Item 'test_external_master'
$external.EnableManufacturer('test_company')
Check ($null -eq $plates.GetMethod('Company',$static).Invoke($null,@($external))) 'Ordinary manufactured items cannot be used as plates'
$null = $external.EnableTag('PE_PHARMA_CERTIFICATE_TEMPLATE')
$null = $external.ModifyTag('PE_PHARMA_COMPANY_NAME', [Action[TagState]] {param($s) $null = $s.Enable().SetString('测试制药')})
Check ($plates.GetMethod('Company',$static).Invoke($null,@($external)) -ceq 'test_company' -and
    $plates.GetMethod('CompanyName',$static).Invoke($null,@('test_company',$external)) -ceq '测试制药') 'Third-party plate supplies its issuer and display name'
$machine.GetField('plate',$inst).SetValue($logic,(Slot $external))
$testChip=Item 'PE_network_registration_chip'
$null=$testChip.ModifyTag('PE_REGISTRATION_CHARGES',[Action[TagState]] {param($s) $null=$s.Enable().SetLong(3)})
$machine.GetField('chip',$inst).SetValue($logic,(Slot $testChip))
PutInteger $cell 'power_source_item_energy' 100
$null=$unit.ModifyTag('PE_CERTIFIER_CARMICHEAL_UL',[Action[TagState]] {param($s) $null=$s.Enable().SetLong(250)})
Check ((PlanFields (CertPlan 1) 'Reason') -match '不足 200') 'New issuer cannot spend either original issuer balance'
function PlateLine($issuer,$label) {
    $machine.GetMethod('PlateReadout',$inst).Invoke($logic,@($issuer,$label)) -replace '<[^>]+>',''
}
function Tip($mode,$batch) {
    $machine.GetMethod('CertificationTip',$static).Invoke($null,@([Enum]::ToObject($modeType,[int]$mode),'测试制药',$batch))
}
Check ((PlateLine 'carmicheal' '卡迈克尔制药') -ceq '已放入的母版：卡迈克尔制药　可用同位素 250 µL' -and
    (PlateLine 'pastel' '帕斯泰尔公司') -ceq '已放入的母版：帕斯泰尔公司　可用同位素 40 µL' -and
    (PlateLine $null '无') -ceq '已放入的母版：无') 'Swapping or removing the plate switches the stock on the same line'
foreach ($mode in 0..3) {
    foreach ($stack in $stacks) {CallBrand 'MarkOutput' @($stack)}
    $null=$unit.ModifyTag('PE_CERTIFIER_ISSUER_UL_test_company',[Action[TagState]] {param($s) $null=$s.Enable().SetLong(200)})
    $before=$testChip.GetTagReadonly('PE_REGISTRATION_CHARGES').GetLong()
    $p=CertPlan $mode
    $tip=Tip $mode $p
    Check ($tip -match '10 件(待认证)?药品' -and $tip.Contains('测试制药') -and
        !$tip.Contains('库存') -and !$tip.Contains('可用同位素') -and
        $tip.Contains('每件 20 微升，共消耗测试制药同位素 200 微升') -eq [bool]($mode -band 1) -and
        $tip.Contains('入侵测试制药数据库') -eq [bool]($mode -band 2)) "Tooltip for mode $mode quotes the selected issuer, batch and costs"
    Check ($null -eq (PlanFields $p 'Reason') -and (Commit $p)) "Independent operation $mode commits"
    $label = if ($mode -band 1) { '厂标不符、同位素不符' } else { '厂标不符' }
    Check ((HeaderLabel $stacks[0]) -ceq $label -and
        $stacks[0].GetTagReadonly('manufacturer').GetString() -ceq 'test_company' -and
        ((CallItemAdapter 'Credential' @($stacks[0],'PE_PHARMA_ISOTOPE_V2')) -ceq 'test_company') -eq [bool]($mode -band 1) -and
        ((CallItemAdapter 'Credential' @($stacks[0],'PE_PHARMA_NETWORK_V2')) -ceq 'test_company') -eq [bool]($mode -band 2)) "Operation $mode stamps the displayed issuer and records selected credentials without falsely marking cross-company isotope complete"
    Check ((Stock $unit 'test_company') -eq (200-200*($mode -band 1)) -and
        $testChip.GetTagReadonly('PE_REGISTRATION_CHARGES').GetLong() -eq ($before-(($mode -band 2)/2)) -and
        (Stock $unit 'carmicheal') -eq 250) "Operation $mode only debits the selected credentials"
}
foreach ($stack in $stacks) { CallBrand 'RemovePrint' @($stack) }
Check ((Tip 3 (CertPlan 3)) -match '只需补印厂标' -and (Tip 3 (CertPlan 3)) -notmatch '消耗') 'Matching credentials only need a reprint'
foreach ($stack in $stacks) {
    CallBrand 'MarkOutput' @($stack)
    CallBrand 'Stamp' @($stack,'test_company',$true,$false)
}
$upgrade=Tip 3 (CertPlan 3)
Check ($upgrade.Contains('1 次登记') -and !$upgrade.Contains('微升')) 'A network-only upgrade quotes no isotope fee'
$tray.Clear()
Check ((Tip 1 (CertPlan 1)) -notmatch '0 件') 'An empty tray explains the action without quoting a fictitious batch'
$tray.Add($stacks[0]); $tray.Add($stacks[1])
CallBrand 'Stamp' @($stacks[0],'test_company',$true,$true)
SetQuality 0
$p=CertPlan 3
Check ((PlanFields $p 'BelowGate') -eq $stacks[1].unitCount -and (PlanFields $p 'Count') -eq 0) 'Only unfinished doses count toward the quality warning'
CallBrand 'Stamp' @($stacks[1],'test_company',$true,$true)
Check ((PlanFields (CertPlan 3) 'BelowGate') -eq 0) 'Fully certified drugs produce no quality warning on this plate'

$tray.Clear()
$original = Item 'pink_injector' 3
CallBrand 'Restore' @($original)
$tray.Add($original)
$master = Item 'PE_carmicheal_certificate_master'
$machine.GetField('plate',$inst).SetValue($logic,(Slot $master))
$machine.GetField('chip',$inst).SetValue($logic,(Slot $null))
SetQuality 200
SetPerformance 240
PutInteger $cell 'power_source_item_energy' 100
$tray.Clear()
foreach ($id in 'unlicensed_phagimycin_pill','pink_injector','large_purple_injector') {
    $dose=Item $id
    CallBrand 'MarkOutput' @($dose)
    $tray.Add($dose)
}
$stockBefore=Stock $unit 'carmicheal'
$batch=CertPlan 3
Check ((PlanFields $batch 'IrradiatedUnits') -eq 3 -and !(PlanFields $batch 'Network') -and (Commit $batch) -and
    (Stock $unit 'carmicheal') -eq ($stockBefore-60) -and $cell.GetTagReadonly('power_source_item_energy').GetInt() -eq 88) 'One offline batch certifies the pill, Oxymo and Immunivax for exactly 60 uL and one 12 kJ cycle'
foreach ($dose in $tray) {
    Check ((CallBrand 'Status' @($dose)).ToString() -ceq 'Correct' -and
        !$dose.IsTag('PE_PHARMA_NETWORK_V2')) "Offline certified $($dose.identifier) has no registry entry"
}
$tray.Clear(); $tray.Add($original)
Check (Commit (ExtractPlan)) 'Extracts the isotope from factory Oxymo via the machine'
Display $original '仅有厂标' '原厂' 'carmicheal'
$beforeStock = Stock $unit 'carmicheal'
$p = CertPlan 1
Check ($null -eq (PlanFields $p 'Reason') -and (Commit $p)) 'The machine restores factory isotope without a registration chip'
Display $original '完整认证' '原厂' 'carmicheal'
Check ((CallBrand 'Status' @($original)).ToString() -ceq 'Correct' -and
    $null -eq $original.FindItemFeatureByID('PE_PHARMA_PARTIAL_CERT') -and
    (Stock $unit 'carmicheal') -eq ($beforeStock-60) -and !(CallBrand 'CanExtract' @($original)) -and
    (PlanFields (CertPlan 3) 'Count') -eq 0) 'Re-irradiation restores the normal grade, charges once and keeps the one-time extraction marker'

$tray.Clear()
$original = Item 'black_injector'
CallBrand 'Restore' @($original)
$tray.Add($original)
Check ((Commit (ExtractPlan)) -and (Commit (CertPlan 1))) 'A factory dose can also be re-irradiated with a different plate'
Display $original '厂标不符、同位素不符' '原厂' 'carmicheal'
Check ((CallBrand 'Status' @($original)).ToString() -ceq 'Wrong' -and
    (CallItemAdapter 'Credential' @($original,'PE_PHARMA_ISOTOPE_V2')) -ceq 'carmicheal' -and
    (CallItemAdapter 'Credential' @($original,'PE_PHARMA_NETWORK_V2')) -ceq 'pastel') 'Wrong packaging is identified first while mismatched isotope is tracked'
$machine.GetField('plate',$inst).SetValue($logic,(Slot (Item 'PE_pastel_certificate_master')))
$reprintOnly = CertPlan 0
Check ((Commit $reprintOnly) -and (CallBrand 'Status' @($original)).ToString() -ceq 'WrongIsotope') 'Reprinting the patent plate alone still exposes the mismatched isotope to chem analyzers'
$beforePastelStock = Stock $unit 'pastel'
$p = CertPlan 3
Check (!(PlanFields $p 'Network') -and (PlanFields $p 'IrradiatedUnits') -eq 1 -and (Commit $p) -and
    (Stock $unit 'pastel') -eq ($beforePastelStock - 20) -and
    (CallBrand 'Status' @($original)).ToString() -ceq 'Correct') 'Full certification with the patent plate overwrites mismatched isotope while keeping network registration'
$saved = [SaveItemNode]::new()
$saved.itemState = $original.state
$saved.OnBeforeSerialize()
$saved.OnAfterDeserialize()
$loadedOriginal = Item 'black_injector'
$loadedOriginal.state = $saved.itemState
CallBrand 'Restore' @($loadedOriginal)
Display $loadedOriginal '完整认证' '原厂' 'pastel'
Check ((CallBrand 'Status' @($loadedOriginal)).ToString() -ceq 'Correct' -and !(CallBrand 'CanExtract' @($loadedOriginal))) 'Reloading retains complete certification and the extraction limit'

$machine.GetField('plate',$inst).SetValue($logic,(Slot $master))
$fromOtherPlate = Item 'pink_injector'
CallBrand 'MarkOutput' @($fromOtherPlate)
CallBrand 'Stamp' @($fromOtherPlate,'pastel',$false,$true)
$needsNetwork = Item 'pink_injector'
CallBrand 'MarkOutput' @($needsNetwork)
CallBrand 'Stamp' @($needsNetwork,'pastel',$true,$false)
$tray.Clear()
$tray.Add($fromOtherPlate); $tray.Add($needsNetwork)
$machine.GetField('chip',$inst).SetValue($logic,(Slot $testChip))
$supplies.GetMethod('SetCount',$static).Invoke($null,@($testChip,[long]2))
$beforeStock = Stock $unit 'carmicheal'
$mixed=CertPlan 3
Check ((Tip 3 $mixed) -match '本批 2 件药品进行同位素辐照认证' -and (Tip 3 $mixed) -notmatch '登记|数据库' -and
    (PlanFields $mixed 'Count') -eq 2 -and !(PlanFields $mixed 'Network')) 'Carmicheal full certification quotes only isotope work for missing or mismatched isotopes'
$remainingPower=$cell.GetTagReadonly('power_source_item_energy').GetInt()
PutInteger $cell 'power_source_item_energy' 0
Check (!(Commit $mixed) -and (ScreenReading $testChip) -ceq '02' -and (Stock $unit 'carmicheal') -eq $beforeStock) 'Failed payment restores both the visible chip counter and the isotope inventory'
PutInteger $cell 'power_source_item_energy' $remainingPower
$machine.GetField('chip',$inst).SetValue($logic,(Slot $null))
Check (Commit (CertPlan 3)) 'Carmicheal full certification repairs both doses without an installed chip'
foreach ($item in $tray) {
    Display $item '完整认证' '非原厂' 'carmicheal'
    Check ((CallBrand 'Status' @($item)).ToString() -ceq 'Correct' -and $null -eq $item.FindItemFeatureByID('PE_PHARMA_PARTIAL_CERT') -and $null -eq $item.FindItemFeatureByID('PE_PHARMA_WRONG_ISOTOPE')) 'Completed Carmicheal credentials clear all partial and mismatched-isotope defects'
}
Check ((CallItemAdapter 'Credential' @($fromOtherPlate,'PE_PHARMA_NETWORK_V2')) -ceq 'pastel' -and
    (CallItemAdapter 'Credential' @($fromOtherPlate,'PE_PHARMA_ISOTOPE_V2')) -ceq 'carmicheal' -and
    (CallItemAdapter 'Credential' @($needsNetwork,'PE_PHARMA_ISOTOPE_V2')) -ceq 'carmicheal' -and
    !(CallItemAdapter 'HasCredential' @($needsNetwork,'PE_PHARMA_NETWORK_V2')) -and
    (Stock $unit 'carmicheal') -eq ($beforeStock-40) -and $testChip.GetTagReadonly('PE_REGISTRATION_CHARGES').GetLong() -eq 2 -and
    (PlanFields (CertPlan 3) 'Count') -eq 0) 'Carmicheal preserves an existing registry entry, leaves a missing one empty, and spends only the quoted isotope and power'
$tray.Clear()
PutInteger $cell 'power_source_item_energy' 100
$mixedPink = Item 'pink_injector'
$mixedBlack = Item 'black_injector'
CallBrand 'MarkOutput' @($mixedPink); CallBrand 'MarkOutput' @($mixedBlack)
$tray.Add($mixedPink); $tray.Add($mixedBlack)
$machine.GetField('chip',$inst).SetValue($logic,(Slot $testChip))
$supplies.GetMethod('SetCount',$static).Invoke($null,@($testChip,[long]2))
SetQuality 100
$offline = CertPlan 2
$registryButton = [Runtime.Serialization.FormatterServices]::GetUninitializedObject([MachineryButton])
$setButton = $machine.GetMethod('UpdateButton',$static)
$setButton.Invoke($null,@($registryButton,(Tip 2 $offline),$offline))
Check ($registryButton.isDisabled -and $registryButton.HasTooltip() -and $registryButton.description -ceq '卡迈克尔制药中低端产线无需联网认证。') 'The disabled registry button shows only the Carmicheal product-line notice'
$powerBefore = $cell.GetTagReadonly('power_source_item_energy').GetInt()
Check ((PlanFields $offline 'Reason') -ceq '卡迈克尔制药中低端产线无需联网认证。' -and !(Commit $offline) -and
    !(PlanFields $offline 'Network') -and $cell.GetTagReadonly('power_source_item_energy').GetInt() -eq $powerBefore -and
    (ScreenReading $testChip) -ceq '02' -and !(CallItemAdapter 'HasCredential' @($mixedPink,'PE_PHARMA_BRAND_STAMP')) -and
    !(CallItemAdapter 'HasCredential' @($mixedBlack,'PE_PHARMA_BRAND_STAMP'))) 'A charged chip cannot enable registry with a Carmicheal plate or stamp either drug in a mixed tray'
$beforeWrong = Stock $unit 'carmicheal'
Check ((Commit (CertPlan 3)) -and (CallBrand 'Status' @($mixedPink)).ToString() -ceq 'Correct' -and
    (CallBrand 'Status' @($mixedBlack)).ToString() -ceq 'Wrong' -and !(CallItemAdapter 'HasCredential' @($mixedBlack,'PE_PHARMA_NETWORK_V2')) -and
    (Stock $unit 'carmicheal') -eq ($beforeWrong-40) -and (ScreenReading $testChip) -ceq '02') 'Full mode on a Carmicheal plate cannot register even a Pastel drug'
$tray.Clear()
Check ((PlanFields (CertPlan 2) 'Reason') -ceq '卡迈克尔制药中低端产线无需联网认证。' -and
    (Tip 3 (CertPlan 3)) -notmatch '芯片|登记|数据库') 'Empty tray with a Carmicheal plate explains the offline service without quoting a registry fee'
$tray.Add($mixedPink); $tray.Add($mixedBlack)
$machine.GetField('plate',$inst).SetValue($logic,(Slot (Item 'PE_pastel_certificate_master')))
SetQuality 50
$partialNet = CertPlan 2
$setButton.Invoke($null,@($registryButton,(Tip 2 $partialNet),$partialNet))
Check (!$registryButton.isDisabled -and $registryButton.HasTooltip() -and $registryButton.description.Contains('1 次登记')) 'Switching plates enables the same button with its live registry quote'
$machine.GetField('plate',$inst).SetValue($logic,(Slot $master))
Check (!(Commit $partialNet) -and (ScreenReading $testChip) -ceq '02') 'A Pastel registry quote cannot execute after a Carmicheal plate is inserted'
$machine.GetField('plate',$inst).SetValue($logic,(Slot (Item 'PE_pastel_certificate_master')))
$machine.GetField('chip',$inst).SetValue($logic,(Slot $null))
SetQuality 100
$pastelStock = Stock $unit 'pastel'
$null=$unit.ModifyTag('PE_CERTIFIER_PASTEL_UL',[Action[TagState]] {param($s) $null=$s.Enable().SetLong(200)})
$pastelWithoutChip = CertPlan 3
Check ((PlanFields $pastelWithoutChip 'Network') -and (PlanFields $pastelWithoutChip 'Reason') -match '芯片可用 0 次' -and
    !(Commit $pastelWithoutChip) -and !(CallItemAdapter 'HasCredential' @($mixedBlack,'PE_PHARMA_NETWORK_V2'))) 'Full certification cannot register a Pastel dose without a chip'
$null=$unit.ModifyTag('PE_CERTIFIER_PASTEL_UL',[Action[TagState]] {param($s) $null=$s.Enable().SetLong($pastelStock)})
$machine.GetField('chip',$inst).SetValue($logic,(Slot $testChip))
SetQuality 50
Check ((PlanFields $partialNet 'Count') -eq 1 -and (PlanFields $partialNet 'BelowGate') -eq 1 -and (Commit $partialNet)) 'Mixed-brand network registration at 50% quality certifies only eligible drugs'
SetQuality 100
$restNet = CertPlan 2
Check ((PlanFields $restNet 'Count') -eq 1 -and (PlanFields $restNet 'Network') -and (Commit $restNet)) 'Raising quality to 100% registers the remaining Synaprest without re-charging already registered Oxymo'

foreach ($case in @(@(4,2),@(7,2),@(8,3))) {
    PutInteger $unit 'PE_CERTIFIER_TRAY_INGOTS' $case[0]
    $rate = $case[1]
    foreach ($mode in 2,3) {
        $tray.Clear()
        $dose = Item 'black_injector' 5
        CallBrand 'MarkOutput' @($dose)
        CallBrand 'Stamp' @($dose,'pastel',$true,$false)
        $tray.Add($dose)
        $supplies.GetMethod('SetCount',$static).Invoke($null,@($testChip,[long]($rate-1)))
        PutInteger $cell 'power_source_item_energy' 12
        $quote = CertPlan $mode
        Check ((PlanFields $quote 'Reason') -match "需要 $rate 次.*可用 $($rate-1) 次" -and !(Commit $quote)) "An expanded tray blocks mode $mode when one charge short at rate $rate"
        $supplies.GetMethod('SetCount',$static).Invoke($null,@($testChip,[long]$rate))
        $quote = CertPlan $mode
        PutInteger $cell 'power_source_item_energy' 0
        Check (!(Commit $quote) -and $testChip.GetTagReadonly('PE_REGISTRATION_CHARGES').GetLong() -eq $rate -and
            !(CallItemAdapter 'HasCredential' @($dose,'PE_PHARMA_NETWORK_V2'))) "A failed power draw refunds all $rate charges and leaves five doses unregistered"
        PutInteger $cell 'power_source_item_energy' 24
        $attempts = [IsotopeDebitProbe]::Attempts
        $beforeGrade = CallBrand 'Status' @($dose)
        $beforeStock = Stock $unit 'pastel'
        try {
            [IsotopeDebitProbe]::Decline = $true
            Check (!(Commit $quote) -and [IsotopeDebitProbe]::Attempts -eq ($attempts + 1) -and
                $testChip.GetTagReadonly('PE_REGISTRATION_CHARGES').GetLong() -eq $rate -and
                $cell.GetTagReadonly('power_source_item_energy').GetInt() -eq 24 -and (Stock $unit 'pastel') -eq $beforeStock -and
                $dose.unitCount -eq 5 -and (CallBrand 'Status' @($dose)) -eq $beforeGrade -and
                !(CallItemAdapter 'HasCredential' @($dose,'PE_PHARMA_NETWORK_V2'))) "A refused final mode $mode debit rolls back the stamp state and all $rate registration charges"
        } finally { [IsotopeDebitProbe]::Decline = $false }
        Check ((Tip $mode $quote).Contains("$rate 次登记") -and (Commit $quote) -and
            $testChip.GetTagReadonly('PE_REGISTRATION_CHARGES').GetLong() -eq 0) "Mode $mode quotes and debits $rate charges once for the whole stack"
        CallBrand 'RemovePrint' @($dose)
        Check ((Commit (CertPlan $mode)) -and $testChip.GetTagReadonly('PE_REGISTRATION_CHARGES').GetLong() -eq 0) 'Reprinting already registered medicine works with an empty chip'
    }
}
PutInteger $unit 'PE_CERTIFIER_TRAY_INGOTS' 0
$machine.GetField('plate',$inst).SetValue($logic,(Slot (Item 'PE_pastel_certificate_master')))
$tray.Clear(); $tray.Add($mixedBlack)
$finishBlack = CertPlan 3
Check (!(PlanFields $finishBlack 'Network') -and (PlanFields $finishBlack 'IrradiatedUnits') -eq 1) 'An already registered Pastel dose requires only its missing native isotope'
$tray.Clear(); $tray.Add($needsNetwork)
$needsNetwork.RemoveFeatureByCategory('PE_PHARMA_BRAND_AUTHENTICITY')
foreach ($i in 1..2) {
    $stale = [ItemFeature]::new('PE_PHARMA_BRAND_AUTHENTICITY')
    $stale.identifier = 'PE_PHARMA_PARTIAL_CERT'
    $needsNetwork.itemFeatures.Add($stale)
}
CallBrand 'Restore' @($needsNetwork)
Check ($null -eq $needsNetwork.FindItemFeatureByID('PE_PHARMA_PARTIAL_CERT') -and
    $null -ne $needsNetwork.FindItemFeatureByID('PE_PHARMA_CERTIFIED_LABEL') -and !(CallItemAdapter 'HasCredential' @($needsNetwork,'PE_PHARMA_NETWORK_V2')) -and
    !$inspect.Invoke($null,@($upperChem,(CallBrand 'Status' @($needsNetwork))))) 'Restoring a Carmicheal dose without network clears stale partial grades and a buyer with an analyzer accepts its credentials'

# Use the toggle's production callback and the same preview and commit paths as the extraction button.
$toggle = $machine.GetMethod('SetSmartExtraction',$inst)
$extractButton = [Runtime.Serialization.FormatterServices]::GetUninitializedObject([MachineryButton])
function ReadExtractionTooltip {
    $batch = ExtractPlan
    $tip = $machine.GetMethod('ExtractionTip',$static).Invoke($null,@($batch))
    $setButton.Invoke($null,@($extractButton,$tip,$batch))
    $extractButton.description
}
$tray.Clear()
$machine.GetField('plate',$inst).SetValue($logic,(Slot $null))
$machine.GetField('chip',$inst).SetValue($logic,(Slot $null))
$factoryStack = Item 'pink_injector' 3
$mismatched = Item 'black_injector' 2
CallBrand 'Restore' @($factoryStack)
CallBrand 'Stamp' @($mismatched,'carmicheal',$true,$false)
CallBrand 'Stamp' @($mismatched,'pastel',$false,$false)
SetPerformance 240
SetQuality 0
PutInteger $cell 'power_source_item_energy' 100
Check ((ReadExtractionTooltip) -ceq '没有可提取同位素的物品' -and $extractButton.isDisabled) 'An empty tray shows its reason without a blank first line'
$tray.Add($factoryStack)
PutInteger $unit ([ModuleHelper]::TOTAL_PERCENTAGE_POWER_BONUS_INT) 100
Check (!(PlanFields (ExtractPlan) 'PreserveIsotope') -and (PlanFields (ExtractPlan) 'MedicineYieldUL') -eq 20) 'A machine without a saved setting defaults to normal extraction'
Check ((ReadExtractionTooltip) -ceq "本批预计入库：卡迈克尔制药 60 µL。`n本批耗电 1 kJ。" -and !$extractButton.isDisabled) 'Normal extraction shows exactly the batch deposit and power'
$toggle.Invoke($logic,@($true))
Check ((ReadExtractionTooltip) -ceq "本批预计入库：卡迈克尔制药 45 µL。`n本批耗电 1 kJ。" -and !$extractButton.isDisabled) 'Smart extraction updates the same two lines to the net deposit'
$tray.Add($mismatched)
foreach ($case in @(@(-50,0),@(0,0),@(4,0),@(5,1),@(24,4),@(25,5),@(74,14),@(75,15),@(120,15))) {
    PutInteger $unit ([ModuleHelper]::TOTAL_PERCENTAGE_POWER_BONUS_INT) $case[0]
    $plan = ExtractPlan
    Check ((PlanFields $plan 'MedicineYieldUL') -eq $case[1]) "Smart yield at $($case[0])% efficiency is $($case[1]) µL per unit"
    if ($case[1] -eq 0) {
        Check ((PlanFields $plan 'Reason') -match '0 µL.*\+5%' -and !(Commit $plan) -and
            $cell.GetTagReadonly('power_source_item_energy').GetInt() -eq 100 -and (CallBrand 'CanExtract' @($factoryStack))) 'Zero yield blocks extraction before consuming energy or donors'
    }
}
$saveMachine = [SaveItemNode]::new()
$saveMachine.itemState = $unit.state.Clone()
$saveMachine.OnBeforeSerialize()
$saveMachine.OnAfterDeserialize()
$machine.GetField('machine',$inst).SetValue($logic,$otherMachine)
Check (!(PlanFields (ExtractPlan) 'PreserveIsotope')) 'Each machine stores its own extraction setting'
$otherMachine.state = $saveMachine.itemState
$otherMachine.ValidateShapeState()
Check (PlanFields (ExtractPlan) 'PreserveIsotope') 'The enabled setting survives native machine save and load'
$machine.GetField('machine',$inst).SetValue($logic,$unit)
PutInteger $unit ([ModuleHelper]::TOTAL_PERCENTAGE_POWER_BONUS_INT) 50
SetPerformance 100
$plan = ExtractPlan
Check ((PlanFields $plan 'Count') -eq 3 -and (PlanFields $plan 'BelowGate') -eq 2) 'Smart extraction keeps issuer performance gates independent of efficiency'
SetPerformance 240
$toggle.Invoke($logic,@($false))
Check ((PlanFields (ExtractPlan) 'MedicineYieldUL') -eq 20 -and (CallBrand 'CanExtract' @($factoryStack))) 'Toggling off immediately restores the ordinary yield without using a donor'
$toggle.Invoke($logic,@($true))
$plan = ExtractPlan
$previewText = $machine.GetMethod('ExtractionAmounts',$static).Invoke($null,@($plan))
$beforeCarmicheal = Stock $unit 'carmicheal'
$beforePastel = Stock $unit 'pastel'
Check ($previewText.Contains('卡迈克尔制药 30 µL') -and $previewText.Contains('帕斯泰尔公司 20 µL')) 'Mixed smart extraction previews the net yield for each original brand'
PutInteger $cell 'power_source_item_energy' 0
Check (!(Commit $plan) -and (Stock $unit 'carmicheal') -eq $beforeCarmicheal -and (Stock $unit 'pastel') -eq $beforePastel -and
    (CallBrand 'CanExtract' @($factoryStack)) -and (CallBrand 'CanExtract' @($mismatched)) -and
    (CallBrand 'Status' @($mismatched)).ToString() -ceq 'WrongIsotope') 'Failed smart extraction restores both balances and donor states'
PutInteger $cell 'power_source_item_energy' 6
Check ((Commit (ExtractPlan)) -and $cell.GetTagReadonly('power_source_item_energy').GetInt() -eq 0 -and
    (Stock $unit 'carmicheal') -eq ($beforeCarmicheal+30) -and (Stock $unit 'pastel') -eq ($beforePastel+20)) 'Smart extraction credits exactly the previewed net amounts for one batch charge'
Check ((CallBrand 'Status' @($factoryStack)).ToString() -ceq 'Correct' -and !(HighlightAt $factoryStack 240) -and !(NeedsCert $factoryStack) -and
    (CallBrand 'Status' @($mismatched)).ToString() -ceq 'WrongIsotope' -and !(HighlightAt $mismatched 240) -and (NeedsCert $mismatched) -and
    (CallItemAdapter 'Credential' @($mismatched,'PE_PHARMA_ISOTOPE_V2')) -ceq 'carmicheal') 'Smart extraction preserves both full certification and an existing incorrect isotope'
$splitSmart = Item 'pink_injector'
CallStacking 'Split' @($factoryStack,$splitSmart)
$savedDonor.itemState = $splitSmart.state.Clone()
$savedDonor.OnBeforeSerialize()
$savedDonor.OnAfterDeserialize()
$loadedSmart = Item 'pink_injector'
$loadedSmart.state = $savedDonor.itemState
CallBrand 'Restore' @($loadedSmart)
Check ((CallBrand 'Status' @($loadedSmart)).ToString() -ceq 'Correct' -and !(CallBrand 'CanExtract' @($loadedSmart))) 'A split and reloaded smart-extracted dose keeps its credentials and spent marker'
$toggle.Invoke($logic,@($false))
Check ((PlanFields (ExtractPlan) 'Count') -eq 0) 'Switching back to ordinary extraction cannot reprocess smart-extracted donors'

& {
    # Use the actual catalog factories so a host change to a food, seed or tool is observable.
    function CatalogItem([type]$type,[string]$id,[int]$count=1) {
        $directory=[Runtime.Serialization.FormatterServices]::GetUninitializedObject($type)
        $type.GetProperty('factoryDictionary',$inst).SetValue($directory,[Collections.Generic.Dictionary[string,Func[GameItem]]]::new())
        $null=$type.GetMethod('InitDirectory',$inst).Invoke($directory,@())
        $item=$directory.Create($id)
        $null=[GeneralHelper]::SetItemOwned($item)
        $item.unitCount=$count
        $item
    }
    function CanPlace($item) { $certifierAdapter.GetMethod('CanPlace',$static).Invoke($null,@($unit,$item)) }

    $unit=Item 'PE_pharma_certifier'
    $cell=Item 'battery'
    $null=$cell.EnableTag('power_source_item')
    PutInteger $cell 'power_source_item_max_energy' 100
    PutInteger $cell 'power_source_item_energy' 100
    $logic=[Runtime.Serialization.FormatterServices]::GetUninitializedObject($machine)
    $tray=[Collections.Generic.List[GameItem]]::new()
    $grid=[Runtime.Serialization.FormatterServices]::GetUninitializedObject([GameGridInventory])
    [GameGridInventory].GetField('items',$inst).SetValue($grid,$tray)
    $machine.GetField('machine',$inst).SetValue($logic,$unit)
    $machine.GetField('battery',$inst).SetValue($logic,(Slot $cell))
    $machine.GetField('plate',$inst).SetValue($logic,(Slot (Item 'PE_carmicheal_certificate_master')))
    $machine.GetField('chip',$inst).SetValue($logic,(Slot $null))
    $machine.GetField('drugs',$inst).SetValue($logic,$grid)
    $scanner=CatalogItem ([MedsItemDirectory]) 'chem_scanner' 2
    $pouch=CatalogItem ([FoodItemDirectory]) 'galaxy_blend' 3
    $seed=CatalogItem ([HydroponicDirectory]) 'nutrifruit_seed'
    $fake=Item 'large_purple_injector'
    $null=$fake.EnableTag('ISSUE_COLOR')
    CallBrand 'Factory' @($fake)
    $scannerValue=$scanner.unitValue
    $scannerUse=$scanner.onItemTargetItemFunc
    Check ($scanner.GetGameItemType().Count -eq 0 -and (CanPlace $scanner) -and (HighlightAt $scanner 50)) 'Native catalog spectrometer with no item type is an eligible Carmicheal tool'
    $scanner.uniqueId=8198
    [ContrabandHelper]::InitContrabandItem($scanner,2)
    PutInteger $scanner 'external_tool_state' 73
    $external=[ItemFeature]::new('external_tool_feature')
    $scanner.itemFeatures.Add($external)
    Check ($scannerUse -and (CanPlace $scanner) -and (CanPlace $pouch) -and !(CanPlace $seed)) 'The tray accepts the native Carmicheal scanner and Pastel pouch and excludes the seed'
    Check (!(HighlightAt $fake 240) -and !(HighlightAt $seed 240)) 'Counterfeit medicine and seed never supply isotope'
    $looseFood=Item 'unpackaged_processed_food'
    $looseFood.EnableManufacturer('pastel')
    $looseFood.SetGameItemType('PROCESSED_FOOD')
    $looseFood.SetGameItemType('FOOD')
    Check (!(CanPlace $looseFood)) 'A processed-food tag alone does not establish a packaged product'
    $tray.Add($scanner)
    $tray.Add($pouch)
    SetPerformance 49
    Check ((PlanFields (ExtractPlan) 'Count') -eq 0 -and !(HighlightAt $scanner 49) -and !(HighlightAt $pouch 119)) 'Branded nonmedicines use the same two issuer performance gates'
    SetPerformance 50
    Check ((PlanFields (ExtractPlan) 'Count') -eq 2 -and (HighlightAt $scanner 50) -and (HighlightAt $pouch 120)) 'Only the two Carmicheal tool units are unlocked at 50% performance'
    SetPerformance 120
    SetQuality 240
    Check ((PlanFields (CertPlan 0) 'Count') -eq 0 -and !(NeedsCert $scanner) -and !(NeedsCert $pouch)) 'Donor-only goods contribute no certification work or incomplete-drug indicator'
    $original=Item 'pink_injector'
    CallBrand 'Restore' @($original)
    $tray.Add($original)
    foreach($excluded in $seed,$fake) { $tray.Add($excluded) }
    $proposal=ExtractPlan
    $gain=PlanFields $proposal 'ExtractedUL'
    Check ((PlanFields $proposal 'Count') -eq 6 -and $gain.Count -eq 2 -and
        $gain['carmicheal'] -eq 26 -and $gain['pastel'] -eq 9) 'Mixed preview counts one original at 20 µL and each tool/pouch unit at 3 µL by its actual issuer'
    $spent='PE_PHARMA_EXTRACTED_V2'
    $replacement=CatalogItem ([FoodItemDirectory]) 'galaxy_blend' 3
    $tray[1]=$replacement
    Check (!(Commit $proposal) -and !$pouch.IsTag($spent) -and !$replacement.IsTag($spent) -and
        (Stock $unit 'carmicheal') -eq 0 -and (Stock $unit 'pastel') -eq 0) 'Replacing a pouch stack with identical SKU and count invalidates the old extraction plan'
    $tray[1]=$pouch
    # Fail the final debit after the real transaction has marked donors and credited stock.
    $attempts = [IsotopeDebitProbe]::Attempts
    try {
        [IsotopeDebitProbe]::Decline=$true
        Check (!(Commit $proposal) -and [IsotopeDebitProbe]::Attempts -eq ($attempts + 1) -and
            !$scanner.state.dict.ContainsKey($spent) -and !$scanner.modifiedState.dict.ContainsKey($spent) -and !$pouch.IsTag($spent) -and
            (CallBrand 'CanExtract' @($original)) -and $scanner.itemFeatures.Contains($external) -and
            (Stock $unit 'carmicheal') -eq 0 -and (Stock $unit 'pastel') -eq 0 -and $cell.GetTagReadonly('power_source_item_energy').GetInt() -eq 100) 'A refused final debit rolls back both brand balances, donor marks and the original medicine credentials'
    } finally { [IsotopeDebitProbe]::Decline=$false }
    PutInteger $cell 'power_source_item_energy' 0
    Check (!(Commit $proposal) -and !$scanner.IsTag($spent) -and !$pouch.IsTag($spent) -and !$original.IsTag($spent) -and
        (Stock $unit 'pastel') -eq 0 -and (Stock $unit 'carmicheal') -eq 0) 'Payment failure preserves all mixed donors and both stocks'
    PutInteger $cell 'power_source_item_energy' 100
    $null=$unit.ModifyTag('PE_CERTIFIER_PASTEL_UL',[Action[TagState]]{param($tag) $null=$tag.Enable().SetLong([long]::MaxValue-8)})
    Check ((PlanFields (ExtractPlan) 'Issue').ToString() -ceq 'StockFull' -and !(Commit $proposal) -and
        !$scanner.IsTag($spent) -and !$pouch.IsTag($spent) -and !$original.IsTag($spent) -and (Stock $unit 'carmicheal') -eq 0 -and
        (Stock $unit 'pastel') -eq ([long]::MaxValue-8) -and $cell.GetTagReadonly('power_source_item_energy').GetInt() -eq 100) 'Overflow in just one target stock prevents all marks, credits and power charges'
    $null=$unit.ModifyTag('PE_CERTIFIER_PASTEL_UL',[Action[TagState]]{param($tag) $null=$tag.Enable().SetLong(0)})
    $proposal=ExtractPlan
    Check ((Commit $proposal) -and !(Commit $proposal) -and (Stock $unit 'carmicheal') -eq 26 -and (Stock $unit 'pastel') -eq 9 -and
        $cell.GetTagReadonly('power_source_item_energy').GetInt() -eq 88) 'Replaying a paid mixed plan cannot credit or debit a second time'
    Check ($scanner.IsTag($spent) -and $pouch.IsTag($spent) -and $original.IsTag($spent) -and
        !$seed.IsTag($spent) -and !$fake.IsTag($spent) -and !(HighlightAt $scanner 240)) 'Only units actually credited receive the spent marker'
    Check ($scanner.uniqueId -eq 8198 -and $scanner.unitCount -eq 2 -and $pouch.unitCount -eq 3 -and
        $scanner.unitValue -eq $scannerValue -and $scanner.GetTagReadonly('manufacturer').GetString() -ceq 'carmicheal' -and
        $scanner.GetTagReadonly('CONTRABAND_LEVEL').GetInt() -eq 2 -and $scanner.GetTagReadonly('external_tool_state').GetInt() -eq 73 -and
        $scanner.itemFeatures.Contains($external) -and [object]::ReferenceEquals($scannerUse,$scanner.onItemTargetItemFunc) -and
        !$scanner.IsTag('PE_PHARMA_ORIGIN_V2') -and !$pouch.IsTag('PE_PHARMA_BRAND_STAMP')) 'Extraction retains the actual tool, its action, price, brand and independent legal state without issuing drug credentials'
    Check (!(CallStacking 'CanStack' @($pouch,$replacement))) 'Fresh and already-extracted pouches cannot merge'
    CallStacking 'Split' @($pouch,$replacement)
    $savedPouch=[SaveItemNode]::new()
    $savedPouch.itemState=$replacement.state.Clone()
    $savedPouch.OnBeforeSerialize()
    $savedPouch.OnAfterDeserialize()
    $restoredPouch=CatalogItem ([FoodItemDirectory]) 'galaxy_blend'
    $restoredPouch.state=$savedPouch.itemState
    Check ($restoredPouch.state.IsTag($spent) -and !(HighlightAt $restoredPouch 240) -and
        (CallStacking 'CanStack' @($restoredPouch,$pouch))) 'A split and reloaded pouch retains the single-use extraction state'

    $tray.Clear()
    $original=Item 'pink_injector'
    CallBrand 'Restore' @($original)
    $case=Item 'branded_storage_case'
    $case.EnableManufacturer('carmicheal')
    $null=$case.EnableTag('CONTAINER_TAG')
    $inside=CatalogItem ([FoodItemDirectory]) 'galaxy_blend' 4
    $contents=Slot $inside
    ContainerContent $case $contents
    $tray.Add($original)
    $tray.Add($case)
    $toggle.Invoke($logic,@($true))
    $smart=ExtractPlan
    $gain=PlanFields $smart 'ExtractedUL'
    Check ((PlanFields $smart 'MedicineYieldUL') -eq 0 -and (PlanFields $smart 'Count') -eq 1 -and
        $gain.Count -eq 1 -and $gain['carmicheal'] -eq 3 -and (HighlightAt $case 120 0) -and !(HighlightAt $original 120 0)) 'With no smart drug yield only the branded case is eligible and highlighted'
    Check ((Commit $smart) -and $case.IsTag($spent) -and !$original.IsTag($spent) -and !$inside.IsTag($spent) -and
        [object]::ReferenceEquals($contents.childItem,$inside) -and $inside.unitCount -eq 4 -and
        (Stock $unit 'carmicheal') -eq 29 -and (Stock $unit 'pastel') -eq 9) 'Smart extraction spends just the case; its contents and the original drug remain untouched'

    $directory=[Runtime.Serialization.FormatterServices]::GetUninitializedObject([ModItemDirectory])
    [ModItemDirectory].GetProperty('factoryDictionary',$inst).SetValue($directory,[Collections.Generic.Dictionary[string,Func[GameItem]]]::new())
    [ModHook].GetField('OnModItemDirectoryInit',$static).GetValue($null).Invoke($directory)
    $ashvin=$directory.Create('PE_ashvins_certificate_master')
    $null=[GeneralHelper]::SetItemOwned($ashvin)
    Check ($ashvin.shape.width -eq 3 -and $ashvin.shape.height -eq 3 -and $ashvin.unitValue -eq 1000 -and
        $ashvin.name -ceq '阿什文医疗母版' -and $ashvin.spritePath -ceq 'pe_ashvins_master_plate' -and
        $ashvin.GetTagReadonly('manufacturer').GetString() -ceq 'ashvins' -and $ashvin.IsTag('PE_PHARMA_CERTIFICATE_TEMPLATE')) 'The registered Ashvin Medical plate has the requested art, footprint, price and native issuer'
    $tray.Clear()
    $externalPlate=Item 'test_external_ashvins_master'
    $externalPlate.EnableManufacturer('ashvins')
    $null=$externalPlate.EnableTag('PE_PHARMA_CERTIFICATE_TEMPLATE')
    $masters=@($directory.Create('PE_carmicheal_certificate_master'),$ashvin,$directory.Create('PE_pastel_certificate_master'),$externalPlate)
    foreach ($masterPlate in $masters) {
        $null=[GeneralHelper]::SetItemOwned($masterPlate)
        Check (!(CanPlace $masterPlate) -and !(HighlightAt $masterPlate 240)) "Master plate $($masterPlate.identifier) is excluded from the donor tray and highlight"
        $tray.Add($masterPlate) # An existing save can already have plates in the tray.
    }
    SetPerformance 240
    PutInteger $cell 'power_source_item_energy' 100
    foreach ($smartMode in $false,$true) {
        $toggle.Invoke($logic,@($smartMode))
        $plan=ExtractPlan
        Check ((PlanFields $plan 'Issue').ToString() -ceq 'NoDonors' -and !(Commit $plan) -and
            $cell.GetTagReadonly('power_source_item_energy').GetInt() -eq 100) "A tray of master plates cannot start extraction or draw power (smart=$smartMode)"
    }
    $ashvinTool=Item 'test_ashvins_tool'
    $ashvinTool.EnableManufacturer('ashvins')
    $ashvinTool.SetGameItemType('TOOL')
    $tray.Add($ashvinTool)
    SetPerformance 79
    Check (!(HighlightAt $ashvinTool 79) -and (PlanFields (ExtractPlan) 'Count') -eq 0) 'Ashvin extraction stays locked one point below its Performance requirement'
    SetPerformance 80
    $null=$unit.state.GetTag('PE_CERTIFIER_ISSUER_UL_ashvins').Enable().SetLong(17)
    Check ((CanPlace $ashvinTool) -and (HighlightAt $ashvinTool 80) -and (Commit (ExtractPlan)) -and
        $ashvinTool.IsTag($spent) -and (Stock $unit 'ashvins') -eq 20 -and
        @($masters | Where-Object { $_.IsTag($spent) }).Count -eq 0) 'At +80% only the branded tool supplies 3 µL in a mixed tray and all master plates stay unmarked'
    $tray.Clear()
    $machine.GetField('plate',$inst).SetValue($logic,(Slot $ashvin))
    $chip=Item 'PE_network_registration_chip'
    $supplies.GetMethod('SetCount',$static).Invoke($null,@($chip,[long]1))
    $machine.GetField('chip',$inst).SetValue($logic,(Slot $chip))
    $dose=Item 'pink_injector'
    CallBrand 'MarkOutput' @($dose)
    $tray.Add($dose)
    Check ((Commit (CertPlan 3)) -and ($dose.GetTagReadonly('manufacturer').GetString() -ceq 'ashvins') -and
        (CallItemAdapter 'Credential' @($dose,'PE_PHARMA_BRAND_STAMP')) -ceq 'ashvins' -and
        (CallItemAdapter 'Credential' @($dose,'PE_PHARMA_ISOTOPE_V2')) -ceq 'ashvins' -and
        (CallItemAdapter 'Credential' @($dose,'PE_PHARMA_NETWORK_V2')) -ceq 'ashvins' -and
        (CallBrand 'Status' @($dose)).ToString() -ceq 'Wrong') 'Ashvin full certification writes all three credentials and preserves the original patent check'
    Check ((Stock $unit 'ashvins') -eq 0 -and (Stock $unit 'carmicheal') -eq 29 -and (Stock $unit 'pastel') -eq 9 -and
        $chip.GetTagReadonly('PE_REGISTRATION_CHARGES').GetLong() -eq 0 -and $ashvin.unitCount -eq 1) 'Certification spends only Ashvin isotope and one registration charge, retaining the master plate'
    $blood=CatalogItem ([MedsItemDirectory]) 'blue_blood_bag'
    $white=CatalogItem ([MedsItemDirectory]) 'pure_white_injector'
    foreach ($sample in $blood,$white) { CallBrand 'Factory' @($sample) }
    Check (!(CallBrand 'CanExtract' @($blood)) -and !(CallItemAdapter 'HasCredential' @($blood,'PE_PHARMA_ISOTOPE_V2')) -and
        (CallBrand 'Status' @($blood)).ToString() -ceq 'Correct' -and (CallBrand 'CanExtract' @($white))) 'Retail Blue Blood is certified without any isotope; retail Naloxgone contains the Carmicheal isotope'
    foreach ($sample in $blood,$white) { CallBrand 'MarkOutput' @($sample) }
    Check ($blood.GetTagReadonly('CONTRABAND_LEVEL').GetInt() -eq 3 -and $white.GetTagReadonly('CONTRABAND_LEVEL').GetInt() -eq 1) 'Crafted bags are high contraband and crafted white injectors are low contraband'
    $tray.Clear()
    $tray.Add($blood)
    SetQuality 49
    Check ((PlanFields (CertPlan 3) 'BelowGate') -eq 1) 'Blue Blood is below its certification gate at +49% Quality'
    SetQuality 50
    $supplies.GetMethod('SetCount',$static).Invoke($null,@($chip,[long]2))
    $machine.GetField('plate',$inst).SetValue($logic,(Slot (Item 'PE_pastel_certificate_master')))
    Check (Commit (CertPlan 2)) 'A wrong-brand registration can be put on Blue Blood'
    $machine.GetField('plate',$inst).SetValue($logic,(Slot $ashvin))
    Check ((Commit (CertPlan 0)) -and (CallBrand 'Status' @($blood)).ToString() -ceq 'Flawed' -and
        (HeaderLabel $blood) -ceq '联网登记厂牌不符') 'An Ashvin stamp alone cannot validate a Pastel registry entry'
    Check ((Commit (CertPlan 3)) -and (CallBrand 'Status' @($blood)).ToString() -ceq 'Correct' -and
        (CallItemAdapter 'Credential' @($blood,'PE_PHARMA_NETWORK_V2')) -ceq 'ashvins' -and
        !(CallItemAdapter 'HasCredential' @($blood,'PE_PHARMA_ISOTOPE_V2')) -and !(HighlightAt $blood 120) -and
        (Stock $unit 'ashvins') -eq 0 -and $chip.GetTagReadonly('PE_REGISTRATION_CHARGES').GetLong() -eq 0) 'Full certification replaces the foreign registry with one Ashvin charge and zero isotope'
    $tray.Clear()
    $tray.Add($white)
    SetQuality 0
    $machine.GetField('plate',$inst).SetValue($logic,(Slot (Item 'PE_carmicheal_certificate_master')))
    $machine.GetField('chip',$inst).SetValue($logic,(Slot $null))
    $null=$unit.state.GetTag('PE_CERTIFIER_CARMICHEAL_UL').Enable().SetLong(0)
    $beforeWaiver = CertPlan 3
    $waiver = $mod.GetType('MedicineCraftingbyKuon.CertificationSettings').GetProperty('WaiveCertification',$static)
    try {
        $waiver.SetValue($null,$true)
        CallBrand 'Restore' @($white)
        Check (!(PlanFields (CertPlan 3) 'Count') -and !(Commit $beforeWaiver) -and (HeaderLabel $white) -ceq '完整认证' -and
            !(CallItemAdapter 'HasCredential' @($white,'PE_PHARMA_BRAND_STAMP'))) 'The waiver skips certification and invalidates the old quote without spending resources'
    } finally {
        $waiver.SetValue($null,$false)
        CallBrand 'Restore' @($white)
    }
    foreach ($mode in 0,3) {
        $plan=CertPlan $mode
        Check ((PlanFields $plan 'Count') -eq 1 -and (PlanFields $plan 'IsotopeCost') -eq 0 -and !(PlanFields $plan 'Network') -and
            (Commit $plan) -and (CallBrand 'Status' @($white)).ToString() -ceq 'Correct' -and (HeaderLabel $white) -ceq '完整认证' -and
            !(CallItemAdapter 'HasCredential' @($white,'PE_PHARMA_ISOTOPE_V2')) -and !(CallItemAdapter 'HasCredential' @($white,'PE_PHARMA_NETWORK_V2')) -and
            !(PlanFields (CertPlan 3) 'Count') -and !$inspect.Invoke($null,@($upperChem,(CallBrand 'Status' @($white))))) "Naloxgone mode $mode needs only the Carmicheal stamp and stays certified on repeat inspection"
        CallBrand 'RemovePrint' @($white)
        Check ((CallBrand 'Status' @($white)).ToString() -ceq 'Pending') 'Removing the stamp leaves Naloxgone uncertified'
    }
    CallBrand 'Stamp' @($white,'pastel',$false,$false)
    Check ((CallBrand 'Status' @($white)).ToString() -ceq 'Wrong' -and $inspect.Invoke($null,@($plainBuyer,(CallBrand 'Status' @($white))))) 'A wrong plate remains detectable on Naloxgone'
    CallItemAdapter 'Set' @($white,'PE_PHARMA_BRAND_STAMP','carmicheal')
    CallItemAdapter 'Set' @($white,'PE_PHARMA_ISOTOPE_V2','pastel')
    $legacyWhite=[SaveItemNode]::new()
    $legacyWhite.itemState=$white.state.Clone()
    $legacyWhite.OnBeforeSerialize()
    $legacyWhite.OnAfterDeserialize()
    $loadedWhite=Item 'pure_white_injector'
    $loadedWhite.state=$legacyWhite.itemState
    $loadedWhite.AddItemFeature([ItemFeature]::new('PE_PHARMA_BRAND_AUTHENTICITY'))
    $loadedWhite.itemFeatures[-1].identifier='PE_PHARMA_WRONG_ISOTOPE'
    CallBrand 'Restore' @($loadedWhite)
    Check ((HeaderLabel $loadedWhite) -ceq '完整认证' -and !$loadedWhite.FindItemFeatureByID('PE_PHARMA_WRONG_ISOTOPE') -and
        (CallItemAdapter 'Field' @($loadedWhite,'PE_PHARMA_ISOTOPE_V2')) -ceq 'pastel' -and !(CallBrand 'Original' @($loadedWhite))) 'Reloading a previously defective white injector regrades its correct stamp and preserves its stored isotope and origin'
    CallBrand 'MarkOutput' @($white)
    $pinkBatch=Item 'pink_injector'
    CallBrand 'MarkOutput' @($pinkBatch)
    $tray.Add($pinkBatch)
    SetQuality 25
    $plan=CertPlan 3
    Check ((PlanFields $plan 'Count') -eq 2 -and (PlanFields $plan 'IrradiatedUnits') -eq 1 -and
        (PlanFields $plan 'IsotopeCost') -eq (PlanFields $plan 'UnitIsotopeUL') -and !(Commit $plan)) 'A mixed Naloxgone and Oxymo batch needs isotope only for Oxymo'
    $null=$unit.state.GetTag('PE_CERTIFIER_CARMICHEAL_UL').Enable().SetLong([long](PlanFields $plan 'IsotopeCost'))
    Check ((Commit (CertPlan 3)) -and (Stock $unit 'carmicheal') -eq 0 -and (HeaderLabel $white) -ceq '完整认证' -and
        (HeaderLabel $pinkBatch) -ceq '完整认证' -and !(CallItemAdapter 'HasCredential' @($white,'PE_PHARMA_ISOTOPE_V2')) -and
        (CallItemAdapter 'HasCredential' @($pinkBatch,'PE_PHARMA_ISOTOPE_V2'))) 'Mixed full certification charges exactly one dose and leaves both correctly certified'

    $machine.GetField('plate',$inst).SetValue($logic,(Slot $null))
    foreach ($smartMode in $false,$true) {
        $tray.Clear()
        $chew=CatalogItem ([MedsItemDirectory]) 'zerochew' 2
        $fruit=CatalogItem ([HydroponicDirectory]) 'nutrifruit' 3
        $tray.Add($chew)
        $tray.Add($fruit)
        $tray.Add($seed)
        $toggle.Invoke($logic,@($smartMode))
        PutInteger $cell 'power_source_item_energy' 100
        Check ((CanPlace $chew) -and (CanPlace $fruit) -and !(HighlightAt $chew 49) -and (HighlightAt $chew 50) -and
            !(HighlightAt $fruit 119) -and (HighlightAt $fruit 120)) "ZeroChew and Nutrifruit use the Carmicheal and Pastel highlight thresholds (smart=$smartMode)"
        SetPerformance 119
        $gain=PlanFields (ExtractPlan) 'ExtractedUL'
        Check ($gain.Count -eq 1 -and $gain['carmicheal'] -eq 6) 'Below the Pastel threshold only the two ZeroChew packs contribute'
        SetPerformance 120
        $carmichealBefore=Stock $unit 'carmicheal'
        $pastelBefore=Stock $unit 'pastel'
        $plan=ExtractPlan
        $gain=PlanFields $plan 'ExtractedUL'
        Check ((PlanFields $plan 'Count') -eq 5 -and $gain['carmicheal'] -eq 6 -and $gain['pastel'] -eq 9 -and
            (Commit $plan) -and (Stock $unit 'carmicheal') -eq ($carmichealBefore+6) -and (Stock $unit 'pastel') -eq ($pastelBefore+9)) "Both foods credit 3 µL per unit to their own brand (smart=$smartMode)"
        Check ($chew.unitCount -eq 2 -and $fruit.unitCount -eq 3 -and $chew.IsTag($spent) -and $fruit.IsTag($spent) -and
            !$seed.IsTag($spent) -and !(CanPlace $chew) -and !(CanPlace $fruit) -and !(Commit (ExtractPlan))) 'Both food stacks keep their quantity and cannot supply isotope twice'
    }
}

# Exercise the same batch planner used by the component links and by the Start button.
$sourceBottle = Item 'test_feed'
$targetBottle = Item 'test_receiver'
foreach($container in $sourceBottle,$targetBottle) {
    $null=$container.EnableTag('LIQUID_CONTAINER_TAG')
    $null=$container.EnableTag('WINE_CONTAINER_TAG')
    PutInteger $container 'LIQUID_CONTAINER_CAPACITY' 30000
}
$first = [Liquid]::new()
$null=[Liquid].GetMethod('SetIdentifier',$inst).Invoke($first,@('centrifuge_test_first'))
$first.displayName = '淀粉'
$first.particleSize = 240
$other = [Liquid]::new()
$null=[Liquid].GetMethod('SetIdentifier',$inst).Invoke($other,@('centrifuge_test_second'))
$other.displayName = '化学污染物'
$other.particleSize = 210
[Liquid]::Liquids.Add($first)
[Liquid]::Liquids.Add($other)
try {
    PutInteger $cell 'power_source_item_energy' 100
    PutInteger $sourceBottle $first.currentPart 3777
    PutInteger $sourceBottle $other.currentPart 22000
    $r = $centrifuge.GetMethod('Ratings',$static).Invoke($null,@(0,0,0))
    # Use the real selection and Start handlers. A plain machine fixture avoids creating animation/UI objects.
    $spin=[Runtime.Serialization.FormatterServices]::GetUninitializedObject($centrifuge)
    $centrifuge.GetField('machine',$inst).SetValue($spin,(Item 'headless_machine'))
    $centrifuge.GetField('input',$inst).SetValue($spin,(Slot $sourceBottle))
    $centrifuge.GetField('output',$inst).SetValue($spin,(Slot $targetBottle))
    $centrifuge.GetField('battery',$inst).SetValue($spin,(Slot $cell))
    $emptyBay=[Runtime.Serialization.FormatterServices]::GetUninitializedObject([GameGridInventory])
    [GameGridInventory].GetField('items',$inst).SetValue($emptyBay,[Collections.Generic.List[GameItem]]::new())
    $centrifuge.GetField('modules',$inst).SetValue($spin,$emptyBay)
    function SpinForecast { $centrifuge.GetMethod('UpdateForecast',$inst).Invoke($spin,@($r)) }
    function ClickName([int]$index) {
        $component=$centrifuge.GetMethod('OptionAt',$inst).Invoke($spin,@($index))
        $null=$centrifuge.GetMethod('SelectComponent',$inst).Invoke($spin,@($component))
    }
    function StartSpin { $null=$centrifuge.GetMethod('Run',$inst).Invoke($spin,@()) }
    [AudioManager].GetField('mInstance',$static).SetValue($null,[Runtime.Serialization.FormatterServices]::GetUninitializedObject([AudioManager]))
    $automatic=SpinForecast
    $linkPattern = '<link="(\d+)"><color=(#[0-9A-F]{6})><u>([^<]+)</u></color></link>'
    $links = [regex]::Matches($automatic,$linkPattern)
    Check ($links.Count -eq 2 -and $links[0].Groups[3].Value -ceq '淀粉' -and $links[1].Groups[3].Value -ceq '化学污染物') 'Both component names are underlined links'
    $firstColor=$links[0].Groups[2].Value
    $otherColor=$links[1].Groups[2].Value
    Check ($firstColor -ne $otherColor -and $automatic.Contains("此次离心可获得<color=$firstColor>淀粉</color>的量：") -and
        ($automatic -replace '<[^>]+>','') -match '此次离心可获得淀粉的量：3.777 mL') 'Distinct component colors and a matching default forecast'
    $first.displayName='用于检查换行的超长可分离物质名称'
    Check ((SpinForecast).Contains("当前可分离出的物质：`n<link=`"0`"><color=$firstColor><u>$($first.displayName)</u></color></link>")) 'A long name wraps as a single clickable link at the larger font size'
    $first.displayName='淀粉'
    ClickName -1
    Check ([MachineSoundProbe]::Requests.Count -eq 0) 'Forecast refresh and invalid links do not play a click'
    ClickName 1
    $chosen=SpinForecast
    Check ($chosen.Contains("此次离心可获得<color=$otherColor>化学污染物</color>的量：") -and
        ($chosen -replace '<[^>]+>','') -match '此次离心可获得化学污染物的量：20 mL' -and
        $sourceBottle.GetTagReadonly($other.currentPart).GetInt() -eq 22000 -and [WaterHelper]::GetTotalVolume($targetBottle) -eq 0 -and
        $cell.GetTagReadonly('power_source_item_energy').GetInt() -eq 100) 'Clicking the second name only changes the persistent preview; no transfer or energy cost'
    ClickName 0
    Check (((SpinForecast) -replace '<[^>]+>','') -match '此次离心可获得淀粉的量：3.777 mL') 'Choosing another link replaces the selection before starting'
    $other.particleSize = 250
    $reordered = SpinForecast
    Check ($reordered.Contains("<link=`"0`"><color=$otherColor><u>化学污染物</u>") -and
        $reordered.Contains("此次离心可获得<color=$firstColor>淀粉</color>")) 'Reordering a mixture preserves the component colors and selected preview'
    $other.particleSize = 210
    $null = SpinForecast
    ClickName 1
    $null=SpinForecast
    PutInteger $targetBottle 'LIQUID_CONTAINER_CAPACITY' 750
    StartSpin
    Check ($cell.GetTagReadonly('power_source_item_energy').GetInt() -eq 100 -and $sourceBottle.GetTagReadonly($other.currentPart).GetInt() -eq 22000) 'Start rejects a changed forecast without charging'
    ClickName 1
    Check (([MachineSoundProbe]::Requests -join ',') -ceq ('ui:interface_click,' * 4).TrimEnd(',')) 'Each valid click, including a repeated selection, plays the native UI click once'
    Check (((SpinForecast) -replace '<[^>]+>','') -match '此次离心可获得化学污染物的量：0.75 mL') 'Refresh preserves the selection and accounts for the new capacity'
    $null=$sourceBottle.ModifyTag('CONTAINER_TEMP_TAG',[Action[TagState]]{param($tag) $null=$tag.Enable().SetDouble(73)})
    $null=$targetBottle.ModifyTag('CONTAINER_TEMP_TAG',[Action[TagState]]{param($tag) $null=$tag.Enable().SetDouble(31)})
    $null=$sourceBottle.ModifyTag('PE_SALVE_BATCH_V1',[Action[TagState]]{param($tag) $null=$tag.Enable().SetInt(40).SetLong(32).SetDouble(20)})
    $attempts = [IsotopeDebitProbe]::Attempts
    try {
        [IsotopeDebitProbe]::Decline = $true
        StartSpin
        $progress = $sourceBottle.GetTagReadonly('PE_SALVE_BATCH_V1')
        Check ([IsotopeDebitProbe]::Attempts -eq ($attempts + 1) -and [MachineSoundProbe]::Requests.Count -eq 4 -and
            $sourceBottle.GetTagReadonly($first.currentPart).GetInt() -eq 3777 -and $sourceBottle.GetTagReadonly($other.currentPart).GetInt() -eq 22000 -and
            [WaterHelper]::GetTotalVolume($targetBottle) -eq 0 -and !$targetBottle.state.dict.ContainsKey($other.currentPart) -and
            $sourceBottle.GetTagReadonly('CONTAINER_TEMP_TAG').GetDouble() -eq 73 -and $targetBottle.GetTagReadonly('CONTAINER_TEMP_TAG').GetDouble() -eq 31 -and
            $progress.GetInt() -eq 40 -and $progress.GetLong() -eq 32 -and $progress.GetDouble() -eq 20 -and
            $cell.GetTagReadonly('power_source_item_energy').GetInt() -eq 100) 'A refused final spin debit preserves contents, temperatures, reaction progress and power without playing a sound'
    } finally { [IsotopeDebitProbe]::Decline = $false }
    StartSpin
    Check ($sourceBottle.GetTagReadonly($first.currentPart).GetInt() -eq 3777 -and $sourceBottle.GetTagReadonly($other.currentPart).GetInt() -eq 21250 -and
        $targetBottle.GetTagReadonly($other.currentPart).GetInt() -eq 750 -and $cell.GetTagReadonly('power_source_item_energy').GetInt() -eq 88) 'Only Start transfers the selected component and charges once'
    $blocked=SpinForecast
    Check ($blocked -match '接收瓶已满' -and $blocked -match '<link=') 'A full receiver blocks starting but still allows component selection'
    ClickName 0
    $null=SpinForecast
    StartSpin
    Check ($cell.GetTagReadonly('power_source_item_energy').GetInt() -eq 88) 'Selecting and pressing Start with a full receiver costs nothing'
    Check (([MachineSoundProbe]::Requests -notlike 'ui:*') -ceq 'MedicineCraftingbyKuon:centrifuge' -and
        [MachineSoundProbe]::Requests.Count -eq 6) 'Only the successful spin requests the packaged centrifuge sound, once'
    PutInteger $targetBottle 'LIQUID_CONTAINER_CAPACITY' 30000
    ClickName 1
    $null=SpinForecast
    PutInteger $sourceBottle $other.currentPart 0
    StartSpin
    Check ($sourceBottle.GetTagReadonly($first.currentPart).GetInt() -eq 3777 -and $cell.GetTagReadonly('power_source_item_energy').GetInt() -eq 88 -and
        ((SpinForecast) -replace '<[^>]+>','') -match '此次离心可获得淀粉的量：3.777 mL') 'A vanished choice does not process another liquid on a stale click; the refreshed panel shows the new default'
    PutInteger $sourceBottle $other.currentPart 1000
    $null=SpinForecast
    ClickName 1
    $null=SpinForecast
    $other.particleSize=179
    StartSpin
    Check ($cell.GetTagReadonly('power_source_item_energy').GetInt() -eq 88 -and ((SpinForecast) -replace '<[^>]+>','') -match '此次离心可获得淀粉的量：3.777 mL') 'Losing the quality gate invalidates the choice before Start'
    $other.particleSize=210
    PutInteger $cell 'power_source_item_energy' 0
    $null=SpinForecast
    ClickName 1
    Check (((SpinForecast) -replace '<[^>]+>','') -match '此次离心可获得化学污染物的量：1 mL\n电量不足') 'While unpowered, selecting still previews the component and reports the blocker'
    $centrifuge.GetField('output',$inst).SetValue($spin,(Slot $null))
    Check (((SpinForecast) -replace '<[^>]+>','') -match '此次离心可获得化学污染物的量：最多 1 mL\n请放入接收瓶') 'Removing only the receiver retains the choice and labels the forecast as an upper bound'
    $centrifuge.GetField('output',$inst).SetValue($spin,(Slot $targetBottle))
    $centrifuge.GetField('input',$inst).SetValue($spin,(Slot $null))
    Check ((SpinForecast) -ceq '') 'Removing the input bottle clears the selection and its readout'
    $centrifuge.GetField('input',$inst).SetValue($spin,(Slot $sourceBottle))
    PutInteger $cell 'power_source_item_energy' 100
    Check (((SpinForecast) -replace '<[^>]+>','') -match '此次离心可获得淀粉的量：3.777 mL') 'A newly inserted bottle starts on its default component'
    $previousFactors=$factorSnapshot.GetValue($null)
    try {
        Use-TestModuleFactors 0.5 2 0.2
        $spinItem=$centrifuge.GetField('machine',$inst).GetValue($spin)
        PutInteger $spinItem ([ModuleHelper]::TOTAL_PERCENTAGE_PERFORMANCE_BONUS_INT) 80
        PutInteger $spinItem ([ModuleHelper]::TOTAL_PERCENTAGE_POWER_BONUS_INT) 20
        PutInteger $spinItem ([ModuleHelper]::TOTAL_PERCENTAGE_QUALITY_BONUS_INT) 50
        $r=$centrifuge.GetMethod('ReadRatings',$inst).Invoke($spin,@())
        $first.particleSize=170
        $other.particleSize=160
        PutInteger $sourceBottle $first.currentPart 30000
        PutInteger $targetBottle 'LIQUID_CONTAINER_CAPACITY' 50000
        $beforeTarget=[WaterHelper]::GetTotalVolume($targetBottle)
        $null=SpinForecast
        StartSpin
        Check ((PlanFields $r 'Limit') -eq 28000 -and (PlanFields $r 'Threshold') -eq 170 -and
            [WaterHelper]::GetTotalVolume($targetBottle) -eq ($beforeTarget+28000) -and
            $sourceBottle.GetTagReadonly($first.currentPart).GetInt() -eq 2000 -and
            $cell.GetTagReadonly('power_source_item_energy').GetInt() -eq 92) 'Scaled centrifuge accepts size 170, transfers its 28 mL limit and pays 8 kJ'
    } finally { $factorSnapshot.SetValue($null,$previousFactors) }
} finally {
    $null=[Liquid]::Liquids.Remove($first)
    $null=[Liquid]::Liquids.Remove($other)
}

# Install the actual Harmony wrappers in this process. The game's Harmony registry uses
# BinaryFormatter, which PowerShell 7.6 removed, so build each wrapper from its patch list.
function Patch-SaleMethod($method,[hashtable]$patches) {
    $info=[HarmonyLib.PatchInfo]::new()
    foreach ($kind in $patches.Keys) {
        $methods=[HarmonyLib.HarmonyMethod[]]@($patches[$kind] | ForEach-Object { [HarmonyLib.HarmonyMethod]::new($_) })
        $info.GetType().GetMethod("Add${kind}",$inst).Invoke($info,@('medicine-sale-tests',$methods))
    }
    $update=[HarmonyLib.Harmony].Assembly.GetType('HarmonyLib.PatchFunctions').GetMethod('UpdateWrapper',$static)
    $null=$update.Invoke($null,@($method,$info))
}
$buyerType=$mod.GetType('MedicineCraftingbyKuon.MedicineBuyer')
$nativeTooltip = [GameItemElement].GetMethod('GetTooltipBasic',$inst)
Patch-SaleMethod $nativeTooltip @{Transpilers=$mod.GetType('MedicineCraftingbyKuon.MedicineTooltipHeader').GetMethod('Transpiler',$static)}
[OverlayHandler]::current = [Runtime.Serialization.FormatterServices]::GetUninitializedObject([OverlayHandler])
$namedDrug = Item 'pink_injector'
$namedDrug.name = '奥克西莫'
CallBrand 'MarkOutput' @($namedDrug)
foreach ($custom in '','样品') {
    [GeneralHelper]::SetCustomName($namedDrug,$custom)
    $builder = $nativeTooltip.Invoke($namedDrug,@())
    $lines = @([RichTextBuilder].GetField('slices',$inst).GetValue($builder) | ForEach-Object text | Where-Object { $_ })
    $title = if ($custom) { '样品 (奥克西莫)' } else { '奥克西莫' }
    $index = [array]::IndexOf($lines,$title)
    Check ($index -ge 0 -and $lines[$index+1] -ceq '当前认证状态：未认证' -and @($lines -clike '*认证状态：*').Count -eq 1) "One status immediately below native title $title"
}
$brandedDose = Item 'large_purple_injector'
$brandedDose.name = '免疫宁注射器'
CallBrand 'MarkOutput' @($brandedDose)
CallItemAdapter 'Set' @($brandedDose,'INJECTOR_SERIAL','0123')
CallBrand 'Stamp' @($brandedDose,'carmicheal',$true,$true)
foreach ($custom in '','样品') {
    [GeneralHelper]::SetCustomName($brandedDose,$custom)
    $builder = $nativeTooltip.Invoke($brandedDose,@())
    $slices = [RichTextBuilder].GetField('slices',$inst).GetValue($builder)
    $rows = (($slices | ForEach-Object { if ($_.isNewLine) { "`n" } else { $_.text } }) -join '') -split "`n"
    $title = if ($custom) { '样品 (免疫宁注射器)' } else { '免疫宁注射器' }
    $index = [array]::IndexOf($rows,$title)
    Check ($index -ge 0 -and $rows[$index+1].Trim() -ceq 'corpo_name_carmicheal' -and
        $rows[$index+2] -ceq '当前认证状态：完整认证' -and $rows[$index+3] -ceq '来源：非原厂') "Native tooltip shows $title, manufacturer, status and origin on consecutive rows"
}
$refusal=$mod.GetType('MedicineCraftingbyKuon.MedicineRefusal')
Patch-SaleMethod ([StoreClient].GetMethod('IsClientRefusingItem')) @{
    Prefixes=$refusal.GetMethod('Prefix',$static)
}
Patch-SaleMethod ([StoreClient].GetMethod('IsClientBuyingThisItem',[type[]]@([GameItem],[bool]))) @{Prefixes=$buyerType.GetMethod('Prefix',$static)}
Patch-SaleMethod ([StoreClient].GetProperty('willAcceptItem').GetMethod) @{Postfixes=$mod.GetType('MedicineCraftingbyKuon.MedicineBuyerDialogue').GetMethod('Postfix',$static)}

$catalog=$mod.GetType('MedicineCraftingbyKuon.RecipeSpec')
$gradeBuyer=[StoreClient]::new()
$gradeBuyer.acceptedChemicalProductGrade=3
$gradeBuyer.clientBuyingTagList.Add('MEDICAL')
$testBuyer=[StoreClient]::new()
$offered=[Collections.Generic.List[GameItem]]::new()
$testBuyer.willAcceptItem=[Func[GameItem,bool]]{param($item); $offered.Add($item); $item.identifier -ceq $wanted }
foreach ($id in 'large_purple_injector','pink_injector','black_injector','salve','phagimycin_pill','unlicensed_phagimycin_pill') {
    $wanted=$id
    $actual=Item $id
    $actual.SetGameItemType('MEDICAL')
    $null=$actual.EnableTag('CHEM_ITEM_TAG')
    $ingredient=$catalog.GetMethod('Find',$static).Invoke($null,@($id)).Ingredient
    [ChemicalHelper]::SetChemContentUL($actual,$ingredient,650)
    [ChemicalHelper]::SetChemContentUL($actual,'starch',350)
    [ChemicalProductHelper]::InitChemicalProduct($actual,$ingredient)
    $offered.Clear()
    Check ($testBuyer.IsClientBuyingThisItem($actual) -and $testBuyer.willAcceptItem.Invoke($actual) -and $offered.Count -eq 2 -and
        [object]::ReferenceEquals($offered[0],$actual) -and [object]::ReferenceEquals($offered[1],$actual)) "$id trade and dialogue each inspect the offered object exactly once"
    Check (!$gradeBuyer.IsClientBuyingThisItem($actual)) "$id is rejected at street standard by a strict buyer"
    [ChemicalHelper]::SetChemContentUL($actual,$ingredient,950)
    [ChemicalHelper]::SetChemContentUL($actual,'starch',50)
    [ChemicalProductHelper]::GradeProduct($actual)
    Check ($gradeBuyer.IsClientBuyingThisItem($actual)) "$id passes the same buyer with a 95% dose"
    $wanted='different_medicine'
    $actual.RemoveFeatureByCategory('CATEGORY_CHEMICAL_PURITY')
    $offered.Clear()
    Check (!$testBuyer.IsClientBuyingThisItem($actual) -and $offered.Count -eq 1 -and
        [ChemicalProductHelper]::GetChemicalFeature($actual).realCondition.identifier -ceq 'pharma_grade') "$id repairs a missing grade and still respects a buyer's refusal"
}

# Slot 1 #150313 returned to inventory with measured contents but without its saved grade.
$returnedBlack=Item 'black_injector'
$returnedBlack.SetGameItemType('MEDICAL')
$returnedBlack.unitValue=350
CallBrand 'Factory' @($returnedBlack)
$null=$returnedBlack.EnableTag('CHEM_ITEM_TAG')
$sampleParts=[ordered]@{synaprest=3141;chemical_contaminant=432;physical_contaminant=255;starch=172}
foreach ($part in $sampleParts.GetEnumerator()) {
    [ChemicalHelper]::SetChemContentUL($returnedBlack,$part.Key,$part.Value)
}
[ChemicalProductHelper]::InitChemicalProduct($returnedBlack,'synaprest')
$returnedBlack.RemoveFeatureByCategory('CATEGORY_CHEMICAL_PURITY')
$medicalBuyer=[StoreClient]::new()
$medicalBuyer.clientFaction='FACTION_UPPER_LEVEL'
$medicalBuyer.clientIntent=[StoreClient+ClientIntent]::BUY
$medicalBuyer.CanExposeChem=$true
$medicalBuyer.clientBuyingTagList.Add('MEDICAL')
[StoreClient].GetField('clientBudget',$inst).SetValue($medicalBuyer,1)
Check ($medicalBuyer.IsClientBuyingThisItem($returnedBlack) -and $returnedBlack.unitValue -eq 350 -and
    [Math]::Abs([ChemicalProductHelper]::GetPurity($returnedBlack)-78.525) -lt 1e-8 -and
    [ChemicalProductHelper]::GetChemicalFeature($returnedBlack).realCondition.identifier -ceq 'street_standard') 'The #150313 mixture regains its measured grade at the counter, independently of the medical buyer budget'
foreach ($part in $sampleParts.GetEnumerator()) {
    Check ($returnedBlack.GetTagReadonly('CURRENT_PART_'+$part.Key.ToUpperInvariant()).GetInt() -eq $part.Value) "Grading a late dose retains its $($part.Key) microlitres"
}
$repaired=[ChemicalProductHelper]::GetChemicalFeature($returnedBlack)
$printed=[ItemConditionList]::CreateLabPure()
$repaired.SetConditions($printed,$repaired.realCondition)
$repaired.SetExposed($true)
$repaired.isDisabled=$true
Check ($medicalBuyer.IsClientBuyingThisItem($returnedBlack) -and
    [object]::ReferenceEquals($repaired,[ChemicalProductHelper]::GetChemicalFeature($returnedBlack)) -and
    [object]::ReferenceEquals($printed,$repaired.fakeCondition) -and $repaired.IsExposed() -and $repaired.isDisabled) 'Repeated inspection leaves a complete relabeled, exposed, disabled grade intact'
$repaired.realCondition=$null
Check ($medicalBuyer.IsClientBuyingThisItem($returnedBlack) -and $repaired.realCondition.identifier -ceq 'street_standard' -and
    [object]::ReferenceEquals($printed,$repaired.fakeCondition) -and !$repaired.isFeatureMatch -and $repaired.IsExposed() -and $repaired.isDisabled) 'Reconstructing only a missing real condition retains the printed grade and inspection state'
$returnedBlack.RemoveFeatureByCategory('CATEGORY_CHEMICAL_PURITY')
[ChemicalHelper]::RemoveAllLiquid($returnedBlack)
Check (!$medicalBuyer.IsClientBuyingThisItem($returnedBlack) -and !$returnedBlack.FindItemFeatureByCategory('CATEGORY_CHEMICAL_PURITY') -and
    [ChemicalHelper]::GetTotalVolume($returnedBlack) -eq 0) 'An empty dose cannot obtain a grade at the counter from a cached numeric purity'
[ChemicalHelper]::SetChemContentUL($returnedBlack,'starch',4000)
Check (!$medicalBuyer.IsClientBuyingThisItem($returnedBlack) -and [ChemicalProductHelper]::GetChemicalFeature($returnedBlack).realCondition.identifier -ceq 'starch_grade') 'A real zero-percent mixture is graded and rejected by the native medical order'
$customBuyer=[StoreClient]::new()
$customBuyer.clientIntent='BUY'
$customBuyer.clientBuyingIdList.Add('pink_injector')
$customBuyer.willAcceptItem=[Func[GameItem,bool]]{param($item); $offered.Add($item); [ChemicalProductHelper]::GetPurity($item) -ge 90}
$customDose=Item 'pink_injector'
$null=$customDose.EnableTag('CHEM_ITEM_TAG')
foreach ($active in 850,950) {
    [ChemicalHelper]::SetChemContentUL($customDose,'pe_oxymo',$active)
    [ChemicalHelper]::SetChemContentUL($customDose,'starch',(1000-$active))
    [ChemicalProductHelper]::InitChemicalProduct($customDose,'pe_oxymo')
    $offered.Clear()
    Check (($customBuyer.IsClientBuyingThisItem($customDose) -eq ($active -ge 900)) -and
        $offered.Count -eq 1 -and [object]::ReferenceEquals($offered[0],$customDose)) "A listed third-party order checks the actual purity exactly once at $active uL"
}
$mine=Item 'large_purple_injector'
CallBrand 'MarkOutput' @($mine)
$testBuyer.willAcceptItem=$null
$testBuyer.clientBuyingTagList.Add('CONTRABAND')
$testBuyer.clientFaction='FACTION_BLACK_MARKET'
$testBuyer.clientIntent='BUY'
Check ($testBuyer.IsClientBuyingThisItem($mine)) 'A contraband-only buyer accepts uncertified patent medicine'
$strictContrabandBuyer = [StoreClient]::new()
$strictContrabandBuyer.clientIntent = 'BUY'
$strictContrabandBuyer.clientFaction = 'FACTION_BLACK_MARKET'
$strictContrabandBuyer.clientBuyingTagList.Add('CONTRABAND')
$strictContrabandBuyer.acceptedChemicalProductGrade = 3
$null = $mine.EnableTag('CHEM_ITEM_TAG')
[ChemicalHelper]::SetChemContentUL($mine,'pe_immunivax',650)
[ChemicalHelper]::SetChemContentUL($mine,'starch',350)
[ChemicalProductHelper]::InitChemicalProduct($mine,'pe_immunivax')
$restoreInjector.Invoke($null,@($mine))
Check ($mine.FindItemFeatureByID($injectorId).realCondition.identifier -ceq 'genuineInjector' -and
    !(CallBrand 'CanExtract' @($mine)) -and !$mine.IsTag('INJECTOR_SERIAL')) 'A usable crafted dose grants neither a serial nor original isotope'
Check (!$strictContrabandBuyer.IsClientBuyingThisItem($mine)) 'A contraband specialist still checks the actual unlicensed Immunivax and rejects its low grade'
[ChemicalHelper]::SetChemContentUL($mine,'pe_immunivax',950)
[ChemicalHelper]::SetChemContentUL($mine,'starch',50)
[ChemicalProductHelper]::GradeProduct($mine)
Check ($strictContrabandBuyer.IsClientBuyingThisItem($mine)) 'The same specialist accepts the same unlicensed item at a qualifying grade'
$testBuyer.clientBuyingIdList.Add('large_purple_injector')
$testBuyer.clientFaction='FACTION_UPPER_LEVEL'
Check (!$testBuyer.IsClientBuyingThisItem($mine)) 'An upper buyer who ordered the original still refuses an uncertified dose'
CallItemAdapter 'Set' @($mine,'INJECTOR_SERIAL','1234567')
CallBrand 'Stamp' @($mine,'carmicheal',$true,$true)
Check ($testBuyer.IsClientBuyingThisItem($mine)) 'The same buyer accepts the certified dose against the native order'
Check ($mine.FindItemFeatureByID($injectorId).realCondition.identifier -ceq 'genuineInjector' -and
    !(CallBrand 'CanExtract' @($mine))) 'Certification preserves vanilla treatment without granting original isotope'
$testBuyer.clientFaction='FACTION_BLACK_MARKET'
$testBuyer.clientBuyingIdList.Clear()
Check (!$testBuyer.IsClientBuyingThisItem($mine)) 'A contraband-only buyer refuses certified patent medicine without matching demand'
$testBuyer.clientBuyingIdList.Add('large_purple_injector')
$testBuyer.clientBlackIdList.Add('large_purple_injector')
Check (!$testBuyer.IsClientBuyingThisItem($mine)) 'Current buyer blacklist vetoes an explicit ID order'
# StoreClientList.CreateMerchant buys every type except contraband, with no specific order.
$merchant=[StoreClient]::new()
$merchant.identifier='merchant'
$merchant.clientIntent='BUY'
$merchant.clientFaction='FACTION_LOWER_LEVEL'
$merchant.CanExposeChem=$true
$merchant.acceptedChemicalProductGrade=0
$merchant.clientBuyingTagList.Add('ALL_TYPE_EXCEPT_CONTRABAND')
$original=Item 'large_purple_injector'
CallBrand 'Factory' @($original)
Check ($merchant.IsClientBuyingThisItem($original)) 'Merchant accepts genuine vanilla Immunivax'
$dose=Item 'large_purple_injector'
CallBrand 'MarkOutput' @($dose)
$null=$dose.EnableTag('CHEM_ITEM_TAG')
[ChemicalHelper]::SetChemContentUL($dose,'pe_immunivax',950)
[ChemicalHelper]::SetChemContentUL($dose,'starch',50)
[ChemicalProductHelper]::InitChemicalProduct($dose,'pe_immunivax')
Check ([ContrabandHelper]::IsContraband($dose) -and $merchant.IsClientRefusingItem($dose,$false) -and !$merchant.IsClientBuyingThisItem($dose)) 'Merchant refuses even a high-purity unlicensed dose'
CallItemAdapter 'Set' @($dose,'INJECTOR_SERIAL','1234567')
CallBrand 'Stamp' @($dose,'carmicheal',$true,$true)
Check (![ContrabandHelper]::IsContraband($dose) -and $merchant.IsClientBuyingThisItem($dose)) 'Merchant accepts the same dose after full certification'
CallBrand 'RemovePrint' @($dose)
Check (!$merchant.IsClientBuyingThisItem($dose)) 'Losing the stamp restores the merchant refusal'
$otherBuyer=[StoreClient]::new()
$otherBuyer.clientIntent='BUY'
$otherBuyer.clientFaction='FACTION_LOWER_LEVEL'
$otherBuyer.CanExposeChem=$true
$otherBuyer.clientBuyingTagList.Add('ALL_TYPE')
$otherBuyer.clientBuyingIdList.Add('large_purple_injector')
$otherBuyer.clientBuyingTagList.Add('ALL_TYPE_EXCEPT_CONTRABAND')
Check (!$otherBuyer.IsClientBuyingThisItem($dose)) 'A positive type or ID match cannot override a contraband exclusion'
$otherBuyer.clientBuyingTagList.Clear()
$otherBuyer.clientBuyingTagList.Add('CONTRABAND')
$otherBuyer.clientBlackTagList.Add('CONTRABAND')
Check (!$otherBuyer.IsClientBuyingThisItem($dose)) 'A matching contraband offer still respects the type blacklist'
$otherBuyer.clientBlackTagList.Clear()
$otherBuyer.noAcceptingContraband=$true
Check (!$otherBuyer.IsClientBuyingThisItem($dose)) 'A matching contraband offer still respects the current visit refusal flag'
$otherBuyer.noAcceptingContraband=$false
$otherBuyer.clientBuyingIdList.Clear()
Check ($otherBuyer.IsClientBuyingThisItem($dose)) 'A contraband buyer without a veto accepts the same dose'
[ChemicalHelper]::SetChemContentUL($dose,'pe_immunivax',650)
[ChemicalHelper]::SetChemContentUL($dose,'starch',350)
[ChemicalProductHelper]::GradeProduct($dose)
$otherBuyer.acceptedChemicalProductGrade=3
Check (!$otherBuyer.IsClientBuyingThisItem($dose)) 'A willing contraband buyer still refuses a dose below their purity threshold'
$pink=Item 'pink_injector'
$null=$pink.EnableTag('CHEM_ITEM_TAG')
$pink.SetGameItemType('SUBSTANCE')
[ChemicalHelper]::SetChemContentUL($pink,'pe_oxymo',500)
[ChemicalHelper]::SetChemContentUL($pink,'starch',500)
[ChemicalProductHelper]::InitChemicalProduct($pink,'pe_oxymo')
$substance=[StoreClientListTierSubstance].GetNestedType('<>c',$inst)
$target=$substance.GetField('<>9',$static).GetValue($null)
foreach ($method in '<CreateDesperateAddict>b__3_1','<CreateWornOutSpacer>b__7_1','<CreateUpperLevelHedonist>b__11_1') {
    $buyer=[StoreClient]::new()
    $buyer.identifier = if ($method -like '*Desperate*') {'desperateAddict'} elseif ($method -like '*Spacer*') {'wornOutSpacer'} else {'upperLevelHedonist'}
    $buyer.willAcceptItem=$substance.GetMethod($method,$inst).CreateDelegate([Func[GameItem,bool]],$target)
    Check ($buyer.IsClientBuyingThisItem($pink) -eq ($method -like '*DesperateAddict*')) "$method applies its own cutoff to a 50% pink injector"
    Check (!$buyer.IsClientBuyingThisItem($mine)) "$method rejects original Immunivax as a product even though the offered item is certified"
}

$replacement=[StoreClient]::new()
$replacement.identifier='upperLevelHedonist'
$replacement.willAcceptItem=[Func[GameItem,bool]]{param($item); [object]::ReferenceEquals($item,$mine)}
Check ($replacement.IsClientBuyingThisItem($mine)) 'A mod replacing a native buyer preference can explicitly order the actual medical injector'

# The sale button reinspects the actual dose. This check uses the buyer's
# cigarette inspection rules for a print-only certificate.
$inspection = $mod.GetType('MedicineCraftingbyKuon.CertificationInspection')
Patch-SaleMethod ([StoreClient].GetMethod('CanClientExposeThisFeature')) @{Postfixes=$inspection.GetMethod('Postfix',$static)}
$hedonist = [StoreClient]::new()
$hedonist.identifier = 'upperLevelHedonist'
$hedonist.clientIntent = 'BUY'
$hedonist.clientFaction = 'FACTION_UPPER_LEVEL'
$hedonist.willAcceptItem = $substance.GetMethod('<CreateUpperLevelHedonist>b__11_1',$inst).CreateDelegate([Func[GameItem,bool]],$target)
$hedonist.canClientExposeFeature = [ClientCanExposeFunc]::ULClientExposeCapacity
[ChemicalHelper]::SetChemContentUL($pink,'pe_oxymo',3800)
[ChemicalHelper]::SetChemContentUL($pink,'starch',200)
[ChemicalProductHelper]::GradeProduct($pink)
CallBrand 'MarkOutput' @($pink)
Check (!$hedonist.IsClientBuyingThisItem($pink)) 'The hedonist refuses uncertified 95% Oxymo'
CallBrand 'Stamp' @($pink,'carmicheal',$false,$false)
$holder = [Runtime.Serialization.FormatterServices]::GetUninitializedObject($clientInstanceType)
$clientInstanceType.GetField('storeClient',$inst).SetValue($holder,$hedonist)
$previousClient = [PlayerStore]::Instance.currentClientInstance
try {
    [PlayerStore]::Instance.currentClientInstance = $holder
    Check ($hedonist.IsClientBuyingThisItem($pink) -and ![PlayerStore]::Instance.TryReinspectBeforeSale($pink)) 'The hedonist accepts 95% print-only Oxymo and passes pre-sale reinspection'
    Check ((CallBrand 'Status' @($pink)).ToString() -eq 'Poor' -and !$pink.IsTag('PE_CERT_SALE')) 'The hedonist leaves the print intact and records no certificate claim'
} finally { [PlayerStore]::Instance.currentClientInstance = $previousClient }

$lowerBuyer = [StoreClient]::new()
$lowerBuyer.canClientExposeFeature = [ClientCanExposeFunc]::LLClientExposeCapacity
Check ($lowerBuyer.CanClientExposeAnyFeatureDeep($pink)) 'A buyer who recognizes counterfeit cigarettes detects the print-only dose'
Check (!$pink.IsTag('PE_CERT_SALE')) 'Inspecting a print-only medicine creates no after-sale marker'
# Simulate the visible reveal, then run the same post-inspection callback used at the counter.
$saveKeys = $mod.GetType('MedicineCraftingbyKuon.SaveKeys')
$pink.FindItemFeatureByID($saveKeys.GetField('PoorFeature',$static).GetRawConstantValue()).SetExposed($true)
$mod.GetType('MedicineCraftingbyKuon.CustomerExposedMedicine').GetMethod('Postfix',$static).Invoke($null,@($pink))
Check ((CallBrand 'Status' @($pink)).ToString() -eq 'Pending' -and [ContrabandHelper]::IsContraband($pink)) 'Revealing the print restores uncertified contraband status'

# Price and willingness are separate native queries. The second quote must see the stripped dose.
$quoteHook = $mod.GetType('MedicineCraftingbyKuon.PendingMedicineQuote').GetMethod('Postfix',$static)
Patch-SaleMethod ([ItemFeature].GetMethod('GetCurrentValueMod',$inst)) @{Postfixes=$quoteHook}
$quoteBuyer = [StoreClient]::new()
$quoteBuyer.clientIntent = 'BUY'
$quoteBuyer.clientFaction = 'FACTION_LOWER_LEVEL'
$quoteBuyer.CanExposeChem = $true
$quoteBuyer.clientBlackTagList.Add('CONTRABAND')
$clientInstanceType.GetField('storeClient',$inst).SetValue($holder,$quoteBuyer)
$previousClient = [PlayerStore]::Instance.currentClientInstance
try {
    [PlayerStore]::Instance.currentClientInstance = $holder
    $offeredDose = Item 'large_purple_injector'
    CallBrand 'MarkOutput' @($offeredDose)
    CallItemAdapter 'Set' @($offeredDose,'INJECTOR_SERIAL','1234567')
    CallBrand 'Stamp' @($offeredDose,'pastel',$false,$false)
    $badStamp = $offeredDose.FindItemFeatureByID($saveKeys.GetField('WrongFeature',$static).GetRawConstantValue())
    Check ($badStamp.GetCurrentValueMod() -eq 0) 'Unexposed wrong branding carries no public discount'
    $badStamp.SetExposed($true)
    $mod.GetType('MedicineCraftingbyKuon.CustomerExposedMedicine').GetMethod('Postfix',$static).Invoke($null,@($offeredDose))
    $pending = $offeredDose.FindItemFeatureByID($saveKeys.GetField('PendingFeature',$static).GetRawConstantValue())
    Check ($pending.GetCurrentValueMod() -eq -25 -and $quoteBuyer.IsClientRefusingItem($offeredDose,$false)) 'After exposure the analyzer requotes the real dose while the same buyer can still refuse contraband'
} finally { [PlayerStore]::Instance.currentClientInstance = $previousClient }

# #2 Checkpoint rollback sets spriteChanged when reverting converted pills
$spriteChangedProp=[GameItem].GetProperty('spriteChanged',$inst)
$rbPill=Item 'unlicensed_phagimycin_pill'
$null=$rbPill.SetSprite('Items/items_medical','pill2')
$spriteChangedProp.SetValue($rbPill,$false)
CallBrand 'MarkOutput' @($rbPill)
$rbUndo=CallBrand 'Checkpoint' @($rbPill)
CallBrand 'Stamp' @($rbPill,'carmicheal',$false,$false)
$spriteChangedProp.SetValue($rbPill,$false)
$rbUndo.Invoke()
Check ($rbPill.identifier -ceq 'unlicensed_phagimycin_pill' -and $rbPill.spritePath -ceq 'pill2' -and $spriteChangedProp.GetValue($rbPill)) 'Checkpoint rollback refreshes spriteChanged when reverting converted pill'

# #4 VanillaMotionSettings handles broken machines in all modes and checks Certifier power
$vmsType=$mod.GetType('MedicineCraftingbyKuon.VanillaMotionSettings')
$vms=[Runtime.Serialization.FormatterServices]::GetUninitializedObject($vmsType)
foreach ($fld in @(@('Active',$true),@('ignoreModules',$true),@('checkPower',$true))) {
    $vmsType.GetField($fld[0],$inst).SetValue($vms,$fld[1])
}
$modeFor=$vmsType.GetMethod('ModeFor',$inst)
$simCert=Item 'PE_pharma_certifier'
$simCertBat=[Runtime.Serialization.FormatterServices]::GetUninitializedObject([GameSlotInventory])
$simCertMods=[Runtime.Serialization.FormatterServices]::GetUninitializedObject([GameGridInventory])
[GameGridInventory].GetField('items',$inst).SetValue($simCertMods,[Collections.Generic.List[GameItem]]::new())
$simCertTray=[Runtime.Serialization.FormatterServices]::GetUninitializedObject([GameGridInventory])
$trayItems=[Collections.Generic.List[GameItem]]::new()
$trayItems.Add((Item 'black_injector'))
[GameGridInventory].GetField('items',$inst).SetValue($simCertTray,$trayItems)
$panelList=[Collections.Generic.List[MachineryPanel]]::new()
foreach ($storage in @($simCertBat,$simCertMods,$simCertTray)) {
    $p=[Runtime.Serialization.FormatterServices]::GetUninitializedObject([MachineryPanel])
    [MachineryPanel].GetField('<content>k__BackingField',$inst).SetValue($p,$storage)
    $panelList.Add($p)
}
$row=[Runtime.Serialization.FormatterServices]::GetUninitializedObject([MachineryPanelRow])
[MachineryPanelRow].GetField('panels',$inst).SetValue($row,$panelList)
$simWin=[Runtime.Serialization.FormatterServices]::GetUninitializedObject([PixelWindow])
[PixelWindow].GetField('<childElement>k__BackingField',$inst).SetValue($simWin,$row)
[GameItem].GetField('<contentWindow>k__BackingField',$inst).SetValue($simCert,$simWin)
Check ($modeFor.Invoke($vms,@($simCert)).ToString() -ceq 'Static') 'Unpowered certifier stays still when checkPower is enabled'
$simBatItem=Item 'battery'
$null=$simBatItem.EnableTag('power_source_item')
PutInteger $simBatItem 'power_source_item_max_energy' 200
PutInteger $simBatItem 'power_source_item_energy' 20
[GameSlotInventory].GetField('currentItem',$inst).SetValue($simCertBat,$simBatItem)
Check ($modeFor.Invoke($vms,@($simCert)).ToString() -ceq 'Always') 'Powered certifier with tray work animates in continuous mode'
$null=$simCert.EnableTag('BROKEN_MACHINE_TAG')
Check ($modeFor.Invoke($vms,@($simCert)).ToString() -ceq 'Static') 'Broken certifier stays still in continuous mode'
$vmsType.GetField('useCycles',$inst).SetValue($vms,$true)
Check ($modeFor.Invoke($vms,@($simCert)).ToString() -ceq 'Static') 'Broken certifier stays still in cycle mode'

$factoryType=$mod.GetType('MedicineCraftingbyKuon.OriginalMedicineFactory',$true)
$nativeFactoryClass=$factoryType.GetMethod('Postfix',$static)
$freshBlack=Item 'black_injector'
$freshBlack.uniqueId=16001
$nativeFactoryClass.Invoke($null,@($freshBlack))
Check ([ChemicalHelper]::GetTotalVolume($freshBlack) -eq 4000 -and !$freshBlack.IsGameItemType('NARCOTIC') -and !$freshBlack.IsTag('NARCOTIC')) 'Fresh black injector has a complete dose without NARCOTIC'
$decoding.SetValue($null,$true)
try {
    $decodingPill=Item 'phagimycin_pill'
    $decodingPill.uniqueId=16002
    $nativeFactoryClass.Invoke($null,@($decodingPill))
    Check ($decodingPill.IsTag('CHEM_ITEM_TAG') -and ![ChemicalProductHelper]::HasChemicalPurity($decodingPill)) 'The factory binds chemistry and defers the dose fill during save decoding'
} finally { $decoding.SetValue($null,$false) }

# Equal managed doses can stack when vanilla permits it. For Immunivax, inspection marks and serials must match.
$mod.GetType('MedicineCraftingbyKuon.ChemistryRegistry').GetMethod('EnsureChemistrySynced',$static).Invoke($null,@())
$salveA=Item 'salve'
$null=$salveA.EnableTag('CHEM_ITEM_TAG')
[ChemicalHelper]::SetChemContentUL($salveA,'pe_salve',950)
[ChemicalHelper]::SetChemContentUL($salveA,'starch',50)
[ChemicalProductHelper]::InitChemicalProduct($salveA,'pe_salve')
$salveB=Item 'salve'
$null=$salveB.EnableTag('CHEM_ITEM_TAG')
[ChemicalHelper]::SetChemContentUL($salveB,'pe_salve',950)
[ChemicalHelper]::SetChemContentUL($salveB,'starch',50)
[ChemicalProductHelper]::InitChemicalProduct($salveB,'pe_salve')
Check (CallStacking 'CanStack' @($salveA,$salveB)) 'Identical salve doses can stack'
$salveLow=Item 'salve'
$null=$salveLow.EnableTag('CHEM_ITEM_TAG')
[ChemicalHelper]::SetChemContentUL($salveLow,'pe_salve',650)
[ChemicalHelper]::SetChemContentUL($salveLow,'starch',350)
[ChemicalProductHelper]::InitChemicalProduct($salveLow,'pe_salve')
Check (!(CallStacking 'CanStack' @($salveA,$salveLow))) 'Salve doses with different composition cannot stack'
$salveGrade=[ChemicalProductHelper]::GetChemicalFeature($salveB)
[ChemicalProductHelper]::SetPurityFeature($salveB,$salveGrade.realCondition,[ItemConditionList]::CreateJunkGrade())
Check (!(CallStacking 'CanStack' @($salveA,$salveB))) 'Salve doses with different relabeled purity features cannot stack'

$pillA=Item 'phagimycin_pill'; $null=$pillA.EnableTag('CHEM_ITEM_TAG')
[ChemicalHelper]::SetChemContentUL($pillA,'pe_antibiotic',1000)
[ChemicalProductHelper]::InitChemicalProduct($pillA,'pe_antibiotic')
CallBrand 'MarkOutput' @($pillA)
CallBrand 'Stamp' @($pillA,'carmicheal',$true,$true)
$pillB=Item 'phagimycin_pill'; $null=$pillB.EnableTag('CHEM_ITEM_TAG')
[ChemicalHelper]::SetChemContentUL($pillB,'pe_antibiotic',1000)
[ChemicalProductHelper]::InitChemicalProduct($pillB,'pe_antibiotic')
CallBrand 'MarkOutput' @($pillB)
CallBrand 'Stamp' @($pillB,'carmicheal',$true,$true)
Check (CallStacking 'CanStack' @($pillA,$pillB)) 'Identical certified phagimycin_pill doses can stack'

$pillPending=Item 'phagimycin_pill'; $null=$pillPending.EnableTag('CHEM_ITEM_TAG')
[ChemicalHelper]::SetChemContentUL($pillPending,'pe_antibiotic',1000)
[ChemicalProductHelper]::InitChemicalProduct($pillPending,'pe_antibiotic')
CallBrand 'MarkOutput' @($pillPending)
Check (!(CallStacking 'CanStack' @($pillA,$pillPending))) 'Certified and Pending pills cannot stack'

$pillStampOnly=Item 'phagimycin_pill'; $null=$pillStampOnly.EnableTag('CHEM_ITEM_TAG')
[ChemicalHelper]::SetChemContentUL($pillStampOnly,'pe_antibiotic',1000)
[ChemicalProductHelper]::InitChemicalProduct($pillStampOnly,'pe_antibiotic')
CallBrand 'MarkOutput' @($pillStampOnly)
CallBrand 'Stamp' @($pillStampOnly,'carmicheal',$false,$false)
Check (!(CallStacking 'CanStack' @($pillA,$pillStampOnly))) 'Full and stamp-only pills cannot stack'

$publicGrade='PE_PHARMA_BRAND_AUTHENTICITY'
$copyOfPill=Item 'phagimycin_pill'
$stampOnly=$pillStampOnly.FindItemFeatureByCategory($publicGrade)
$stampOnly.SetExposed($true)
$stampOnly.isDisabled=$true
$stampOnly.SetFeatureDiscovered($true)
$stampOnly.fakeCondition.customValue=943
$observedCondition=$stampOnly.fakeCondition
CallBrand 'Restore' @($pillStampOnly)
CallBrand 'RefreshLabel' @($pillStampOnly)
Check ($stampOnly.IsExposed() -and $stampOnly.isDisabled -and $stampOnly.IsFeatureDiscovered() -and
    [object]::ReferenceEquals($observedCondition,$stampOnly.fakeCondition)) 'Restoring credentials and retranslating keep the original inspection and condition'
CallStacking 'Split' @($pillStampOnly,$copyOfPill)
$copyStamp=$copyOfPill.FindItemFeatureByCategory($publicGrade)
Check ($copyStamp.IsExposed() -and $copyStamp.isDisabled -and $copyStamp.IsFeatureDiscovered() -and
    $copyStamp.fakeCondition.customValue -eq 943 -and ![object]::ReferenceEquals($copyStamp.fakeCondition,$observedCondition) -and
    (CallStacking 'CanStack' @($pillStampOnly,$copyOfPill))) 'Split doses inherit their inspection and keep separately mutable conditions'
$copyStamp.SetExposed($false)
Check (!(CallStacking 'CanStack' @($pillStampOnly,$copyOfPill))) 'An exposed and a concealed defect cannot merge'
$copyStamp.SetExposed($true)
$copyStamp.isDisabled=$false
Check (!(CallStacking 'CanStack' @($pillStampOnly,$copyOfPill))) 'Separately disabled defects cannot merge'
$ambiguousPink=Item 'pink_injector'
CallItemAdapter 'Set' @($ambiguousPink,'ACTIVATE_INGREDIENT_TAG','dream_cap_extract')
$null=$ambiguousPink.ModifyTag('CURRENT_PART_DREAM_CAP_EXTRACT',[Action[TagState]]{param($tag) $null=$tag.Enable().SetInt(470)})
$lateMedicine.Invoke($null,@($ambiguousPink))
Check ($ambiguousPink.GetTagReadonly('CURRENT_PART_DREAM_CAP_EXTRACT').GetInt() -eq 470 -and
    $ambiguousPink.GetTagReadonly('ACTIVATE_INGREDIENT_TAG').GetString() -ceq 'dream_cap_extract' -and
    !$ambiguousPink.state.dict.ContainsKey('PE_PHARMA_ORIGIN_V2')) 'An unowned pink-injector formulation survives reprojection without credentials or regrading'
$pillOrig=Item 'phagimycin_pill'; $null=$pillOrig.EnableTag('CHEM_ITEM_TAG')
[ChemicalHelper]::SetChemContentUL($pillOrig,'pe_antibiotic',1000)
[ChemicalProductHelper]::InitChemicalProduct($pillOrig,'pe_antibiotic')
CallBrand 'Restore' @($pillOrig)
$pillExtracted=Item 'phagimycin_pill'; $null=$pillExtracted.EnableTag('CHEM_ITEM_TAG')
[ChemicalHelper]::SetChemContentUL($pillExtracted,'pe_antibiotic',1000)
[ChemicalProductHelper]::InitChemicalProduct($pillExtracted,'pe_antibiotic')
CallBrand 'Restore' @($pillExtracted)
CallBrand 'TakeIsotope' @($pillExtracted,$false)
CallBrand 'Stamp' @($pillExtracted,'carmicheal',$true,$true)
Check (!(CallStacking 'CanStack' @($pillOrig,$pillExtracted))) 'Extracted and unextracted certified pills cannot stack'
Check (!(CallStacking 'CanStack' @($pillOrig,$pillA))) 'Original and self-crafted certified pills cannot stack'

$immA=Item 'large_purple_injector'; $null=$immA.EnableTag('CHEM_ITEM_TAG')
[ChemicalHelper]::SetChemContentUL($immA,'pe_immunivax',4000)
[ChemicalProductHelper]::InitChemicalProduct($immA,'pe_immunivax')
CallBrand 'MarkOutput' @($immA)
CallItemAdapter 'Set' @($immA,'INJECTOR_SERIAL','1234567')
CallBrand 'Stamp' @($immA,'carmicheal',$true,$true)
$immB=Item 'large_purple_injector'; $null=$immB.EnableTag('CHEM_ITEM_TAG')
[ChemicalHelper]::SetChemContentUL($immB,'pe_immunivax',4000)
[ChemicalProductHelper]::InitChemicalProduct($immB,'pe_immunivax')
CallBrand 'MarkOutput' @($immB)
CallItemAdapter 'Set' @($immB,'INJECTOR_SERIAL','7654321')
CallBrand 'Stamp' @($immB,'carmicheal',$true,$true)
Check (!(CallStacking 'CanStack' @($immA,$immB))) 'Different inspection serials protect canonical Immunivax from stacking'
CallItemAdapter 'Set' @($immB,'INJECTOR_SERIAL','1234567')
Check (CallStacking 'CanStack' @($immA,$immB)) 'Matching certified, self-made Immunivax can stack if vanilla permits it'
$immPending=Item 'large_purple_injector'; $null=$immPending.EnableTag('CHEM_ITEM_TAG')
[ChemicalHelper]::SetChemContentUL($immPending,'pe_immunivax',4000)
[ChemicalProductHelper]::InitChemicalProduct($immPending,'pe_immunivax')
CallBrand 'MarkOutput' @($immPending)
Check (!(CallStacking 'CanStack' @($immA,$immPending))) 'Certified and pending Immunivax doses cannot stack'

$nativeImmA=Item 'large_purple_injector'; CallBrand 'Restore' @($nativeImmA)
$nativeImmB=Item 'large_purple_injector'; CallBrand 'Restore' @($nativeImmB)
Check (CallStacking 'CanStack' @($nativeImmA,$nativeImmB)) 'An existing stacking mod can combine identical native stock'
Check (!(CallStacking 'CanStack' @($nativeImmA,$immA))) 'Crafted and factory Immunivax remain separate batches on the same physical SKU'

$salvePart=Item 'salve'
PutInteger $salvePart 'OTHER_MOD_PART' 17
CallStacking 'Split' @($salveA,$salvePart)
Check ($salvePart.GetTagReadonly('OTHER_MOD_PART').GetInt() -eq 17) 'Medicine postfix preserves an earlier split mod tag'
PutInteger $salvePart 'OTHER_MOD_PART' 23
Check ($salvePart.GetTagReadonly('OTHER_MOD_PART').GetInt() -eq 23 -and !$salveA.IsTag('OTHER_MOD_PART')) 'A later split mod writes an independent child tag'
PutInteger $salvePart 'CURRENT_PART_STARCH' 333
Check ($salveA.GetTagReadonly('CURRENT_PART_STARCH').GetInt() -ne 333) 'A split owns its own mutable ingredient tags'
Check ([ChemicalProductHelper]::GetPurity($salvePart) -eq 95 -and (CallBrand 'Status' @($salvePart)).ToString() -ceq 'Outside') 'Splitting legacy salve stack preserves measured purity without certification tags'

# Route B: Chem Finisher uses vanilla CanOutput without fragile UI/button hijacking, and marks patent output on IntroduceImpurity
$mod.GetType('MedicineCraftingbyKuon.ChemistryRegistry').GetMethod('EnsureChemistrySynced',$static).Invoke($null,@())
Check ($null -eq $mod.GetType('MedicineCraftingbyKuon.FinisherMachineGuard') -and $null -eq $mod.GetType('MedicineCraftingbyKuon.FinisherOutputBinding')) 'Removed FinisherMachineGuard and FinisherOutputBinding'
$marking=$mod.GetType('MedicineCraftingbyKuon.FinisherOutputMarking').GetMethod('Postfix',$static)
$outPink=Item 'pink_injector'
$null=$outPink.EnableTag('CHEM_ITEM_TAG')
[ChemicalHelper]::SetChemContentUL($outPink,'pe_oxymo',3600)
[ChemicalHelper]::SetChemContentUL($outPink,'physical_contaminant',400)
$marking.Invoke($null,@($outPink))
[ChemicalProductHelper]::GradeProduct($outPink)
Check ([ChemicalProductHelper]::HasChemicalPurity($outPink) -and [ChemicalProductHelper]::GetPurity($outPink) -eq 90 -and
    (CallBrand 'Status' @($outPink)).ToString() -ceq 'Pending' -and
    $outPink.GetTagReadonly('PE_PHARMA_ORIGIN_V2').GetString() -ceq 'self') 'FinisherOutputMarking initializes purity and Pending self-crafted status for patent medicine'
$outSalve=Item 'salve'
$null=$outSalve.EnableTag('CHEM_ITEM_TAG')
[ChemicalHelper]::SetChemContentUL($outSalve,'pe_salve',4500)
[ChemicalHelper]::SetChemContentUL($outSalve,'physical_contaminant',500)
$marking.Invoke($null,@($outSalve))
[ChemicalProductHelper]::GradeProduct($outSalve)
Check ([ChemicalProductHelper]::HasChemicalPurity($outSalve) -and [ChemicalProductHelper]::GetPurity($outSalve) -eq 90 -and
    (CallBrand 'Status' @($outSalve)).ToString() -ceq 'Outside') 'FinisherOutputMarking initializes purity for salve without patent certification tags'
$outVanilla=Item 'caffeine_pill'
$marking.Invoke($null,@($outVanilla))
Check ((CallBrand 'Status' @($outVanilla)).ToString() -ceq 'Outside' -and ![ChemicalProductHelper]::HasChemicalPurity($outVanilla)) 'FinisherOutputMarking skips vanilla non-mod finisher items'

Patch-SaleMethod ([ChemFinisherRecipe].GetMethod('CanOutput')) @{Prefixes=$mod.GetType('MedicineCraftingbyKuon.FinisherRecipeGuard').GetMethod('Prefix',$static)}
$upgrades=[Collections.Generic.Dictionary[string,NetworkUpgrade]]::new()
foreach ($uid in 'RETIRED_CHEMIST','PE_RETIRED_CHEMIST_II') {
    $u=[Runtime.Serialization.FormatterServices]::GetUninitializedObject([NetworkUpgrade])
    [NetworkUpgrade].GetField('state',$inst).SetValue($u,2)
    $upgrades[$uid]=$u
}
[PlayerStore]::Instance.networkUpgrade=$upgrades
$finisherStub=Item 'chem_finisher'
$null=$finisherStub.ModifyTag('SELECTED_CHEM_ID_TAG',[Action[TagState]]{param($t) $null=$t.Enable().SetString('pink_injector')})
$reagentBottle=Item 'mini_bottle'
$null=$reagentBottle.EnableTag('LIQUID_CONTAINER_TAG')
[ChemicalHelper]::SetChemContentUL($reagentBottle,'pe_oxymo',4000)
$finisherSlot=[Runtime.Serialization.FormatterServices]::GetUninitializedObject([GameSlotInventory])
[GameSlotInventory].GetField('currentItem',$inst).SetValue($finisherSlot,$reagentBottle)
Check ([MachineChemFinisher]::CanOutput($finisherStub,$finisherSlot)) 'Vanilla MachineChemFinisher.CanOutput succeeds for mod recipe without Inspecting contentWindow'
$null=$finisherStub.ModifyTag('SELECTED_CHEM_ID_TAG',[Action[TagState]]{param($t) $null=$t.Enable().SetString('phagimycin_pill')})
Check (![MachineChemFinisher]::CanOutput($finisherStub,$finisherSlot)) 'Saved licensed pill selection cannot produce directly'
$foreignRecipe=[ChemFinisherRecipe]::new()
$foreignRecipe.identifier='phagimycin_pill'
$foreignRecipe.activeIngredientId='pe_antibiotic'
$foreignRecipe.requiredVolume=1000
foreach ($upgrade in $upgrades.Values) { $upgrade.state = 0 }
foreach ($product in 'unlicensed_phagimycin_pill','pink_injector','salve','large_purple_injector','black_injector') {
    $result = [object[]]@($product, $null)
    Check ($entry.GetType().GetMethod('TryGetCraftingBlockReason').Invoke($null,$result) -and $null -eq $result[1]) "Available finisher definition for $product without a chemist tier"
}
[ChemFinisherRecipe]::chemFinisherRecipes.Add($foreignRecipe)
try {
    $result = [object[]]@('phagimycin_pill', $null)
    Check (![MachineChemFinisher]::CanOutput($finisherStub,$finisherSlot) -and $entry.GetType().GetMethod('TryGetCraftingBlockReason').Invoke($null,$result) -and $result[1]) 'An externally supplied licensed pill row remains locked in the UI and real machine'
} finally { $null=[ChemFinisherRecipe]::chemFinisherRecipes.Remove($foreignRecipe) }
$null=$finisherStub.ModifyTag('SELECTED_CHEM_ID_TAG',[Action[TagState]]{param($t) $null=$t.Enable().SetString('salve')})
[ChemicalHelper]::SetChemContentUL($reagentBottle,'pe_salve',5000)
Check ([MachineChemFinisher]::CanOutput($finisherStub,$finisherSlot)) 'Finisher permits salve before the handbook teaches it'
$u3=[Runtime.Serialization.FormatterServices]::GetUninitializedObject([NetworkUpgrade])
[NetworkUpgrade].GetField('state',$inst).SetValue($u3,2)
$upgrades['PE_RETIRED_CHEMIST_III']=$u3
[ChemicalHelper]::RemoveAllLiquid($reagentBottle)
[ChemicalHelper]::SetChemContentUL($reagentBottle,'pe_salve',5000)
Check ([MachineChemFinisher]::CanOutput($finisherStub,$finisherSlot)) 'FinisherRecipeGuard allows salve once Tier III is unlocked and volume is sufficient'

$upgrades.Clear()
foreach ($row in @(
    @('unlicensed_phagimycin_pill','pe_antibiotic',1000), @('pink_injector','pe_oxymo',4000),
    @('salve','pe_salve',5000), @('large_purple_injector','pe_immunivax',4000), @('black_injector','synaprest',4000)
)) {
    $null=$finisherStub.ModifyTag('SELECTED_CHEM_ID_TAG',[Action[TagState]]{param($t) $null=$t.Enable().SetString($row[0])})
    [ChemicalHelper]::RemoveAllLiquid($reagentBottle)
    [ChemicalHelper]::SetChemContentUL($reagentBottle,$row[1],$row[2])
    Check ([MachineChemFinisher]::CanOutput($finisherStub,$finisherSlot)) "At tier zero the real finisher accepts $($row[0])"
}

# Exercise the original game callbacks on bottles whose contents change between reaction ticks.
function New-ReactionBottle([hashtable]$contents, [int]$capacity = 20000, [double]$temperature = 20) {
    $bottle = Item 'test_reaction_bottle'
    $null = $bottle.EnableTag('LIQUID_CONTAINER_TAG')
    PutInteger $bottle 'LIQUID_CONTAINER_CAPACITY' $capacity
    foreach ($ingredient in $contents.Keys) {
        [ChemicalHelper]::SetChemContentUL($bottle, $ingredient, $contents[$ingredient])
    }
    $null = $bottle.ModifyTag('CONTAINER_TEMP_TAG', [Action[TagState]]{
        param($tag)
        $null = $tag.Enable().SetDouble($temperature)
    })
    return $bottle
}
$dragHandler = [Runtime.Serialization.FormatterServices]::GetUninitializedObject([ItemMouseDragHandler])
[ItemMouseDragHandler]::current = $dragHandler
$draggedItem = [ItemMouseDragHandler].GetField('currentItem', $inst)
function Notify-LiquidChanged($bottle) {
    # A held bottle still receives the entire water update, but doesn't need a Unity sprite redraw.
    $draggedItem.SetValue($dragHandler, $bottle)
    [WaterFeatureHelper]::OnLiquidChanged($bottle, $true)
}
function Read-PureWaterAfterPour {
    $water = New-ReactionBottle @{water = 10000}
    $portion = New-ReactionBottle @{} 5000
    Notify-LiquidChanged $water
    [WaterHelper]::TransferLiquid($water, $portion)
    Notify-LiquidChanged $portion
    $feature = [WaterFeatureHelper]::GetWaterFeature($portion)
    Check (([WaterHelper]::GetTotalVolume($portion) -eq 5000) -and
        ([WaterHelper]::GetWaterPurity($portion) -eq 10000) -and
        !($portion.state.dict.Keys -match '^PE_(PHAGIMYCIN_REMAINING|SALVE_BATCH|IMMUNIVAX_BATCH)')) 'Pure-water transfers keep their native composition and have no medicine batch state' | Out-Null
    return @($feature.GetBaseCurrentDisplay(), $feature.realCondition.identifier, $portion.unitValue, $feature.IsExposed())
}
$vanillaWaterResult = Read-PureWaterAfterPour
$liquidCallback = $mod.GetType('MedicineCraftingbyKuon.ReactionBatchContentsChanged').GetMethod('Postfix', $static)
foreach ($name in 'OnLiquidContainerPourOutOf','OnLiquidChanged') {
    Patch-SaleMethod ([WaterFeatureHelper].GetMethod($name, $static)) @{Postfixes = $liquidCallback}
}
foreach ($reaction in @{
    HandleNightmareCapExtractDegradation = 'PhagimycinReaction'
    HandleProteinPrecipitation = 'SalveReaction'
    HandleMethylolHeatReaction = 'ImmunivaxReaction'
}.GetEnumerator()) {
    $postfix = $mod.GetType("MedicineCraftingbyKuon.$($reaction.Value)").GetMethod('Postfix', $static)
    Patch-SaleMethod ([ChemicalHelper].GetMethod($reaction.Key, $static)) @{Postfixes = $postfix}
}

$antibiotic = New-ReactionBottle @{nightmare_extract = 2000; microbe = 2000} 20000 45
$pending = 'PE_PHAGIMYCIN_REMAINING_UL_V1'
$null = [ChemicalHelper]::HandleNightmareCapExtractDegradation($antibiotic)
Check ($antibiotic.GetTagReadonly($pending).GetInt() -eq 1800) 'The first antibiotic tick leaves 1.8 mL of the original reaction pending'
$half = New-ReactionBottle @{} 2000
[WaterHelper]::TransferLiquid($antibiotic, $half)
Check ($antibiotic.GetTagReadonly($pending).GetInt() -eq 900 -and !$half.IsTag($pending)) 'The first pour clamps the source remainder and does not copy its batch to the receiver'
[WaterHelper]::TransferLiquid($half, $antibiotic)
Notify-LiquidChanged $antibiotic
Check ($antibiotic.GetTagReadonly($pending).GetInt() -eq 900) 'Refilling the bottle below the start threshold does not recreate the poured-out remainder'
[ChemicalHelper]::SetChemContentUL($antibiotic, 'microbe', 0)
Notify-LiquidChanged $antibiotic
Check (!$antibiotic.state.dict.ContainsKey($pending)) 'Removing the catalyst clears the antibiotic remainder'

foreach ($case in @(
    @{ product = 'salve'; contents = @{pe_antibiotic = 1000; plant_matter = 2000}; temperature = 110; stage = 'HandleProteinPrecipitation'; tag = 'PE_SALVE_BATCH_V1' },
    @{ product = 'immunivax'; contents = @{pe_antibiotic = 1000; methylol = 1000; caffeine = 2000}; temperature = 145; stage = 'HandleMethylolHeatReaction'; tag = 'PE_IMMUNIVAX_BATCH_V1' }
)) {
    $bottle = New-ReactionBottle $case.contents 20000 $case.temperature
    $stage = [ChemicalHelper].GetMethod($case.stage, $static)
    $null = $stage.Invoke($null, @($bottle))
    Notify-LiquidChanged $bottle
    Notify-LiquidChanged $bottle
    $batch = $bottle.GetTagReadonly($case.tag)
    Check ($batch.GetInt() -eq 1000 -and $batch.GetLong() -eq 950 -and $batch.GetDouble() -eq 5) "Repeated liquid notifications preserve $($case.product) batch progress while amounts are unchanged"
    $portion = New-ReactionBottle @{} ([WaterHelper]::GetTotalVolume($bottle) / 2)
    [WaterHelper]::TransferLiquid($bottle, $portion)
    Check (!$bottle.state.dict.ContainsKey($case.tag) -and !$portion.state.dict.ContainsKey($case.tag)) "Pouring out an active $($case.product) batch clears its progress"
    $null = $stage.Invoke($null, @($bottle))
    Check ($bottle.GetTagReadonly($case.tag).GetInt() -eq 475) "The next $($case.product) tick starts with only the remaining reactants"
    foreach ($ingredient in $case.contents.Keys) {
        [ChemicalHelper]::SetChemContentUL($bottle, $ingredient, $case.contents[$ingredient])
    }
    Notify-LiquidChanged $bottle
    Check (!$bottle.state.dict.ContainsKey($case.tag)) "Refilling $($case.product) reactants clears the partially processed batch"
    $null = $stage.Invoke($null, @($bottle))
    $batch = $bottle.GetTagReadonly($case.tag)
    Check ($batch.GetInt() -eq 1000 -and $batch.GetLong() -eq 950 -and $batch.GetDouble() -eq 5) "The first $($case.product) tick after a refill uses the new batch size"
}
$patchedWaterResult = Read-PureWaterAfterPour
Check (($patchedWaterResult -join '|') -ceq ($vanillaWaterResult -join '|')) 'The medicine callbacks preserve the vanilla pure-water condition, label, price and exposure'

# Exercise the first paid batch through real package lookup and delayed loader registration.
$originalFolder=$package.FolderPath
$balanceDir=[IO.Directory]::CreateTempSubdirectory('medicine-balance-')
$balanceFile=Join-Path $balanceDir.FullName 'Balance.json'
$packages=[ModLoader].GetField('mods',$static).GetValue($null)
try {
    $package.FolderPath=$balanceDir.FullName
    $template = Item 'PE_pastel_certificate_master'
    $machine.GetField('plate',$inst).SetValue($logic,(Slot $template))
    $machine.GetField('battery',$inst).SetValue($logic,(Slot $cell))
    SetQuality 200
    foreach ($case in @(
        @{name='custom'; file='{"Certifier":{"BatchPowerKJ":20,"IrradiationUL":29,"ExtractionUL":31}}'; power=8; isotope=17; change='−41.38%'},
        @{name='missing'; file=$null; power=5; isotope=8; change='−60%'},
        @{name='invalid'; file='{"Certifier":{"BatchPowerKJ":20,"EfficiencyStep":0}}'; power=5; isotope=8; change='−60%'}
    )) {
        $entry.OnDisable()
        if ($null -eq $case.file) { [IO.File]::Delete($balanceFile) } else { [IO.File]::WriteAllText($balanceFile,$case.file) }
        $null=$packages.Remove($package)
        $entry.OnEnable()
        $packages.Add($package)
        $tray.Clear()
        $dose=Item 'black_injector'
        CallBrand 'MarkOutput' @($dose)
        $tray.Add($dose)
        PutInteger $unit ([ModuleHelper]::TOTAL_PERCENTAGE_POWER_BONUS_INT) 64
        PutInteger $cell 'power_source_item_energy' 100
        $null=$unit.ModifyTag('PE_CERTIFIER_PASTEL_UL',[Action[TagState]]{ param($t) $null=$t.Enable().SetLong(100) })
        $plan=CertPlan 1
        $setButton.Invoke($null,@($registryButton,(Tip 1 $plan),$plan))
        Check (!$registryButton.isDisabled -and $registryButton.description.Contains("本批耗电 $($case.power) kJ") -and
            (BonusRows $unit).Contains("每批认证耗电 $($case.power) kJ，每晚破解耗电 −60%，辐照每件消耗同位素 $($case.change)") -and
            (PlanFields $plan 'UnitIsotopeUL') -eq $case.isotope) "$($case.name) balance: first button and module hover quote $($case.power) kJ"
        Check ((Commit $plan) -and (Stock $unit 'pastel') -eq (100-$case.isotope) -and
            $cell.GetTagReadonly('power_source_item_energy').GetInt() -eq (100-$case.power)) "$($case.name) balance: first batch debits $($case.power) kJ and $($case.isotope) uL"
    }
    $entry.OnDisable()
    [IO.File]::WriteAllText($balanceFile,'{"Certifier":{"ExtractionUL":2147483647,"IrradiationUL":2147483647}}')
    $entry.OnEnable()
    $tray.Clear()
    foreach ($i in 1..3) {
        $dose=Item 'black_injector'
        $dose.unitCount=[int]::MaxValue
        CallBrand 'MarkOutput' @($dose)
        $tray.Add($dose)
    }
    PutInteger $unit ([ModuleHelper]::TOTAL_PERCENTAGE_POWER_BONUS_INT) 0
    PutInteger $cell 'power_source_item_energy' 100
    $machine.GetField('chip',$inst).SetValue($logic,(Slot $testChip))
    $supplies.GetMethod('SetCount',$static).Invoke($null,@($testChip,[long]5))
    $null=$unit.ModifyTag('PE_CERTIFIER_PASTEL_UL',[Action[TagState]]{param($t) $null=$t.Enable().SetLong(0L)})
    $oversize=CertPlan 3
    Check ((PlanFields $oversize 'Issue').ToString() -eq 'BatchTooLarge' -and (Tip 3 $oversize).Contains('13835058042397261827') -and
        !(Commit $oversize) -and (Stock $unit 'pastel') -eq 0 -and (ScreenReading $testChip) -eq '05' -and
        $cell.GetTagReadonly('power_source_item_energy').GetInt() -eq 100 -and
        @($tray | Where-Object { (CallBrand 'Status' @($_.PSObject.BaseObject)).ToString() -ne 'Pending' }).Count -eq 0) 'Oversized batch quotes the exact cost and leaves all doses, stock, power and registry charges intact'
    $tray[2].unitCount=1
    $null=$unit.ModifyTag('PE_CERTIFIER_PASTEL_UL',[Action[TagState]]{param($t) $null=$t.Enable().SetLong([long]::MaxValue)})
    $previousQuote=CertPlan 3
    $tray[2].unitCount=[int]::MaxValue
    Check ((PlanFields $previousQuote 'Issue').ToString() -eq 'None' -and !(Commit $previousQuote) -and
        (Stock $unit 'pastel') -eq [long]::MaxValue -and (ScreenReading $testChip) -eq '05' -and
        $cell.GetTagReadonly('power_source_item_energy').GetInt() -eq 100 -and
        @($tray | Where-Object { (CallBrand 'Status' @($_.PSObject.BaseObject)).ToString() -ne 'Pending' }).Count -eq 0) 'Commit rejects a previously payable quote if a stack grows beyond reservoir capacity'
    $tray.RemoveAt(2)
    $payable=[long](2d * [int]::MaxValue * [int]::MaxValue)
    $null=$unit.ModifyTag('PE_CERTIFIER_PASTEL_UL',[Action[TagState]]{param($t) $null=$t.Enable().SetLong($payable)})
    Check ((Commit (CertPlan 1)) -and (Stock $unit 'pastel') -eq 0) 'A payable large batch debits its exact 64-bit cost'
} finally {
    $package.FolderPath=$originalFolder
    if (!$packages.Contains($package)) { $packages.Add($package) }
    $entry.OnDisable()
    $entry.OnEnable()
    [IO.File]::Delete($balanceFile)
    $balanceDir.Delete()
}


# Nondefault factors share the same native module tags across previews, gates and commits.
$previousFactors=$factorSnapshot.GetValue($null)
try {
    $tray.Clear()
    $dose=Item 'black_injector'
    CallBrand 'MarkOutput' @($dose)
    $tray.Add($dose)
    SetPerformance 80
    SetQuality 499
    PutInteger $unit ([ModuleHelper]::TOTAL_PERCENTAGE_POWER_BONUS_INT) 20
    PutInteger $cell 'power_source_item_energy' 100
    $null=$unit.ModifyTag('PE_CERTIFIER_PASTEL_UL',[Action[TagState]]{param($t) $null=$t.Enable().SetLong(100)})
    $beforeApply=CertPlan 1
    Use-TestModuleFactors 0.5 2 0.2
    Check (!(Commit $beforeApply) -and (PlanFields (CertPlan 1) 'Count') -eq 0 -and
        (CapabilityText 499 80).Contains('还差 1% 质量') -and (CapabilityText 499 80).Contains('还差 20% 性能')) 'Changing multipliers rejects a stale certification quote and exposes the exact raw gate gaps'
    SetQuality 500
    $night=$machine.GetMethod('NightRatings',$inst).Invoke($logic,@())
    $plan=CertPlan 1
    Check ((PlanFields $night 'NightGain') -eq 90 -and (PlanFields $night 'NightPower') -eq 6 -and
        (BonusRows $unit).Contains('每晚破解进度积攒 +40 点') -and (BonusRows $unit).Contains('每批认证耗电 8 kJ，每晚破解耗电 −40%，辐照每件消耗同位素 −40%') -and
        (Commit $plan) -and (Stock $unit 'pastel') -eq 88 -and $cell.GetTagReadonly('power_source_item_energy').GetInt() -eq 92) 'Scaled certifier accepts 500% installed quality, pays 8 kJ and 12 uL, and quotes 90 nightly points'
    $nightChip=Item 'PE_network_registration_chip'
    $machine.GetField('chip',$inst).SetValue($logic,(Slot $nightChip))
    $machine.GetField('modules',$inst).SetValue($logic,$emptyBay)
    $machine.GetMethod('Night',$inst).Invoke($logic,@())
    Check ($nightChip.GetTagReadonly('PE_REGISTRATION_PROGRESS').GetInt() -eq 90 -and
        $cell.GetTagReadonly('power_source_item_energy').GetInt() -eq 86) 'The installed chip actually receives 90 points and the battery pays the quoted 6 kJ overnight'
    $tray.Clear()
    $donor=Item 'marked_tool'
    $donor.SetGameItemType([TypeHelper]::TOOL)
    $donor.EnableManufacturer('carmicheal')
    $tray.Add($donor)
    SetPerformance 99
    Check (!(HighlightAt $donor 99) -and (PlanFields (ExtractPlan) 'BelowGate') -eq 1) 'At half performance, 99% stays below the 50% extraction gate in both tray and highlight'
    SetPerformance 100
    Check ((HighlightAt $donor 100) -and (Commit (ExtractPlan))) 'At exactly 100% installed performance both the highlight and the extraction succeed'
} finally { $factorSnapshot.SetValue($null,$previousFactors) }

# The native quote and BuyItem share the discounted final amount; purchase clears just the temporary offer.
$chemistPrice = $mod.GetType('MedicineCraftingbyKuon.ChemistOfferPrice',$true)
Patch-SaleMethod ([GameItem].GetMethod('GetNegociatedValue')) @{Postfixes=$chemistPrice.GetMethod('Postfix',$static)}
$store = [PlayerStore]::Instance
$store.storeReputations = [Collections.Generic.List[StoreReputation]]::new()
$merchant = [StoreClient]::new()
$merchant.identifier = 'retired_chemist'
$holder = [Runtime.Serialization.FormatterServices]::GetUninitializedObject($clientInstanceType)
$clientInstanceType.GetField('storeClient',$inst).SetValue($holder,$merchant)
$store.currentClientInstance = $holder
$option = [Runtime.Serialization.FormatterServices]::GetUninitializedObject([EmporiumOption])
[UnityEngine.Object].GetField('m_CachedPtr',$inst).SetValue($option,[IntPtr]1)
[EmporiumOption].GetField('<Instance>k__BackingField',$static).SetValue($null,$option)
$option.moveBoughtItemsToInventory = $false
$tablet = [Runtime.Serialization.FormatterServices]::GetUninitializedObject([NegociationUIManager])
$ask = [NegociationUIManager].GetMethod('GetFinalOfferValue',$inst)
function New-ChemistOfferSample([int]$purityPercent) {
    $syringe = Item 'black_injector'
    $null = $syringe.DisableTag('IS_OWNED_TAG')
    $syringe.unitValue = 350
    $null = $syringe.EnableTag('CHEM_ITEM_TAG')
    [ChemicalHelper]::SetChemContentUL($syringe,'synaprest',40*$purityPercent)
    [ChemicalHelper]::SetChemContentUL($syringe,'starch',40*(100-$purityPercent))
    [ChemicalProductHelper]::InitChemicalProduct($syringe,'synaprest')
    $markup = [ItemFeatureList]::PremiumBuy15()
    $null = $syringe.AddItemFeature($markup)
    $other = [ItemFeature]::new('ExtraFinalModifier')
    $other.identifier = 'extra_final_modifier'
    $other.valueStage = [ItemFeature+ValueStage]::Final
    $null = $other.SetPreExposedValueMod(11)
    $null = $syringe.AddItemFeature($other)
    if ($markup.GetCurrentValueMod() -le 0) { throw 'Expected a seller markup before purchase' }
    return $syringe
}
foreach ($purityPercent in 80,99) {
    # 1.0.2 reprices items left on the counter. Compare two purchased items at the same stage.
    $control = New-ChemistOfferSample $purityPercent
    $store.playerCash = 10000
    $store.BuyItem($control)
    $syringe = New-ChemistOfferSample $purityPercent
    $normal = $syringe.GetNegociatedValue()
    $chemistPrice.GetMethod('Mark',$static).Invoke($null,@($syringe))
    $chemistPrice.GetMethod('Mark',$static).Invoke($null,@($syringe))
    $expected = [long][Math]::Round([decimal]$normal * 85 / 100,[MidpointRounding]::ToEven)
    $merchant.identifier = 'other_seller'
    Check ($syringe.GetNegociatedValue() -eq $normal) 'The offer is specific to the retired chemist'
    $merchant.identifier = 'retired_chemist'
    Check ($ask.Invoke($tablet,@($syringe)) -eq $expected) "The $purityPercent% factory syringe's actual counter price is $expected after supplier markup, another final modifier, and the visit discount (ordinary price $normal)"
    $store.playerCash = 10000
    $store.BuyItem($syringe)
    Check ($store.playerCash -eq 10000-$expected -and $syringe.GetTagReadonly('BOUGHT_PRICE_TAG').GetInt() -eq $expected -and
        $null -eq $syringe.FindItemFeatureByID('PE_CHEMIST_SYNAPREST_OFFER') -and $syringe.GetNegociatedValue() -eq $control.GetNegociatedValue()) 'Native purchase records and debits the displayed amount and removes the visit discount'
}
