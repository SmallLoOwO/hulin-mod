#requires -Version 7
param([string]$ChildModules)
$ErrorActionPreference = 'Stop'
$dll = (Resolve-Path "$PSScriptRoot/../src/HulinSandbox/bin/Release/netstandard2.1/HulinSandbox.dll").Path
$asm = [Reflection.Assembly]::LoadFrom($dll)
$mode = $asm.GetType('HulinLab.SandboxMode', $true)
$flags = [Reflection.BindingFlags]'Public,Static'
$configure = $mode.GetMethod('Configure', $flags)
$marker = $mode.GetProperty('Marker', $flags)
$hash = $mode.GetMethod('Hash', $flags)
$build = $mode.GetMethod('BuildPayload', $flags)
$checkPayload = $mode.GetMethod('CheckPayload', $flags)
$checkWelcome = $mode.GetMethod('CheckWelcome', $flags)
$notSandbox = $mode.GetField('NotSandboxReason', $flags).GetRawConstantValue()
$mismatch = $mode.GetField('MismatchReason', $flags).GetRawConstantValue()

# A child process stands in for the other player. -File hands over one string, so the list is split here.
if ($PSBoundParameters.ContainsKey('ChildModules')) {
    [string[]]$list = $ChildModules -split ';'
    [void]$configure.Invoke($null, [object[]]@(,$list))
    $marker.GetValue($null)
    exit 0
}
function Configure([string[]]$modules) { [void]$configure.Invoke($null, [object[]]@(,$modules)) }
function Hash([string[]]$modules) { $hash.Invoke($null, [object[]]@(,$modules)) }
function Payload([string[]]$parts) { $build.Invoke($null, [object[]]@(,$parts)) }
function Same($got, $want) { if (![object]::Equals($got, $want)) { throw "Expected '$want', got '$got'" } }

# Hash: order does not matter, content does.
Same (Hash @('b@1','a@2')) (Hash @('a@2','b@1'))
if ((Hash @('a@2','b@1')) -eq (Hash @('a@2','b@2'))) { throw 'Hash ignores content' }
if ((Hash $null).Length -ne 16) { throw 'Hash of no modules' }

# The marker carries the module set.
$both = @('local.hulin.core@0.2.0','local.hulin.sandbox.progress@0.5.1')
Configure $both
$m = $marker.GetValue($null)
Same $m ('HULIN-SANDBOX/1/' + (Hash $both))

