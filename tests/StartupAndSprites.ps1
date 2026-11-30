#requires -Version 7.0
# Run in a fresh pwsh process. All simulated game state lives in that process.
param([string]$ModFolder, [string]$GameRoot = $env:PROBABLY_STOLEN_DIR)
$ErrorActionPreference = 'Stop'
if (!$GameRoot) { throw 'Set PROBABLY_STOLEN_DIR or pass -GameRoot with the game installation directory.' }
$gameRoot = (Resolve-Path -LiteralPath $GameRoot).Path
if (!$ModFolder) { $ModFolder = Join-Path $PSScriptRoot '../src/bin/MedicineCraftingbyKuon' }
$ModFolder = (Resolve-Path $ModFolder).Path
$null = [Reflection.Assembly]::LoadFrom((Join-Path $gameRoot 'Probably Stolen_Data/Managed/0Harmony.dll'))
foreach ($dependency in 'UnityEngine.CoreModule','Unity.ResourceManager','Unity.Localization') {
    $null = [Reflection.Assembly]::LoadFrom((Join-Path $gameRoot "Probably Stolen_Data/Managed/$dependency.dll"))
}
$game = [Reflection.Assembly]::LoadFrom((Join-Path $gameRoot 'Probably Stolen_Data/Managed/Assembly-CSharp.dll'))
$mod = [Reflection.Assembly]::LoadFrom((Join-Path $ModFolder 'MedicineCraftingbyKuon.dll'))
$static = [Reflection.BindingFlags]'Static,NonPublic,Public'
$entry = [Activator]::CreateInstance($mod.GetType('MedicineCraftingbyKuon.Entry', $true))
function Check([bool]$condition, [string]$message) {
    if (!$condition) { throw $message }
    Write-Output "OK  $message"
}
function Hook([string]$name) {
    $game.GetType('ModHook').GetField($name, $static).GetValue($null)
}

Check (![PlayerStore]::HasInstance) 'Cold start has no store'
$package = [LoadedMod]::new()
$package.Manifest = [ModManifest]::new()
$package.Manifest.ID = 'MedicineCraftingbyKuon'
$package.FolderPath = (Resolve-Path $ModFolder).Path
$package.Assembly = $mod
$package.IsEnabled = $true
[ModLoader].GetField('mods',$static).GetValue($null).Add($package)
$entry.OnEnable()
Check (![PlayerStore]::HasInstance) 'Enabling the mod does not create a store'
foreach ($name in 'OnModItemDirectoryInit','OnModAssetsLoaded','OnGameLoadedInit','OnDifficultyApplied','OnNewGameStarted','OnPaperOpened') {
    Check ($null -ne (Hook $name)) "Subscribed to $name"
}
Check ((Hook 'OnPlaceInventorInventoryItemEarly').Method.Name -ceq 'PlaceMachines' -and
    (Hook 'OnPlaceInventorInventoryItemLate').Method.Name -ceq 'PlaceStock') 'Both machines get early stock slots and supplies use the late hook'
$onLoad = Hook 'OnGameLoadedInit'
$onLoad.Invoke()
Check (![PlayerStore]::HasInstance) 'Upgrade registration waits for a store'

$store = [Runtime.Serialization.FormatterServices]::GetUninitializedObject([PlayerStore])
$store.networkUpgrade = [System.Collections.Generic.Dictionary[string,NetworkUpgrade]]::new()
[PlayerStore].GetField('instance',$static).SetValue($null,$store)
$onLoad.Invoke()
$ids = 'PE_RETIRED_CHEMIST_II','PE_RETIRED_CHEMIST_III','PE_RETIRED_CHEMIST_IV'
foreach ($id in $ids) { Check ($store.networkUpgrade.ContainsKey($id)) "Registered $id" }
$tier = $store.networkUpgrade[$ids[0]]
$onLoad.Invoke()
Check ([object]::ReferenceEquals($tier,$store.networkUpgrade[$ids[0]])) 'Repeated load preserves the runtime upgrade'

