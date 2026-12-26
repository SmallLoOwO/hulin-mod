Set-Location -LiteralPath (Split-Path $PSScriptRoot)
$ErrorActionPreference='Stop'
$core=(Resolve-Path .tools/Bep5/BepInEx/core).Path
$game='C:\Program Files (x86)\Steam\steamapps\common\Hulin Backrooms RPG\BackroomsRPG_Data\Managed'
Add-Type -Path "$core/Mono.Cecil.dll"
$b=[Reflection.Assembly]::LoadFrom("$core/BepInEx.dll")
$lib=[Reflection.Assembly]::LoadFrom((Resolve-Path src/HulinCore/bin/Release/netstandard2.1/HulinCore.dll).Path)
$api=$lib.GetType('HulinLab.GameApi',$true)
$missing=$api::Check("$game/Assembly-CSharp.dll")
if ($missing.Length) {throw "Missing game API: $missing"}
'PASS: current build, 7 signatures'
$modes=$lib.GetType('HulinLab.HulinModes',$true)
$modes.GetMethod('Clear',[Reflection.BindingFlags]'Static,NonPublic').Invoke($null,$null)
if ($modes::Entries.Count -ne 0) {throw 'Expected empty mode registry'}
$modes::Register('local.test.mode','測試模式','0.1.0')
if ($modes::Entries.Count -ne 1 -or $modes::Entries[0].DisplayName -cne '測試模式') {throw 'Mode registration failed'}
$modes.GetMethod('Clear',[Reflection.BindingFlags]'Static,NonPublic').Invoke($null,$null)
'PASS: core mode extension registry'
if (Test-Path references/offline/Assembly-CSharp.dll) {
    $old=$api::Check((Resolve-Path references/offline/Assembly-CSharp.dll).Path)
    if (!$old.Length) {throw 'Old version unexpectedly accepted'}
    "PASS: legacy build rejected, $($old.Length) missing signatures"
}
$resolver=[Mono.Cecil.DefaultAssemblyResolver]::new()
$resolver.AddSearchDirectory($core)
$resolver.AddSearchDirectory($game)
$params=[Mono.Cecil.ReaderParameters]::new()
$params.AssemblyResolver=$resolver
function Read-HulinMetadata($type,$name) {
    $b.GetType("BepInEx.$name").GetMethod('FromCecilType',[Reflection.BindingFlags]'Public,NonPublic,Static').Invoke($null,@($type))
}
foreach ($name in 'HulinCore','HulinSandbox') {
    $isCore = $name -eq 'HulinCore'
    $path = (Resolve-Path "src/$name/bin/Release/netstandard2.1/$name.dll").Path
    $m = [Mono.Cecil.ModuleDefinition]::ReadModule($path,$params)
    try {
        $class = if ($isCore) {'HulinLab.CorePlugin'} else {'HulinLab.Plugin'}
        $t = $m.GetType($class)
        if ($t.BaseType.FullName -ne 'BepInEx.BaseUnityPlugin' -or !$t.IsPublic -or $t.IsAbstract) {throw $class}
        $meta = Read-HulinMetadata $t BepInPlugin
        $deps = @(Read-HulinMetadata $t BepInDependency)
        $proc = @(Read-HulinMetadata $t BepInProcess)
        if ($proc.Count -ne 1 -or $proc[0].ProcessName -ne 'BackroomsRPG.exe') {throw 'Process filter'}
        if ($isCore) {
            if ($meta.GUID -ne 'local.hulin.core' -or $deps.Count -or ($m.AssemblyReferences.Name -match '^Hulin')) {throw 'Core must stand alone'}
            $basePlugin=$meta
        } else {
            if ($meta.GUID -ne 'local.hulin.sandbox.progress' -or $deps.Count -ne 1 -or
                $deps[0].DependencyGUID -ne $basePlugin.GUID -or $deps[0].Flags.ToString() -ne 'HardDependency' -or
                !$deps[0].MinimumVersion -or $deps[0].MinimumVersion -gt $basePlugin.Version) {throw 'Dependency mismatch'}
        }
        "PASS: $($meta.GUID) $($meta.Version), $($deps.Count) dependencies"
    } finally { $m.Dispose() }
}
$resolver.Dispose()
