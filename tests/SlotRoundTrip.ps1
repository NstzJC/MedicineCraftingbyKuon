#requires -Version 7.0
# The release drill operates on a private copy of an ES3 slot. Loaded item records
# pass through the game's DecodeNodes / EncodeNodes and serialization callbacks.
param(
    [Parameter(Mandatory)][string]$GameRoot,
    [Parameter(Mandatory)][string]$ModFolder,
    [Parameter(Mandatory)][string]$SlotCopy,
    [switch]$WithMigration,
    [ValidateSet("Historical","Current","Vanilla","Migrated")][string]$Scenario = "Historical"
)
$ErrorActionPreference = 'Stop'
$tmp=[IO.Path]::TrimEndingDirectorySeparator([IO.Path]::GetTempPath())
$private=[IO.DirectoryInfo]::new([IO.Path]::GetDirectoryName([IO.Path]::GetFullPath($SlotCopy)))
if($private.Parent.FullName -ne $tmp -or !$private.Name.StartsWith('medicine-retirement-')) {
    throw 'Use LegacySaveRetirement.ps1 to create private slot copies for this worker.'
}
. (Join-Path $PSScriptRoot 'ItemHarness.ps1') -GameRoot $GameRoot -ModFolder $ModFolder -SaveRoundTrip
$package = [LoadedMod]::new()
$package.Manifest = [ModManifest]::new()
$package.Manifest.ID = 'MedicineCraftingbyKuon'
$package.FolderPath = (Resolve-Path $ModFolder).Path
$package.Assembly = $mod
$package.IsEnabled = $true
[ModLoader].GetField('mods',$static).GetValue($null).Add($package)
$entry = [Activator]::CreateInstance($mod.GetType('MedicineCraftingbyKuon.Entry',$true))
$entry.OnEnable()
$mod.GetType('MedicineCraftingbyKuon.ChemistryRegistry').GetMethod('EnsureChemistrySynced',$static).Invoke($null,@())
$session = $mod.GetType('MedicineCraftingbyKuon.SessionItems')
$project = $session.GetMethod('ReprojectItem',$static)
$loadedDirectory=[Runtime.Serialization.FormatterServices]::GetUninitializedObject([ModItemDirectory])
$factories=[Collections.Generic.Dictionary[string,Func[GameItem]]]::new()
[ModItemDirectory].GetProperty('factoryDictionary',$inst).SetValue($loadedDirectory,$factories)
$register=[ModHook].GetField('OnModItemDirectoryInit',$static).GetValue($null)
$register.Invoke($loadedDirectory)
Check ($factories.ContainsKey('PE_immunivax') -eq $WithMigration.IsPresent) 'Release and retired directories expose the expected save reader'
$native=[Runtime.Serialization.FormatterServices]::GetUninitializedObject([MedsItemDirectory])
$meds=[Collections.Generic.Dictionary[string,Func[GameItem]]]::new()
[MedsItemDirectory].GetProperty('factoryDictionary',$inst).SetValue($native,$meds)
[MedsItemDirectory].GetMethod('InitDirectory',$inst).Invoke($native,@())
$directories=[DirectoryMaster].GetProperty('directories',$static).GetValue($null)
$directories[[GameItem]]=[Collections.Generic.List[object]]::new()
$directories[[GameItem]].Add($native)
$directories[[GameItem]].Add($loadedDirectory)
[PlayerStore]::Instance.ActivePermits=[Activator]::CreateInstance([PlayerStore].GetField('ActivePermits',$inst).FieldType)
[PlayerStore]::Instance.savedItemFeatureList=[Collections.Generic.List[ItemFeature]]::new()
[PlayerStore]::Instance.soldItemsTracker=[Collections.Generic.List[SoldItem]]::new()
[OverlayHandler]::current=[Runtime.Serialization.FormatterServices]::GetUninitializedObject([OverlayHandler])
# The finisher's tray topology is carried by the saved slot unchanged. For the
# selection-tag migration only, its headless factory needs no Unity window.
$factories['chem_finisher']=[Func[GameItem]]{ Item 'chem_finisher' }
$nodeFlags=[Reflection.BindingFlags]'Public,NonPublic,Instance'
function Read-Fields($instance, $fields) {
    foreach ($name in $fields.Keys) {
        $field=$instance.GetType().GetField($name,$nodeFlags)
        if (!$field) { $field=$instance.GetType().GetField(('<'+$name+'>k__BackingField'),$nodeFlags) }
        if ($field) {
            if ($field.FieldType -eq [ItemCondition]) {
                if ($null -ne $fields[$name]) {
                    $condition=[ItemCondition]::new()
                    Read-Fields $condition $fields[$name]
                    $field.SetValue($instance,$condition)
                }
                continue
            }
            $value=[Management.Automation.LanguagePrimitives]::ConvertTo($fields[$name],$field.FieldType)
            $field.SetValue($instance,$value)
        }
    }
}
function Read-Node($data) {
    $node=[SaveItemNode]::new()
    foreach($field in [SaveItemNode].GetFields($nodeFlags)) {
        $name=$field.Name
        if (!$data.Contains($name)) { continue }
        switch ($name) {
            { $_ -in 'childItems','childItemInventoryNode' } { continue }
            { $_ -in 'itemShape','itemModifiedShape' } {
                $shape=[GridShapeBuilder]::new()
                Read-Fields $shape $data[$name]
                $field.SetValue($node,$shape)
                continue
            }
            '_values' {
                $values=[Collections.Generic.List[TagState]]::new()
                foreach ($encoded in $data['_values']) {
                    $tag=[Runtime.Serialization.FormatterServices]::GetUninitializedObject([TagState])
                    Read-Fields $tag $encoded
                    $values.Add($tag)
                }
                $field.SetValue($node,$values)
                continue
            }
            default {
                $field.SetValue($node,[Management.Automation.LanguagePrimitives]::ConvertTo($data[$name],$field.FieldType))
            }
        }
    }
    $node.OnAfterDeserialize()
    return $node
}
function Write-Node($data, [GameItem]$item) {
    try { $encoded=[SaveManager]::EncodeNodes($item)[0] }
    catch {throw "Encode $($item.identifier) #$($item.uniqueId): $($_.Exception.InnerException)"}
    $encoded.OnBeforeSerialize()
    $data.identifier=$encoded.identifier
    $data.itemTypes=@($encoded.itemTypes)
    $data._keys=@([SaveItemNode].GetField('_keys',$inst).GetValue($encoded))
    $values=[SaveItemNode].GetField('_values',$inst).GetValue($encoded)
    $data._values=@(foreach($tag in $values) {
        $fields=[ordered]@{}
        foreach ($f in [TagState].GetFields($nodeFlags)) {$fields[$f.Name]=$f.GetValue($tag)}
        $fields
    })
    if($encoded.unitCount -ne $data.unitCount -or $encoded.uniqueId -ne $data.uniqueId -or
       $encoded.unitValue -ne $data.unitValue -or $encoded.name -cne $data.name) { throw "Saved identity, count, price or name changed on $($data.uniqueId)" }
}
function Test-RoundTrip($data) {
    $originalId=$data.identifier
    $node=Read-Node $data
    $nodes=[Collections.Generic.List[SaveItemNode]]::new()
    $nodes.Add($node)
    try { $item=[SaveManager]::DecodeNodes($nodes) }
    catch { throw "Decode $originalId #$($data.uniqueId): $($_.Exception.InnerException)" }
    if($loadedFeatures.ContainsKey($item.uniqueId)) {
        foreach($row in $loadedFeatures[$item.uniqueId]) {
            $feature=[ItemFeature]::new([string]$row.category)
            Read-Fields $feature $row
            $item.RemoveFeatureByCategory($row.category)
            $item.itemFeatures.Add($feature)
        }
    }
    [void]$project.Invoke($null,@($item))
    [void]$project.Invoke($null,@($item))
    if($originalId -ceq 'PE_immunivax' -and $item.identifier -cne 'large_purple_injector') { throw 'Historical SKU was not normalized' }
    if ($loadedFeatures.ContainsKey($item.uniqueId)) {
        foreach ($row in $loadedFeatures[$item.uniqueId]) {
            if ($row.category -in 'CATEGORY_CHEMICAL_PURITY','PE_PHARMA_BRAND_AUTHENTICITY') {
                $live=$item.FindItemFeatureByCategory($row.category)
                if ($row.isFeatureExposed -and !$live.IsExposed()) {throw "Lost an exposed saved label on #$($item.uniqueId)"}
                if ($row.category -ceq 'CATEGORY_CHEMICAL_PURITY' -and
                    $row.fakeCondition.identifier -cne $row.realCondition.identifier -and
                    $row.fakeCondition.identifier -cne $live.fakeCondition.identifier) {throw "Lost printed purity on #$($item.uniqueId)"}
                [void]$allFeatures.Remove($row)
            }
        }
    }
    Add-Features $item
    $null=Write-Node $data $item
    if ($Scenario -eq 'Vanilla' -and $data.uniqueId -eq 2100000001) {
        Check ([ChemicalProductHelper]::GetPurity($item) -eq 70 -and $item.GetTagReadonly('CURRENT_PART_PE_OXYMO').GetInt() -eq 2800) 'The clean retail pink injector gains 2800 uL Oxymo at 70% purity' | Out-Host
    }
    return $item
}

