#requires -Version 7.0
# LegacySave is read-only. All experiments use a private copy; the source hash is checked before and after.
param([Parameter(Mandatory)][string]$GameRoot, [Parameter(Mandatory)][string]$ModFolder,
      [Parameter(Mandatory)][string]$LegacySave)
$ErrorActionPreference = 'Stop'
$source = (Resolve-Path -LiteralPath $LegacySave).Path
$before = (Get-FileHash -LiteralPath $source).Hash
$work = [IO.Directory]::CreateTempSubdirectory('medicine-layout-').FullName
try {
    $copy = Join-Path $work 'historical.es3'
    Copy-Item -LiteralPath $source -Destination $copy
    if ((Get-FileHash -LiteralPath $copy).Hash -cne $before) { throw 'Historical copy digest mismatch' }
    $raw = [IO.File]::ReadAllText($copy)
    $match = [regex]::Match($raw, '"mainInvJSON"\s*:\s*("(?:\\.|[^"\\])*")')
    $inventory = (($match.Groups[1].Value -replace '\\(?=[“”‘’])','') | ConvertFrom-Json) | ConvertFrom-Json -AsHashtable
    $oldId = 'PE_pharma_certifier_2026_11_07'
    $layout = 'PE_CERTIFIER_LAYOUT_V3'
    $root = @($inventory.saveItems | Where-Object { $_.identifier -ceq $oldId -and $_._keys -ccontains $layout -and $_.childItems.Count -gt 0 })[0]
    if (!$root) { throw 'Need a historical certifier with its layout tag and saved contents' }
    $byUuid = @{}
    foreach ($row in $inventory.saveItems) { $byUuid[[long]$row.uuid] = $row }
    $rows = @($root) + @(foreach ($uuid in $root.childItems) { $byUuid[[long]$uuid] })
    if (@($rows | Select-Object -Skip 1 | Where-Object { $_.childItems.Count }).Count) { throw 'Unexpected deeper contents in layout fixture' }
    # The headless host has no Unity canvas. Preserve the actual inventory graph that the
    # shipping CreateWindow supplies to the host; replace only graphical widget creation.
    Add-Type -TypeDefinition @'
using System;
using System.Reflection;
using System.Collections;
using System.Runtime.Serialization;
public static class LayoutWidgets {
    static object Blank(Type t) => FormatterServices.GetUninitializedObject(t);
    static FieldInfo Field(Type t,string n) => t.GetField(n,BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic);
    public static object Panel(Type type,object content,string role) {
        var p=Blank(type); Field(type,"role").SetValue(p,role); Field(type,"<content>k__BackingField").SetValue(p,content); return p;
    }
    public static object Window(Type type,Array panels) {
        var rowType=type.Assembly.GetType("MachineryPanelRow"); var row=Blank(rowType);
        var field=Field(rowType,"panels"); var list=(IList)Activator.CreateInstance(field.FieldType);
        foreach(var panel in panels) list.Add(panel);
        field.SetValue(row,list);
        var w=Blank(type); Field(type,"<childElement>k__BackingField").SetValue(w,row);
        var parents=Field(type,"<parentItems>k__BackingField"); parents.SetValue(w,Activator.CreateInstance(parents.FieldType)); return w;
    }
}
'@ -CompilerOptions '/nowarn:SYSLIB0050'
    $prepare = {
        param($module)
        foreach ($op in @(@('MachineHelper','Panel','panel'),@('MachineHelper','PowerPanel','battery'),
            @('MachineHelper','CreateMachineryWindow','window'),@('MachineryPanel','SetMinWidth','self'),
            @('PixelWindow','Validate','noop'),@('PixelWindow','IsVisible','false'),@('GameSlotInventory','Validate','noop'),
            @('PixelElement','SetRenderingParent','true'))) {
            foreach ($method in $module.GetType($op[0]).Methods | Where-Object Name -ceq $op[1]) {
                if ($op[2] -eq 'window' -and $method.Parameters.Count -ne 2) { continue }
                $method.Body=[Mono.Cecil.Cil.MethodBody]::new($method)
                $il=$method.Body.GetILProcessor()
                if ($op[2] -in 'panel','battery','window') {
                    $il.Emit([Mono.Cecil.Cil.OpCodes]::Ldtoken,$method.ReturnType)
                    $il.Emit([Mono.Cecil.Cil.OpCodes]::Call,$module.ImportReference([Type].GetMethod('GetTypeFromHandle')))
                    if ($op[2] -eq 'panel') { $il.Emit([Mono.Cecil.Cil.OpCodes]::Ldarg_1); $il.Emit([Mono.Cecil.Cil.OpCodes]::Ldarg_2) }
                    if ($op[2] -eq 'battery') { $il.Emit([Mono.Cecil.Cil.OpCodes]::Ldarg_0); $il.Emit([Mono.Cecil.Cil.OpCodes]::Ldstr,'power') }
                    if ($op[2] -eq 'window') { $il.Emit([Mono.Cecil.Cil.OpCodes]::Ldarg_1) }
                    $helper = if ($op[2] -eq 'window') { 'Window' } else { 'Panel' }
                    $il.Emit([Mono.Cecil.Cil.OpCodes]::Call,$module.ImportReference([LayoutWidgets].GetMethod($helper)))
                    $il.Emit([Mono.Cecil.Cil.OpCodes]::Castclass,$method.ReturnType)
                } elseif ($op[2] -eq 'self') { $il.Emit([Mono.Cecil.Cil.OpCodes]::Ldarg_0) }
                elseif ($op[2] -eq 'true') { $il.Emit([Mono.Cecil.Cil.OpCodes]::Ldc_I4_1) }
                elseif ($op[2] -eq 'false') { $il.Emit([Mono.Cecil.Cil.OpCodes]::Ldc_I4_0) }
                $il.Emit([Mono.Cecil.Cil.OpCodes]::Ret)
            }
        }
    }
    . (Join-Path $PSScriptRoot 'ItemHarness.ps1') -GameRoot $GameRoot -ModFolder $ModFolder -SaveRoundTrip -PrepareSaveModule $prepare
    $store = [PlayerStore]::Instance
    [GraphHandler].GetField('<windowGraphNodeRoots>k__BackingField',$static).SetValue($null,[Collections.Generic.List[GraphNodeWindow]]::new())
    $store.ActivePermits = [Activator]::CreateInstance([PlayerStore].GetField('ActivePermits',$inst).FieldType)
    $store.savedItemFeatureList = [Collections.Generic.List[ItemFeature]]::new()
    # Converter billing reads the reactor perk even when the store has no reactor.
    $store.startingPerks = [Collections.Generic.List[StartingPerk]]::new()
    $store.soldItemsTracker = [Collections.Generic.List[SoldItem]]::new()
    $store.networkUpgrade = [Collections.Generic.Dictionary[string,NetworkUpgrade]]::new()
    $package = [LoadedMod]::new()
    $package.Manifest = [ModManifest]::new()
    $package.Manifest.ID = 'MedicineCraftingbyKuon'
    $package.FolderPath = (Resolve-Path -LiteralPath $ModFolder).Path
    $package.Assembly = $mod
    $package.IsEnabled = $true
    [ModLoader].GetField('mods',$static).GetValue($null).Add($package)
    $entry = [Activator]::CreateInstance($mod.GetType('MedicineCraftingbyKuon.Entry'))
    $entry.OnEnable()
    $directory = [Runtime.Serialization.FormatterServices]::GetUninitializedObject([ModItemDirectory])
    $factories = [Collections.Generic.Dictionary[string,Func[GameItem]]]::new()
    [ModItemDirectory].GetProperty('factoryDictionary',$inst).SetValue($directory,$factories)
    [ModHook].GetField('OnModItemDirectoryInit',$static).GetValue($null).Invoke($directory)
    $directories = [DirectoryMaster].GetProperty('directories',$static).GetValue($null)
    $directories[[GameItem]] = [Collections.Generic.List[object]]::new()
    $directories[[GameItem]].Add($directory)
    $catalog=$mod.GetType('MedicineCraftingbyKuon.MedicineCatalog')
    $machineId=$catalog.GetField('Certifier',$static).GetRawConstantValue()
    $plateId=$catalog.GetField('CarmichealPlate',$static).GetRawConstantValue()
    $kind=$mod.GetType('MedicineCraftingbyKuon.CertificateMachine')
    $controllers=[Collections.Generic.List[object]]::new()
    function Blank([Type]$type) { [Runtime.Serialization.FormatterServices]::GetUninitializedObject($type) }
    function Headless-Certifier {
        $unit=Item $machineId
        $controller=Blank $kind
        $kind.GetField('machine',$inst).SetValue($controller,$unit)
        foreach ($name in 'battery','modules','drugs','plate','chip') {
            $field=$kind.GetField($name,$inst)
            $inv=Blank $field.FieldType
            if ($inv -is [GameGridInventory]) {
                [GameGridInventory].GetField('items',$inst).SetValue($inv,[Collections.Generic.List[GameItem]]::new())
                $null=$inv.SetShape(4,6)
            }
            $field.SetValue($controller,$inv)
        }
        $language=[Activator]::CreateInstance($mod.GetType('MedicineCraftingbyKuon.MachineWindowLanguage'),$true)
        $window=$kind.GetMethod('CreateWindow',$inst).Invoke($controller,@($language,$null))
        $null=$unit.SetContentWindow($window)
        $controllers.Add($controller)
        return $unit
    }
    $factories[$machineId]=[Func[GameItem]]{ Headless-Certifier }
    $factories[$oldId]=$factories[$machineId]
    $factories[$plateId]=[Func[GameItem]]{ Item $plateId }
    $factories['PE_pharma_certificate_2026_11_07']=$factories[$plateId]
    $factories['PE_network_registration_chip']=[Func[GameItem]]{ Item 'PE_network_registration_chip' }
    $pillId=$catalog.GetField('LoosePill',$static).GetRawConstantValue()
    $factories[$pillId]=[Func[GameItem]]{ Item $pillId }
    $printedId=$catalog.GetField('LicensedPill',$static).GetRawConstantValue()
    $factories[$printedId]=[Func[GameItem]]{ Item $printedId }
    # Vanilla module/battery item graphics and the power source implementation live outside the topology under test.
    # GetNewClosure uses a module scope where Item can resolve to Get-Item.
    $makeItem = ${function:Item}
    foreach ($row in $rows | Select-Object -Skip 1) {
        $sku = [string]$row.identifier
        if (!$factories.ContainsKey($sku)) { $factories[$sku] = [Func[GameItem]]{ & $makeItem $sku }.GetNewClosure() }
    }
    function Restore-Fields($obj, $encoded) {
        foreach ($field in $obj.GetType().GetFields($inst)) {
            if (!$encoded.Contains($field.Name)) { continue }
            $value = $encoded[$field.Name]
            switch ($field.Name) {
                { $_ -in 'itemShape','itemModifiedShape' } {
                    $shape = [GridShapeBuilder]::new()
                    Restore-Fields $shape $value
                    $field.SetValue($obj,$shape)
                    continue
                }
                '_values' {
                    $tags = [Collections.Generic.List[TagState]]::new()
                    foreach ($saved in $value) {
                        $tag = [Runtime.Serialization.FormatterServices]::GetUninitializedObject([TagState])
                        Restore-Fields $tag $saved
                        $tags.Add($tag)
                    }
                    $field.SetValue($obj,$tags)
                    continue
                }
                default { $field.SetValue($obj,[Management.Automation.LanguagePrimitives]::ConvertTo($value,$field.FieldType)) }
            }
        }
    }
    function Get-NodeRows($item) {
        $nodes = [SaveManager]::EncodeNodes($item)
        foreach ($node in $nodes) { $node.OnBeforeSerialize() }
        return ,$nodes
    }
    function Compare-Inventory($nodes, $original) {
        $children = @{}
        foreach ($n in $nodes) { $children[[long]$n.uuid] = $n }
        $r = $nodes[0]
        for ($i = 0; $i -lt $r.childItems.Count; $i++) {
            $child = $children[$r.childItems[$i]]
            $id = $child.uniqueId
            if ($original) {
                $old = @($rows | Where-Object uniqueId -eq $id)
                if ($old.Count -ne 1 -or $old[0].unitCount -ne $child.unitCount) { throw "Lost original child $id" }
                $index = [Array]::IndexOf([object[]]$root.childItems,$old[0].uuid)
                $placement=$old[0].itemModifiedShape
                if ($index -lt 0 -or $root.childItemInventoryNode[$index] -ne $r.childItemInventoryNode[$i] -or
                    $placement['<minX>k__BackingField'] -ne $child.itemModifiedShape.minX -or
                    $placement['<minY>k__BackingField'] -ne $child.itemModifiedShape.minY) { throw "Child $id moved inventories or cells" }
            }
            "$id/$($child.unitCount)/$($r.childItemInventoryNode[$i])/$($child.itemModifiedShape.minX),$($child.itemModifiedShape.minY)"
        }
    }
    $results = [Collections.Generic.List[object]]::new()
    foreach ($withMarker in $true,$false) {
        $nodes = [Collections.Generic.List[SaveItemNode]]::new()
        foreach ($row in $rows) {
            $node = [SaveItemNode]::new()
            Restore-Fields $node $row
            $node.OnAfterDeserialize()
            if (!$withMarker -and $node.uniqueId -eq $root.uniqueId) { [void]$node.itemState.dict.Remove($layout) }
            $nodes.Add($node)
        }
        try { $machine = [SaveManager]::DecodeNodes($nodes) }
        catch { throw $_.Exception.GetBaseException().ToString() }
        $encoded = Get-NodeRows $machine
        if ($machine.uniqueId -ne $root.uniqueId -or $encoded.Count -ne $rows.Count) { throw "Native decode changed item identities or count" }
        $membership = @(Compare-Inventory $encoded $true | Sort-Object)
        if ($machine.IsTag($layout) -ne $withMarker) {throw 'A/B layout perturbation did not reach the native machine'}
        $controller=$controllers[$controllers.Count - 1]
        $tray=$kind.GetField('drugs',$inst).GetValue($controller)
        $battery=$kind.GetField('battery',$inst).GetValue($controller).childItem
        $chip=$kind.GetField('chip',$inst).GetValue($controller).childItem
        if ($tray -ne [MachineHelper]::GetBodyStorage($machine,2) -or $chip.uniqueId -ne 132466 -or $battery.uniqueId -ne 14619) {
            throw 'Shipped window did not restore the historical sockets'
        }
        $stock=@('PE_CERTIFIER_CARMICHEAL_UL','PE_CERTIFIER_PASTEL_UL') | ForEach-Object {$machine.GetTagReadonly($_).GetLong()}
        if (($stock -join ',') -ne '10,210') {throw 'Historical isotope balances lost'}
        $progress='PE_CERTIFIER_TRAY_INGOTS'
        $fillFrom=0
        foreach ($ingots in 0,3,4,7,8) {
            $null=$machine.state.GetTag($progress).Enable().SetInt($ingots)
            $machine.ValidateShapeState()
            $null=$kind.GetMethod('ResizeTray',$inst).Invoke($controller,@($machine))
            $width=4*(1+[int][math]::Floor($ingots/4))
            if ($tray.inventoryShape.width -ne $width -or $tray.inventoryShape.height -ne 6) {throw "Bad tray dimensions $($tray.inventoryShape.width)x$($tray.inventoryShape.height) at $ingots ingots / effective $($machine.GetTagReadonly($progress).GetInt())"}
            for ($x=$fillFrom;$x -lt $width;$x++) {
                for ($y=0;$y -lt 6;$y++) {
                    $pill=Item $pillId
                    $pill.uniqueId=2100000000+$x*6+$y
                    $shape=[GridShapeBuilder]::new().SetDataFill(1,1).SetPosition($x,$y).Build()
                    $null=$pill.SetShape($shape)
                    [GameItem].GetProperty('modifiedShape',$inst).SetValue($pill,$shape.Clone())
                    $null=CallBrand 'MarkOutput' @($pill)
                    if (!$tray.UncheckedAccept($pill)) {throw "Failed to fill tray at ($x,$y)"}
                }
            }
            $fillFrom=$width
            if ($tray.childItems.Count -ne $width*6) {throw 'Full tray lost contents during expansion'}
        }
        $null=$battery.state.GetTag('CURRENT_CONVERTER_ON_BOOL').Enable().SetBool($true)
        $battery.ValidateShapeState()
        $store.playerCash=10000
        $ops=$kind.GetProperty('Operations',$inst).GetValue($controller)
        $mode=$mod.GetType('MedicineCraftingbyKuon.CertificationMode')
        $plan=$ops.GetType().GetMethod('Preview',$inst).Invoke($ops,@([Enum]::Parse($mode,'Print')))
        $issue=$plan.GetType().GetField('Issue',$inst).GetValue($plan)
        $charge=$plan.GetType().GetField('Power',$inst).GetValue($plan)
        if ($issue.ToString() -ne 'None' -or $plan.GetType().GetField('Count',$inst).GetValue($plan) -ne 72) {throw "Full print batch blocked: $issue"}
        if (!$ops.GetType().GetMethod('Commit',$inst).Invoke($ops,@($plan))) {throw 'Full tray print failed'}
        $credits=[CurrentConverterHelper].GetMethod('ToCredits',$static).Invoke($null,@($charge,[CurrentConverterHelper]::GetRate($battery)))
        if ($credits -le 0 -or $store.playerCash -ne (10000-$credits)) {throw 'Full batch converter debit changed'}
        $full=Get-NodeRows $machine
        $filled=@(Compare-Inventory $full $false | Sort-Object)
        if (@($full | Where-Object identifier -ceq $printedId).Count -ne 72) {throw 'Expected 72 printed pills on disk nodes'}
        if ($full.Count -ne 79) {throw "Expected the machine, six historical children, and 72 pills"}
        for ($x=0;$x -lt 12;$x++) {
            for ($y=0;$y -lt 6;$y++) {
                $position="$(2100000000+$x*6+$y)/1/4/$x,$y"
                if ($filled -cnotcontains $position) {throw "Expanded tray placement lost: $position"}
            }
        }
        foreach ($node in $full) {
            $node.itemState=$null
            $node.OnAfterDeserialize()
        }
        $again=[SaveManager]::DecodeNodes($full)
        $restored=$controllers[$controllers.Count - 1]
        $null=$kind.GetMethod('ResizeTray',$inst).Invoke($restored,@($again))
        $loaded=Get-NodeRows $again
        if ($again.GetTagReadonly($progress).GetInt() -ne 8 -or [MachineHelper]::GetBodyStorage($again,2).inventoryShape.width -ne 12 -or
            @($loaded | Where-Object identifier -ceq $printedId).Count -ne 72 -or
            (Compare-Object $filled @(Compare-Inventory $loaded $false | Sort-Object))) {throw 'Expanded full tray changed across native save/load'}
        $results.Add([pscustomobject]@{ Membership=$membership -join ';'; Filled=$filled -join ';'; Power=$charge; Credits=$credits })
    }
    if ($results[0].Membership -cne $results[1].Membership -or $results[0].Filled -cne $results[1].Filled -or $results[0].Power -ne $results[1].Power -or $results[0].Credits -ne $results[1].Credits) { throw 'Layout changed when the historical marker was omitted' }
    "Compared native decode/encode of certifier #$($root.uniqueId) and its saved children: $($results[0].Membership)"
    "Both variants retained the 4/8/12-column tray, 72 occupied cells, print operation ($($results[0].Power) kJ, $($results[0].Credits) credits), and second decode."
}
finally {
    if ((Get-FileHash -LiteralPath $source).Hash -cne $before) { throw 'Historical source changed during test' }
    $absolute = [IO.DirectoryInfo]::new($work)
    if ($absolute.Parent.FullName -eq [IO.Path]::TrimEndingDirectorySeparator([IO.Path]::GetTempPath()) -and $absolute.Name.StartsWith('medicine-layout-')) {
        Remove-Item -LiteralPath $absolute.FullName -Force -Recurse
    }
    "Historical source SHA-256 unchanged: $before"
}