$id = 'MedicineCraftingbyKuon'
[xml]$manifest = Get-Content -LiteralPath (Join-Path $ModFolder 'manifest.xml') -Raw
Check ($manifest.Mod.ID -ceq $id -and $manifest.Mod.Assemblies.Assembly -ceq "$id.dll" -and
    $entry.GetType().Namespace -ceq $id -and $entry.GetType().GetField('Id').GetRawConstantValue() -ceq $id -and
    $mod.GetName().Name -ceq $id) 'Manifest, entry, namespace and DLL use the same ID'
$store.modData = [System.Collections.Generic.Dictionary[string,string]]::new()
$progress = $mod.GetType("$id.Progress", $true)
$saves = $mod.GetType("$id.SupplySave", $true)
$upgrades = $mod.GetType("$id.ChemistUpgrades", $true)
$counterAdapter = $mod.GetType("$id.SupplyCounterAdapter", $true)
$read = $saves.GetMethod('Read', $static)
$save = $saves.GetMethod('Save', $static)
$state = $read.Invoke($null, $null)
Check ($store.modData.Count -eq 0 -and $null -ne $state) 'An empty slot starts without writing progress'
$state.CertifierSale.Day = 7
$state.CertifierSale.Placed = $true
$save.Invoke($null,@($state))
$savedKey = "${id}:chemist_progress_2026_11_06"
Check ($store.modData.Count -eq 1 -and $read.Invoke($null,$null).CertifierSale.Placed -and $read.Invoke($null,$null).CertifierSale.Day -eq 7) 'The daily certifier stock receipt survives saving'
$old = $store.modData[$savedKey] | ConvertFrom-Json -AsHashtable
$old.Remove('CertificationGuideDelivered')
$old.BooksDelivered = @($false,$false,$true,$true,$false)
$old.BooksUnlocked = @($false,$false,$true,$true,$false)
$store.modData[$savedKey] = $old | ConvertTo-Json -Depth 8
$restored = $read.Invoke($null,$null)
Check ($null -ne $restored -and !$restored.CertificationGuideDelivered) 'A save that predates the guide can still receive its first copy'
$restored.CertificationGuideDelivered = $true
$save.Invoke($null,@($restored))
Check ($read.Invoke($null,$null).CertificationGuideDelivered -and $store.modData[$savedKey] -notmatch 'BooksUnlocked|BooksDelivered') 'Only one guide delivery receipt is kept'
$store.networkUpgrade['RETIRED_CHEMIST'] = [Runtime.Serialization.FormatterServices]::GetUninitializedObject([NetworkUpgrade])
$store.networkUpgrade['RETIRED_CHEMIST'].state = 2
$store.networkUpgrade[$ids[0]].state = 2
$unlock = $upgrades.GetMethod('IsRecipeUnlocked', $static)
$store.networkUpgrade['RETIRED_CHEMIST'].state = 0
foreach ($product in 'unlicensed_phagimycin_pill','pink_injector','salve','large_purple_injector','black_injector') {
    Check ($unlock.Invoke($null,@($product)) -and $null -eq $entry.GetType().GetMethod('LockedReason').Invoke($null,@($product))) "A new shop can form $product before the chemist referral"
}
Check (!$unlock.Invoke($null,@('phagimycin_pill'))) 'Licensed pills still require certification'
$store.networkUpgrade['RETIRED_CHEMIST'].state = 2
$store.networkUpgrade[$ids[1]].state = 2
$store.networkUpgrade[$ids[2]].state = 2
$tierNumber = $upgrades.GetProperty('Tier',$static)
$store.networkUpgrade[$ids[0]].state = 0
Check ($tierNumber.GetValue($null) -eq 1) 'A save with levels III and IV but no level II only grants level I'
$store.networkUpgrade[$ids[0]].state = 2
$store.networkUpgrade['RETIRED_CHEMIST'].state = 0
Check ($tierNumber.GetValue($null) -eq 0) 'Extra upgrades require the native chemist referral'
$store.networkUpgrade['RETIRED_CHEMIST'].state = 2
$visits = $counterAdapter.GetProperty('VisitCount',$static)
Check ($visits.GetValue($null) -eq 0) 'Old stores without a client tracker begin at visit zero'
$manager = [Runtime.Serialization.FormatterServices]::GetUninitializedObject([StoreClientManager])
$manager.permanentClientTracker = [Collections.Generic.Dictionary[string,int]]::new()
$store.storeClientManager = $manager
Check ($visits.GetValue($null) -eq 0) 'An existing tracker with no chemist entry begins at visit zero'
$manager.permanentClientTracker['retired_chemist'] = 3
Check ($visits.GetValue($null) -eq 3) 'The persisted chemist visit count is read from the current store'
$store.storeClientManager = $null

