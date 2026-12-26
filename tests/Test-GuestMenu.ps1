#requires -Version 7
$ErrorActionPreference = 'Stop'
$base=Split-Path $PSScriptRoot
$managed='C:\Program Files (x86)\Steam\steamapps\common\Hulin Backrooms RPG\BackroomsRPG_Data\Managed'
$game="$managed/Assembly-CSharp.dll"
$plugin="$base/src/HulinGuestMenu/bin/Release/netstandard2.1/HulinGuestMenu.dll"
Add-Type -Path "$base/.tools/Bep5/BepInEx/core/Mono.Cecil.dll"
$m=[Mono.Cecil.ModuleDefinition]::ReadModule($game)
$md=[Mono.Cecil.ModuleDefinition]::ReadModule("$managed/Backrooms.Data.dll")
$p=[Mono.Cecil.ModuleDefinition]::ReadModule($plugin)
function Get-MemberCalls($type,$name) {
    $method=@($type.Methods | Where-Object Name -ceq $name)
    if ($method.Count -ne 1) {throw "Expected one $name method"}
    $method[0].Body.Instructions | Where-Object { $_.Operand -is [Mono.Cecil.MemberReference] } | ForEach-Object { $_.Operand }
}
function Get-Names($items) { @($items | ForEach-Object { $_.Name }) }
try {
    $guest=$p.GetType('HulinLab.GuestMenu')
    if ($guest.BaseType.FullName -cne 'BepInEx.BaseUnityPlugin') {throw 'Incorrect plugin type'}
    $declarations=$guest.CustomAttributes
    $deps=@($declarations.Where({$_.AttributeType.Name -eq 'BepInDependency'}))
    $core=@($deps | Where-Object { $_.ConstructorArguments[0].Value -ceq 'local.hulin.core' })
    $sandbox=@($deps | Where-Object { $_.ConstructorArguments[0].Value -ceq 'local.hulin.sandbox.progress' })
    $me=$declarations.Where({$_.AttributeType.Name -eq 'BepInPlugin'})[0].ConstructorArguments
    if ($deps.Count -ne 2 -or $core.Count -ne 1 -or $core[0].ConstructorArguments[1].Value -cne '0.2.1' -or
        $sandbox.Count -ne 1 -or $sandbox[0].ConstructorArguments[1].Value -cne '0.5.1' -or
        $declarations.Where({$_.AttributeType.Name -eq 'BepInProcess'})[0].ConstructorArguments[0].Value -cne 'BackroomsRPG.exe' -or
        $me[0].Value -cne 'local.hulin.guestmenu' -or $me[2].Value -cne '0.2.6') {throw 'Plugin declaration mismatch'}
    if ($guest.Fields.Where({$_.Name -ceq 'Supported'})[0].Constant -cne (Get-FileHash $game).Hash) {throw 'Steam build changed'}

    foreach ($name in 'Data','Holy') {
        if ($guest.Fields.Where({$_.Name -ceq ($name + 'Hash')})[0].Constant -cne (Get-FileHash "$managed/Backrooms.$name.dll").Hash) {
            throw "Backrooms.$name changed"
        }
    }
    $bg=$m.GetType('Backrooms.BackroomsGame')
    $ui=$m.GetType('Backrooms.GameUI')

    # Every game member the plugin touches exists in this build, with the same full name.
    $members=@{}
    foreach ($t in @($m.Types)+@($md.Types) | Where-Object Namespace -ceq 'Backrooms') {
        foreach ($x in @($t.Methods)+@($t.Fields)) { $members[$x.FullName]=$true }
    }
    $refs=@($p.GetMemberReferences() | Where-Object { $_.DeclaringType.Namespace -ceq 'Backrooms' })
    foreach ($r in $refs) { if (!$members.ContainsKey($r.FullName)) { throw "Missing game member: $($r.FullName)" } }
    if ($p.GetMemberReferences().DeclaringType.FullName -match 'UnityEngine\.PlayerPrefs|System\.Net\.|UnityWebRequest') {throw 'Unexpected networking or preference access'}
    if ($p.GetMemberReferences().FullName -match 'Backrooms\.UIKit::MakeButton') {throw 'Overlay must not mutate native UIKit'}
    "PASS: plugin pinned to this game build, $($refs.Count) game member references resolve, no direct PlayerPrefs, UIKit.MakeButton or web calls"

    # The game reads the device profile from Awake, long before its guest switch. The plugin runs
    # earlier. It must make the profile read-only before it patches anything, and only when the
    # sandbox plugin has put the mode on.
    $awake=Get-Names (Get-MemberCalls $guest Awake)
    if ('GetCommandLineArgs' -notin $awake -or 'MatchesGameBuild' -notin $awake -or 'EnableSandbox' -notin $awake -or 'ReadOnly' -in $awake -or 'PatchAll' -in $awake -or 'Apply' -in $awake) {
        throw "Awake must gate the sandbox on the build hash and the launch switch only: $($awake -join ', ')"
    }
    # ReadOnly and avatar are fields, so their names carry no set_ prefix.
    $on=Get-Names (Get-MemberCalls $guest EnableSandbox)
    $active=[array]::IndexOf($on,'get_Active')
    $readOnly=[array]::IndexOf($on,'ReadOnly')
    $patch=[array]::IndexOf($on,'Apply')
    if ($active -lt 0 -or $readOnly -lt 0 -or $patch -lt 0 -or !($active -lt $readOnly -and $readOnly -lt $patch)) {
        throw "Expected active check, then read-only, then patching in EnableSandbox: $($on -join ', ')"
    }
    $apply=Get-Names (Get-MemberCalls $guest Apply)
    if ('PatchAll' -notin $apply -or 'ReadOnly' -in $apply) { throw 'Apply must only patch' }
    $ro=$m.GetType('Backrooms.Profile').Fields | Where-Object Name -ceq 'ReadOnly'
    if (!$ro -or !$ro.IsPublic -or !$ro.IsStatic -or $ro.IsInitOnly -or $ro.FieldType.FullName -ne 'System.Boolean') { throw 'Profile.ReadOnly is no longer a public static field' }
    $profileLoad=@((Get-MemberCalls $bg Awake) | Where-Object Name -ceq 'Load')
    if ($profileLoad.Count -ne 1 -or $profileLoad[0].DeclaringType.FullName -cne 'Backrooms.Profile') { throw 'Awake no longer reads the profile directly' }
    $save=Get-Names (Get-MemberCalls $m.GetType('Backrooms.Profile') Save)
    $check=[array]::IndexOf($save,'ReadOnly')
    if ($check -lt 0 -or $check -gt [array]::IndexOf($save,'Write')) { throw "Profile.Save no longer honours ReadOnly before writing: $($save -join ', ')" }
    'PASS: profile is made read-only ahead of the game load, and the game load honours it'

    # The guest switch must still come before the sign-in in the game's own Start.
    $startup=Get-Names (Get-MemberCalls ($bg.NestedTypes | Where-Object Name -like '<Start>d__*') MoveNext)
    $parse=[array]::IndexOf($startup,'ParseCommandLine')
    if ($parse -lt 0 -or $parse -ge [array]::IndexOf($startup,'BeginCloud') -or
        'StartGuest' -notin (Get-Names (Get-MemberCalls $bg ParseCommandLine)) -or
        'get_Guest' -notin (Get-Names (Get-MemberCalls $bg get_CloudRequired))) { throw 'Guest entry changed' }
    $beginState=$bg.NestedTypes | Where-Object Name -like '<BeginCloud>d__*'
    $begin=Get-Names (Get-MemberCalls $beginState MoveNext)
    $required=[array]::IndexOf($begin,'get_CloudRequired')
    if ($required -lt 0 -or $required -gt [array]::IndexOf($begin,'SteamAutoLogin')) { throw "BeginCloud no longer returns before sign-in for guests: $($begin -join ', ')" }
    'PASS: guest mode is entered before any sign-in could start (static only)'

    # The guest profile must not carry the main account's picture into a room.
    $guestPatches=$p.GetType('HulinLab.GuestPatches')
    $memory=$guestPatches.Methods | Where-Object Name -ceq 'MemoryProfile'
    $il=$memory.Body.Instructions
    if ('Guest' -notin (Get-Names (Get-MemberCalls $guestPatches MemoryProfile)) -or
        $il[-2].OpCode.Code -ne 'Ldc_I4_0' -or $il[-1].OpCode.Code -ne 'Ret' -or
        !$memory.CustomAttributes.Where({$_.AttributeType.Name -eq 'HarmonyPrefix'}) -or
        !$memory.CustomAttributes.Where({$_.AttributeType.Name -eq 'HarmonyPatch' -and $_.ConstructorArguments[1].Value -ceq 'Load'})) {
        throw 'Expected Profile.Load prefix to substitute a guest and skip the original'
    }
    'PASS: sandbox Load prefix returns a fresh guest and skips device loading'
    if ('avatar' -notin (Get-Names (Get-MemberCalls $guestPatches NoAvatar))) { throw 'Guest avatar is not cleared' }
    $avatar=$m.GetType('Backrooms.Profile').Fields | Where-Object Name -ceq 'avatar'
    if (!$avatar -or !$avatar.IsPublic -or $avatar.IsStatic -or $avatar.IsInitOnly) { throw 'Profile.avatar is no longer a public instance field' }
    $seed=Get-Names (Get-MemberCalls $guestPatches SeedSandboxLoadout)
    foreach ($req in 'get_ListedHere','ownerOnly','limited','xp','shards') {
        if ($req -notin $seed) { throw "Sandbox loadout missing expected member check: $req" }
    }
    $achPatch=$guestPatches.Methods | Where-Object Name -ceq 'NoSandboxAchievements'
    if (!$achPatch -or !$achPatch.CustomAttributes.Where({$_.AttributeType.Name -eq 'HarmonyPrefix'}) -or
        !$achPatch.CustomAttributes.Where({$_.AttributeType.Name -eq 'HarmonyPatch' -and $_.ConstructorArguments[1].Value -ceq 'Unlock'})) {
        throw 'Expected SteamLayer.Unlock prefix to block sandbox achievements'
    }
    'PASS: guest profile clears avatar, seeds authorized sandbox loadout and blocks Steam achievement unlocks'

    $edit='<BuildMenu>b__8553_0'
    $menu=Get-Names (Get-MemberCalls $ui BuildMenu)
    $callback=Get-Names (Get-MemberCalls $ui $edit)
    if ($edit -notin $menu -or 'get_onEndEdit' -notin $menu -or 'SetString' -notin $callback -or
        'UploadName' -notin $callback) { throw 'Recheck the native name callback' }
    $guard=Get-Names (Get-MemberCalls $guestPatches CanEdit)
    foreach ($gate in 'get_IsolationReady','get_Active','get_UsedMemoryProfile','get_CloudSkipped','IsIsolated','InSession') {
        if ($gate -notin $guard) { throw "Missing identity guard: $gate" }
    }
    foreach ($handler in 'EditName','ApplyOffline','PickOffline','ClearOffline','SaveAvatar') {
        if ('Editing' -notin (Get-Names (Get-MemberCalls $guestPatches $handler))) { throw "Unguarded: $handler" }
    }
    'PASS: name end-edit binding, guest isolation and session gates'

    $panel=($ui.Methods|Where-Object Name -eq BuildIpPanel).Body.Instructions
    $names=@($panel|Where-Object {$_.OpCode.Code -eq 'Ldstr'} | ForEach-Object { $_.Operand })
    foreach ($name in 'IpPanel','HostIp','Join','Close','Note') {
        if ($name -cnotin $names) { throw "Missing control $name" }
    }
    $reads=@($panel | Where-Object {$_.Operand.FullName -ceq 'System.String UnityEngine.PlayerPrefs::GetString(System.String,System.String)'})
    if ($reads.Count -ne 2 -or 'backrooms.ip' -cnotin $names -or 'backrooms.port' -cnotin $names -or
        '127.0.0.1' -cnotin $names) { throw 'Recheck IP defaults and preference calls' }
    foreach ($patch in 'UseIpDefaults','KeepMenuPrefs','ReadTitle','WriteTitle','ReadPublic','WritePublic') {
        if (!$guestPatches.Methods.Where({$_.Name -ceq $patch}).CustomAttributes.Where({$_.AttributeType.Name -eq 'HarmonyPatch'})) {
            throw "Missing preference patch $patch"
        }
    }
    $toggle=Get-Names (Get-MemberCalls $ui ToggleIpPanel)
    if ('ToggleIpPanel' -notin (Get-Names (Get-MemberCalls $ui BuildMenu)) -or 'SetActive' -notin $toggle -or
        ($toggle -match 'Host|Join|Login|Cloud|Connect')) { throw 'Unexpected Steam IP link' }
    foreach ($field in 'ui','ipLinkButton','ipPanel','nameInput','menuRoot') {
        $type=if ($field -eq 'ui') {$bg} else {$ui}
        if (!$type.Fields.Where({$_.Name -ceq $field -and !$_.IsPublic -and !$_.IsStatic})) {throw $field}
    }
    'PASS: native IP panel, all controls and private members verified'

    # The receive filter must cover the actual list registered by this game build.
    $handlers = @(($bg.Methods | Where-Object Name -ceq RegisterHandlers).Body.Instructions |
        Where-Object { $_.OpCode.Code -in 'Ldftn','Ldvirtftn' } | ForEach-Object { $_.Operand.Name })
    $targets = @($p.GetType('HulinLab.LanReceive').NestedTypes.Methods |
        Where-Object Name -ceq MoveNext | ForEach-Object { $_.Body.Instructions } |
        Where-Object { $_.OpCode.Code -eq 'Ldstr' -and $_.Operand -cmatch '^On[A-Z]' } |
        ForEach-Object { $_.Operand })
    if (!$handlers.Count -or (Compare-Object $handlers $targets -CaseSensitive)) { throw 'Uncovered game message handler' }
    $sends = @($bg.Methods | Where-Object { $_.Body.Instructions.Operand.Name -contains 'SendNamedMessage' })
    if ($sends.Count -ne 2 -or ($sends | Where-Object Name -cne NetSend)) { throw 'Recheck game send paths' }
    $lan = $p.GetType('HulinLab.LanHandshake')
    foreach ($name in 'SendOne','SendMany','Connected','Register','Disconnect','Stop','Destroy','Join','Host') {
        if (!$lan.Methods.Where({$_.Name -ceq $name}).CustomAttributes.Where({$_.AttributeType.Name -eq 'HarmonyPatch'})) {
            throw "Missing LAN patch $name"
        }
    }
    if ('Release' -notin (Get-Names (Get-MemberCalls $lan Connected)) -or
        'get_CanExchange' -notin (Get-Names (Get-MemberCalls $lan Release))) { throw 'Premature session entry' }
    "PASS: $($handlers.Count) registered game handlers, both send paths and delayed session entry"
} finally { $p.Dispose(); $md.Dispose(); $m.Dispose() }
