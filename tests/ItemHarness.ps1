#requires -Version 7.0
param([string]$GameRoot,[string]$ModFolder,[switch]$SaveRoundTrip,[scriptblock]$PrepareSaveModule)
$m = (Resolve-Path -LiteralPath (Join-Path $GameRoot 'Probably Stolen_Data/Managed')).Path
# Substitute native Unity services in a private in-memory copy and record machine sound requests.
# The native rich-text layout and the inventory, certification and transaction code run as shipped.
$null=[Reflection.Assembly]::LoadFrom((Join-Path $m 'Unity.Burst.Cecil.dll'))
$context=[Runtime.Loader.AssemblyLoadContext]::Default
$context.add_Resolving([Func[Runtime.Loader.AssemblyLoadContext,Reflection.AssemblyName,Reflection.Assembly]]{
    param($ctx,$name)
    if ($name.Name.EndsWith('.resources')) { return $null }
    $path=[IO.Path]::Combine($m, $name.Name + '.dll')
    if ([IO.File]::Exists($path)){return $ctx.LoadFromAssemblyPath($path)}
    return $null
})
$resolver=[Mono.Cecil.DefaultAssemblyResolver]::new()
$resolver.AddSearchDirectory($m)
$options=[Mono.Cecil.ReaderParameters]::new()
$options.AssemblyResolver=$resolver
$module=[Mono.Cecil.ModuleDefinition]::ReadModule((Join-Path $m 'Assembly-CSharp.dll'),$options)
Add-Type -TypeDefinition @'
public static class MachineSoundProbe
{
    public static readonly System.Collections.Generic.List<string> Requests = new System.Collections.Generic.List<string>();
    public static bool Play(string modId, string key)
    {
        Requests.Add(modId + ":" + key);
        return true;
    }
}
public static class AddictionTreatmentProbe
{
    public static int Calls;
    public static void Treat() { Calls++; }
}
public static class IsotopeDebitProbe
{
    public static bool Decline;
    public static int Attempts;
    public static bool Reject() { if (!Decline) return false; Attempts++; return true; }
}
'@
$bytes=[IO.MemoryStream]::new()
try {
    $draw=$module.GetType('PowerHelper').Methods | Where-Object Name -ceq 'DrawPowerSource'
    $il=$draw.Body.GetILProcessor()
    $first=$draw.Body.Instructions[0]
    $il.InsertBefore($first,$il.Create([Mono.Cecil.Cil.OpCodes]::Call,$module.ImportReference([IsotopeDebitProbe].GetMethod('Reject'))))
    $il.InsertBefore($first,$il.Create([Mono.Cecil.Cil.OpCodes]::Brfalse,$first))
    $il.InsertBefore($first,$il.Create([Mono.Cecil.Cil.OpCodes]::Ldc_I4_0))
    $il.InsertBefore($first,$il.Create([Mono.Cecil.Cil.OpCodes]::Ret))
    # Button eligibility and hover text run in the host; drawing a button face needs Unity's canvas.
    foreach ($paint in $module.GetType('MachineryButton').Methods | Where-Object Name -in 'OnDisable','OnDefocus','OnReset') {
        $paint.Body = [Mono.Cecil.Cil.MethodBody]::new($paint)
        $paint.Body.GetILProcessor().Emit([Mono.Cecil.Cil.OpCodes]::Ret)
    }
    $warning=$module.GetType('Debug').Methods | Where-Object { $_.Name -eq 'LogWarning' -and $_.Parameters.Count -eq 1 }
    $warning.Body=[Mono.Cecil.Cil.MethodBody]::new($warning)
    $il=$warning.Body.GetILProcessor()
    $il.Emit([Mono.Cecil.Cil.OpCodes]::Ldarg_0)
    $il.Emit([Mono.Cecil.Cil.OpCodes]::Call,$module.ImportReference([Console].GetMethod('WriteLine',[type[]]@([object]))))
    $il.Emit([Mono.Cecil.Cil.OpCodes]::Ret)
    # Record the handoff to the game's random treatment and notification service.
    # Eligibility, callback dispatch and stack consumption still run on the actual dose.
    $treat = $module.GetType('HealthData').Methods | Where-Object Name -eq 'RemoveOneRandomAddiction'
    $treat.Body = [Mono.Cecil.Cil.MethodBody]::new($treat)
    $il = $treat.Body.GetILProcessor()
    $il.Emit([Mono.Cecil.Cil.OpCodes]::Call,$module.ImportReference([AddictionTreatmentProbe].GetMethod('Treat')))
    $il.Emit([Mono.Cecil.Cil.OpCodes]::Ret)
    $sound = $module.GetType('ModHelper').Methods | Where-Object Name -eq 'PlaySound2'
    $sound.Body=[Mono.Cecil.Cil.MethodBody]::new($sound)
    $il=$sound.Body.GetILProcessor()
    $il.Emit([Mono.Cecil.Cil.OpCodes]::Ldarg_0)
    $il.Emit([Mono.Cecil.Cil.OpCodes]::Ldarg_1)
    $il.Emit([Mono.Cecil.Cil.OpCodes]::Call,$module.ImportReference([MachineSoundProbe].GetMethod('Play')))
    $il.Emit([Mono.Cecil.Cil.OpCodes]::Ret)
    $audio = $module.GetType('AudioManager')
    $instance = $audio.Methods | Where-Object Name -eq 'get_Instance'
    $instance.Body=[Mono.Cecil.Cil.MethodBody]::new($instance)
    $il=$instance.Body.GetILProcessor()
    $il.Emit([Mono.Cecil.Cil.OpCodes]::Ldsfld,($audio.Fields | Where-Object Name -eq 'mInstance'))
    $il.Emit([Mono.Cecil.Cil.OpCodes]::Ret)
    $click = $audio.Methods | Where-Object { $_.Name -eq 'Play' -and $_.Parameters.Count -eq 1 }
    $click.Body=[Mono.Cecil.Cil.MethodBody]::new($click)
    $il=$click.Body.GetILProcessor()
    $il.Emit([Mono.Cecil.Cil.OpCodes]::Ldstr,'ui')
    $il.Emit([Mono.Cecil.Cil.OpCodes]::Ldarg_1)
    $il.Emit([Mono.Cecil.Cil.OpCodes]::Call,$module.ImportReference([MachineSoundProbe].GetMethod('Play')))
    $il.Emit([Mono.Cecil.Cil.OpCodes]::Ret)
    foreach ($method in $module.GetType('LocHelper').Methods | Where-Object Name -in 'Get','GetLocalizedOrDefault') {
        $method.Body=[Mono.Cecil.Cil.MethodBody]::new($method)
        $il=$method.Body.GetILProcessor()
        $op=if ($method.Name -eq 'Get') {[Mono.Cecil.Cil.OpCodes]::Ldarg_1} else {[Mono.Cecil.Cil.OpCodes]::Ldarg_2}
        $il.Emit($op)
        $il.Emit([Mono.Cecil.Cil.OpCodes]::Ret)
    }
    foreach ($rng in $module.GetType('RNG').Methods | Where-Object { $_.Name -in 'GetRandomIntExculsive','GetRandomInt' -and $_.Parameters.Count -eq 2 }) {
        $rng.Body=[Mono.Cecil.Cil.MethodBody]::new($rng)
        $il=$rng.Body.GetILProcessor()
        $il.Emit([Mono.Cecil.Cil.OpCodes]::Ldarg_0)
        $il.Emit([Mono.Cecil.Cil.OpCodes]::Ret)
    }
    $addText = $module.GetType('RichTextBuilder').Methods | Where-Object { $_.Name -eq 'Add' -and $_.Parameters.Count -gt 2 }
    $il = $addText.Body.GetILProcessor()
    $scale = $addText.Body.Instructions | Where-Object { $_.Operand -is [Mono.Cecil.MethodReference] -and $_.Operand.FullName -eq 'System.Single UnityEngine.Canvas::get_scaleFactor()' }
    $il.Remove($scale.Previous.Previous)
    $il.Remove($scale.Previous)
    $il.Replace($scale,$il.Create([Mono.Cecil.Cil.OpCodes]::Ldc_R4,[single]1))
    # 1.0.1 caches pricing events per Unity frame. All simulated trades share one frame.
    $pricing = $module.GetType('StoreEventManager').Methods | Where-Object Name -eq 'GetActiveEventsForPricing'
    if ($pricing) {
        $il = $pricing.Body.GetILProcessor()
        $clock = $pricing.Body.Instructions | Where-Object { $_.Operand -is [Mono.Cecil.MethodReference] -and $_.Operand.FullName -eq 'System.Int32 UnityEngine.Time::get_frameCount()' }
        $il.Replace($clock, $il.Create([Mono.Cecil.Cil.OpCodes]::Ldc_I4_0))
    }
    # The fixtures have no Unity renderer. The managed destruction flag still applies.
    $element=$module.GetType('GameItemElement')
    $alive=$element.Methods | Where-Object Name -eq 'IsDestroyed'
    $alive.Body=[Mono.Cecil.Cil.MethodBody]::new($alive)
    $il=$alive.Body.GetILProcessor()
    $il.Emit([Mono.Cecil.Cil.OpCodes]::Ldarg_0)
    $il.Emit([Mono.Cecil.Cil.OpCodes]::Ldfld,($element.Fields | Where-Object Name -eq 'destroyed'))
    $il.Emit([Mono.Cecil.Cil.OpCodes]::Ret)
    if ($SaveRoundTrip) {
        $roll=$module.GetType('RNG').Methods | Where-Object { $_.Name -eq 'Roll' -and $_.Parameters.Count -eq 1 -and $_.Parameters[0].ParameterType.FullName -eq 'System.Int32' }
        $roll.Body=[Mono.Cecil.Cil.MethodBody]::new($roll)
        $il=$roll.Body.GetILProcessor()
        $il.Emit([Mono.Cecil.Cil.OpCodes]::Ldc_I4_1)
        $il.Emit([Mono.Cecil.Cil.OpCodes]::Ret)
        $loc=$module.GetType('LocHelper').Methods | Where-Object Name -eq 'RelocalizeIfMissing'
        $loc.Body=[Mono.Cecil.Cil.MethodBody]::new($loc)
        $il=$loc.Body.GetILProcessor()
        $il.Emit([Mono.Cecil.Cil.OpCodes]::Ldarg_0)
        $il.Emit([Mono.Cecil.Cil.OpCodes]::Ret)
        $visuals = @($element.Methods | Where-Object Name -eq 'HandleInnateModSprite') +
            @($module.GetType('GameGridInventory').Methods | Where-Object Name -eq 'Validate') +
            @($module.GetType('AchievementTracker').Methods | Where-Object Name -eq 'Unlock')
        foreach ($visual in $visuals) {
            $visual.Body=[Mono.Cecil.Cil.MethodBody]::new($visual)
            $visual.Body.GetILProcessor().Emit([Mono.Cecil.Cil.OpCodes]::Ret)
        }
        # A decoded save restores the actual serialized shapes and sprite identifiers. Only
        # the scene-side object allocation and atlas graphics are replaced for the drill.
        $ctor=$element.Methods | Where-Object Name -eq '.ctor'
        $ctor.Body=[Mono.Cecil.Cil.MethodBody]::new($ctor)
        $il=$ctor.Body.GetILProcessor()
        $il.Emit([Mono.Cecil.Cil.OpCodes]::Ldarg_0)
        $il.Emit([Mono.Cecil.Cil.OpCodes]::Ldarg_1)
        $il.Emit([Mono.Cecil.Cil.OpCodes]::Ldarg_S,$ctor.Parameters[3])
        $il.Emit([Mono.Cecil.Cil.OpCodes]::Call,($module.GetType('GameItem').Methods | Where-Object Name -eq '.ctor'))
        $il.Emit([Mono.Cecil.Cil.OpCodes]::Ldarg_0)
        $il.Emit([Mono.Cecil.Cil.OpCodes]::Ldc_I4_1)
        $il.Emit([Mono.Cecil.Cil.OpCodes]::Stfld,($element.Fields | Where-Object Name -eq 'validateLock'))
        $il.Emit([Mono.Cecil.Cil.OpCodes]::Ret)
        $itemType=$module.GetType('GameItem')
        $sprite=$itemType.Methods | Where-Object Name -eq 'SetSpriteAndShape'
        $sprite.Body=[Mono.Cecil.Cil.MethodBody]::new($sprite)
        $il=$sprite.Body.GetILProcessor()
        $il.Emit([Mono.Cecil.Cil.OpCodes]::Ldarg_0)
        $il.Emit([Mono.Cecil.Cil.OpCodes]::Ldarg_1)
        $il.Emit([Mono.Cecil.Cil.OpCodes]::Ldarg_2)
        $il.Emit([Mono.Cecil.Cil.OpCodes]::Call,($itemType.Methods | Where-Object Name -eq 'SetSprite'))
        $il.Emit([Mono.Cecil.Cil.OpCodes]::Ret)
    }
    if ($PrepareSaveModule) { & $PrepareSaveModule $module $context $m }
    $module.Write($bytes)
    $bytes.Position=0
    $game=$context.LoadFromStream($bytes)
} finally {$module.Dispose();$bytes.Dispose();$resolver.Dispose()}
$mod=[Reflection.Assembly]::LoadFrom((Join-Path (Resolve-Path $ModFolder).Path 'MedicineCraftingbyKuon.dll'))
$static=[Reflection.BindingFlags]'Public,NonPublic,Static'
$inst=[Reflection.BindingFlags]'Public,NonPublic,Instance'
# 1.0.2 subscribes stock recipe tables to language changes during static initialization.
# Provide the scene's settings instance so Unity need not search for it in a headless test.
$null=[Reflection.Assembly]::LoadFrom((Join-Path $m 'Unity.Localization.dll'))
$localeSettings=[Runtime.Serialization.FormatterServices]::GetUninitializedObject([UnityEngine.Localization.Settings.LocalizationSettings])
[UnityEngine.Object].GetField('m_CachedPtr',$inst).SetValue($localeSettings,[IntPtr]2)
[UnityEngine.Localization.Settings.LocalizationSettings]::Instance=$localeSettings
$brand=$mod.GetType('MedicineCraftingbyKuon.BrandCertification')
function Item([string]$id,[int]$count=1) {
  $item=[Runtime.Serialization.FormatterServices]::GetUninitializedObject([GameItemElement])
  $null=[GameItem].GetConstructors($inst)[0].Invoke($item,[object[]]@($id,$null))
  [GameItemElement].GetField('validateLock',$inst).SetValue($item,$true)
  $item.unitCount=$count
  $null=$item.EnableTag('IS_OWNED_TAG')
  return $item
}
[PlayerStore].GetField('instance',$static).SetValue($null,[Runtime.Serialization.FormatterServices]::GetUninitializedObject([PlayerStore]))
function CallBrand([string]$method,[object[]]$values) { $brand.GetMethod($method,$static).Invoke($null,$values) }
$itemAdapter = $mod.GetType('MedicineCraftingbyKuon.MedicineItemAdapter')
function CallItemAdapter([string]$method,[object[]]$values) { $itemAdapter.GetMethod($method,$static).Invoke($null,$values) }
$stacking = $mod.GetType('MedicineCraftingbyKuon.MedicineStacking')
function CallStacking([string]$method,[object[]]$values) { $stacking.GetMethod($method,$static).Invoke($null,$values) }
$medicineTooltip = $mod.GetType('MedicineCraftingbyKuon.MedicineTooltip')?.GetMethod('Tooltip',$static)
function Check([bool]$pass,[string]$msg) { if (!$pass) {throw $msg}; "OK $msg" }