$defs = $mod.GetType("$id.ChemistChannelDefinitions").GetMethod('Postfix',$static)
$foreign = [Runtime.Serialization.FormatterServices]::GetUninitializedObject([NetworkUpgrade])
$foreign.id = 'unrelated'; $foreign.subtitle = 'Custom group'
$store.networkUpgrade[$foreign.id] = $foreign
$tier.subtitle = 'Old group'
$defs.Invoke($null,@($store.networkUpgrade))
$channelGroup = $tier.subtitle
Check ($channelGroup -ceq "$id.Chemist" -and $foreign.subtitle -ceq 'Custom group') 'Definition creation groups only the chemist upgrades'
$tier.subtitle = 'Old group'
$progress.GetMethod('Loaded',$static).Invoke($null,@())
Check ($tier.subtitle -ceq $channelGroup -and $foreign.subtitle -ceq 'Custom group') 'Loading applies the same group without changing other upgrades'
$enabledField = $entry.GetType().GetField('Enabled',$static)
$enabledField.SetValue($null,$false)
try {
    $tier.subtitle = 'While disabled'
    $defs.Invoke($null,@($store.networkUpgrade))
    Check ($tierNumber.GetValue($null) -eq 0 -and $tier.subtitle -ceq 'While disabled') 'Disabling hides recipe progression and leaves group names alone'
} finally {
    $enabledField.SetValue($null,$true)
    $tier.subtitle = $channelGroup
    $null = $store.networkUpgrade.Remove($foreign.id)
}

$recipeType = $mod.GetType("$id.Revision18Recipe")
$defaults = [Newtonsoft.Json.JsonConvert]::DeserializeObject('{}',$recipeType)
Check ($defaults.MinTemperature -eq 40 -and $defaults.MaxTemperature -eq 200 -and $defaults.ReactionPerSecond -eq 1000) 'Missing effective Revision 18 reaction parameters retain their defaults'
$custom = [Newtonsoft.Json.JsonConvert]::DeserializeObject('{"RawVolume":750,"MinTemperature":-5}',$recipeType)
Check ($custom.MinTemperature -eq -5 -and $custom.ReactionPerSecond -eq 1000) 'Removed bottle fields do not affect supported legacy reaction settings'
$chemistStock = $progress.GetField('ChemistStock',$static).GetValue($null)
$shouldStockItem = $progress.GetMethod('ShouldStockItem',$static)
Check ($chemistStock -cnotcontains 'PE_raw_pe_immunivax' -and !$shouldStockItem.Invoke($null,@('PE_raw_pe_immunivax',4))) 'New visits and pending tier IV orders both exclude bottled Immunivax'
$doseId = 'black_injector'
Check (!$shouldStockItem.Invoke($null,@($doseId,3)) -and $shouldStockItem.Invoke($null,@($doseId,4))) 'Original Synaprest goes on sale at tier IV'
$chemistVisit = [Activator]::CreateInstance($mod.GetType("$id.Progress+Visit"),$true)
$beginStock = $progress.GetMethod('BeginStock',$static)
$fillCounter = $progress.GetMethod('FillChemistCounter',$static)
$snapshot = $read.Invoke($null,$null)
$snapshot.StockDay = $counterAdapter.GetProperty('Day',$static).GetValue($null)
$snapshot.StockVisit = $counterAdapter.GetProperty('VisitCount',$static).GetValue($null)
$snapshot.StockTier = 4
$snapshot.StockDone = $true
$save.Invoke($null,@($snapshot))
$beginStock.Invoke($null,@($chemistVisit))
$snapshot = $read.Invoke($null,$null)
Check (!$snapshot.StockDone -and ($snapshot.StockItemIds -ceq $doseId).Count -eq 5) 'Opening an existing tier IV visit reserves five original syringes'
$plateId = 'PE_pastel_certificate_master'
$snapshot.StockItemIds.Insert(0,$plateId)
$attempts = [Collections.Generic.List[string]]::new()
$narrowCounter = [Func[string,int,bool]]{
    param($itemId,$tier)
    $attempts.Add($itemId)
    return $itemId -ceq $doseId -and ($attempts -ceq $doseId).Count -le 2
}
$fillCounter.Invoke($null,@($snapshot,$narrowCounter,$true))
Check ($attempts.Count -eq 1 -and $attempts[0] -ceq $plateId -and !$snapshot.StockDone) 'Only eligible plates are attempted before vanilla stock; the pending order remains available'
$attempts.Clear()
$fillCounter.Invoke($null,@($snapshot,$narrowCounter,$false))
Check (!$snapshot.StockDone -and ($attempts -ceq $plateId).Count -eq 1 -and ($attempts -ceq $doseId).Count -eq 3 -and
    ($snapshot.StockOfferedIds -ceq $doseId).Count -eq 2) 'A blocked plate allows two fitting syringes; the first blocked syringe stops duplicate attempts'
