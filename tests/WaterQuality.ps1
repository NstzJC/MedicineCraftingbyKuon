#requires -Version 7.0
param([string]$ModFolder, [string]$GameRoot = $env:PROBABLY_STOLEN_DIR,
    [ValidateSet('Lifecycle','ColdLocale','Chemistry','ChemistryEarly','ChemistryCold','Items','Supply','Faults','Coverage','Scan','Config')][string]$Audit, [string]$LocaleGuardSource)
$ErrorActionPreference = 'Stop'
if (!$GameRoot) { throw 'Pass -GameRoot or set PROBABLY_STOLEN_DIR.' }
if (!$ModFolder) { $ModFolder = Join-Path $PSScriptRoot '../src/bin/MedicineCraftingbyKuon' }
$root = (Resolve-Path -LiteralPath $GameRoot).Path
$managed = Join-Path $root 'Probably Stolen_Data/Managed'
$mod = (Resolve-Path -LiteralPath (Join-Path $ModFolder 'MedicineCraftingbyKuon.dll')).Path
# The game's GridShape interface uses members unsupported by the Framework 4 compiler.
$roslyn = dotnet msbuild (Join-Path $PSScriptRoot '../src/MedicineCraftingbyKuon.csproj') -nologo -getProperty:RoslynTargetsPath
$csc = (Resolve-Path -LiteralPath (Join-Path $roslyn 'bincore/csc.dll')).Path
if ($LocaleGuardSource) { $LocaleGuardSource = (Resolve-Path -LiteralPath $LocaleGuardSource).Path }
$dir = [IO.Directory]::CreateTempSubdirectory('medicine-water-').FullName
$resolver = $null
$probe = $null
Push-Location -LiteralPath $dir
try {
    $refs = 'mscorlib','netstandard','System','System.Core','System.Xml','System.Xml.Linq','0Harmony','Assembly-CSharp','UnityEngine.CoreModule','UnityEngine.AudioModule','UnityEngine.UI','Unity.Localization','Unity.ResourceManager'
    if ($Audit -eq 'Config') { $refs += 'Newtonsoft.Json' }
    $refs = $refs | ForEach-Object { '/reference:' + (Join-Path $managed "$_.dll") }
    if ($LocaleGuardSource) {
        & dotnet $csc /nologo /noconfig /nostdlib+ /target:library /out:LiquidLocaleGuard.dll @refs $LocaleGuardSource
        if ($LASTEXITCODE) { throw 'Could not compile the supplied Liquid Locale Guard source.' }
    }
    $probeSources = @((Join-Path $PSScriptRoot 'WaterQualityProbe.cs'), (Join-Path $PSScriptRoot 'MachineWindowProbe.cs'), (Join-Path $PSScriptRoot 'LocaleOperations.cs'))
    $defines = @()
    if ($Audit) {
        $sourceName = switch ($Audit) {
            { $_ -in 'ChemistryEarly','ChemistryCold' } { 'Chemistry' }
            { $_ -in 'Faults','Coverage' } { 'Diagnostics' }
            default { $Audit }
        }
        $probeSources += Join-Path $PSScriptRoot ("Audit{0}.cs" -f $sourceName)
        if ($Audit -eq 'Items') { $probeSources += Join-Path $PSScriptRoot 'AuditPurityPrices.cs' }
        $defines += "/define:AUDIT_$($Audit.ToUpperInvariant())"
    }
    & dotnet $csc /nologo /noconfig /nostdlib+ /platform:x64 /out:WaterQualityProbe.exe @defines @refs @probeSources
    if ($LASTEXITCODE) { throw "Could not compile the water quality probe ($LASTEXITCODE)." }
    Copy-Item -LiteralPath $mod -Destination $dir
    $package = Split-Path -LiteralPath $mod
    Copy-Item -LiteralPath (Join-Path $package 'manifest.xml') -Destination $dir
    $legacy = Get-Content (Join-Path $PSScriptRoot 'fixtures/Balance.Revision18.json') -Raw | ConvertFrom-Json -AsHashtable
    $immune = $legacy.Recipes | Where-Object { $_.Id -ceq 'PE_immunivax' }
    $immune.Volume = 4200
    $immune.ReactionPercentPerSecond = 8
    $immune.RawPrice = 350
    $legacy.UpgradeCosts[1] = 1750
    $legacy | ConvertTo-Json -Depth 12 | Set-Content (Join-Path $dir 'Balance.Revision18.json')
    $balance = Get-Content -LiteralPath (Join-Path $package 'Balance.json') -Raw | ConvertFrom-Json -AsHashtable
    $balance['Prices']['CentrifugePrice'] = 71
    $balance | ConvertTo-Json -Depth 16 | Set-Content -LiteralPath (Join-Path $dir 'Balance.json')
    Copy-Item -LiteralPath (Join-Path $package 'Localization') -Destination $dir -Recurse
    Copy-Item -LiteralPath (Join-Path $package 'Books/certification_guide.json') -Destination $dir
    $null = [Reflection.Assembly]::LoadFrom((Join-Path $managed 'Unity.Burst.Cecil.dll'))
    $resolver = [Mono.Cecil.DefaultAssemblyResolver]::new()
    $resolver.AddSearchDirectory($managed)
    $options = [Mono.Cecil.ReaderParameters]::new()
    $options.AssemblyResolver = $resolver
    $probe = [Mono.Cecil.ModuleDefinition]::ReadModule((Join-Path $dir 'WaterQualityProbe.exe'))
    $checks = $probe.GetType('WaterQualityChecks')

    # Keep the shipped MOD, buyers, features and Harmony untouched. Substitute
    # localization readiness and the scene services needed by Mono during compilation.
    $nativeServices = @{
        'UnityEngine.CoreModule' = @{
            'Application' = 'get_dataPath','get_isEditor'
            'Debug' = 'Log','LogWarning'
            'Object' = 'Destroy','SetName','GetName'
            'Sprite' = 'get_rect_Injected','get_pixelsPerUnit','get_texture','get_pivot_Injected'
            'Component' = 'get_gameObject'
            'Time' = 'get_unscaledTime','get_unscaledTimeAsDouble','get_unscaledDeltaTime','get_frameCount'
            'ColorUtility' = 'DoTryParseHtmlColor'
            'Random' = 'RandomRangeInt'
            'GameObject' = 'SetActive','get_activeSelf','get_transform','Find','Internal_CreateGameObject'
            'Transform' = 'get_childCount','GetChild','SetAsLastSibling'
            'RectTransform' = 'get_sizeDelta_Injected','get_anchoredPosition_Injected','set_anchoredPosition_Injected','set_sizeDelta_Injected'
            'Behaviour' = 'set_enabled','get_enabled'
        }
        'UnityEngine.UIModule' = @{ 'Canvas' = 'get_scaleFactor' }
        'UnityEngine.AudioModule' = @{ 'AudioSource' = 'PlayHelper' }
    }
    if ($Audit -in 'Lifecycle','ColdLocale','Config','Items','Chemistry') {
        $nativeServices['UnityEngine.CoreModule']['Application'] += 'get_persistentDataPath'
    }
    if ($Audit -eq 'Items') {
        $nativeServices['UnityEngine.CoreModule']['Sprite'] += 'get_border_Injected'
    }
    if ($Audit -eq 'Config') {
        $nativeServices['UnityEngine.JSONSerializeModule'] = @{ 'JsonUtility' = 'ToJsonInternal','FromJsonInternal' }
    }
    if ($Audit -eq 'Chemistry') {
        $nativeServices['UnityEngine.AudioModule']['AudioSource'] = 'PlayHelper','set_clip'
    }
    $sceneAssemblies = @('Assembly-CSharp','Unity.Localization') + $nativeServices.Keys
    if ($Audit -eq 'Scan') { $sceneAssemblies = @('UnityEngine.CoreModule') }
    foreach ($dll in $sceneAssemblies) {
        $module = [Mono.Cecil.ModuleDefinition]::ReadModule((Join-Path $managed "$dll.dll"), $options)
        try {
            switch ($dll) {
                'Assembly-CSharp' {
                    $loc = $module.GetType('LocHelper')
                    foreach ($name in 'Get','GetCurrentLocaleCode','ResolveStartupLocale') {
                        $method = $loc.Methods | Where-Object Name -eq $name
                        $method.Body = [Mono.Cecil.Cil.MethodBody]::new($method)
                        $il = $method.Body.GetILProcessor()
                        if ($name -eq 'Get') {
                            $il.Emit([Mono.Cecil.Cil.OpCodes]::Ldarg_1)
                            $il.Emit([Mono.Cecil.Cil.OpCodes]::Call, $module.ImportReference(($checks.Methods | Where-Object Name -eq 'Translate')))
                        } else {
                            $field = if ($name -eq 'GetCurrentLocaleCode') { 'Locale' } else { 'WantedLocale' }
                            $il.Emit([Mono.Cecil.Cil.OpCodes]::Ldsfld, $module.ImportReference(($checks.Fields | Where-Object Name -eq $field)))
                        }
                        $il.Emit([Mono.Cecil.Cil.OpCodes]::Ret)
                    }
                    # Layout needs a live canvas. Use a scale of one as in CertificationDisplayAndDose.
                    $addText = $module.GetType('RichTextBuilder').Methods | Where-Object { $_.Name -eq 'Add' -and $_.Parameters.Count -gt 2 }
                    $il = $addText.Body.GetILProcessor()
                    $scale = $addText.Body.Instructions | Where-Object { $_.Operand -is [Mono.Cecil.MethodReference] -and $_.Operand.FullName -eq 'System.Single UnityEngine.Canvas::get_scaleFactor()' }
                    $il.Remove($scale.Previous.Previous)
                    $il.Remove($scale.Previous)
                    $il.Replace($scale, $il.Create([Mono.Cecil.Cil.OpCodes]::Ldc_R4, [single]1))
                }
                'Unity.Localization' {
                    $ls = $module.GetType('UnityEngine.Localization.Settings.LocalizationSettings')
                    $selected = $ls.Methods | Where-Object Name -eq 'get_SelectedLocale'
                    $selected.Body = [Mono.Cecil.Cil.MethodBody]::new($selected)
                    $il = $selected.Body.GetILProcessor()
                    $il.Emit([Mono.Cecil.Cil.OpCodes]::Ldsfld, $module.ImportReference(($checks.Fields | Where-Object Name -eq 'SelectedLocale')))
                    $il.Emit([Mono.Cecil.Cil.OpCodes]::Ret)
                    $avail = $ls.Methods | Where-Object Name -eq 'get_AvailableLocales'
                    $avail.Body = [Mono.Cecil.Cil.MethodBody]::new($avail)
                    $il = $avail.Body.GetILProcessor()
                    $il.Emit([Mono.Cecil.Cil.OpCodes]::Call, $module.ImportReference(($checks.Methods | Where-Object Name -eq 'GetAvailableLocales')))
                    $il.Emit([Mono.Cecil.Cil.OpCodes]::Ret)
                    $sdb = $ls.Methods | Where-Object Name -eq 'get_StringDatabase'
                    $sdb.Body = [Mono.Cecil.Cil.MethodBody]::new($sdb)
                    $il = $sdb.Body.GetILProcessor()
                    $il.Emit([Mono.Cecil.Cil.OpCodes]::Ldsfld, $module.ImportReference(($checks.Fields | Where-Object Name -eq 'StringDatabase')))
                    $il.Emit([Mono.Cecil.Cil.OpCodes]::Ret)
                    $dbType = $module.GetType('UnityEngine.Localization.Settings.LocalizedStringDatabase')
                    $getStr = $dbType.Methods | Where-Object {
                        $_.Name -eq 'GetLocalizedString' -and $_.Parameters.Count -eq 5 -and
                        $_.Parameters[0].ParameterType.Name -eq 'TableReference' -and
                        $_.Parameters[2].ParameterType.Name -eq 'Locale'
                    } | Select-Object -First 1
                    $getStr.Body = [Mono.Cecil.Cil.MethodBody]::new($getStr)
                    $il = $getStr.Body.GetILProcessor()
                    $il.Emit([Mono.Cecil.Cil.OpCodes]::Ldarg_2)
                    $il.Emit([Mono.Cecil.Cil.OpCodes]::Ldarg_3)
                    $il.Emit([Mono.Cecil.Cil.OpCodes]::Call, $module.ImportReference(($checks.Methods | Where-Object Name -eq 'TranslateForLocale')))
                    $il.Emit([Mono.Cecil.Cil.OpCodes]::Ret)
                    $method = $ls.Methods | Where-Object Name -eq 'get_InitializationOperation'
                    $method.Body = [Mono.Cecil.Cil.MethodBody]::new($method)
                    $ops = $probe.GetType('LocaleOperations')
                    $il = $method.Body.GetILProcessor()
                    $il.Emit([Mono.Cecil.Cil.OpCodes]::Call, $module.ImportReference(($ops.Methods | Where-Object Name -eq 'Initialization')))
                    $il.Emit([Mono.Cecil.Cil.OpCodes]::Ret)
                    $getTable = $module.GetType('UnityEngine.Localization.Settings.LocalizedDatabase`2').Methods | Where-Object Name -eq 'GetTableAsync'
                    $getTable.Body = [Mono.Cecil.Cil.MethodBody]::new($getTable)
                    $il = $getTable.Body.GetILProcessor()
                    $il.Emit([Mono.Cecil.Cil.OpCodes]::Ldarg_1)
                    $il.Emit([Mono.Cecil.Cil.OpCodes]::Call, $module.ImportReference(($ops.Methods | Where-Object Name -eq 'Table')))
                    $il.Emit([Mono.Cecil.Cil.OpCodes]::Unbox_Any, $getTable.ReturnType)
                    $il.Emit([Mono.Cecil.Cil.OpCodes]::Ret)
                }
                default {
                    foreach ($service in $nativeServices[$dll].GetEnumerator()) {
                        $type = $module.GetType('UnityEngine.' + $service.Key)
                        foreach ($method in $type.Methods | Where-Object Name -in $service.Value) {
                            $method.ImplAttributes = [Mono.Cecil.MethodImplAttributes]::IL
                            $method.Body = [Mono.Cecil.Cil.MethodBody]::new($method)
                            $il = $method.Body.GetILProcessor()
                            if ($method.Name -in 'ToJsonInternal','FromJsonInternal') {
                                # Only the engine-native JSON codec is unavailable in scene-free Mono.
                                foreach ($arg in $method.Parameters) { $il.Emit([Mono.Cecil.Cil.OpCodes]::Ldarg, $arg) }
                                $il.Emit([Mono.Cecil.Cil.OpCodes]::Call, $module.ImportReference(($checks.Methods | Where-Object Name -eq $method.Name)))
                                $il.Emit([Mono.Cecil.Cil.OpCodes]::Ret)
                                continue
                            }
                            if ($method.Name -eq 'get_scaleFactor') {
                                $il.Emit([Mono.Cecil.Cil.OpCodes]::Ldc_R4, [single]1)
                                $il.Emit([Mono.Cecil.Cil.OpCodes]::Ret)
                                continue
                            }
                            if ($method.Name -eq 'RandomRangeInt') {
                                $il.Emit([Mono.Cecil.Cil.OpCodes]::Ldarg_0)
                                if ($Audit -eq 'Items') {
                                    $il.Emit([Mono.Cecil.Cil.OpCodes]::Ldarg_1)
                                    $il.Emit([Mono.Cecil.Cil.OpCodes]::Call,$module.ImportReference(($checks.Methods | Where-Object Name -eq 'DrawItemTestInt')))
                                }
                                $il.Emit([Mono.Cecil.Cil.OpCodes]::Ret)
                                continue
                            }
                            if ($method.Name -eq 'get_dataPath') {
                                # Supply Unity's actual installation path to the console command in this scene-free process.
                                $il.Emit([Mono.Cecil.Cil.OpCodes]::Ldsfld, $module.ImportReference(($checks.Fields | Where-Object Name -eq 'GameDataFolder')))
                                $il.Emit([Mono.Cecil.Cil.OpCodes]::Ret)
                                continue
                            }
                            if ($method.Name -eq 'get_persistentDataPath') {
                                $il.Emit([Mono.Cecil.Cil.OpCodes]::Ldsfld, $module.ImportReference(($checks.Fields | Where-Object Name -eq 'AuditProfileRoot')))
                                $il.Emit([Mono.Cecil.Cil.OpCodes]::Ret)
                                continue
                            }
                            if ($method.Name -eq 'PlayHelper') {
                                $il.Emit([Mono.Cecil.Cil.OpCodes]::Ldarg_0)
                                $il.Emit([Mono.Cecil.Cil.OpCodes]::Call, $module.ImportReference(($checks.Methods | Where-Object Name -eq 'RecordAudio')))
                            }
                            foreach ($out in $method.Parameters | Where-Object IsOut) {
                                $il.Emit([Mono.Cecil.Cil.OpCodes]::Ldarg, $out)
                                $il.Emit([Mono.Cecil.Cil.OpCodes]::Initobj, $out.ParameterType.ElementType)
                            }
                            if ($method.ReturnType.FullName -ne 'System.Void') {
                                $method.Body.InitLocals = $true
                                $method.Body.Variables.Add([Mono.Cecil.Cil.VariableDefinition]::new($method.ReturnType))
                                $il.Emit([Mono.Cecil.Cil.OpCodes]::Ldloc_0)
                            }
                            $il.Emit([Mono.Cecil.Cil.OpCodes]::Ret)
                        }
                    }
                }
            }
            $module.Write((Join-Path $dir "$dll.dll"))
        } finally { $module.Dispose() }
    }
    function Run-Locale([string]$language) {
        & (Join-Path $dir 'WaterQualityProbe.exe') $root $language $package
        if ($LASTEXITCODE) { throw "Water quality regression failed for $language ($LASTEXITCODE)." }
    }
    $languages = 'zh','en','ru','fr','es','de','ja','pl'
    if ($Audit -eq 'ChemistryCold') {
        $previousMode = $env:MEDICINE_AUDIT_CHEMISTRY_MODE
        try {
            foreach ($mode in 'Vanilla','Release','Ablated','Candidate') {
                $env:MEDICINE_AUDIT_CHEMISTRY_MODE = $mode
                Run-Locale 'zh'
            }
        } finally { $env:MEDICINE_AUDIT_CHEMISTRY_MODE = $previousMode }
    } elseif ($Audit -eq 'ColdLocale') {
        $previousOrder = $env:MEDICINE_GUARD_ORDER
        try {
            $orders = if ($LocaleGuardSource) { 'off','before','after' } else { 'off' }
            foreach ($order in $orders) {
                $env:MEDICINE_GUARD_ORDER = $order
                foreach ($language in $languages) { Run-Locale $language }
            }
            $env:MEDICINE_GUARD_ORDER = 'poisoned'
            Run-Locale 'zh'
        } finally { $env:MEDICINE_GUARD_ORDER = $previousOrder }
    } elseif ($Audit -eq 'Config') {
        foreach ($language in $languages) {
            Run-Locale $language
            Run-Locale $language
        }
    } elseif ($Audit -eq 'Scan') {
        Run-Locale 'zh'
    } else {
        foreach ($language in $languages) { Run-Locale $language }
    }
} finally {
    if ($probe) { $probe.Dispose() }
    if ($resolver) { $resolver.Dispose() }
    Pop-Location
    $path = [IO.Path]::GetFullPath($dir)
    if ([IO.Path]::GetDirectoryName($path) -eq [IO.Path]::TrimEndingDirectorySeparator([IO.Path]::GetTempPath()) -and
        [IO.Path]::GetFileName($path).StartsWith('medicine-water-')) {
        Remove-Item -LiteralPath $path -Recurse -Force
    }
}
