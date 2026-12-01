#requires -Version 7.0
# Runs only in a managed PowerShell worker. SaveFiles and Easy Save are bound to the same private directory before any game assembly executes.
param([Parameter(Mandatory)][string]$GameRoot,[Parameter(Mandatory)][string]$ModFolder,
      [Parameter(Mandatory)][string]$PrivateRoot,[ValidateSet('NormalWrite','NormalRead','CurrentWrite','CurrentRead','ClaimSeed','PublishedCold','MigratedCold','Historical','WithoutGuideSeed')][string]$Scenario='NormalWrite')
$ErrorActionPreference='Stop'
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
        if ($Scenario -in 'Historical','WithoutGuideSeed') {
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
    if ($Scenario -in 'Historical','WithoutGuideSeed') {
        $read=[ES3].GetMethods($static)|Where-Object {$_.Name -ceq 'LoadInto' -and $_.IsGenericMethod -and $_.GetParameters().Count -eq 3 -and $_.GetParameters()[1].ParameterType -eq [string]}
        $read.MakeGenericMethod([PlayerStore]).Invoke($null,@('playerStore','save_1.es3',$store))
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
                if ($id -ceq 'MedicineCraftingbyKuon_certification_guide') { $guideCountBefore++ }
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
        $book=[ModHelper]::ParsePaperBook([IO.File]::ReadAllText((Join-Path (Resolve-Path $ModFolder).Path 'Books/certification_guide.json')))
        [ModHelper]::RegisterPaperBook('MedicineCraftingbyKuon',$book)
        if (!$factories.ContainsKey('MedicineCraftingbyKuon_certification_guide') -or !$book.pages.Count -or
            'certification_guide' -cnotin [ModHelper]::GetPaperBookIds('MedicineCraftingbyKuon')) {throw 'Shipping paper guide was not registered by the host'}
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
                CallBrand 'MarkOutput' @($sample)
                CallBrand 'Stamp' @($sample,'carmicheal',$true,$false)
                if ((CallBrand 'Status' @($sample)).ToString() -ne 'Flawed') {throw 'New canonical dose lacks its requested credentials'}
            }
            [GameGridInventory].GetField('items',$inst).GetValue($shop.soldElement).Add($sample)
            [GameItem].GetProperty('parentInventory',$inst).SetValue($sample,$shop.soldElement)
        }
        $store.SaveGame()
        if(!(Test-Path $savedSlot) -or !(Test-Path (Join-Path $private.FullName 'saves_index.es3'))) { throw 'Host did not write a slot and preview index' }
        $disk=[IO.File]::ReadAllText($savedSlot)
        if(!$disk.Contains('storeStation') -or !$disk.Contains('playerStore')) {throw 'Incomplete ES3 slot'}
        Write-Output "OK  $Scenario PlayerStore.SaveGame / WriteSlotFile produced $((Get-Item $savedSlot).Length) bytes"
        return
    }
    if($Scenario -in 'MigratedCold','NormalRead','CurrentRead','Historical') {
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
        $guide.onActivateSlotItemFunc.Invoke($guide,$guide.parentInventory,$null)
        $open=[ModHelper]::GetOpenPaper('MedicineCraftingbyKuon','certification_guide')
        if([SlotFileBoundary]::HookFailure -or $seen.Count -ne 1 -or $seen[0] -cne 'MedicineCraftingbyKuon:certification_guide' -or
            $null -eq $open -or $open.Data.id -cne 'certification_guide' -or $open.Data.pages.Count -lt 1) {throw 'The recovered paper item did not open its registered handbook'}
        Write-Output ("OK  Actual item activation opened {0} with {1} pages" -f $seen[0],$open.Data.pages.Count)
        $guideCountAfter=0
        foreach($field in $savedFields) {
            $value=$field.GetValue($store)
            if(!$value){continue}
            foreach($node in [InventoryJsonFixture]::FromJson($value).saveItems){
                if($node.identifier -ceq 'MedicineCraftingbyKuon_certification_guide') {$guideCountAfter++}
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
        if($Scenario -eq 'CurrentRead' -and ((CallBrand 'Status' @($pink)).ToString() -ne 'Flawed' -or
            (CallBrand 'Source' @($pink)) -ne 'self')){throw 'Canonical new-save credentials changed on a cold start'}
    }
    $store.SaveGame()
    Write-Output "OK  $Scenario native LoadGame / SaveGame / WriteSlotFile returned $((Get-Item $savedSlot).Length) bytes"
}