$beginStock.Invoke($null,@($chemistVisit))
$snapshot = $read.Invoke($null,$null)
$attempts.Clear()
$freeCounter = [Func[string,int,bool]]{ param($itemId,$tier) $attempts.Add($itemId); return $true }
$fillCounter.Invoke($null,@($snapshot,$freeCounter,$false))
Check ($snapshot.StockDone -and ($attempts -ceq $doseId).Count -eq 3 -and ($attempts -ceq $plateId).Count -eq 1) 'Reloading and freeing space offers exactly the missing three syringes and the plate'
$beginStock.Invoke($null,@($chemistVisit))
$snapshot = $read.Invoke($null,$null)
$attempts.Clear()
$fillCounter.Invoke($null,@($snapshot,$freeCounter,$false))
Check ($snapshot.StockDone -and $attempts.Count -eq 0) 'Returning to the same completed visit never restocks purchased syringes'
$offerType = $mod.GetType("$id.DoctorMachineOffer")
$prepare = $offerType.GetMethod('Prepare',$static -bor [Reflection.BindingFlags]::Instance)
foreach ($machineSeed in 0x435446,0x434552) {
    $offer = [Activator]::CreateInstance($offerType,$true)
    $prepare.Invoke($offer,@(7,$false,1,$machineSeed))
    Check ($offer.Offer -and !$offer.Placed) "A missing machine is stocked on first visit ($machineSeed)"
    $offer.Placed=$true
    $prepare.Invoke($offer,@(7,$true,1,$machineSeed))
    Check ($offer.Placed -and $offer.Offer) "Reopening the doctor on the same day preserves the stock decision ($machineSeed)"
    $sales=0
    foreach ($day in 8..207) {
        $prepare.Invoke($offer,@($day,$true,1,$machineSeed))
        $repeat = [Activator]::CreateInstance($offerType,$true)
        $prepare.Invoke($repeat,@($day,$true,1,$machineSeed))
        if ($repeat.Offer -ne $offer.Offer -or $offer.Placed){throw 'Machine roll changed on reload'}
        if ($offer.Offer){$sales++}
    }
    Check ($sales -gt 0 -and $sales -lt 50) "Owned machine supply is occasional and deterministic ($machineSeed)"
}
$guideType = $mod.GetType("$id.PharmaGuide")
$edition = $guideType.GetMethod('Edition',$static)
$guide = [ModHelper]::ParsePaperBook((Get-Content -LiteralPath (Join-Path $ModFolder 'Books/certification_guide.json') -Raw -Encoding UTF8))
$ii = $edition.Invoke($null,@($guide,2))
$iii = $edition.Invoke($null,@($ii,3))
$iv = $edition.Invoke($null,@($iii,4))
$expected = @('噬菌霉素片','奥克西莫','南丁格尔软膏','免疫宁','塞纳普斯')
$appendix = @('专利药与厂牌','同位素与联网登记','分离、成型与认证')
foreach ($pair in @(@($ii,2),@($iii,4),@($iv,5))) {
    $book,$n = $pair
    Check (($book.pages.name -join '|') -ceq (($expected[0..($n-1)] + $appendix) -join '|')) "Guide has the correct $n recipes followed by its reference pages"
}
$catalog = $mod.GetType("$id.RecipeSpec")
$salve = $catalog.GetMethod('Find',$static).Invoke($null,@('salve'))
$salveName = $salve.GetType().GetProperty('IngredientName',[Reflection.BindingFlags]'Instance,NonPublic,Public').GetValue($salve)
Check ($salve.Ingredient -ceq 'pe_salve' -and $salveName -ceq '南丁格尔软膏' -and
    $iii.pages[2].slots['reaction'].Contains($salveName) -and $iii.pages[2].slots['forming'].Contains($salveName)) 'The existing salve ingredient and both manufacturing steps share the full product name'