# ModeChoice: unmanaged when absent, atomic toggle between SANDBOX and ORIGINAL, fail-closed on corruption.
$choice = $asm.GetType('HulinLab.ModeChoice', $true)
$nonPublic = [Reflection.BindingFlags]'Static,NonPublic'
$readMode = $choice.GetMethod('Read', $nonPublic)
$changeMode = $choice.GetMethod('Change', $nonPublic)
$tempDir = Join-Path ([IO.Path]::GetTempPath()) ("hulin-mode-" + [guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $tempDir | Out-Null
try {
    [string]$modeFile = Join-Path $tempDir 'HulinMode.txt'
    Same ($readMode.Invoke($null, [object[]]@($modeFile)).ToString()) 'Unmanaged'
    [IO.File]::WriteAllText($modeFile, "SANDBOX`r`n")
    $cur = $readMode.Invoke($null, [object[]]@($modeFile))
    Same ($cur.ToString()) 'Sandbox'
    [void]$changeMode.Invoke($null, [object[]]@($modeFile, $cur))
    $cur = $readMode.Invoke($null, [object[]]@($modeFile))
    Same ($cur.ToString()) 'Original'
    [void]$changeMode.Invoke($null, [object[]]@($modeFile, $cur))
    Same ($readMode.Invoke($null, [object[]]@($modeFile)).ToString()) 'Sandbox'
    if (@(Get-ChildItem -LiteralPath $tempDir).Count -ne 1) { throw 'Temporary mode files leaked' }
    [IO.File]::WriteAllText($modeFile, 'CORRUPT')
    $failed = $false
    try { [void]$readMode.Invoke($null, [object[]]@($modeFile)) } catch { $failed = $true }
    if (!$failed) { throw 'Corrupted HulinMode.txt must fail closed' }
} finally {
    if (Test-Path -LiteralPath $tempDir) { Remove-Item -LiteralPath $tempDir -Recurse -Force }
}
'PASS: ModeChoice unmanaged, atomic toggle and fail-closed corruption check'

# Payload: the game's four lines stay intact, the marker rides along as a fifth.
$game = @('V', "`n", '', "`n", '3', "`n", '')
$lines = (Payload $game).Split("`n")
if ($lines.Length -ne 5) { throw "Payload lines: $($lines.Length)" }
Same ($lines[0..3] -join "`n") ($game -join '')
Same $lines[4] $m

# A host reads the fifth line.
Same $checkPayload.Invoke($null, [object[]]@(Payload $game)) $null
Same $checkPayload.Invoke($null, [object[]]@("V`n`n3`n")) $notSandbox
foreach ($invalid in @("V`naccount`n3`n`n$m","V`n`n3`n`n$m`nextra","`n`n3`n`n$m","V`r`n`n3`n`n$m","V`n`n3`n`0`n$m")) {
    Same $checkPayload.Invoke($null, [object[]]@($invalid)) $notSandbox
}
Same $checkPayload.Invoke($null, [object[]]@($null)) $notSandbox
Same $checkPayload.Invoke($null, [object[]]@('')) $notSandbox
Same $checkPayload.Invoke($null, [object[]]@("V`n`n3`n`ngarbage")) $notSandbox
Same $checkPayload.Invoke($null, [object[]]@("V`n`n3`n`nHULIN-SANDBOX/1/0000000000000000")) $mismatch
Same $checkPayload.Invoke($null, [object[]]@("V`n`n3`n`nHULIN-SANDBOX/2/$(Hash $both)")) $notSandbox

# A guest reads the host's welcome the same way.
Same $checkWelcome.Invoke($null, [object[]]@($m)) $null
Same $checkWelcome.Invoke($null, [object[]]@('HULIN-SANDBOX/1/0000000000000000')) $mismatch
Same $checkWelcome.Invoke($null, [object[]]@('x')) $notSandbox
Same $checkWelcome.Invoke($null, [object[]]@($null)) $notSandbox

# Two processes with the same modules agree; one with a different set does not.
$me = Join-Path $PSHOME pwsh.exe
$peer = & $me -NoProfile -File $PSCommandPath -ChildModules ($both -join ';')
if ($LASTEXITCODE) { throw 'Peer process' }
Same $peer $m
$other = & $me -NoProfile -File $PSCommandPath -ChildModules 'local.hulin.core@0.2.0'
if ($LASTEXITCODE) { throw 'Other process' }
if ($other -eq $m) { throw 'Different module sets share a marker' }

# Every signature the sandbox patches is in the current game, and the legacy build lacks them.
$core = (Resolve-Path "$PSScriptRoot/../.tools/Bep5/BepInEx/core").Path
Add-Type -Path "$core/Mono.Cecil.dll"
$gameDir = 'C:\Program Files (x86)\Steam\steamapps\common\Hulin Backrooms RPG\BackroomsRPG_Data\Managed'
$startup = $asm.GetType('HulinLab.StartupCheck', $true)
if (!$startup::ReadsDeviceProfile("$gameDir/Assembly-CSharp.dll")) { throw 'Startup path changed. Recheck profile isolation.' }
if ($startup::IsOfflineHost("$gameDir/Assembly-CSharp.dll",'HulinLabTestsX','HulinFixture','C:\HulinLabTestsX\HulinFixture')) { throw 'Real assembly accepted as fixture' }
foreach ($type in 'GameAccess','GuestPatches','LanHandshake','LanPatches') {
    if ($asm.GetType("HulinLab.$type")) { throw "Unexpected game patch in package: $type" }
}
foreach ($ref in $asm.GetReferencedAssemblies()) {
    if ($ref.Name -match '^(Assembly-CSharp|Backrooms\.|0Harmony|Unity\.Netcode|Unity\.Services|Steamworks)') {
        throw "Unexpected dependency: $($ref.Name)"
    }
}
'PASS: no game, Harmony or Netcode assembly dependency in HulinSandbox'
'PASS: early Profile.Load detected; the integration plugin makes the profile read-only before it'
$api = [Reflection.Assembly]::LoadFrom((Resolve-Path "$PSScriptRoot/../src/HulinCore/bin/Release/netstandard2.1/HulinCore.dll").Path).GetType('HulinLab.GameApi', $true)
$check = $api.GetMethod('Check', $flags, $null, [Type[]]@([string], [Collections.Generic.IEnumerable[string]]), $null)
$sig = $asm.GetType('HulinLab.SandboxSignatures', $true)
foreach ($set in 'Guest','Lan') {
    $expected = $sig.GetField($set, $flags).GetValue($null)
    $missing = $check.Invoke($null, [object[]]@("$gameDir/Assembly-CSharp.dll", $expected))
    if ($missing.Length) { throw "Current build lacks ${set} signatures: $($missing -join ', ')" }
    "PASS: $set signatures, $($expected.Length) found"
}
$legacy = "$PSScriptRoot/../references/offline/Assembly-CSharp.dll"
if (Test-Path $legacy) {
    $old = $check.Invoke($null, [object[]]@((Resolve-Path $legacy).Path, $sig.GetField('Guest', $flags).GetValue($null)))
    if (!$old.Length) { throw 'Legacy build unexpectedly accepted' }
    "PASS: legacy build rejected, $($old.Length) guest signatures missing"
}

# Each transpiler swaps one call for other instructions. Counting the call sites is not enough:
# the swap is only valid when both sides move the evaluation stack the same way. get_Guest is an
# instance call with no arguments that returns a bool, so it takes one value and gives one back.
# pop + ldc.i4.0 does the same. Concat(string[]) takes one array and gives one string, and so does
# BuildPayload(string[]).
$resolver = [Mono.Cecil.DefaultAssemblyResolver]::new(); $resolver.AddSearchDirectory($gameDir)
$rp = [Mono.Cecil.ReaderParameters]::new(); $rp.AssemblyResolver = $resolver
$module = [Mono.Cecil.ModuleDefinition]::ReadModule("$gameDir/Assembly-CSharp.dll", $rp)
try {
    $bg = $module.GetType('Backrooms.BackroomsGame')
    $guest = 'System.Boolean Backrooms.BackroomsGame::get_Guest()'
    $concat = 'System.String System.String::Concat(System.String[])'
    $found = @{}
    foreach ($t in @(@('Join', $guest), @('ApproveConnection', $guest), @('StartJoining', $concat))) {
        $body = ($bg.Methods | Where-Object Name -eq $t[0]).Body
        $hits = @($body.Instructions | Where-Object { $_.OpCode.Code -in 'Call','Callvirt' -and $_.Operand.FullName -ceq $t[1] })
        if ($hits.Count -ne 1) { throw "$($t[0]) calls $($t[1]) $($hits.Count) times, expected 1" }
        $i = [array]::IndexOf($body.Instructions, $hits[0])
        if ($t[1] -ceq $guest) {
            if ($body.Instructions[$i - 1].OpCode.Code -ne 'Ldarg_0') { throw "get_Guest in $($t[0]) is not called on this" }
        }
        $found[$t[0]] = $hits[0].Operand
    }
    $g = $found['Join']
    if ($g.HasThis -ne $true -or $g.Parameters.Count -ne 0 -or $g.ReturnType.FullName -ne 'System.Boolean') { throw 'get_Guest shape changed' }
    $c = $found['StartJoining']
    if ($c.HasThis -or $c.Parameters.Count -ne 1 -or $c.Parameters[0].ParameterType.FullName -ne 'System.String[]' -or $c.ReturnType.FullName -ne 'System.String') { throw 'Concat shape changed' }
    $b = $build
    if ($b.IsStatic -ne $true -or $b.GetParameters().Count -ne 1 -or $b.GetParameters()[0].ParameterType -ne [string[]] -or $b.ReturnType -ne [string]) { throw 'BuildPayload shape changed' }
    'PASS: hash, marker, payload, welcome, two processes, signatures, one call per transpiler target, stack shape of every swap'
} finally { $module.Dispose(); $resolver.Dispose() }
