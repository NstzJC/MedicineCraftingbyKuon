#requires -Version 7.0
param(
    [Parameter(Mandatory)][string]$GameRoot,
    [Parameter(Mandatory)][string]$ModFolder,
    [string]$RetiredFolder,
    [ValidateSet('Run','Migrate','Read')][string]$Mode='Run',
    [string]$PrivateRoot
)
$ErrorActionPreference='Stop'
trap { [Console]::Error.WriteLine($_.Exception.GetBaseException().ToString()); break }
if ($Mode -eq 'Run') {
    if (!$RetiredFolder) { throw 'Supply the package built without Compatibility/LegacySaves.' }
    $work=[IO.Directory]::CreateTempSubdirectory('medicine-bottle-').FullName
    try {
        foreach($stage in 'Migrate','Read') {
            $package=if($stage -eq 'Migrate'){$ModFolder}else{$RetiredFolder}
            & pwsh -NoProfile -File $PSCommandPath -Mode $stage -GameRoot $GameRoot -ModFolder $package -PrivateRoot $work
            if ($LASTEXITCODE) { throw "$stage bottle worker failed" }
        }
    } finally {
        $dir=[IO.DirectoryInfo]::new([IO.Path]::GetFullPath($work))
        if($dir.Parent.FullName -eq [IO.Path]::TrimEndingDirectorySeparator([IO.Path]::GetTempPath()) -and $dir.Name.StartsWith('medicine-bottle-')){
            Remove-Item -LiteralPath $dir.FullName -Recurse -Force
        }
    }
    return
}
$dir=[IO.DirectoryInfo]::new([IO.Path]::GetFullPath($PrivateRoot))
if($dir.Parent.FullName -ne [IO.Path]::TrimEndingDirectorySeparator([IO.Path]::GetTempPath()) -or
    !$dir.Name.StartsWith('medicine-bottle-') -or !$dir.Exists -or $dir.Attributes -band [IO.FileAttributes]::ReparsePoint){
    throw 'Workers only open the temporary directory supplied by the bottle drill.'
}
$scene={
    param($module)
    # Retain the real liquid targeting, transfer, heating and both water-quality callbacks.
    foreach($pair in @(@('SpriteHelper','UpdateWaterContainerSprite'),@('AudioHelper','PourWater'))){
        $method=$module.GetType($pair[0]).Methods | Where-Object Name -ceq $pair[1]
        $method.Body=[Mono.Cecil.Cil.MethodBody]::new($method)
        $method.Body.GetILProcessor().Emit([Mono.Cecil.Cil.OpCodes]::Ret)
    }
}
. (Join-Path $PSScriptRoot 'ItemHarness.ps1') -GameRoot $GameRoot -ModFolder $ModFolder -SaveRoundTrip -PrepareSaveModule $scene
$helper=Join-Path $dir.FullName 'InventoryJsonFixture.dll'
if($Mode -eq 'Migrate'){
    $compiler=Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
    $refs='mscorlib','netstandard','System','System.Core','Assembly-CSharp','Assembly-CSharp-firstpass','UnityEngine.CoreModule','UnityEngine','Newtonsoft.Json'
    $arguments=@('/noconfig','/nologo','/nowarn:1701','/target:library','/nostdlib')+@($refs|ForEach-Object {'/reference:'+(Join-Path $m ($_+'.dll'))})
    & $compiler @arguments "/out:$helper" (Join-Path $PSScriptRoot 'InventoryJsonFixture.cs')
    if($LASTEXITCODE){ throw 'Could not compile the private inventory serializer' }
}
$null=[Reflection.Assembly]::LoadFrom($helper)
$directories=[DirectoryMaster].GetProperty('directories',$static).GetValue($null)
$directories[[GameItem]]=[Collections.Generic.List[object]]::new()
foreach($kind in [FoodItemDirectory],[ModItemDirectory]){
    $directory=[Runtime.Serialization.FormatterServices]::GetUninitializedObject($kind)
    $factories=[Collections.Generic.Dictionary[string,Func[GameItem]]]::new()
    $kind.GetProperty('factoryDictionary',$inst).SetValue($directory,$factories)
    if($kind -eq [FoodItemDirectory]){ $kind.GetMethod('InitDirectory',$inst).Invoke($directory,@()) }
    else{ $mod.GetType('MedicineCraftingbyKuon.ItemFactories').GetMethod('Register',$static).Invoke($null,@($directory)) }
    $directories[[GameItem]].Add($directory)
}
$legacy='PE_caffeine_solution'
Check ($factories.ContainsKey($legacy) -eq ($Mode -eq 'Migrate') -and
    [bool]$mod.GetType('MedicineCraftingbyKuon.PublishedItems') -eq ($Mode -eq 'Migrate')) "Expected physical legacy reader for $Mode"