Check ($iii.pages[3].slots['reaction'] -match '伊缪宁维克' -and $iii.pages[3].slots['forming'] -match '4 mL' -and
    (($iii.pages[3].slots.Values -join '') -notmatch '商购|出售|补购')) 'The tier III Immunivax page teaches synthesis and dosing without promising a vendor supply'
Check ($guide.pages.Count -eq 3 -and [object]::ReferenceEquals($iv,$edition.Invoke($null,@($iv,4)))) 'Building editions preserves the registered book and repeating a refresh is stable'
Check (($edition.Invoke($null,@($iv,2)).pages.name -join '|') -ceq ($ii.pages.name -join '|')) 'Switching to a lower-tier save removes higher-tier pages'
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
    if ($recipe.name -eq '南丁格尔软膏') {
        Check ($certElements.Count -eq 0) 'The salve has no empty certification section'
    } else {
        $plateName = if ($recipe.name -eq '塞纳普斯') { '帕斯泰尔母版' } else { '卡迈克尔母版' }
        Check ($certElements.Count -eq 2 -and $certElements[0].text -ceq '产品认证' -and
            $recipe.slots['certification'] -ceq "可在药品认证机中使用${plateName}认证。") "$($recipe.name) names its in-game plate in the product certification section"
    }
    $icon = $elements | Where-Object id -ceq 'product'
    $name = $elements | Where-Object id -ceq 'product_name'
    $ratio = if ($recipe.name -in '奥克西莫','免疫宁','塞纳普斯') { 4 } else { 1 }
    Check ($icon.fit -ceq 'fit' -and $icon.w -eq ($ratio * $icon.h) -and $icon.x+$icon.w -lt $name.x -and
        $icon.y+$icon.h/2 -eq $name.y+$name.h/2) "$($recipe.name) has the proper icon aspect and shares its title centerline"
}
$issuers = $iv.pages | Where-Object name -ceq '专利药与厂牌'
$columns = @($issuers.elements | Where-Object id -like '*_quality')
Check ($columns.Count -eq 2 -and $columns[0].align -ceq 'right' -and $columns[1].align -ceq 'right' -and
    $columns[0].x+$columns[0].w -eq $columns[1].x+$columns[1].w -and
    (($columns | ForEach-Object { $ui.ResolveText($_,$issuers) }) -join "`n") -ceq "+0%`n+25%`n+50%`n+100%") 'All four issuer thresholds share the same right edge'
