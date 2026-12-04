#requires -Version 7.0
# Runs only in a managed PowerShell worker. SaveFiles and Easy Save are bound to the same private directory before any game assembly executes.
param([Parameter(Mandatory)][string]$GameRoot,[Parameter(Mandatory)][string]$ModFolder,
      [Parameter(Mandatory)][string]$PrivateRoot,[ValidateSet('NormalWrite','NormalRead','CurrentWrite','CurrentRead','ClaimSeed','PublishedCold','MigratedCold','Historical','WithoutGuideSeed','PlayerMedicine115','PlayerMedicine117','PlayerDonorWrite','PlayerDonorRead','PlayerSmuggler')][string]$Scenario='NormalWrite',
      [switch]$VerifyPlayerReadback, [switch]$WithRetiredBottle,
      [ValidateSet('C1','Vanilla','Foreign')][string]$ExpectedGuideCover='C1',
      [ValidateSet('Vanilla','Foreign')][string]$SaveNextGuideCover)
$ErrorActionPreference='Stop'
$playerSample=$Scenario -in 'PlayerMedicine115','PlayerMedicine117'
$playerDonors=$Scenario -in 'PlayerDonorWrite','PlayerDonorRead'
$purpleIds=150056,150058,150060,150062,150064,150066
$useSavedLayouts=$playerSample -or $playerDonors -or $Scenario -in 'Historical','WithoutGuideSeed','PlayerSmuggler'
if ($VerifyPlayerReadback -and $Scenario -ne 'PlayerMedicine117') { throw 'Readback checks require the repaired day 117 player fixture' }
$private=[IO.DirectoryInfo]::new([IO.Path]::GetFullPath($PrivateRoot))
if ($private.Parent.FullName -ne [IO.Path]::TrimEndingDirectorySeparator([IO.Path]::GetTempPath()) -or !$private.Name.StartsWith('medicine-retirement-') -or !$private.Exists) {
    throw 'This worker requires a private directory created by the retirement driver'
}
if ($private.Attributes -band [IO.FileAttributes]::ReparsePoint) {throw 'Refusing redirected private directory'}
Add-Type -TypeDefinition @'
using System;
using System.IO;
using System.Text.RegularExpressions;
public static class SlotFileBoundary {
    public static string Root;
    public static string HookFailure;
    public static void Warning(object value) {
        var text=Convert.ToString(value);
        if (text.StartsWith("[ModHook]") && text.Contains(" threw")) HookFailure=text;
        Console.WriteLine(text);
    }
    public static string Resolve(string name) {
        if (String.IsNullOrWhiteSpace(name) || Path.GetFileName(name) != name ||
            !Regex.IsMatch(name, @"^(?:save_[12](?:_day\d+_\d{8}-\d{6}(?:_\d+)?)?|saves_index|SaveFile)\.es3(?:\.(?:bak|tmp))?$"))
            throw new InvalidOperationException("Unrecognized fixture path: " + name);
        string path = Path.Combine(Root, name);
        if (File.Exists(path) && (File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0)
            throw new InvalidOperationException("Redirected fixture file: " + name);
        return path;
    }
}
'@
[SlotFileBoundary]::Root=$private.FullName
function New-Body($method) {
    $method.Body=[Mono.Cecil.Cil.MethodBody]::new($method)
    return $method.Body.GetILProcessor()
}
function Get-GuidePlacement($field,$node) {
    $shape=$node.itemModifiedShape
    return $field.Name,$node.uniqueId,$node.unitCount,$shape.minX,$shape.minY,$shape.width,$shape.height,$shape.orientation,$shape.flipped -join '/'
}
function Emit-PrivatePath($module,$method,$pathField) {
    $il=New-Body $method
    if ($pathField) {
        $il.Emit([Mono.Cecil.Cil.OpCodes]::Ldarg_0)
        $il.Emit([Mono.Cecil.Cil.OpCodes]::Ldfld,$pathField)
    } else { $il.Emit([Mono.Cecil.Cil.OpCodes]::Ldarg_0) }
    $il.Emit([Mono.Cecil.Cil.OpCodes]::Call,$module.ImportReference([SlotFileBoundary].GetMethod('Resolve')))
    $il.Emit([Mono.Cecil.Cil.OpCodes]::Ret)
}
$prepare={
    param($module,$context,$managed)
    $codec=[Mono.Cecil.ModuleDefinition]::ReadModule((Join-Path $managed 'Assembly-CSharp-firstpass.dll'),$options)
    $stream=[IO.MemoryStream]::new()
    try {
        $settings=$codec.GetType('ES3Settings')
        Emit-PrivatePath $codec ($settings.Methods|Where-Object Name -ceq 'get_FullPath') ($settings.Fields|Where-Object Name -ceq 'path')
        $io=$codec.GetType('ES3Internal.ES3IO')
        $il=New-Body ($io.Methods|Where-Object Name -ceq '.cctor')
        foreach($field in 'persistentDataPath','dataPath') {
            $il.Emit([Mono.Cecil.Cil.OpCodes]::Ldstr,$private.FullName)
            $il.Emit([Mono.Cecil.Cil.OpCodes]::Stsfld,($io.Fields|Where-Object Name -ceq $field))
        }
        $il.Emit([Mono.Cecil.Cil.OpCodes]::Ret)
        $il=New-Body ($settings.Methods|Where-Object Name -ceq 'get_location')
        $il.Emit([Mono.Cecil.Cil.OpCodes]::Ldarg_0)
        $il.Emit([Mono.Cecil.Cil.OpCodes]::Ldfld,($settings.Fields|Where-Object Name -ceq '_location'))
        $il.Emit([Mono.Cecil.Cil.OpCodes]::Ret)
        $il=New-Body ($settings.Methods|Where-Object Name -ceq 'get_defaultSettings')
        $il.Emit([Mono.Cecil.Cil.OpCodes]::Ldsfld,($settings.Fields|Where-Object Name -ceq '_defaults'))
        $il.Emit([Mono.Cecil.Cil.OpCodes]::Ret)
        foreach($method in $codec.GetType('ES3Internal.ES3Debug').Methods|Where-Object { $_.Name -eq 'Log' }) {
            $il=New-Body $method
            $il.Emit([Mono.Cecil.Cil.OpCodes]::Ret)
        }
        $codec.Write($stream)
        $stream.Position=0
        $null=$context.LoadFromStream($stream)
    } finally {$stream.Dispose();$codec.Dispose()}
    Emit-PrivatePath $module ($module.GetType('SaveFiles').Methods|Where-Object Name -ceq 'AbsolutePath') $null
    $warning=$module.GetType('Debug').Methods|Where-Object { $_.Name -eq 'LogWarning' -and $_.Parameters.Count -eq 1 }
    $il=New-Body $warning
    $il.Emit([Mono.Cecil.Cil.OpCodes]::Ldarg_0)
    $il.Emit([Mono.Cecil.Cil.OpCodes]::Call,$module.ImportReference([SlotFileBoundary].GetMethod('Warning')))
    $il.Emit([Mono.Cecil.Cil.OpCodes]::Ret)

    $compiler=Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
    $references=@('mscorlib','netstandard','System','System.Core','Assembly-CSharp','Assembly-CSharp-firstpass','UnityEngine.CoreModule','UnityEngine','Newtonsoft.Json')
    $args=@('/noconfig','/nologo','/nowarn:1701','/target:library','/nostdlib')+@($references|ForEach-Object { '/reference:'+(Join-Path $managed ($_+'.dll')) })
    $helper=Join-Path $private.FullName 'InventoryJsonFixture.dll'
    if (!(Test-Path -LiteralPath $helper)) {
        & $compiler @args "/out:$helper" (Join-Path $PSScriptRoot 'InventoryJsonFixture.cs')
        if ($LASTEXITCODE) {throw 'Cannot compile the managed Unity JSON substitute'}
    }
    $shim=[Mono.Cecil.ModuleDefinition]::ReadModule($helper,$options)
    try {
        $store=$module.GetType('PlayerStore')
        $fixture=$shim.GetType('InventoryJsonFixture')
        foreach($m in $store.Methods|Where-Object Name -in 'EncodeSaveItem','EncodeItem','DecodeSaveItem') {
            foreach($i in $m.Body.Instructions|Where-Object { $_.Operand -is [Mono.Cecil.MethodReference] -and $_.Operand.DeclaringType.FullName -eq 'UnityEngine.JsonUtility' }) {
                $i.Operand=$module.ImportReference(($fixture.Methods|Where-Object Name -ceq $i.Operand.Name))
            }
        }
        $window=$module.GetType('PixelWindow')
        if ($useSavedLayouts) {
            if ($Scenario -eq 'Historical') {
                # Substitute the Unity atlas asset only. ResolveSpriteByName selects the actual provider.
                $atlasLookup=$module.GetType('RenderHandler').Methods|Where-Object Name -ceq 'LoadFromAtlas'
                $il=New-Body $atlasLookup
                $il.Emit([Mono.Cecil.Cil.OpCodes]::Ldarg_0)
                $il.Emit([Mono.Cecil.Cil.OpCodes]::Ldarg_1)
                $il.Emit([Mono.Cecil.Cil.OpCodes]::Call,$module.ImportReference(($fixture.Methods|Where-Object Name -ceq 'LoadCoverAtlas')))
                $il.Emit([Mono.Cecil.Cil.OpCodes]::Ret)
            }
            # No Unity locale scene exists in this worker. Use ModHelper's English fallback.
            $localized=$module.GetType('ModHelper').Methods|Where-Object Name -ceq 'GetLocalized'
            $locale=$localized.Body.Instructions|Where-Object { $_.Operand.Name -ceq 'get_SelectedLocale' }
            $locale.OpCode=[Mono.Cecil.Cil.OpCodes]::Ldnull
            $locale.Operand=$null
            $localizationLoader=$module.GetType('ModLoader').Methods|Where-Object Name -ceq 'LoadLocalization'
            $logCall=$localizationLoader.Body.Instructions|Where-Object { $_.Operand.FullName -ceq 'System.Void UnityEngine.Debug::Log(System.Object)' }
            $logCall.OpCode=[Mono.Cecil.Cil.OpCodes]::Pop
            $logCall.Operand=$null
            # Keep the game's mod sprite lookup and shape calculation. Only the two GPU reads use PNG data.
            $spriteMethod=$module.GetType('GameItem').Methods|Where-Object Name -ceq 'SetSpriteAndShapeFromMod'
            foreach ($i in $spriteMethod.Body.Instructions) {
                if ($i.Operand.DeclaringType.FullName -eq 'UnityEngine.Sprite' -and $i.Operand.Name -eq 'get_texture') {
                    $i.OpCode=[Mono.Cecil.Cil.OpCodes]::Nop
                    $i.Operand=$null
                } elseif ($i.Operand.FullName -in 'UnityEngine.Rect UnityEngine.Sprite::get_rect()','UnityEngine.Color UnityEngine.Texture2D::GetPixel(System.Int32,System.Int32)') {
                    $reader=if ($i.Operand.Name -eq 'get_rect') { 'CoverRect' } else { 'CoverPixel' }
                    $i.OpCode=[Mono.Cecil.Cil.OpCodes]::Call
                    $i.Operand=$module.ImportReference(($fixture.Methods|Where-Object Name -ceq $reader))
                }
            }
            # PaperBookRegistry.Open still resolves the actual ID, constructs PaperUI
            # from shipping data and fires OnPaperOpened. Substitute only its canvas.
            $paper=$module.GetType('PaperUI')
            foreach($name in 'Show','get_IsAlive','RefreshPage','Rebuild') {
                $method=$paper.Methods|Where-Object Name -ceq $name
                $il=New-Body $method
                if($name -eq 'Show'){$il.Emit([Mono.Cecil.Cil.OpCodes]::Ldarg_0)}
                if($name -eq 'get_IsAlive'){$il.Emit([Mono.Cecil.Cil.OpCodes]::Ldc_I4_1)}
                $il.Emit([Mono.Cecil.Cil.OpCodes]::Ret)
            }
            # Reconstruct the numbered storage surfaces of third-party containers on a renderer-free host.
            $il=New-Body ($window.Methods|Where-Object Name -ceq 'ChildStorage')
            $il.Emit([Mono.Cecil.Cil.OpCodes]::Ldarg_0)
            $il.Emit([Mono.Cecil.Cil.OpCodes]::Call,$module.ImportReference(($fixture.Methods|Where-Object Name -ceq 'Slots')))
            $il.Emit([Mono.Cecil.Cil.OpCodes]::Ret)
            # Slot counts have already been reconstructed from the snapshot. The vanilla
            # tab renderer would create another set of grid surfaces and Unity objects.
            foreach($pair in @(@('StorageExpansionHelper','RestoreTabs'),@('MachineHelper','LoadUpgrade'))) {
                $restore=$module.GetType($pair[0]).Methods|Where-Object Name -ceq $pair[1]
                $il=New-Body $restore
                $il.Emit([Mono.Cecil.Cil.OpCodes]::Ret)
            }
        }
        $m=$window.Methods|Where-Object { $_.Name -ceq 'Attach' -and $_.Parameters.Count -eq 1 }
        $il=New-Body $m
        $il.Emit([Mono.Cecil.Cil.OpCodes]::Ldarg_0)
        $il.Emit([Mono.Cecil.Cil.OpCodes]::Ldarg_1)
        $il.Emit([Mono.Cecil.Cil.OpCodes]::Stfld,($window.Fields|Where-Object Name -ceq '<childElement>k__BackingField'))
        $il.Emit([Mono.Cecil.Cil.OpCodes]::Ldc_I4_1)
        $il.Emit([Mono.Cecil.Cil.OpCodes]::Ret)
        foreach($m in $store.Methods|Where-Object Name -in 'SaveGame','LoadGame') {
            foreach($i in $m.Body.Instructions|Where-Object { $_.Operand -is [Mono.Cecil.MethodReference] -and $_.Operand.FullName -eq 'System.Single UnityEngine.Time::get_realtimeSinceStartup()' }) {
                $i.OpCode=[Mono.Cecil.Cil.OpCodes]::Ldc_R4
                $i.Operand=[single]1
            }
        }
        # These subsystems allocate scene visuals, localized catalog content or analytics.
        # Their serialized state still travels through LoadInto and the ES3 writer.
        $destroy=$module.GetType('GameItemElement').Methods|Where-Object Name -ceq 'Destroy'
        $render=$destroy.Body.Instructions|Where-Object { $_.Operand -is [Mono.Cecil.MethodReference] -and $_.Operand.Name -eq 'get_contentWindow' }|Select-Object -First 1
        $render.Previous.OpCode=[Mono.Cecil.Cil.OpCodes]::Ret
        $load=$store.Methods|Where-Object Name -ceq 'LoadGame'
        $visual=$load.Body.Instructions|Where-Object { $_.Operand -is [Mono.Cecil.FieldReference] -and $_.Operand.Name -ceq 'isVendingMachineUnlocked' }
        $after=$load.Body.Instructions|Where-Object { $_.OpCode.Name -eq 'ldfld' -and $_.Operand.Name -ceq 'isLoadFromMainMenu' }
        if(@($visual).Count -ne 1 -or @($after).Count -ne 1){throw 'Unexpected vending display initialization in LoadGame'}
        $visual.Previous.OpCode=[Mono.Cecil.Cil.OpCodes]::Br
        $visual.Previous.Operand=$after.Previous
        foreach($s in @('Debug/Log','Debug/LogError','SaveUIManager/UpdateCacheEntry','StoreService/HealIntroducedAfterLoad',
            'StoreClientData/HealButcherArrestAfterLoad','NetworkUpgrade/AddMissingAfterLoad','StoreReputation/AddMissingPerksAfterLoad',
            'PlayerStore/LoadPower','StorePoster/LoadStorePoster','Shotgun/LoadShotgun','PlayerStore/AlwayCall',
            'EmporiumAnalytics/TrackLoadGame','PermitHelper/ReapplyPermits','Shotgun/ReturnIfLostWithPermit','GameItemElement/ValidatePartialSprite','GameSlotInventory/Validate')) {
            $type,$name=$s.Split('/')
            foreach($m in $module.GetType($type).Methods|Where-Object Name -ceq $name){
                if($m.ReturnType.FullName -ne 'System.Void'){throw $m.FullName}
                $il=New-Body $m
                if($name -eq 'LogError' -and $m.Parameters[0].ParameterType.FullName -eq 'System.Object') {
                    $il.Emit([Mono.Cecil.Cil.OpCodes]::Ldarg_0)
                    $il.Emit([Mono.Cecil.Cil.OpCodes]::Call,$module.ImportReference([SlotFileBoundary].GetMethod('Warning')))
                }
                $il.Emit([Mono.Cecil.Cil.OpCodes]::Ret)
            }
        }
    } finally {$shim.Dispose()}
}
. (Join-Path $PSScriptRoot 'ItemHarness.ps1') -GameRoot $GameRoot -ModFolder $ModFolder -SaveRoundTrip -PrepareSaveModule $prepare
$settings=[ES3Settings].GetConstructor($inst,$null,[type[]]@([bool]),$null).Invoke(@($false))
[ES3Settings].GetField('_defaults',$static).SetValue($null,$settings)
if ([ES3Settings]::new('save_1.es3',$settings).FullPath -cne (Join-Path $private.FullName 'save_1.es3')) {throw 'ES3 private path check failed'}
$store=[PlayerStore]::Instance
$store.saveSlotId=1
function Test-SmugglerVisit([bool]$restored) {
    $client=[StoreClient]::new()
    $client.identifier='hypertech_smuggler'
    $holder=Empty ([StoreClientInstance])
    [StoreClientInstance].GetField('storeClient',$inst).SetValue($holder,$client)
    $store.currentClientInstance=$holder
    try {
        $eligible=$mod.GetType('MedicineCraftingbyKuon.SmugglerChipStock',$true).GetMethod('CanOfferChip',$static)
        if (!$restored) {
            $store.storeClientManager=[StoreClientManager]::new()
            $store.storeClientManager.TrackClientVisit($client)
        }
        if ([StoreClientManager]::GetCustomerTotalVisitedCount($client.identifier) -ne 1 -or
            $eligible.Invoke($null,@()) -ne (!$restored) -or $eligible.Invoke($null,@())) {
            throw "Unexpected chip eligibility for visit 1, restored=$restored"
        }
        if ($restored) {
            $store.storeClientManager.TrackClientVisit($client)
            if (!$eligible.Invoke($null,@())) {throw 'A new smuggler visit after a cold load must get its own chip draw'}
        }
        Write-Output "OK  Smuggler visit and slot receipt agree across native save/load, restored=$restored"
    } finally { $store.currentClientInstance=$null }
}
function Add-PublishedClaim($store,$shop) {
        $store.storeClientManager=[StoreClientManager]::new()
        $store.storeClientManager.clientTracker['retired_chemist']=3
        $rep=Empty ([StoreReputation])
        $rep.factionId='FACTION_LOWER_LEVEL'
        [StoreReputation].GetField('amount',$inst).SetValue($rep,[double]17.25)
        $store.storeReputations.Add($rep)
        $dose=Item 'black_injector' 3
        $dose.uniqueId=701
        $children=[GameGridInventory].GetField('items',$inst).GetValue($shop.soldElement)
        $children.Add($dose)
        [GameItem].GetProperty('parentInventory',$inst).SetValue($dose,$shop.soldElement)
        $sale=[SoldItem]::new()
        $sale.itemUniqueId=$dose.uniqueId
        $sale.itemId=$dose.identifier
        $sale.clientId='fixture_buyer'
        $sale.clientName='Fixture'
        $sale.itemName='Synaprest'
        $sale.soldPrice=171
        $store.soldItemsTracker.Add($sale)
        $claims=$mod.GetType('MedicineCraftingbyKuon.CertificationClaims',$true)
        $feedback=$mod.GetType('MedicineCraftingbyKuon.CertificateFeedback',$true).GetField('RefundSale',$static)
        $feedback.SetValue($null,$sale)
        $notes=[Collections.Generic.List[string]]::new()
        $notes.Add('历史售后演练')
        $claims.GetMethod('Queue',$static).Invoke($null,@($sale,[Collections.Generic.List[SoldItem]]::new(),$notes,$false,-1))
        $value=$store.modData['MedicineCraftingbyKuon:certificate_refund_v2_701']
        if (!$value -or $store.storeClientManager.chemicalFeedbackStack.Count -ne 1) {throw 'Published claim writer failed to queue its claim'}
        [IO.File]::WriteAllText((Join-Path $private.FullName 'claim.json'),$value)
        Write-Output ('Published writer '+(Get-FileHash -LiteralPath (Join-Path $ModFolder 'MedicineCraftingbyKuon.dll')).Hash+' emits '+$value.Length+' characters')
}
& {
    $null=[Reflection.Assembly]::LoadFrom((Join-Path $private.FullName 'InventoryJsonFixture.dll'))
    function Empty([type]$type) {[Runtime.Serialization.FormatterServices]::GetUninitializedObject($type)}
    function New-Grid() {
        $grid=Empty ([GameGridInventory])
        [GameGridInventory].GetField('items',$inst).SetValue($grid,[Collections.Generic.List[GameItem]]::new())
        [GameGridInventory].GetField('<inventoryShape>k__BackingField',$inst).SetValue($grid,[GridShapeBuilder]::new().SetDataFill(8,6,0).SetDataOutside(1).Build())
        return $grid
    }
    function New-Bag([string]$id) {
        $bag=Item $id
        $window=Empty ([PixelWindow])
        [PixelWindow].GetField('<parentItems>k__BackingField',$inst).SetValue($window,[Collections.Generic.List[GameItem]]::new())
        [PixelWindow].GetField('<childElement>k__BackingField',$inst).SetValue($window,(New-Grid))
        [GameItem].GetProperty('contentWindow',$inst).SetValue($bag,$window)
        return $bag
    }
    foreach($field in [PlayerStore].GetFields($inst)) {
        if (!$field.IsInitOnly -and !$field.GetValue($store) -and $field.FieldType.IsGenericType -and
            ($field.FieldType.GetGenericTypeDefinition().FullName -in 'System.Collections.Generic.List`1','System.Collections.Generic.Dictionary`2','System.Collections.Generic.HashSet`1')) {
            $field.SetValue($store,[Activator]::CreateInstance($field.FieldType))
        }
    }
    $shop=Empty ([EmporiumEntry])
    [OverlayHandler]::current=Empty ([OverlayHandler])
    [UISettings]::current=Empty ([UISettings])
    [UISettings]::current.gridSize=16
    [EmporiumEntry].GetField('<Instance>k__BackingField',$static).SetValue($null,$shop)
    [UnityEngine.Object].GetField('m_CachedPtr',$inst).SetValue($shop,[IntPtr]1)
    foreach($key in 'invElement','backInvinvElement','hiddenElement','showcaseElement','soldElement','frontInvinvElement','trashcanInvElement') {
        $field=[EmporiumEntry].GetField(('<'+$key+'>k__BackingField'),$inst)
        if($field){$field.SetValue($shop,(New-Grid))}
    }
    $shop.hirelingInv=New-Grid
    foreach($key in 'vendingMachineElement','vendingFountainElement','cassettePlayerElement') {
        [EmporiumEntry].GetField(('<'+$key+'>k__BackingField'),$inst).SetValue($shop,(Empty ([GameSlotInventory])))
    }
    foreach($key in 'trashcan','dossier'){
        [EmporiumEntry].GetField(('<'+$key+'>k__BackingField'),$inst).SetValue($shop,(New-Bag $key))
    }
    # The shop stores the dossier in a slot. DecodeSaveItem targets its inner grid
    # whereas GetAllItems traverses the outer docInvElement.
    $documentSlot=Empty ([GameSlotInventory])
    [GameSlotInventory].GetField('currentItem',$inst).SetValue($documentSlot,$shop.dossier)
    [GameItem].GetProperty('parentInventory',$inst).SetValue($shop.dossier,$documentSlot)
    [EmporiumEntry].GetField('<docInvElement>k__BackingField',$inst).SetValue($shop,$documentSlot)
    $bags=[Collections.Generic.Dictionary[string,GameItem]]::new()
    [PlayerStore].GetField('saveBags',$inst).SetValue($store,$bags)
    foreach($id in 'save_bag','back_inv_save_bag','hidden_save_bag','showcase_save_bag','sold_save_bag') {
        $bags.Add($id,(New-Bag $id))
    }
    $directory=Empty ([ModItemDirectory])
    $factories=[Collections.Generic.Dictionary[string,Func[GameItem]]]::new()
    [ModItemDirectory].GetProperty('factoryDictionary',$inst).SetValue($directory,$factories)
    foreach($id in @($bags.Keys)+@('trashcan','dossier')) {
        $factories.Add($id,[Func[GameItem]]{New-Bag 'save_bag'})
    }
    $directories=[DirectoryMaster].GetProperty('directories',$static).GetValue($null)
    $directories[[GameItem]]=[Collections.Generic.List[object]]::new()
    $directories[[GameItem]].Add($directory)
    if ($WithRetiredBottle) {
        [ItemMouseDragHandler]::current=Empty ([ItemMouseDragHandler])
        $food=Empty ([FoodItemDirectory])
        [FoodItemDirectory].GetProperty('factoryDictionary',$inst).SetValue($food,[Collections.Generic.Dictionary[string,Func[GameItem]]]::new())
        [FoodItemDirectory].GetMethod('InitDirectory',$inst).Invoke($food,@())
        $directories[[GameItem]].Add($food)
        $mod.GetType('MedicineCraftingbyKuon.ItemFactories').GetMethod('Register',$static).Invoke($null,@($directory))
        if ($factories.ContainsKey('PE_caffeine_solution')) { throw 'Retired bottle factory is still registered' }
    }
    $newGame=Empty ([NewGameData])
    [UnityEngine.Object].GetField('m_CachedPtr',$inst).SetValue($newGame,[IntPtr]1)
    [NewGameData].GetField('<Instance>k__BackingField',$static).SetValue($null,$newGame)
    $newGame.saveSlot=1
    [StorePoster].GetField('<Instance>k__BackingField',$static).SetValue($null,(Empty ([StorePoster])))
    $store.modData=[Collections.Generic.Dictionary[string,string]]::new()
    $store.modData['fixture']='canary'
    $store.playerCash=703
    if (!$store.exchangeManager) {
        $store.exchangeManager=Empty ([ExchangeManager])
        $store.exchangeManager.activeBarter=[Collections.Generic.List[ExchangeBarter]]::new()
    }
    $factories['black_injector']=[Func[GameItem]] { Item 'black_injector' }
    $factories['pink_injector']=[Func[GameItem]] { Item 'pink_injector' }
    $savedSlot=Join-Path $private.FullName 'save_1.es3'
    if ($useSavedLayouts) {
        $read=[ES3].GetMethods($static)|Where-Object {$_.Name -ceq 'LoadInto' -and $_.IsGenericMethod -and $_.GetParameters().Count -eq 3 -and $_.GetParameters()[1].ParameterType -eq [string]}
        $read.MakeGenericMethod([PlayerStore]).Invoke($null,@('playerStore','save_1.es3',$store))
        if ($VerifyPlayerReadback) {
            $onDisk=@($store.savedItemFeatureList | Where-Object { $_.parentItemUniqueId -eq 150313 -and $_.category -ceq 'CATEGORY_CHEMICAL_PURITY' })
            if ($onDisk.Count -ne 1 -or $onDisk[0].GetCurrentItemCondition().identifier -cne 'street_standard') {
                throw 'Cold readback of private slot must start with the one already-persisted grade'
            }
        }
        $startingCash=$store.playerCash
        $startingSales=$store.soldItemsTracker.Count
        $physicalBefore=[InventoryJsonFixture]::Snapshot($store)
        $layouts=[Collections.Generic.Dictionary[string,int]]::new()
        $guideCountBefore=0
        $savedFields=@([PlayerStore].GetFields($inst)|Where-Object Name -like '*InvJSON')
        foreach($field in $savedFields) {
            $json=$field.GetValue($store)
            if(!$json){continue}
            $layout=[InventoryJsonFixture]::FromJson($json)
            foreach($node in $layout.saveItems) {
                $id=$node.identifier
                if ($VerifyPlayerReadback -and $node.uniqueId -in $purpleIds -and
                    ($node.itemState.IsTag('CONTRABAND_ITEM_TAG') -or $node.itemState.IsTag('CONTRABAND') -or $node.itemTypes.Contains('CONTRABAND'))) {
                    throw "The saved private slot still contains a certification restriction on #$($node.uniqueId)"
                }
                if ($id -ceq 'MedicineCraftingbyKuon_certification_guide') {
                    $guideCountBefore++
                    $guidePlacement=Get-GuidePlacement $field $node
                }
                $slots=0
                foreach($slot in $node.childItemInventoryNode){if($slot -gt $slots){$slots=$slot}}
                if(!$layouts.ContainsKey($id) -or $layouts[$id] -lt $slots){$layouts[$id]=$slots}
            }
        }
        $frameFactory=[Func[string,int,GameItem]]{
            param($id,$slots)
            if($slots -le 0){return Item $id}
            $item=New-Bag $id
            $surfaces=[Collections.Generic.List[GraphNodeStorage]]::new()
            1..$slots|ForEach-Object {$surfaces.Add((New-Grid))}
            [InventoryJsonFixture]::SetSlots($item.contentWindow,$surfaces)
            return $item
        }
        $layoutTypes=$mod.GetType('MedicineCraftingbyKuon.ItemFactories')
        $layoutTypes.GetMethod('Register',$static).Invoke($null,@($directory))
        $registry=$game.GetType('PaperBookRegistry',$true)
        $registry.GetField('liveDirectory',$static).SetValue($null,$directory)
        [UnityEngine.Object].GetField('m_CachedPtr',$inst).SetValue($directory,[IntPtr]1)
        Add-Type -AssemblyName System.Drawing
        $coverFile=Get-Item -LiteralPath (Join-Path $ModFolder 'Textures/Items/guide_cover.png')
        $cover=[Drawing.Bitmap]::new($coverFile.FullName)
        try {
            [InventoryJsonFixture]::CoverWidth=$cover.Width
            [InventoryJsonFixture]::CoverAlpha=[byte[]]@(for ($y=0; $y -lt $cover.Height; $y++) {
                for ($x=0; $x -lt $cover.Width; $x++) { $cover.GetPixel($x,$y).A }
            })
        } finally { $cover.Dispose() }
        $art=[LoadedMod]::new()
        $art.Manifest=[ModManifest]::new()
        $art.Manifest.ID='MedicineCraftingbyKuon'
        $art.FolderPath=(Resolve-Path $ModFolder).Path
        [ModLoader].GetMethod('LoadLocalization',$inst).Invoke((Empty ([ModLoader])),@($art))
        $art.Sprites.Add($coverFile.BaseName,(Empty ([UnityEngine.Sprite])))
        [ModLoader].GetField('mods',$static).GetValue($null).Add($art)
        if ($Scenario -eq 'Historical') {
            $foreign=[LoadedMod]::new()
            $foreign.Manifest=[ModManifest]::new()
            $foreign.Manifest.ID='TestCoverMod'
            $foreign.Sprites.Add('manual1',(Empty ([UnityEngine.Sprite])))
            [ModLoader].GetField('mods',$static).GetValue($null).Add($foreign)
            [InventoryJsonFixture]::VanillaManual=Empty ([UnityEngine.Sprite])
            $covers=@{
                C1=@($art.Manifest.ID,$coverFile.BaseName,$true,$art.Sprites[$coverFile.BaseName])
                Vanilla=@('Items/items_misc','manual1',$false,[InventoryJsonFixture]::VanillaManual)
                Foreign=@($foreign.Manifest.ID,'manual1',$true,$foreign.Sprites['manual1'])
            }
        }
        $book=[ModHelper]::ParsePaperBook([IO.File]::ReadAllText((Join-Path (Resolve-Path $ModFolder).Path 'Books/certification_guide.json')))
        [ModHelper]::RegisterPaperBook('MedicineCraftingbyKuon',$book)
        if (!$factories.ContainsKey('MedicineCraftingbyKuon_certification_guide') -or !$book.pages.Count -or
            'certification_guide' -cnotin [ModHelper]::GetPaperBookIds('MedicineCraftingbyKuon')) {throw 'Shipping paper guide was not registered by the host'}
        $freshGuide=$factories['MedicineCraftingbyKuon_certification_guide'].Invoke()
        if ($freshGuide.spriteAtlasPath -cne $art.Manifest.ID -or $freshGuide.spritePath -cne $coverFile.BaseName -or
            !$freshGuide.useSpriteFromMod -or $freshGuide.shape.width -ne 2 -or $freshGuide.shape.height -ne 3) {
            throw 'The native book factory did not create a 2x3 guide with its own sprite'
        }
        Write-Output 'OK  Native book factory resolved guide_cover and built a 2x3 inventory item from its PNG'
        if ($playerDonors) {
            # A plain item placeholder would never receive the factory's targeting action.
            $meds=Empty ([MedsItemDirectory])
            $factories['chem_scanner']=[MedsItemDirectory].GetMethod('ChemScanner',$inst).CreateDelegate([Func[GameItem]],$meds)
        }
        foreach($id in @($layouts.Keys)+@('large_purple_injector','handnote','mini_bottle')) {
            if(!$factories.ContainsKey($id)){$factories.Add($id,[InventoryJsonFixture]::Factory($id,$layouts[$id],$frameFactory))}
        }
        # These canonical machine factories require Unity prefabs to construct their windows.
        # Retain the saved storage-node numbering. The registered historical lookup and its
        # subsequent UID/stock/selection migration still execute on the original object.
        $null=[Reflection.Assembly]::LoadFrom((Join-Path $m '0Harmony.dll'))
        foreach($pair in @(@('PE_pharma_certifier','PE_pharma_certifier_2026_11_07','Certifier','CertificateMachine'),@('PE_centrifuge','PE_centrifuge','Centrifuge','Centrifuge'))) {
            $n=[Math]::Max($layouts[$pair[0]],$layouts[$pair[1]])
            [InventoryJsonFixture].GetField($pair[2]).SetValue($null,[InventoryJsonFixture]::Factory($pair[0],$n,$frameFactory))
            $target=$mod.GetType('MedicineCraftingbyKuon.'+$pair[3]).GetMethod('Create',$static)
            $patch=[HarmonyLib.HarmonyMethod]::new([InventoryJsonFixture].GetMethod($pair[2]+'Surface'))
            $info=[HarmonyLib.PatchInfo]::new()
            $null=$info.GetType().GetMethod('AddPrefixes',$inst).Invoke($info,@('tests.medicine.private-machine-surfaces',[HarmonyLib.HarmonyMethod[]]@($patch)))
            $null=[HarmonyLib.Harmony].Assembly.GetType('HarmonyLib.PatchFunctions').GetMethod('UpdateWrapper',$static).Invoke($null,@($target,$info))
        }
        Write-Output "Loaded actual ES3 state: $startingCash cash, $startingSales sales, $($layouts.Count) distinct inventory IDs"
    }
    if($Scenario -in 'NormalWrite','CurrentWrite','ClaimSeed') {
        if($Scenario -eq 'ClaimSeed') {
            Add-PublishedClaim $store $shop
            $store.modData['MedicineCraftingbyKuon:certificate_refund_v2_702']='{broken'
            $store.modData['External:certificate_refund_v2_701']='third-party'
        } else {
            $sample=Item 'pink_injector' 2
            $sample.uniqueId=711
            if ($Scenario -eq 'CurrentWrite') {
                Test-SmugglerVisit $false
                CallBrand 'MarkOutput' @($sample)
                CallBrand 'Stamp' @($sample,'carmicheal',$true,$false)
                if ((CallBrand 'Status' @($sample)).ToString() -ne 'Correct' -or $sample.IsTag('PE_PHARMA_NETWORK_V2')) {throw 'Carmicheal stamp and isotope should certify the dose offline'}
            }
            [GameGridInventory].GetField('items',$inst).GetValue($shop.soldElement).Add($sample)
            [GameItem].GetProperty('parentInventory',$inst).SetValue($sample,$shop.soldElement)
            if ($WithRetiredBottle) {
                foreach ($id in 'PE_caffeine_solution','mini_bottle') {
                    $bottle=[DirectoryMaster]::Item('mini_bottle',$true)
                    $bottle.identifier=$id
                    $bottle.uniqueId=if ($id -eq 'mini_bottle') {713} else {712}
                    [ChemicalHelper]::SetChemContentUL($bottle,'caffeine',5000)
                    [GameGridInventory].GetField('items',$inst).GetValue($shop.invElement).Add($bottle)
                    [GameItem].GetProperty('parentInventory',$inst).SetValue($bottle,$shop.invElement)
                }
            }
        }
        $store.SaveGame()
        if(!(Test-Path $savedSlot) -or !(Test-Path (Join-Path $private.FullName 'saves_index.es3'))) { throw 'Host did not write a slot and preview index' }
        $disk=[IO.File]::ReadAllText($savedSlot)
        if(!$disk.Contains('storeStation') -or !$disk.Contains('playerStore')) {throw 'Incomplete ES3 slot'}
        Write-Output "OK  $Scenario PlayerStore.SaveGame / WriteSlotFile produced $((Get-Item $savedSlot).Length) bytes"
        return
    }
    if($playerSample -or $playerDonors -or $Scenario -in 'MigratedCold','NormalRead','CurrentRead','Historical') {
        $manifest=[ModManifest]::new()
        $manifest.ID='MedicineCraftingbyKuon'
        $entryType=$mod.GetType('MedicineCraftingbyKuon.Entry',$true)
        $entryType.GetField('log',$static).SetValue($null,[ModLog]::new($manifest))
        $entryType.GetField('Enabled',$static).SetValue($null,$true)
        $registry=$mod.GetType('MedicineCraftingbyKuon.ChemistryRegistry',$true)
        $registry.GetMethod('EnsureChemistrySynced',$static).Invoke($null,@())
        $session=$mod.GetType('MedicineCraftingbyKuon.SessionItems',$true)
        $remember=$session.GetMethod('RememberSavedFeatures',$static)
        if(!$remember){$remember=$session.GetMethod('RememberSavedPurity',$static)}
        [ModHook]::add_OnGameLoadedNormal([Action]$remember.CreateDelegate([Action]))
        [ModHook]::add_OnGameLoadedLate([Action]$session.GetMethod('ReprojectAllManagedItems',$static).CreateDelegate([Action]))
    }
    $store.playerCash=-1
    $store.modData.Clear()
    $store.LoadGame()
    if ([SlotFileBoundary]::HookFailure) {throw [SlotFileBoundary]::HookFailure}
    if ($Scenario -eq 'CurrentRead') {Test-SmugglerVisit $true}
    if ($Scenario -eq 'PlayerSmuggler') {
        $savedChip=$physicalBefore[132466]
        $chips=@($shop.GetAllItems() | Where-Object identifier -ceq 'PE_network_registration_chip')
        $installed=@($chips | Where-Object uniqueId -eq 132466)
        if ($savedChip.Parent -ne 45334 -or $savedChip.Slot -ne 6 -or $installed.Count -ne 1 -or
            ![GeneralHelper]::IsItemEffectivelyOwned($installed[0])) {throw 'Expected owned chip #132466 in certifier #45334 slot 6'}
        $inventory=$mod.GetType('MedicineCraftingbyKuon.SmugglerChipInventory',$true)
        if (!$inventory.GetMethod('PlayerHasChip',$static).Invoke($null,@())) {throw 'Loaded player inventory missed the installed chip'}
        $client=[StoreClient]::new()
        $client.identifier='hypertech_smuggler'
        $store.storeClientManager.TrackClientVisit($client)
        $holder=Empty ([StoreClientInstance])
        [StoreClientInstance].GetField('storeClient',$inst).SetValue($holder,$client)
        $store.currentClientInstance=$holder
        $stock=$mod.GetType('MedicineCraftingbyKuon.SmugglerChipStock',$true)
        if ($stock.GetMethod('CanOfferChip',$static).Invoke($null,@())) {throw 'The smuggler offered a chip to the player with chip #132466 installed'}
        Write-Output 'OK  Day 117: chip #132466 in certifier #45334 slot 6 counted as owned. A new smuggler visit excludes chips.'
        return
    }
    if ($playerDonors) {
        $inventory=@{}
        foreach ($item in $shop.GetAllItems()) { $inventory[$item.uniqueId]=$item }
        $scanner,$fruit,$seed,$certifier=$inventory[8198,69094,81275,45334]
        if ($scanner.identifier -cne 'chem_scanner' -or $fruit.identifier -cne 'nutrifruit' -or
            $seed.identifier -cne 'nutrifruit_seed' -or $certifier.identifier -cne 'PE_pharma_certifier') {throw 'Expected day 117 field-sample UIDs are missing'}
        $action=$scanner.onItemTargetItemFunc
        if (!$action -or $scanner.unitValue -ne 400 -or $scanner.unitCount -ne 1 -or [ContrabandHelper]::IsContraband($scanner) -or
            $scanner.GetTagReadonly('manufacturer').GetString() -cne 'carmicheal') {throw 'Actual scanner identity, price, targeting action or legality changed on load'}
        $adapterType=$mod.GetType('MedicineCraftingbyKuon.CertifierBatchAdapter',$true)
        $stock=$adapterType.GetMethod('Stock',$static)
        $canPlace=$adapterType.GetMethod('CanPlace',$static)
        $readback=$Scenario -eq 'PlayerDonorRead'
        $spent='PE_PHARMA_EXTRACTED_V2'
        if ($canPlace.Invoke($null,@($certifier,$seed)) -or $seed.IsTag($spent)) {throw 'Nutrifruit seed wrongly accepted or marked'}
        $carmichealBefore=if ($readback) {28L} else {25L}
        $pastelBefore=if ($readback) {243L} else {240L}
        if ($stock.Invoke($null,@($certifier,'carmicheal')) -ne $carmichealBefore -or $stock.Invoke($null,@($certifier,'pastel')) -ne $pastelBefore) {throw 'Unexpected initial machine stock'}
        foreach ($donor in $scanner,$fruit) {
            if ($donor.IsTag($spent) -ne $readback -or $canPlace.Invoke($null,@($certifier,$donor)) -eq $readback) {throw "Unexpected extraction eligibility for #$($donor.uniqueId)"}
        }
        # Retain each original parent and slot while presenting these three objects to the
        # real planner. The actual machine receives the stock; only tray and battery are fixtures.
        $tray=New-Grid
        $items=[GameGridInventory].GetField('items',$inst).GetValue($tray)
        foreach ($item in $scanner,$fruit,$seed){$items.Add($item)}
        $battery=Item 'battery'
        $null=$battery.EnableTag('power_source_item')
        foreach ($tag in 'power_source_item_max_energy','power_source_item_energy') {$null=$battery.state.GetTag($tag).Enable().SetInt(100)}
        $battery.ValidateShapeState()
        $socket=Empty ([GameSlotInventory])
        [GameSlotInventory].GetField('currentItem',$inst).SetValue($socket,$battery)
        $ops=$adapterType.GetConstructors($inst)[0].Invoke(@($certifier,(Empty ([GameSlotInventory])),$tray,(Empty ([GameSlotInventory])),$socket))
        $plan=$adapterType.GetMethod('ExtractionPreview',$inst).Invoke($ops,@())
        $units=$plan.GetType().GetField('Count',$inst).GetValue($plan)
        $paid=$adapterType.GetMethod('Commit',$inst).Invoke($ops,(,$plan))
        $expectedUnits=if ($readback) {0} else {2}
        if ($paid -eq $readback -or $units -ne $expectedUnits -or !$scanner.IsTag($spent) -or !$fruit.IsTag($spent) -or $seed.IsTag($spent) -or
            $stock.Invoke($null,@($certifier,'carmicheal')) -ne 28L -or $stock.Invoke($null,@($certifier,'pastel')) -ne 243L -or
            $scanner.unitValue -ne 400 -or $scanner.unitCount -ne 1 -or [ContrabandHelper]::IsContraband($scanner) -or
            ![object]::ReferenceEquals($scanner.onItemTargetItemFunc,$action)) {throw "Unexpected $Scenario commit, stock balance, scanner properties or excluded donor state (paid=$paid count=$units)"}
        $store.SaveGame()
        $after=[InventoryJsonFixture]::Snapshot($store)
        foreach ($id in 8198,69094,81275,45334) {
            $before=$physicalBefore[$id]; $next=$after[$id]
            if (!$next -or $before.Id -cne $next.Id -or $before.Root -cne $next.Root -or $before.Parent -ne $next.Parent -or
                $before.Slot -ne $next.Slot -or $before.Count -ne $next.Count) {throw "Private save lost or moved #$id"}
        }
        Write-Output "OK  $Scenario paid=$paid units=$units, scanner #8198 Carmicheal $carmichealBefore -> 28 uL, Nutrifruit #69094 Pastel $pastelBefore -> 243 uL, seed #81275 unmarked, original locations and scanner action retained"
        return
    }
    if ($playerSample) {
        $itemsByUid=@{}
        foreach ($item in $shop.GetAllItems()) { $itemsByUid[$item.uniqueId]=$item }
        $restricted=@()
        foreach ($id in $purpleIds) {
            $dose=$itemsByUid[$id]
            if (!$dose -or $dose.identifier -cne 'large_purple_injector' -or
                (CallBrand 'Source' @($dose.PSObject.BaseObject)) -cne 'self') { throw "Missing historical crafted dose #$id" }
            if ($Scenario -eq 'PlayerMedicine115') {
                if ($physicalBefore[$id].Id -cne 'PE_immunivax' -or ![ContrabandHelper]::IsContraband($dose) -or
                    $dose.GetTagReadonly('CONTRABAND_LEVEL').GetInt() -ne 2) { throw "Missing pending historical restriction on #$id" }
                CallBrand 'Stamp' @($dose.PSObject.BaseObject,'carmicheal',$true,$true)
            }
            if ((CallBrand 'Status' @($dose.PSObject.BaseObject)).ToString() -cne 'Correct' -or
                [ContrabandHelper]::IsContraband($dose)) { $restricted+=$id }
        }
        if ($Scenario -eq 'PlayerMedicine117') {
            $black=$itemsByUid[150313]
            if (!$black) {throw 'Black injector #150313 missing after native load'}
            $grade=[ChemicalProductHelper]::GetChemicalFeature($black)
            if ($black.identifier -cne 'black_injector' -or $black.GetTagReadonly('CURRENT_PART_SYNAPREST').GetInt() -ne 3141 -or
                [ChemicalHelper]::GetTotalVolume($black) -ne 4000 -or $grade.realCondition.identifier -cne 'street_standard' -or
                $grade.GetCurrentItemCondition().identifier -cne 'street_standard') {throw 'Black injector #150313 lacks its measured street-standard grade'}
            # PowerShell's runtime cannot use Harmony's global patch registry. Install the two
            # shipping purchase prefixes on the actual host methods using per-method patch info.
            $patchUpdate=[HarmonyLib.Harmony].Assembly.GetType('HarmonyLib.PatchFunctions').GetMethod('UpdateWrapper',$static)
            foreach ($pair in @(@('IsClientRefusingItem','MedicineRefusal'),@('IsClientBuyingThisItem','MedicineBuyer'))) {
                $target=[StoreClient].GetMethod($pair[0],[type[]]@([GameItem],[bool]))
                $hook=[HarmonyLib.HarmonyMethod]::new($mod.GetType('MedicineCraftingbyKuon.'+$pair[1]).GetMethod('Prefix',$static))
                $info=[HarmonyLib.PatchInfo]::new()
                $null=$info.GetType().GetMethod('AddPrefixes',$inst).Invoke($info,@('tests.medicine.saved-buyer',[HarmonyLib.HarmonyMethod[]]@($hook)))
                $null=$patchUpdate.Invoke($null,@($target,$info))
            }
            $hospital=[StoreClientListTier]::CreateHospitalAdmin()
            if (!$hospital.IsClientBuyingThisItem($black)) {throw 'Ordinary district hospital rejects corrected #150313'}
            Write-Output 'OK  #150313 retained 3141/4000 uL, acquired street_standard, passed hospitalAdmin purchase eligibility'
        }
        if ($Scenario -eq 'PlayerMedicine117' -and !$VerifyPlayerReadback) {
            # Recreate the recorded in-session state after cold-start recovery. The first
            # normal buyer query must repair it, including for the next save.
            $black.RemoveFeatureByCategory('CATEGORY_CHEMICAL_PURITY')
            if ([ChemicalProductHelper]::GetChemicalFeature($black)) {throw 'Could not recreate the missing-grade condition'}
            if (!$hospital.IsClientBuyingThisItem($black) -or
                [ChemicalProductHelper]::GetChemicalFeature($black).realCondition.identifier -cne 'street_standard') {
                throw 'The first hospital eligibility check did not recover the missing grade of #150313'
            }
            if ((CallBrand 'Source' @($black.PSObject.BaseObject)) -cne 'original' -or
                (CallBrand 'Status' @($black.PSObject.BaseObject)).ToString() -cne 'Correct' -or
                !$black.IsTag('PE_PHARMA_EXTRACTED_V2') -or [Math]::Abs([ChemicalProductHelper]::GetPurity($black)-78.525) -gt 0.000001) {
                throw 'Repairing #150313 changed factory origin, measured purity, certification or extraction state'
            }
            Write-Output 'OK  first in-session hospital offer repaired missing grade without changing extraction, purity or certification'
        }
        if ($restricted) {throw ("Certified historical doses still restricted: " + ($restricted -join ', '))}
        Write-Output "OK  $Scenario all six historical doses have valid certification and no certification restriction"
        $store.SaveGame()
        $saved=[InventoryJsonFixture]::Snapshot($store)
        foreach ($id in $purpleIds) {
            if (!$saved.ContainsKey($id) -or $physicalBefore[$id].Composition -cne $saved[$id].Composition -or
                $physicalBefore[$id].Count -ne $saved[$id].Count) {throw "Dose composition/count changed on #$id"}
        }
        if ($Scenario -eq 'PlayerMedicine117') {
            $read.MakeGenericMethod([PlayerStore]).Invoke($null,@('playerStore','save_1.es3',$store))
            $savedGrades=@($store.savedItemFeatureList | Where-Object { $_.parentItemUniqueId -eq 150313 -and $_.category -ceq 'CATEGORY_CHEMICAL_PURITY' })
            if ($savedGrades.Count -ne 1 -or $savedGrades[0].GetCurrentItemCondition().identifier -cne 'street_standard') {
                throw 'Private slot did not persist one street-standard chemical grade for #150313'
            }
        }
        Write-Output "OK  $Scenario saved private slot with all six dose identities and compositions"
        return
    }
    if ($Scenario -eq 'WithoutGuideSeed') {
        $oldBooks=@($shop.GetAllItems()|Where-Object identifier -ceq 'MedicineCraftingbyKuon_certification_guide')
        if($oldBooks.Count -ne 1){throw 'Private negative-control seed needs one existing guide'}
        $oldBooks[0].Destroy()
        $store.SaveGame()
        $seed=[InventoryJsonFixture]::Snapshot($store)
        if(@($seed.Values|Where-Object Id -ceq 'MedicineCraftingbyKuon_certification_guide').Count -ne 0 -or
            @($seed.Values|Where-Object Id -in 'PE_book_2','PE_book_3','PE_book_4','PE_oxymo_formula').Count -ne 4) {
            throw 'Private no-guide control lost another document'
        }
        Write-Output 'OK  Private control: removed the one pre-existing guide, retained all four historical notes'
        return
    }
    if($Scenario -eq 'Historical') {
        if($store.playerCash -ne $startingCash -or $store.soldItemsTracker.Count -ne $startingSales){throw 'Actual historical trade state changed'}
        $store.SaveGame()
        $after=[InventoryJsonFixture]::Snapshot($store)
        $lost=@($physicalBefore.Keys | Where-Object { !$after.ContainsKey($_) })
        $extra=@($after.Keys | Where-Object { !$physicalBefore.ContainsKey($_) })
        $moved=@($physicalBefore.Keys | Where-Object { $after.ContainsKey($_) -and
            ($physicalBefore[$_].Root -cne $after[$_].Root -or $physicalBefore[$_].Parent -ne $after[$_].Parent -or
            $physicalBefore[$_].Slot -ne $after[$_].Slot -or $physicalBefore[$_].Count -ne $after[$_].Count) })
        $noteIds='PE_book_2','PE_book_3','PE_book_4','PE_oxymo_formula'
        if($moved.Count -or @($lost|Where-Object { $physicalBefore[$_].Id -notin $noteIds }).Count -or
            @($extra|Where-Object { $after[$_].Id -cne 'MedicineCraftingbyKuon_certification_guide' }).Count){throw 'The host round trip lost, moved or duplicated an inventory item'}
        $mapping=@{'PE_immunivax'='large_purple_injector';'PE_pharma_certificate_2026_11_07'='PE_carmicheal_certificate_master';
            'PE_pharma_certifier_2026_11_07'='PE_pharma_certifier'}
        $survivors=@($physicalBefore.Keys|Where-Object { $after.ContainsKey($_) })
        foreach($uid in $survivors) {
            $before=$physicalBefore[$uid]; $next=$after[$uid]
            $expected=$before.Id
            if($mapping.ContainsKey($expected)){$expected=$mapping[$expected]}
            if($next.Id -cne $expected -or $before.Owned -ne $next.Owned){throw "SKU/ownership drift on #$uid ($($before.Id) -> $($next.Id))"}
            if($expected -in 'pink_injector','black_injector','large_purple_injector','unlicensed_phagimycin_pill','phagimycin_pill','salve') {
                if($next.ObsoleteTag -or ($before.Composition -and $before.Composition -cne $next.Composition) -or
                    ($before.Credentials -and $before.Credentials -cne $next.Credentials)) {throw "Persistent chemistry/credentials drift on $expected #$uid"}
            }
            if($expected -in 'PE_pharma_certifier','PE_carmicheal_certificate_master','PE_network_registration_chip' -and
                ($before.Tags -cne $next.Tags -or $before.Shape -cne $next.Shape)){ throw "Machine/plate/chip stock, progress or shape drift on #$uid" }
        }
        $books=@($shop.GetAllItems()|Where-Object identifier -ceq 'MedicineCraftingbyKuon_certification_guide')
        $usable=$mod.GetType('MedicineCraftingbyKuon.SupplyCounterAdapter').GetMethod('IsReadableGuide',$static)
        if(!$usable -or $books.Count -ne 1 -or !$usable.Invoke($null,@($books[0].PSObject.BaseObject))){throw 'The migrated guide is missing its actual paper-book capabilities'}
        $guideType=$mod.GetType('MedicineCraftingbyKuon.PharmaGuide')
        [ModHook]::add_OnPaperOpened([Action[string,PaperUI]]$guideType.GetMethod('Opened',$static).CreateDelegate([Action[string,PaperUI]]))
        $seen=[Collections.Generic.List[string]]::new()
        [ModHook]::add_OnPaperOpened([Action[string,PaperUI]]{param($id,$ui) $seen.Add($id)})
        $guide=$books[0].PSObject.BaseObject
        $atlas,$key,$modSource,$sprite=$covers[$ExpectedGuideCover]
        $resolved=[GameItemElement].GetMethod('ResolveSpriteByName',$inst).Invoke($guide,@($guide.spritePath))
        if ($guide.spriteAtlasPath -cne $atlas -or $guide.spritePath -cne $key -or $guide.useSpriteFromMod -ne $modSource -or
            ![object]::ReferenceEquals($resolved,$sprite)) {
            throw "The restored guide failed to resolve $atlas/$key from the expected provider"
        }
        Write-Output "OK  The native guide renderer resolved $atlas/$key after loading"
        $guide.onActivateSlotItemFunc.Invoke($guide,$guide.parentInventory,$null)
        $open=[ModHelper]::GetOpenPaper('MedicineCraftingbyKuon','certification_guide')
        if([SlotFileBoundary]::HookFailure -or $seen.Count -ne 1 -or $seen[0] -cne 'MedicineCraftingbyKuon:certification_guide' -or
            $null -eq $open -or $open.Data.id -cne 'certification_guide' -or $open.Data.pages.Count -lt 1) {throw 'The recovered paper item did not open its registered handbook'}
        Write-Output ("OK  Actual item activation opened {0} with {1} pages" -f $seen[0],$open.Data.pages.Count)
        if ($open.CurrentPage -ne 0 -or $open.Data.pages[0].name -cne 'chemist_foreword' -or
            $open.Data.pages[1].name -cne 'chemist_foreword_continued' -or $open.Data.pages[2].name -cne '分离、成型与认证' -or
            $open.Data.pages[3].name -cne '专利药与厂牌' -or $open.Data.pages[4].name -cne '专利药与厂牌（续）' -or
            $open.Data.pages[5].name -cne '帕斯泰尔公司' -or $open.Data.pages[6].name -cne '同位素与联网登记') {
            throw 'The historical guide did not open at the illustrated introduction'
        }
        $guideCountAfter=0
        foreach($field in $savedFields) {
            $value=$field.GetValue($store)
            if(!$value){continue}
            foreach($node in [InventoryJsonFixture]::FromJson($value).saveItems){
                if($node.identifier -ceq 'MedicineCraftingbyKuon_certification_guide') {
                    $guideCountAfter++
                    if ($node.spriteAtlasPath -cne $atlas -or $node.spritePath -cne $key) { throw 'Wrong cover persisted to disk' }
                    if ($guideCountBefore -eq 1 -and $guidePlacement -cne (Get-GuidePlacement $field $node)) { throw 'The guide changed inventory, UID, quantity, position, dimensions or rotation' }
                    Write-Output "OK  Persisted $($node.spritePath) with placement $(Get-GuidePlacement $field $node)"
                }
            }
        }
        if($guideCountAfter -ne 1){throw 'Normal serialization did not retain exactly one guide'}
        Write-Output "OK  Actual serialized guide count $guideCountBefore -> $guideCountAfter"
        $docNotes=@($after.Values|Where-Object Id -in $noteIds)
        if ($docNotes.Count -or $store.modData.ContainsKey('MedicineCraftingbyKuon:chemist_progress_2026_11_06') -or
            !$store.modData.ContainsKey('MedicineCraftingbyKuon:supplier_receipts_v1')) {throw 'The historical save still requires compatibility records'}
        Write-Output ("Historical physical IDs {0} -> {1}; removed: {2}; added: {3}; moved/count changed: {4}" -f $physicalBefore.Count,$after.Count,
            (($lost|ForEach-Object { $physicalBefore[$_].Id+'#'+$_ }) -join ','),(($extra|ForEach-Object { $after[$_].Id+'#'+$_ }) -join ','),(($moved|Select-Object -First 12) -join ','))
        Write-Output "OK  Actual historical file loaded and saved by original methods"
        if ($SaveNextGuideCover) {
            $nextAtlas,$nextKey,$fromMod,$unused=$covers[$SaveNextGuideCover]
            $null=$guide.SetSprite($nextAtlas,$nextKey)
            $guide.useSpriteFromMod=$fromMod
            $store.SaveGame()
        }
        return
    }
    if($store.playerCash -ne 703 -or $store.modData['fixture'] -cne 'canary'){throw 'Native LoadGame did not restore saved cash and canary'}
    if ($Scenario -in 'PublishedCold','MigratedCold') {
        $sale=$store.soldItemsTracker|Where-Object itemUniqueId -eq 701
        if($sale.soldPrice -ne 171 -or $sale.GetGameItem().unitCount -ne 3){throw 'Lost sold dose or price'}
        $rep=$store.storeReputations|Where-Object factionId -ceq 'FACTION_LOWER_LEVEL'
        if($store.storeClientManager.clientTracker['retired_chemist'] -ne 3 -or $null -eq $rep -or
            [StoreReputation].GetField('amount',$inst).GetValue($rep.PSObject.BaseObject) -ne 17.25){throw 'Claim migration changed native customer progress or reputation'}
        $key='MedicineCraftingbyKuon:certificate_refund_v2_701'
        $expect=$Scenario -eq 'PublishedCold'
        if($store.modData.ContainsKey($key) -ne $expect){throw "Unexpected claim ownership after $Scenario"}
        if($expect -and $store.modData[$key] -cne [IO.File]::ReadAllText((Join-Path $private.FullName 'claim.json'))){throw 'Published receipt bytes changed on disk'}
        if($store.modData['External:certificate_refund_v2_701'] -cne 'third-party' -or $store.modData['MedicineCraftingbyKuon:certificate_refund_v2_702'] -cne '{broken'){throw 'Foreign or ambiguous claim was changed'}
    } else {
        $pink=($shop.soldElement.childItems|Where-Object uniqueId -eq 711).PSObject.BaseObject
        if($pink.unitCount -ne 2 -or $pink.GetTagReadonly('CURRENT_PART_PE_OXYMO').GetInt() -ne 2800) {throw 'Native round trip did not restore the two pink doses at 70% purity'}
        if($Scenario -eq 'CurrentRead' -and ((CallBrand 'Status' @($pink)).ToString() -ne 'Correct' -or $pink.IsTag('PE_PHARMA_NETWORK_V2') -or
            (CallBrand 'Source' @($pink)) -ne 'self')){throw 'Canonical new-save credentials changed on a cold start'}
    }
    if ($WithRetiredBottle) {
        $old=$shop.invElement.childItems | Where-Object uniqueId -eq 712
        $native=$shop.invElement.childItems | Where-Object uniqueId -eq 713
        if ($old.identifier -cne 'PE_caffeine_solution' -or $null -ne $old.onThisTargetItemFunc -or
            $native.identifier -cne 'mini_bottle' -or $null -eq $native.onThisTargetItemFunc -or
            $native.GetTagReadonly('CURRENT_PART_CAFFEINE').GetInt() -ne 5000) {
            throw 'Expected a host placeholder beside a functional native bottle with its saved mixture'
        }
        Write-Output 'OK  Unregistered reagent bottle uses the host fallback; the adjacent mini_bottle retains its contents and targeting action'
    }
    $store.SaveGame()
    Write-Output "OK  $Scenario native LoadGame / SaveGame / WriteSlotFile returned $((Get-Item $savedSlot).Length) bytes"
}