# A whole slot can contain third-party ES3 dictionaries with numeric unquoted
# keys. Parse just the two arrays the game owns and the quoted Unity inventory
# fields. No external mod payload is deserialized or regenerated.
function Feature-Fields($instance) {
    $data=[ordered]@{}
    foreach ($f in $instance.GetType().GetFields($inst)) {
        $name=$f.Name -replace '^<(.+)>k__BackingField$','$1'
        $value=$f.GetValue($instance)
        if ($value -is [ItemCondition]) {$value=Feature-Fields $value}
        if ($value -is [Enum]) {$value=[int]$value}
        $data[$name]=$value
    }
    return $data
}
function Add-Features([GameItem]$item) {
    foreach ($f in $item.itemFeatures) {
        if ($f.category -in 'CATEGORY_CHEMICAL_PURITY','PE_PHARMA_BRAND_AUTHENTICITY') {
            $row=Feature-Fields $f
            $allFeatures.Add($row)
        }
    }
}
function Slot-Array([string]$text,[string]$key) {
    $start=[regex]::Match($text,('"'+$key+'"\s*:\s*(?=\[)'))
    if (!$start.Success) { throw "Missing slot field $key" }
    $pos=$start.Index+$start.Length; $depth=0; $quoted=$false
    for ($end=$pos; $end -lt $text.Length; $end++) {
        $c=$text[$end]
        if ($quoted -and $c -eq '\') { $end++; continue }
        if ($c -eq '"') { $quoted=!$quoted; continue }
        if (!$quoted) {
            if ($c -eq '[') { $depth++ }
            if ($c -eq ']') { $depth--; if (!$depth) {break} }
        }
    }
    $body=$text.Substring($pos,$end-$pos+1)
    return [pscustomobject]@{Body=$body;Start=$pos;Rows=(ConvertFrom-Json -InputObject ($body -replace '\\(?=[“”‘’])','') -AsHashtable -NoEnumerate)}
}
function Update-Array([string]$text,[string]$name,[object[]]$rows) {
    $old=Slot-Array $text $name
    $encoded=ConvertTo-Json -InputObject $rows -Depth 40 -Compress
    return $text.Remove($old.Start,$old.Body.Length).Insert($old.Start,$encoded)
}
function Fields($instance) {
    $values=[ordered]@{}
    foreach ($field in $instance.GetType().GetFields($nodeFlags)) {
        $value=$field.GetValue($instance)
        if($field.FieldType -eq [byte[]]) { $value=[int[]]$value }
        $values[$field.Name]=$value
    }
    return $values
}
function Fresh-Node([GameItem]$item) {
    $node=[SaveManager]::EncodeNodes($item)[0]
    $node.OnBeforeSerialize()
    $map=Fields $node
    $map.Remove('tempLink'); $map.Remove('itemState')
    $map.itemShape=Fields $node.itemShape
    $map.itemModifiedShape=Fields $node.itemModifiedShape
    $map._values=@(foreach($tag in $map._values){Fields $tag})
    return $map
}
function Add-Node($inventory,$parent,$node) {
    $next=1+($inventory.saveItems.uuid | Measure-Object -Maximum).Maximum
    $node.uuid=[long]$next
    $parent.childItems=@($parent.childItems)+@($node.uuid)
    $parent.childItemInventoryNode=@($parent.childItemInventoryNode)+@(1)
    $inventory.saveItems=@($inventory.saveItems)+@($node)
}
function Inventory([string]$id) {
    $bag=Item $id
    $bag.name=$id
    return [ordered]@{saveItems=@((Fresh-Node $bag))}
}
$mark=$mod.GetType('MedicineCraftingbyKuon.FinisherOutputMarking').GetMethod('Postfix',$static)
if($Scenario -in 'Vanilla','Current') {
    # Both seed inventories are produced by the installed game's actual factories and
    # serializer. The scene, guides, contacts and unrelated progression are not needed.
    $seed=[ordered]@{soldItemsTracker=@();savedItemFeatureList=@();modData=@{}}
    foreach($pair in @(@('mainInvJSON','save_bag'),@('backInvJSON','back_inv_save_bag'),@('soldInvJSON','save_bag'),@('hirelingInvJSON','save_bag'))) {
        $inventory=Inventory $pair[1]
        if($pair[0] -ceq 'mainInvJSON') {
            foreach($sku in 'pink_injector','large_purple_injector') {
                $stock=[DirectoryMaster]::Item($sku,$true)
                $stock.uniqueId=if($sku -ceq 'pink_injector'){2100000001}else{2100000002}
                if($Scenario -eq 'Vanilla') {
                    Check (!$stock.IsTag('CHEMICAL_PRODUCT_TAG') -and $stock.GetTagReadonly('CURRENT_PART_DREAM_CAP_EXTRACT').GetInt() -eq 0) "Stock $sku comes from the unmodified native factory"
                } else {
                    $project.Invoke($null,@($stock))
                    if($sku -ceq 'large_purple_injector') { $mark.Invoke($null,@($stock)) }
                }
                Add-Node $inventory $inventory.saveItems[0] (Fresh-Node $stock)
            }
        }
        $seed[$pair[0]]=ConvertTo-Json -InputObject $inventory -Depth 40 -Compress
    }
    $raw=ConvertTo-Json -InputObject @{playerStore=@{__type='PlayerStore,Assembly-CSharp';value=$seed}} -Depth 40 -Compress
} else { $raw=[IO.File]::ReadAllText($SlotCopy) }
$pattern=[regex]::new('"(?<field>\w+InvJSON)"\s*:\s*"(?<body>(?:\\.|[^"\\])*)"', [Text.RegularExpressions.RegexOptions]::Singleline)
$inventories=[ordered]@{}
foreach ($match in $pattern.Matches($raw)) {
    $json=ConvertFrom-Json -InputObject ('"' + ($match.Groups['body'].Value -replace '\\(?=[“”‘’])','') + '"')
    $inventories[$match.Groups['field'].Value]=ConvertFrom-Json -InputObject ($json -replace '\\(?=[“”‘’])','') -AsHashtable
}
if (!$inventories.Contains('mainInvJSON')) {throw 'No native main inventory in supplied ES3 slot'}
$tracker=[Collections.Generic.List[object]]::new()
foreach ($row in (Slot-Array $raw 'soldItemsTracker').Rows) {
    $sale=[SoldItem]::new()
    Read-Fields $sale $row
    [PlayerStore]::Instance.soldItemsTracker.Add($sale); $tracker.Add($row)
}
$loadedFeatures=[Collections.Generic.Dictionary[int,Collections.Generic.List[object]]]::new()
$allFeatures=[Collections.Generic.List[object]]::new()
foreach($row in (Slot-Array $raw 'savedItemFeatureList').Rows) {
    $allFeatures.Add($row)
    $uid=[int]$row.parentItemUniqueId
    if(!$loadedFeatures.ContainsKey($uid)) { $loadedFeatures[$uid]=[Collections.Generic.List[object]]::new() }
    $loadedFeatures[$uid].Add($row)
}
if($Scenario -eq 'Historical') {
    # The backed-up shop has no sold or hireling legacy injector. Add explicit witnesses
    # to this private copy, including a selected finisher and a medicine inside a box.
    $template=$inventories['mainInvJSON'].saveItems | Where-Object identifier -ceq 'PE_immunivax' | Select-Object -First 1
    if(!$template) {throw 'Select a released historical slot containing crafted Immunivax'}
    $testNumber=2100000100
    foreach ($field in 'backInvJSON','hirelingInvJSON','soldInvJSON','mainInvJSON') {
        $inventory=$inventories[$field]
        $parent=$inventory.saveItems[0]
        $node=($template | ConvertTo-Json -Depth 30 -Compress) | ConvertFrom-Json -AsHashtable
        $node.uniqueId=++$testNumber
        $node.name='迁移演练 '+$field
        if ($field -ceq 'mainInvJSON') {
            $box=Fresh-Node (Item 'save_bag')
            $box.uniqueId=2100000105
            Add-Node $inventory $parent $box
            $parent=$box
        }
        if($field -ceq 'soldInvJSON') {
            $testGrade=[ItemFeature]::new('CATEGORY_CHEMICAL_PURITY')
            $testGrade.identifier='chemical_purity'
            $testGrade.parentItemUniqueId=$node.uniqueId
            $testGrade.SetConditions([ItemConditionList]::CreateJunkGrade(),[ItemConditionList]::CreateLabPure())
            $testGrade.SetExposed($true)
            $row=Feature-Fields $testGrade
            $allFeatures.Add($row)
            $loadedFeatures[[int]$node.uniqueId]=[Collections.Generic.List[object]]::new()
            $loadedFeatures[[int]$node.uniqueId].Add($row)
        }
        Add-Node $inventory $parent $node
        if ($field -ceq 'soldInvJSON') {
            $record=[SoldItem]::new(); $record.itemId='PE_immunivax'; $record.itemUniqueId=$node.uniqueId
            $record.itemName=$node.name; $record.soldPrice=137
            [PlayerStore]::Instance.soldItemsTracker.Add($record);$tracker.Add((Fields $record))
        }
    }
    $machine=Item 'chem_finisher'
    $machine.uniqueId=2100000110
    $null=$machine.ModifyTag('SELECTED_CHEM_ID_TAG',[Action[TagState]]{param($t) $null=$t.Enable().SetString('PE_immunivax')})
    Add-Node $inventories['mainInvJSON'] $inventories['mainInvJSON'].saveItems[0] (Fresh-Node $machine)
    $witness = [DirectoryMaster]::Item('black_injector',$true)
    $witness.uniqueId = 2100000307
    [ContrabandHelper]::InitContrabandItem($witness,1)
    CallBrand 'MarkOutput' @($witness)
    Check ($witness.IsTag('PE_PHARMA_CONTRABAND_PROJECTION_V1') -and
        [ContrabandHelper]::GetContrabandLevelInInt($witness) -eq 3) 'Historical copy contains a pending dose over an independent low restriction'
    Add-Node $inventories['mainInvJSON'] $inventories['mainInvJSON'].saveItems[0] (Fresh-Node $witness)
}
$updated=@{}
$counts=@{}
$legacyCount=0
$managedIds='PE_immunivax','large_purple_injector','black_injector','pink_injector','phagimycin_pill','unlicensed_phagimycin_pill','salve','chem_finisher'
$lastDose=$null
foreach($field in $inventories.Keys) {
    $inventory=$inventories[$field]
    $changed=0
    foreach($data in $inventory.saveItems) {
        if($data.identifier -cnotin $managedIds) {continue}
        if($data.identifier -ceq 'PE_immunivax') {
            if(!$WithMigration) {throw "Current slot still requires the removed reader in $field"}
            $legacyCount++
        }
        $dose=Test-RoundTrip $data
        if ($Scenario -eq 'Migrated' -and $data.uniqueId -eq 2100000307) {
            Check ($dose.IsTag('PE_PHARMA_CONTRABAND_PROJECTION_V1') -and
                [ContrabandHelper]::GetContrabandLevelInInt($dose) -eq 3) 'Second process restores pending ownership from the private ES3 slot'
            CallBrand 'Stamp' @($dose,'pastel',$true,$true)
            Check (!$dose.IsTag('PE_PHARMA_CONTRABAND_PROJECTION_V1') -and
                [ContrabandHelper]::GetContrabandLevelInInt($dose) -eq 1) 'Certification after ES3 reload restores the independent low restriction'
        }
        if($dose.identifier -ceq 'large_purple_injector') {$lastDose=$dose}
        if($data.uniqueId -eq 2100000110 -and $dose.GetTagReadonly('SELECTED_CHEM_ID_TAG').GetString() -cne 'large_purple_injector') {throw 'Finisher retained its retired selection'}
        $changed++
    }
    if($changed) { $updated[$field]=$true }
    $counts[$field]=$changed
}
if($Scenario -in 'Historical','Migrated') {
    $sale=[PlayerStore]::Instance.soldItemsTracker | Where-Object itemUniqueId -eq 2100000103
    Check ($sale.itemId -ceq 'large_purple_injector' -and $sale.soldPrice -eq 137) 'The historical sale still points to the same physical dose and price'
    $visible=$allFeatures | Where-Object { $_.parentItemUniqueId -eq 2100000103 -and $_.category -ceq 'CATEGORY_CHEMICAL_PURITY' }
    Check ($visible.isFeatureExposed -and $visible.fakeCondition.identifier -ceq 'junk_grade') 'A revealed counterfeit purity label survives the save, reload and regrade'
    $nested=$inventories['mainInvJSON'].saveItems | Where-Object uniqueId -eq 2100000104
    $box=$inventories['mainInvJSON'].saveItems | Where-Object uniqueId -eq 2100000105
    Check ($nested.identifier -ceq 'large_purple_injector' -and $box.childItems -contains $nested.uuid) 'The migrated injector stays in its original nested slot'
}
for($i=0;$i -lt $tracker.Count;$i++){ $tracker[$i].itemId=[PlayerStore]::Instance.soldItemsTracker[$i].itemId }
# Perform one finisher batch, one sale, and one night cycle, then actually serialize
# the resulting new stock and sale. The next process verifies those saved values.
if($Scenario -eq 'Migrated') {
    $prior=$inventories['soldInvJSON'].saveItems | Where-Object uniqueId -eq 2100000200
    $balance=$inventories['mainInvJSON'].saveItems | Where-Object uniqueId -eq 2100000201
    $sold=[PlayerStore]::Instance.soldItemsTracker | Where-Object itemUniqueId -eq 2100000200
    Check ($prior.identifier -ceq 'large_purple_injector' -and $sold.soldPrice -eq 160 -and
        $balance._values[[array]::IndexOf($balance._keys,'PE_REGISTRATION_CHARGES')].valueLong -eq 1) 'Second release restores the prior production, sale and charged chip'
}
$testId=if ($Scenario -eq 'Migrated') {2100000203} else {2100000200}
$original=[MachineChemFinisher].GetMethod('IntroduceImpurity',$static)
$hooks=[HarmonyLib.PatchInfo]::new()
[void]$hooks.GetType().GetMethod('AddPostfixes',$inst).Invoke($hooks,@('save-retirement-drill',[HarmonyLib.HarmonyMethod[]]@([HarmonyLib.HarmonyMethod]::new($mark))))
[void][HarmonyLib.Harmony].Assembly.GetType('HarmonyLib.PatchFunctions').GetMethod('UpdateWrapper',$static).Invoke($null,@($original,$hooks))
$nativeVariant=[DirectoryMaster]::Item('large_purple_injector',$true)
CallBrand 'Factory' @($nativeVariant)
$null=$nativeVariant.EnableTag('ISSUE_SERIAL')
$null=$nativeVariant.ModifyTag('INJECTOR_SERIAL',[Action[TagState]]{param($tag) $null=$tag.Enable().SetString([InsInjectorHelper]::RECALLED_PREFIX[0].ToString()+'1234')})
Check ((CallBrand 'CanExtract' @($nativeVariant))) 'Recalled-only serial from the native stock remains factory medicine'
[InsInjectorHelper]::SetCounterfeit($nativeVariant)
$counterfeit=$mod.GetType('MedicineCraftingbyKuon.CounterfeitImmunivaxOrigin').GetMethod('Postfix',$static)
[void]$counterfeit.Invoke($null,@($nativeVariant))
Check (!(CallBrand 'CanExtract' @($nativeVariant)) -and (CallBrand 'Source' @($nativeVariant)) -ceq 'unlicensed') 'Native SetCounterfeit variant is never an isotope donor'
$target=Item 'chem_finisher'
$null=$target.ModifyTag('SELECTED_CHEM_ID_TAG',[Action[TagState]]{param($t) $null=$t.Enable().SetString('large_purple_injector')})
$bottle=Item 'mini_bottle'
$null=$bottle.EnableTag('LIQUID_CONTAINER_TAG')
$null=$bottle.ModifyTag('LIQUID_CONTAINER_CAPACITY',[Action[TagState]]{param($t) $null=$t.Enable().SetInt(4000)})
[ChemicalHelper]::SetChemContentUL($bottle,'pe_immunivax',3800)
[ChemicalHelper]::SetChemContentUL($bottle,'starch',200)
Check ([WaterHelper]::GetTotalVolume($bottle) -eq 4000) 'Finisher source bottle starts with the complete 4000 uL dose'
$inputSlot=[Runtime.Serialization.FormatterServices]::GetUninitializedObject([GameSlotInventory])
[GameSlotInventory].GetField('currentItem',$inst).SetValue($inputSlot,$bottle)
[UISettings]::current=[Runtime.Serialization.FormatterServices]::GetUninitializedObject([UISettings])
[UISettings]::current.gridSize=16
$output=[Runtime.Serialization.FormatterServices]::GetUninitializedObject([GameGridInventory])
$resultItems=[Collections.Generic.List[GameItem]]::new()
[GameGridInventory].GetField('items',$inst).SetValue($output,$resultItems)
[GameGridInventory].GetField('<inventoryShape>k__BackingField',$inst).SetValue($output,[GridShapeBuilder]::new().SetDataFill(8,6,0).SetDataOutside(1).Build())
$actionContext=[MachineChemFinisher].GetNestedType('<>c__DisplayClass1_0',$inst)
$button=[Activator]::CreateInstance($actionContext)
$actionContext.GetField('machine',$inst).SetValue($button,$target)
$actionContext.GetField('containerSlot',$inst).SetValue($button,$inputSlot)
$actionContext.GetField('outputGrid',$inst).SetValue($button,$output)
$achievements=[Runtime.Serialization.FormatterServices]::GetUninitializedObject([AchievementTracker])
[AchievementTracker].GetField('<Instance>k__BackingField',$static).SetValue($null,$achievements)
try {[void]$actionContext.GetMethod('<ChemFinisher>b__4',$inst).Invoke($button,@())}
catch {throw "Native finisher action: $($_.Exception.InnerException)"}
if ($resultItems.Count -ne 1 -or [WaterHelper]::GetTotalVolume($bottle) -ne 0) {throw 'Finisher did not transfer one full dose to the output tray'}
$made=$resultItems[0]
$made.uniqueId=$testId
Check ((CallBrand 'Status' @($made)).ToString() -ceq 'Pending' -and !(CallBrand 'CanExtract' @($made))) 'A formed dose is self-made on the native SKU'
CallBrand 'Stamp' @($made,'carmicheal',$true,$true)
$buyer=[StoreClient]::new(); $buyer.clientIntent='BUY';$buyer.identifier='test_buyer'
$buyer.clientBuyingIdList.Add('large_purple_injector')
Check ($buyer.IsClientBuyingThisItem($made) -and [ChemicalProductHelper]::GetPurity($made) -ge 80) 'A native order accepts the actual dose after finisher impurity'
$shop=[Runtime.Serialization.FormatterServices]::GetUninitializedObject([EmporiumEntry])
[UnityEngine.Object].GetField('m_CachedPtr',$inst).SetValue($shop,[IntPtr]1)
$soldBag=[Runtime.Serialization.FormatterServices]::GetUninitializedObject([GameGridInventory])
$soldChildren=[Collections.Generic.List[GameItem]]::new()
[GameGridInventory].GetField('items',$inst).SetValue($soldBag,$soldChildren)
[EmporiumEntry].GetField('<soldElement>k__BackingField',$inst).SetValue($shop,$soldBag)
[EmporiumEntry].GetField('<Instance>k__BackingField',$static).SetValue($null,$shop)
# The sale button placed this item on the sold grid. TrackItem records its real
# buyer/price/identity and recognizes the already attached item there.
$soldChildren.Add($made)
[GameItem].GetProperty('parentInventory',$inst).SetValue($made,$soldBag)
try {[SoldItem]::TrackItem($made,$buyer,160)}
catch {throw "Native sale: $($_.Exception.InnerException)"}
$soldRecord=[PlayerStore]::Instance.soldItemsTracker | Select-Object -Last 1
Check ($soldRecord.itemUniqueId -eq $made.uniqueId -and [object]::ReferenceEquals($made,$soldRecord.GetGameItem())) 'Native sale tracking resolves the same injector in the sold bag'
$tracker.Add((Fields $soldRecord))
Add-Features $made
Add-Node $inventories['soldInvJSON'] $inventories['soldInvJSON'].saveItems[0] (Fresh-Node $made)
$chip=Item 'PE_network_registration_chip';$chip.uniqueId=$testId+1
$cell=Item 'battery';$cell.uniqueId=$testId+2
$null=$cell.EnableTag('power_source_item')
$null=$cell.ModifyTag('power_source_item_energy',[Action[TagState]]{param($t) $null=$t.Enable().SetInt(15)})
$machine=Item 'PE_pharma_certifier_2026_11_07'
$null=$machine.ModifyTag([ModuleHelper]::TOTAL_PERCENTAGE_PERFORMANCE_BONUS_INT,[Action[TagState]]{param($t) $null=$t.Enable().SetInt(50)})
$type=$mod.GetType('MedicineCraftingbyKuon.CertificateMachine')
$controller=[Runtime.Serialization.FormatterServices]::GetUninitializedObject($type)
$type.GetField('machine',$inst).SetValue($controller,$machine)
$modules=[Runtime.Serialization.FormatterServices]::GetUninitializedObject([GameGridInventory])
[GameGridInventory].GetField('items',$inst).SetValue($modules,[Collections.Generic.List[GameItem]]::new())
$type.GetField('modules',$inst).SetValue($controller,$modules)
foreach($slotData in @(@('chip',$chip),@('battery',$cell))) {
    $socket=[Runtime.Serialization.FormatterServices]::GetUninitializedObject([GameSlotInventory])
    [GameSlotInventory].GetField('currentItem',$inst).SetValue($socket,$slotData[1])
    $type.GetField($slotData[0],$inst).SetValue($controller,$socket)
}
try { [void]$type.GetMethod('Night',$inst).Invoke($controller,@()) }
catch { throw "Night cycle: $($_.Exception.InnerException)" }
Check ($chip.GetTagReadonly('PE_REGISTRATION_CHARGES').GetLong() -eq 1 -and
    $cell.GetTagReadonly('power_source_item_energy').GetInt() -eq 5) 'Actual +50% certifier night cycle grants one charge and consumes 10 kJ'
Add-Node $inventories['mainInvJSON'] $inventories['mainInvJSON'].saveItems[0] (Fresh-Node $chip)
Add-Node $inventories['mainInvJSON'] $inventories['mainInvJSON'].saveItems[0] (Fresh-Node $cell)
$updated['soldInvJSON']=$true;$updated['mainInvJSON']=$true
$revision=Get-Content -Raw -Encoding utf8 -LiteralPath (Join-Path $PSScriptRoot 'fixtures/Balance.Revision18.json') | ConvertFrom-Json -AsHashtable
$legacyDose=$revision.Recipes | Where-Object Id -ceq 'PE_immunivax'
$legacyDose.Volume=4200
$settings=$mod.GetType('MedicineCraftingbyKuon.Settings')
$tuning=$settings.GetMethod('Read',$static).Invoke($null,@([string](ConvertTo-Json $revision -Depth 20 -Compress)))
$drugs=$tuning.GetType().GetField('Drugs',$inst).GetValue($tuning)
$numbers=$drugs[[Enum]::Parse($mod.GetType('MedicineCraftingbyKuon.Drug'),'Immunivax')]
Check ($numbers.GetType().GetField('DoseUL',$inst).GetValue($numbers) -eq 4200) 'Revision 18 hand tuning is independent of the legacy save reader'
$plate=Item 'external_retirement_plate'
$null=$plate.EnableTag('PE_PHARMA_CERTIFICATE_TEMPLATE')
CallItemAdapter 'Set' @($plate,'manufacturer','independent_company')
$plate.ValidateShapeState()
$issuer=$mod.GetType('MedicineCraftingbyKuon.CompanyPlates').GetMethod('Company',$static).Invoke($null,@($plate))
$key=$mod.GetType('MedicineCraftingbyKuon.MedicineCatalog').GetMethod('StockKey',$static).Invoke($null,@($issuer))
Check ($issuer -ceq 'independent_company' -and $key -ceq 'PE_CERTIFIER_ISSUER_UL_independent_company') 'External plate and issuer stock remain available with either package'
$raw=Update-Array $raw 'soldItemsTracker' $tracker.ToArray()
$raw=Update-Array $raw 'savedItemFeatureList' $allFeatures.ToArray()
$raw=$pattern.Replace($raw,[Text.RegularExpressions.MatchEvaluator]{
    param($m)
    $fieldName=$m.Groups['field'].Value
    if(!$updated.ContainsKey($fieldName)) {return $m.Value}
    $json=ConvertTo-Json -InputObject $inventories[$fieldName] -Depth 80 -Compress
    return '"' + $fieldName + '":' + (ConvertTo-Json -InputObject $json -Compress)
})
[IO.File]::WriteAllText($SlotCopy,$raw,[Text.UTF8Encoding]::new($false))
Write-Output ("OK  ES3 inventory round trip. Legacy IDs: $legacyCount. Nodes by inventory: " +
    (($counts.GetEnumerator() | Sort-Object Name | ForEach-Object { $_.Name+'='+$_.Value }) -join ', '))
