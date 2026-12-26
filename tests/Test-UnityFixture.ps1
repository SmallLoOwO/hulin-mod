#requires -Version 7
param([ValidateSet('loader','probe','core','missing','normal','sandbox','removed','pair','guard','guardNormal','all')][string]$Case='all')
$ErrorActionPreference='Stop'
$root=Split-Path $PSScriptRoot
Push-Location -LiteralPath $root
try {
    . ./dev.ps1
    $archive=(Resolve-Path references/offline/backrooms.rar).Path
    function Assert-FixtureHash($path,$expected) {
        if ((Get-FileHash -LiteralPath $path).Hash -cne $expected) { throw "Different fixture input: $path" }
    }
    Assert-FixtureHash $archive '68B7D0BDB2BB22D1E83531B5EC0A76E74AE4A500ED1D9619AC45F0EE3726300F'
    Assert-FixtureHash '.tools/bep.zip' '6C57A714A892EFB4E9E1FEF63D608A3391F30EC984031C465404E4EE381A0755'
    $run=New-Item -ItemType Directory -Path ".tools/unity-test-$([guid]::NewGuid().ToString('N'))"
    "Fixture directory: $($run.Name)"
    $seed=New-Item -ItemType Directory -Path "$run/seed"
    $data="$seed/BackroomsRPG_Data"
    $managed="$data/Managed"
    # Only Unity runtime, boot metadata and minimal scene. No original executable,
    # Assembly-CSharp, game content, native plugins, services or runtime startup callbacks.
    $inputs=@('UnityPlayer.dll','MonoBleedingEdge\*','BackroomsRPG_Data\Resources\*')
    foreach ($name in 'globalgamemanagers','globalgamemanagers.assets','globalgamemanagers.assets.resS','level0','sharedassets0.assets','sharedassets0.assets.resS','ScriptingAssemblies.json') {
        $inputs+="BackroomsRPG_Data\$name"
    }
    foreach ($name in 'mscorlib','netstandard','Mono.Security','System','System.*','UnityEngine','UnityEngine.*','Unity.*','Newtonsoft.Json') {
        $inputs+="BackroomsRPG_Data\Managed\$name.dll"
    }
    & 'C:\Program Files\WinRAR\UnRAR.exe' x -idq -o- $archive @inputs "$seed\"
    if ($LASTEXITCODE) { throw "Engine extraction failed: $LASTEXITCODE" }
    Assert-FixtureHash "$seed/UnityPlayer.dll" 'FC749FC75AAF743CF5F666A849A4BB06BCF8F4BF188E1230451F2AC399C8C500'
    Assert-FixtureHash "$seed/MonoBleedingEdge/EmbedRuntime/mono-2.0-bdwgc.dll" '4EA64AA2C09BE86DB7341E5C9001E1266B1CF765A3CECA4D798EFB7B4DCAEC1A'
    Assert-FixtureHash "$data/globalgamemanagers" 'CF17A6B0E29F3C838CC00E5DEA38CA7F6813B5EBC48E88F292E96A51E4BEFAF1'
    if ((Get-ChildItem $managed -File | Where-Object Name -match 'Assembly-CSharp|Backrooms|Steamworks|Unity\.Services') -or
        (Test-Path "$data/Plugins") -or (Test-Path "$seed/BackroomsRPG.exe")) { throw 'Unexpected game or service component' }
    $encoding=[Text.Encoding]::Latin1
    $settings=$encoding.GetString([IO.File]::ReadAllBytes("$data/globalgamemanagers"))
    foreach ($pair in @(@('DefaultCompany','HulinLabTestsX'),@('BackroomsRPG','HulinFixture'))) {
        if ($pair[0].Length -ne $pair[1].Length -or $settings.Split([string]$pair[0]).Length -ne 2) {throw 'Unexpected boot identity'}
        $settings=$settings.Replace($pair[0],$pair[1])
    }
    if ($settings -match 'DefaultCompany|BackroomsRPG|https?://') {throw 'Unexpected fixture metadata'}
    [IO.File]::WriteAllBytes("$data/globalgamemanagers",$encoding.GetBytes($settings))
    [IO.File]::WriteAllText("$data/app.info","HulinLabTestsX`nHulinFixture")
    [IO.File]::WriteAllText("$data/RuntimeInitializeOnLoads.json",'{"root":[{"assemblyName":"Assembly-CSharp","nameSpace":"Backrooms","className":"BackroomsGame","methodName":"Bootstrap","loadTypes":1,"isUnityClass":false}]}')
    $list=Get-Content -Raw "$data/ScriptingAssemblies.json" | ConvertFrom-Json
    $items=@{names=@();types=@()}
    for ($i=0;$i -lt $list.names.Length;$i++) {
        $n=$list.names[$i]
        if ($n -eq 'Assembly-CSharp.dll' -or (Test-Path -LiteralPath "$managed/$n")) {
            $items.names+=$n
            $items.types+=$list.types[$i]
        }
    }
    [IO.File]::WriteAllText("$data/ScriptingAssemblies.json",($items|ConvertTo-Json -Compress))
    & "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe" /nologo /target:winexe /platform:x64 "/out:$seed\BackroomsRPG.exe" tests\UnityFixture\Launcher.cs
    if ($LASTEXITCODE) {throw 'Fixture launcher build failed'}
    dotnet build tests/UnityFixture -c Release --source "$env:NUGET_PACKAGES" "-p:FixtureManaged=$managed"
    if ($LASTEXITCODE) {throw 'Fixture build failed'}
    $synthetic=(Resolve-Path tests/UnityFixture/bin/Release/netstandard2.1/Assembly-CSharp.dll).Path
    if ($Case -in 'probe','all') {
        dotnet build tests/LoadProbe -c Release --source "$env:NUGET_PACKAGES"
        if ($LASTEXITCODE) {throw 'LoadProbe build failed'}
    }
    Copy-Item -LiteralPath $synthetic -Destination $managed
    $loader="$run/loader-files"
    Expand-Archive -LiteralPath .tools/bep.zip -DestinationPath $loader
    $cases=if ($Case -eq 'all') {'loader','probe','core','missing','normal','sandbox','removed','pair','guard','guardNormal'} else {$Case}
    function Start-FixturePlayer($folder,[string[]]$options) {
        Assert-FixtureHash "$folder/BackroomsRPG_Data/Managed/Assembly-CSharp.dll" (Get-FileHash $synthetic).Hash
        $launch=@('-batchmode','-nographics','-logFile','player.log')+$options
        Start-Process -FilePath "$folder/BackroomsRPG.exe" -WorkingDirectory $folder -WindowStyle Hidden -ArgumentList $launch -PassThru
    }
    function Confirm-FixturePlayer($process,$folder,$scenario) {
        if (!$process.WaitForExit(30000)) {throw "$scenario timed out"}
        if ($scenario -eq 'guard') {
            $player=Get-Content -Raw -LiteralPath "$folder/player.log"
            if ($process.ExitCode -ne -1 -or !$player -or $player -notmatch 'FIXTURE isolated bootstrap' -or
                $player -match 'FIXTURE managed Chainloader returned|FIXTURE isolated Awake|FIXTURE scene started' -or
                $player -notmatch 'Sandbox startup cancelled before profile load') {
                throw "Unexpected guard failure path, exit $($process.ExitCode)"
            }
            "PASS: sandbox with missing guest plugin exited $($process.ExitCode) before fixture Awake"
            return
        }
        if ($process.ExitCode -ne 0) {throw "$scenario failed, exit $($process.ExitCode)"}
        $player=Get-Content -Raw -LiteralPath "$folder/player.log"
        $log=Get-Content -Raw -LiteralPath "$folder/BepInEx/LogOutput.log"
        if (!$player -or !$log -or $player -notmatch '(?s)FIXTURE isolated bootstrap Unity 6000\.3\.18f1.*FIXTURE managed Chainloader returned.*FIXTURE isolated Awake Unity.*FIXTURE scene started' -or
            $log -notmatch 'Chainloader startup complete' -or $player -match 'Exception|could not be instantiated|is missing!|different serialization layout') { throw "$scenario startup failure" }
        if ($scenario -eq 'guardNormal' -and $log -notmatch 'Loading \[Hulin Startup Guard 0\.2\.5\]') {
            throw 'Guard not present in normal fixture launch'
        }
        if ($scenario -eq 'missing') {
            if ($log -notmatch 'missing dependencies.*local.hulin.core' -or $log -match 'Loading \[Hulin Sandbox') {throw 'Missing dependency was not rejected'}
        } elseif ($log -match '\[(Error|Fatal)|Exception') { throw "$scenario unexpected error" }
        if ($scenario -eq 'probe' -and $log -notmatch 'LoadProbe ready\. Harmony') {throw 'Load probe failed'}
        $core=$scenario -in 'core','normal','sandbox','removed','pair'
        $active=$scenario -in 'sandbox','pair'
        if ([regex]::Matches($log,'Hulin Core ready\. Game API checked\.').Count -ne [int]$core) {throw 'Core readiness mismatch'}
        if (($log -match 'Loading \[Hulin Sandbox 0\.5\.1\]') -ne ($scenario -in 'normal','sandbox','pair')) {throw 'Wrong plugin set'}
        if (($log -match 'Sandbox ready: memory\.') -ne $active -or ($player -match 'FIXTURE session attached') -ne $active -or
            ($player -match 'FIXTURE session absent') -eq $active) {throw 'Unexpected sandbox state'}
        if ($scenario -eq 'pair' -and $player -notmatch 'FIXTURE modules local\.hulin\.core@0\.2\.0, local\.hulin\.fixture@1, local\.hulin\.sandbox\.progress@0\.5\.1, local\.hulin\.synthetic@1') {throw 'Missing loaded module in handshake'}
        "PASS: $scenario exit=0, Unity 6000.3.18f1, managed Chainloader before Awake, core=$core, in-memory session=$active"
    }
    foreach ($test in $cases) {
        $dir=$seed.FullName
        Copy-Item -LiteralPath "$loader/BepInEx" -Destination "$dir/BepInEx" -Recurse
        $plugins=New-Item -ItemType Directory -Path "$dir/BepInEx/plugins" -Force
        if ($test -eq 'probe') { Copy-Item tests/LoadProbe/bin/Release/netstandard2.1/LoadProbe.dll -Destination $plugins }
        if ($test -in 'core','normal','sandbox','removed','pair') { Expand-Archive -LiteralPath dist/HulinCore.zip -DestinationPath $dir -Force }
        if ($test -in 'missing','normal','sandbox','pair') { Expand-Archive -LiteralPath dist/HulinSandbox.zip -DestinationPath $dir -Force }
        if ($test -in 'guard','guardNormal') {
            Copy-Item -LiteralPath src/HulinGuard/bin/Release/netstandard2.1/HulinGuard.dll -Destination $plugins
        }
        $flags=@()
        if ($test -in 'sandbox','missing','pair','removed','guard') { $flags+='--hulin-sandbox' }
        $guest=$null
        $server=$null
        if ($test -eq 'pair') {
            $peer="$run/peer"
            Copy-Item -LiteralPath $dir -Destination $peer -Recurse
            $flags+='--fixture-peer=host'
        }
        try {
            $server=Start-FixturePlayer $dir $flags
            if ($test -eq 'pair') {
                $timer=[Diagnostics.Stopwatch]::StartNew()
                $port=0
                while (!$server.HasExited -and $timer.Elapsed.TotalSeconds -lt 18) {
                    Start-Sleep -Milliseconds 100
                    if ((Test-Path "$dir/player.log") -and (Get-Content "$dir/player.log" -Raw) -match 'FIXTURE LISTEN (\d+)') {
                        $port=[int]$Matches[1]
                        break
                    }
                }
                if (!$port) {throw 'Unity host did not listen'}
                $guest=Start-FixturePlayer $peer @('--hulin-sandbox',"--fixture-peer=$port")
                Confirm-FixturePlayer $guest $peer $test
            }
            Confirm-FixturePlayer $server $dir $test
            if ($test -eq 'pair') {
                $a=@(Get-Content "$dir/player.log"|Where-Object { $_ -match '^FIXTURE (PATH|RESULT|DONE) ' })
                $b=@(Get-Content "$peer/player.log"|Where-Object { $_ -match '^FIXTURE (PATH|RESULT|DONE) ' })
                if ($a.Count -ne 3 -or ($a -join '|') -cne ($b -join '|') -or
                    $a[0] -cnotmatch '^FIXTURE PATH ([a-f0-9]{32}) 1 right$' -or
                    $a[1] -cne "FIXTURE RESULT $($Matches[1]) 2 clear" -or
                    $a[2] -cne 'FIXTURE DONE floor=13 clears=1') {throw 'Unity peers diverged'}
                'PASS: 2 Unity processes, same room, round 1 right, round 2 clear, floor=13 clears=1'
            }
        } finally {
            foreach ($p in $server,$guest) {
                if ($null -ne $p) {
                    if (!$p.HasExited) { $p.Kill(); $p.WaitForExit() }
                    $p.Dispose()
                }
            }
        }
        $evidence=New-Item -ItemType Directory -Path "$run/$test"
        foreach ($item in 'BepInEx','player.log') {
            $source=(Resolve-Path -LiteralPath "$dir/$item").Path
            if ((Split-Path $source) -ne $seed.FullName -or $evidence.Parent.FullName -ne $run.FullName) {throw 'Unexpected evidence path'}
            Move-Item -LiteralPath $source -Destination $evidence.FullName
        }
    }
} finally {Pop-Location}