foreach ($company in 'carmicheal','pastel') {
    $art = $issuers.elements | Where-Object id -ceq "${company}_art"
    $names = $issuers.elements | Where-Object id -ceq "${company}_use"
    $values = $issuers.elements | Where-Object id -ceq "${company}_quality"
    Check ($art.w -eq 48 -and $art.h -eq 48 -and $art.x+$art.w -lt $names.x -and $names.y -eq $values.y -and
        $names.h -eq $values.h -and $names.valign -ceq $values.valign -and $names.fontSize -eq $values.fontSize) "$company seal and rows share a band without overlapping"
}
Check ($iv.pages[4].slots['materials'] -match '芬太、伊缪宁维克、微生物、梦魇菇萃取物' -and $iv.pages[4].slots['reaction'] -match '各消耗 1 mL，生成 2 mL') 'The Synaprest page gives all four reagents and their yield'
$inst = [Reflection.BindingFlags]'Public,NonPublic,Instance'
function New-TestItem([string]$identifier) {
    $item = [Runtime.Serialization.FormatterServices]::GetUninitializedObject([GameItemElement])
    $null = [GameItem].GetConstructors($inst)[0].Invoke($item,[object[]]@($identifier,$null))
    [GameItemElement].GetField('validateLock',$inst).SetValue($item,$true)
    return $item
}
$stockGuide = $counterAdapter.GetMethod('ShouldStockGuide',$static)
$empty = [Collections.Generic.List[GameItem]]::new()
$one = [Collections.Generic.List[GameItem]]::new()
$one.Add((New-TestItem $guide.item.id))
Check (!$stockGuide.Invoke($null,@(1,$empty,$empty)) -and $stockGuide.Invoke($null,@(2,$empty,$empty))) 'Replacement stock begins at tier II when the guide is missing'
Check (!$stockGuide.Invoke($null,@(4,$one,$empty)) -and !$stockGuide.Invoke($null,@(4,$empty,$one))) 'Owned or already displayed guides suppress duplicate offers'
$parts = 'CURRENT_PART_FANTA','CURRENT_PART_PE_IMMUNIVAX','CURRENT_PART_MICROBE','CURRENT_PART_NIGHTMARE_EXTRACT','CURRENT_PART_SYNAPREST'
$bottle = New-TestItem 'mini_bottle'
$null = $bottle.EnableTag('LIQUID_CONTAINER_TAG')
$prefix = $mod.GetType("$id.SynaprestReaction").GetMethod('Prefix',$static)
function Check-Reaction([int[]]$start, [int[]]$expected, [bool]$reacted, [string]$message) {
    for ($i=0; $i -lt $parts.Count; $i++) {
        $null = $bottle.state.GetTag($parts[$i]).Enable().SetInt($start[$i])
    }
    $null = $bottle.state.GetTag('CURRENT_PART_WATER').Enable().SetInt(250)
    $bottle.ValidateShapeState()
    $reactionArgs = [object[]]@($bottle,$false)
    $prefix.Invoke($null,$reactionArgs)
    $actual = foreach ($part in $parts) { $bottle.state.GetTag($part).GetInt() }
    Check ($reactionArgs[1] -eq $reacted -and ($actual -join ',') -ceq ($expected -join ',') -and
        $bottle.state.GetTag('CURRENT_PART_WATER').GetInt() -eq 250) $message
}
Check-Reaction @(1000,1000,1000,1000,0) @(0,0,0,0,2000) $true 'One millilitre of each reagent makes two millilitres of Synaprest'
Check-Reaction @(3000,2500,4000,2000,250) @(1000,500,2000,0,4250) $true 'Multiple doses preserve surplus reagents, existing product and unrelated liquid'
Check-Reaction @(1000,1000,0,1000,4000) @(1000,1000,0,1000,4000) $false 'A missing reagent leaves the bottle untouched'
$store.networkUpgrade[$ids[2]].state = 0
Check-Reaction @(1000,1000,1000,1000,0) @(0,0,0,0,2000) $true 'Synaprest reacts before the tier IV handbook page'
$motion = $mod.GetType("$id.MachineMotion").GetMethod('KeyFor',$static)
Check ($motion.Invoke($null,@('PE_pharma_certifier_2026_11_07')) -ceq 'pe_labeler_2026_11_08' -and
    $motion.Invoke($null,@('PE_centrifuge')) -ceq 'pe_centrifuge') 'Machine types resolve to their packaged animation keys'