[OverlayHandler]::current=[Runtime.Serialization.FormatterServices]::GetUninitializedObject([OverlayHandler])
[ItemMouseDragHandler]::current=[Runtime.Serialization.FormatterServices]::GetUninitializedObject([ItemMouseDragHandler])
[PlayerStore]::Instance.ActivePermits=[Activator]::CreateInstance([PlayerStore].GetField('ActivePermits',$inst).FieldType)
[PlayerStore]::Instance.savedItemFeatureList=[Collections.Generic.List[ItemFeature]]::new()
$data=Join-Path $dir.FullName 'bottle.json'
function Write-Bottle([GameItem]$item){
    $state=[SaveState]::new()
    $state.saveItems=[SaveManager]::EncodeNodes($item)
    [IO.File]::WriteAllText($data,[InventoryJsonFixture]::ToJson($state))
}
function Read-Bottle {
    $state=[InventoryJsonFixture]::FromJson([IO.File]::ReadAllText($data))
    return [SaveManager]::DecodeNodes($state.saveItems)
}
function Amount([GameItem]$bottle,[string]$part) { $bottle.GetTagReadonly([Liquid]::GetCurrentPartFromId($part)).GetInt() }
function Receiver([int]$space) {
    $receiver=[DirectoryMaster]::Item('mini_bottle',$true)
    [ChemicalHelper]::SetChemContentUL($receiver,'starch',$receiver.GetTagReadonly('LIQUID_CONTAINER_CAPACITY').GetInt()-$space)
    return $receiver
}
if ($Mode -eq 'Migrate') {
    # The real supplied save has a bottled-order receipt but no reagent bottle. Construct the published caffeine SKU at its native factory base.
    $seed=[DirectoryMaster]::Item('mini_bottle',$true)
    $seed.identifier=$legacy; $seed.uniqueId=960071
    [ChemicalHelper]::SetChemContentUL($seed,'caffeine',6000); [ChemicalHelper]::SetChemContentUL($seed,'starch',12000)
    [WaterHelper]::TransferLiquid($seed,(Receiver 3000))
    $seed.unitValue=137
    $null=$seed.ModifyTag('external_bottle_evidence',[Action[TagState]]{param($t) $null=$t.Enable().SetString('keep')})
    Write-Bottle $seed
    $bottle=Read-Bottle
    Check ($bottle.identifier -ceq $legacy) 'Real DecodeNodes recognized the published reagent bottle before normalization'
    $mod.GetType('MedicineCraftingbyKuon.SessionItems').GetMethod('ReprojectItem',$static).Invoke($null,@($bottle))
    Write-Bottle $bottle
} else {
    $bottle=Read-Bottle
}
Check ($bottle.identifier -ceq 'mini_bottle' -and $bottle.uniqueId -eq 960071 -and $bottle.unitCount -eq 1 -and
    $bottle.unitValue -eq 137 -and [GeneralHelper]::IsItemOwned($bottle) -and
    $bottle.GetTagReadonly('external_bottle_evidence').GetString() -ceq 'keep' -and
    (Amount $bottle 'caffeine') -eq 5000 -and (Amount $bottle 'starch') -eq 10000 -and [WaterHelper]::GetTotalVolume($bottle) -eq 15000) "Partially poured custom mixture, UID, price, ownership and outside tag survive $Mode"
if($Mode -eq 'Read') {
    $receiver=Receiver 4500
    $before=(Amount $receiver 'starch')
    Check ($null -ne $bottle.onThisTargetItemFunc -and $bottle.onThisTargetItemFunc.Method.DeclaringType.DeclaringType -eq [WaterHelper]) 'Retired release restores the native bottle targeting callback'
    $bottle.onThisTargetItemFunc.Invoke($bottle,$receiver)
    Check ((Amount $bottle 'caffeine') -eq 3500 -and (Amount $bottle 'starch') -eq 7000 -and
        (Amount $receiver 'caffeine') -eq 1500 -and (Amount $receiver 'starch') -eq $before+3000 -and
        $bottle.GetTagReadonly('external_bottle_evidence').GetString() -ceq 'keep') 'The actual targeting callback transfers 1500 uL caffeine and 3000 uL starch without loss'
}
