#requires -Version 7.0
param(
    [Parameter(Mandatory)][string]$GameRoot,
    [Parameter(Mandatory)][string]$ModFolder,
    [Parameter(Mandatory)][string]$LifecycleLog,
    [Parameter(Mandatory)][string]$EvidenceDir
)
$ErrorActionPreference = 'Stop'
$managed = Join-Path $GameRoot 'Probably Stolen_Data/Managed'
$null = [Reflection.Assembly]::LoadFrom((Join-Path $managed 'Unity.Burst.Cecil.dll'))
$game = [Mono.Cecil.ModuleDefinition]::ReadModule((Join-Path $managed 'Assembly-CSharp.dll'))
$mod = [Mono.Cecil.ModuleDefinition]::ReadModule((Join-Path $ModFolder 'MedicineCraftingbyKuon.dll'))
try {
    $targetNames = @{}
    $eventNames = @{}
    $seenStages = @{}
    foreach ($line in Get-Content -LiteralPath $LifecycleLog) {
        $cells = $line.Split([char]9)
        if ($cells[0] -eq 'EVENTS' -and $cells[1] -eq 'menu') {
            foreach ($pair in $cells[2].Split(',')) {
                $name,$handler = $pair.Split('=')
                $dispatcher = 'Fire' + $name
                if (!$eventNames.ContainsKey($dispatcher)) { $eventNames[$dispatcher] = @() }
                if ($handler -notin $eventNames[$dispatcher]) { $eventNames[$dispatcher] += $handler }
            }
        }
        if ($cells[0] -ne 'TARGET') { continue }
        $stage,$type,$name,$parameters,$hooks = $cells[1..5]
        $key = ($type.Replace('+','/')) + '::' + $name + '(' + $parameters.Replace('+','/') + ')'
        if (!$seenStages.ContainsKey($key)) { $seenStages[$key] = $stage }
        if ($stage -eq 'localized') { $targetNames[$key] = $hooks }
    }
    $bySignature = @{}
    $allMethods = @($game.GetTypes() | ForEach-Object { $_.Methods })
    foreach ($m in $allMethods) {
        # Reflection prints generic arguments as List`1[T], Cecil uses List`1<T>.
        $parameters = ($m.Parameters | ForEach-Object { $_.ParameterType.FullName }) -join ','
        $key = $m.DeclaringType.FullName + '::' + $m.Name + '(' + $parameters.Replace('<','[').Replace('>',']') + ')'
        if ($targetNames.ContainsKey($key)) {
            $bySignature[$m.FullName] = [pscustomobject]@{
                Key=$key; Signature=$m.FullName; Hooks=$targetNames[$key]; Stage=$seenStages[$key]
                Token=$m.MetadataToken.ToString(); StaticSites=0
            }
        } elseif ($m.DeclaringType.FullName -eq 'ModHook' -and $eventNames.ContainsKey($m.Name)) {
            $bySignature[$m.FullName] = [pscustomobject]@{
                Key=$m.Name; Signature=$m.FullName; Hooks=$eventNames[$m.Name] -join ','; Stage='ModHook'
                Token=$m.MetadataToken.ToString(); StaticSites=0
            }
        }
    }
    $resolved = @($bySignature.Values | Where-Object Stage -ne 'ModHook')
    $missing = @($targetNames.Keys | Where-Object { $_ -notin $resolved.Key })
    if (!$targetNames.Count -or $missing.Count -or $resolved.Count -ne $targetNames.Count) {
        throw "Lifecycle targets did not resolve uniquely against this assembly. Expected $($targetNames.Count), found $($resolved.Count). Missing $($missing -join ', ')"
    }
    $sites = [Collections.Generic.List[object]]::new()
    $virtualSites = [Collections.Generic.List[object]]::new()
    $baseSlots = @{}
    foreach ($m in $allMethods) {
        if (!$bySignature.ContainsKey($m.FullName) -or !$m.IsVirtual -or $m.IsNewSlot) {continue}
        $parent = $m.DeclaringType.BaseType
        while ($parent -and ($type = $game.GetType($parent.FullName))) {
            foreach ($slot in $type.Methods) {
                if ($slot.IsVirtual -and $slot.Name -ceq $m.Name -and
                    ($slot.Parameters.ParameterType.FullName -join ',') -ceq ($m.Parameters.ParameterType.FullName -join ',')) {
                    $baseSlots[$slot.FullName] = $m.FullName
                }
            }
            $parent = $type.BaseType
        }
    }
    foreach ($m in $allMethods) {
        if (!$m.HasBody) { continue }
        foreach ($i in $m.Body.Instructions) {
            $reference = $i.Operand
            if ($reference -isnot [Mono.Cecil.MethodReference]) {continue}
            if ($i.OpCode.Name -in 'callvirt','ldvirtftn' -and $baseSlots.ContainsKey($reference.FullName)) {
                $virtualSites.Add([pscustomobject]@{Override=$baseSlots[$reference.FullName];Slot=$reference.FullName;Caller=$m.FullName;IL=('IL_{0:x4}' -f $i.Offset)})
            }
            $row = $bySignature[$reference.FullName]
            if ($null -eq $row) {continue}
            $row.StaticSites++
            $sites.Add([pscustomobject]@{Target=$row.Key;Caller=$m.FullName;IL=('IL_{0:x4}' -f $i.Offset);Opcode=$i.OpCode.Name})
        }
    }
    $binds = [Collections.Generic.List[object]]::new()
    foreach ($m in ($mod.GetTypes() | ForEach-Object { $_.Methods })) {
        if (!$m.HasBody) { continue }
        foreach ($i in $m.Body.Instructions) {
            # Include emitted writes, including compiler-generated closures and assignment of cached delegates.
            $f = $i.Operand
            if ($f -isnot [Mono.Cecil.MemberReference] -or $null -eq $f.DeclaringType -or
                $f.DeclaringType.Scope.Name -ne 'Assembly-CSharp' -or $f.DeclaringType.Name -eq 'ModHook') {continue}
            $writesField = $i.OpCode.Name -in 'stfld','stsfld' -and $f -is [Mono.Cecil.FieldReference] -and
                $f.FieldType.FullName -match '^System\.(Action|Func|Predicate)'
            $bindsThroughMethod = $i.OpCode.Name -in 'call','callvirt' -and $f -is [Mono.Cecil.MethodReference] -and
                ($f.Parameters | Where-Object { $_.ParameterType.FullName -match '^System\.(Action|Func|Predicate)' } | Select-Object -First 1)
            if ($writesField -or $bindsThroughMethod) {
                $binds.Add([pscustomobject]@{Member=$f.FullName;Writer=$m.FullName;IL=('IL_{0:x4}' -f $i.Offset);Opcode=$i.OpCode.Name})
            }
        }
    }
    $bySignature.Values | Sort-Object Stage,Key | Export-Csv -Delimiter ([char]9) -NoTypeInformation -LiteralPath (Join-Path $EvidenceDir 'signatures.tsv')
    $sites | Sort-Object Target,Caller,IL | Export-Csv -Delimiter ([char]9) -NoTypeInformation -LiteralPath (Join-Path $EvidenceDir 'callers.tsv')
    $virtualSites | Sort-Object Slot,Caller,IL | Export-Csv -Delimiter ([char]9) -NoTypeInformation -LiteralPath (Join-Path $EvidenceDir 'virtual-callers.tsv')
    $binds | Sort-Object Member,Writer,IL | Export-Csv -Delimiter ([char]9) -NoTypeInformation -LiteralPath (Join-Path $EvidenceDir 'delegate-writes.tsv')
    Write-Output ("Resolved {0} targets/events, {1} explicit CIL references, {2} host delegate writes or delegate-taking calls." -f $bySignature.Count,$sites.Count,$binds.Count)
} finally {
    $mod.Dispose()
    $game.Dispose()
}