Add-Type -AssemblyName System.Drawing
$sizes = @{
    pe_network_chip = @(32,32); pe_labeler_2026_11_08 = @(48,48); pe_labeler_2026_11_08_cycle_v2 = @(384,288)
    pe_centrifuge = @(64,48); pe_centrifuge_cycle_v2 = @(512,336)
    pe_master_carmicheal_c = @(144,144); pe_master_pastel_d = @(144,144)
}
foreach ($key in $sizes.Keys) {
    $stream = [IO.File]::OpenRead((Join-Path $ModFolder "Textures/Items/$key.png"))
    $png = $null
    try {
        $png = [Drawing.Bitmap]::new($stream)
        Check ($png.Width -eq $sizes[$key][0] -and $png.Height -eq $sizes[$key][1]) "Readable texture with expected dimensions: $key"
    } finally {
        if ($png) { $png.Dispose() }
        $stream.Dispose()
    }
}
function Read-LocCsv([string]$path) {
    $map = [Collections.Generic.Dictionary[string,string]]::new([StringComparer]::Ordinal)
    foreach ($line in [IO.File]::ReadAllLines($path, [Text.UTF8Encoding]::new($false, $true))) {
        if ([string]::IsNullOrWhiteSpace($line) -or $line.TrimStart().StartsWith('#')) { continue }
        $idx = $line.IndexOf(',')
        if ($idx -le 0) { throw "Malformed localization line in ${path}: $line" }
        $k = $line.Substring(0, $idx).Trim()
        $v = $line.Substring($idx + 1)
        if ($v.Length -ge 2 -and $v.StartsWith('"') -and $v.EndsWith('"')) { $v = $v.Substring(1, $v.Length - 2).Replace('""', '"') }
        if ([string]::IsNullOrWhiteSpace($v)) { throw "Empty translation for '$k' in $path" }
        if (!$map.TryAdd($k, $v)) { throw "Duplicate localization key '$k' in $path" }
    }
    return $map
}
$enLoc = Read-LocCsv (Join-Path $ModFolder 'Localization/en.csv')
$argumentPattern = [regex]'(?<!\{)\{(\d+)(?:,-?\d+)?(?::[^{}]+)?\}'
foreach ($language in 'en','zh','ru') {
    $table = if ($language -eq 'en') { $enLoc } else { Read-LocCsv (Join-Path $ModFolder "Localization/$language.csv") }
    $keyDiff = Compare-Object @($enLoc.Keys) @($table.Keys) -CaseSensitive
    if ($keyDiff) { throw "Mismatched $language keys: $($keyDiff.InputObject -join ', ')" }
    foreach ($key in $enLoc.Keys) {
        $source = $enLoc[$key]
        $value = $table[$key]
        $sourceArgs = @($argumentPattern.Matches($source) | ForEach-Object { [int]$_.Groups[1].Value } | Sort-Object -Unique)
        $argsUsed = @($argumentPattern.Matches($value) | ForEach-Object { [int]$_.Groups[1].Value } | Sort-Object -Unique)
        if (($sourceArgs -join ',') -cne ($argsUsed -join ',')) { throw "$language/$key placeholders differ: [$argsUsed] vs [$sourceArgs]" }
        $count = if ($sourceArgs.Count) { $sourceArgs[-1] + 1 } else { 0 }
        try { $null = [string]::Format($value, [object[]]::new($count)) } catch { throw "Invalid format string in $language/$key ($value)" }
        $sourceTags = [regex]::Matches($source, '</?[a-zA-Z][^>]*>').Value -join ' '
        $tags = [regex]::Matches($value, '</?[a-zA-Z][^>]*>').Value -join ' '
        if ($tags -cne $sourceTags) { throw "$language/$key rich-text tags differ: [$tags] vs [$sourceTags]" }
    }
    Check ($table.Count -gt 100) "$language package has $($table.Count) complete keys with valid format strings and rich text"
}
$entry.OnDisable()
Check ($null -eq (Hook 'OnGameLoadedInit') -and $null -eq (Hook 'OnPaperOpened')) 'Disabling unsubscribes the load and paper hooks'
Check ($null -eq (Hook 'OnDifficultyApplied')) 'Disabling unsubscribes the staged gameplay installer'
Check ($null -eq (Hook 'OnPlaceInventorInventoryItemEarly') -and $null -eq (Hook 'OnPlaceInventorInventoryItemLate')) 'Disabling unsubscribes both doctor stock hooks'
