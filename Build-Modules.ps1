#requires -Version 7
param([switch]$GuestMenuOnly)
$ErrorActionPreference = 'Stop'
Push-Location $PSScriptRoot
try {
    . ./dev.ps1
    dotnet build src/HulinGuestMenu -c Release --source "$env:NUGET_PACKAGES"
    if ($LASTEXITCODE) { throw 'Guest menu build failed' }
    & (Join-Path $PSHOME pwsh.exe) -NoProfile -File tests/Test-GuestMenu.ps1
    if ($LASTEXITCODE) { throw 'Guest menu checks failed' }
    & (Join-Path $PSHOME pwsh.exe) -NoProfile -File tests/Test-LaunchChecks.ps1
    if ($LASTEXITCODE) { throw 'Launch checks failed' }
    & (Join-Path $PSHOME pwsh.exe) -NoProfile -File tests/Test-Identity.ps1
    if ($LASTEXITCODE) { throw 'Local identity checks failed' }
    $packages = @('HulinGuestMenu')
    if (!$GuestMenuOnly) {
        dotnet build src/HulinSandbox -c Release --source "$env:NUGET_PACKAGES"
        if ($LASTEXITCODE) { throw 'Build failed' }
        & (Join-Path $PSHOME pwsh.exe) -NoProfile -File tests/Test-Framework.ps1
        if ($LASTEXITCODE) { throw 'Framework checks failed' }
        & (Join-Path $PSHOME pwsh.exe) -NoProfile -File sandbox/Test-Sandbox.ps1
        if ($LASTEXITCODE) { throw 'Sandbox checks failed' }
        dotnet build tests/HulinLan.Tests -c Release --source "$env:NUGET_PACKAGES"
        if ($LASTEXITCODE) { throw 'LAN build failed' }
        dotnet tests/HulinLan.Tests/bin/Release/net10.0/HulinLan.Tests.dll
        if ($LASTEXITCODE) { throw 'LAN loopback checks failed' }
        $packages += 'HulinCore','HulinSandbox','HulinLan'
    }
    $out = Join-Path $PSScriptRoot 'dist'
    New-Item -ItemType Directory -Path $out -Force | Out-Null
    Add-Type -AssemblyName System.IO.Compression
    foreach ($name in $packages) {
        $dir = "src/$name/bin/Release/netstandard2.1"
        $prefix = "BepInEx/plugins/$name/"
        $files = @("$name.dll")
        if ($name -eq 'HulinGuestMenu') { $files += 'HulinGuard.dll' }
        if ($name -eq 'HulinSandbox') { $files += 'HulinProgress.dll' }
        if ($name -eq 'HulinLan') {
            $dir = 'sandbox/HulinLan/bin/Release/net10.0'
            $prefix = 'HulinLan/'
            $files += 'HulinProgress.dll','HulinLan.deps.json','HulinLan.runtimeconfig.json'
        }
        $target = Join-Path $out "$name.zip"
        $temp = "$target.$([guid]::NewGuid()).tmp"
        $zip = [IO.Compression.ZipFile]::Open($temp,'Create')
        try {
            foreach ($file in $files) {
                $source = (Resolve-Path "$dir/$file").Path
                [void][IO.Compression.ZipFileExtensions]::CreateEntryFromFile($zip,$source,"$prefix$file")
            }
        } finally { $zip.Dispose() }
        $zip = [IO.Compression.ZipFile]::OpenRead($temp)
        try {
            if ($zip.Entries.Count -ne $files.Count) { throw "Unexpected entries in $name" }
            foreach ($file in $files) {
                $entry = $zip.GetEntry("$prefix$file")
                if (!$entry) { throw "Missing $file" }
                $stream = $entry.Open()
                try { $hash = (Get-FileHash -InputStream $stream -Algorithm SHA256).Hash }
                finally { $stream.Dispose() }
                if ($hash -cne (Get-FileHash -LiteralPath "$dir/$file").Hash) { throw "Package mismatch: $file" }
                "PASS: $($entry.FullName) $hash"
            }
        } finally { $zip.Dispose() }
        [IO.File]::Move($temp,$target,$true)
        "$name.zip $((Get-FileHash -LiteralPath $target).Hash)"
    }
    if (!$GuestMenuOnly) {
        foreach ($stale in 'HulinPlay-0.2.4-win-x64.zip','HulinMod-0.2.4-win-x64.zip','player-0.2.4') {
            $stalePath = Join-Path $out $stale
            if (Test-Path -LiteralPath $stalePath) { Remove-Item -LiteralPath $stalePath -Recurse -Force }
        }
        $playerZip = Join-Path $out 'HulinMod-0.2.6-win-x64.zip'
        $tempZip = "$playerZip.$([guid]::NewGuid()).tmp"
        $modEntries = [ordered]@{
            'BepInEx/plugins/HulinCore/HulinCore.dll'           = 'src/HulinCore/bin/Release/netstandard2.1/HulinCore.dll'
            'BepInEx/plugins/HulinSandbox/HulinSandbox.dll'     = 'src/HulinSandbox/bin/Release/netstandard2.1/HulinSandbox.dll'
            'BepInEx/plugins/HulinSandbox/HulinProgress.dll'    = 'src/HulinSandbox/bin/Release/netstandard2.1/HulinProgress.dll'
            'BepInEx/plugins/HulinGuestMenu/HulinGuestMenu.dll' = 'src/HulinGuestMenu/bin/Release/netstandard2.1/HulinGuestMenu.dll'
            'BepInEx/plugins/HulinGuestMenu/HulinGuard.dll'     = 'src/HulinGuestMenu/bin/Release/netstandard2.1/HulinGuard.dll'
        }
        $textEntries = [ordered]@{
            'BepInEx/config/HulinMode.txt' = "SANDBOX`r`n"
            'BepInEx/config/BepInEx.cfg'   = "[Logging]`r`nUnityLogListening = false`r`n"
        }
            $zip = [IO.Compression.ZipFile]::Open($tempZip, 'Create')
            try {
                foreach ($entryName in $modEntries.Keys) {
                    $srcPath = (Resolve-Path $modEntries[$entryName]).Path
                    [void][IO.Compression.ZipFileExtensions]::CreateEntryFromFile($zip, $srcPath, $entryName)
                }
                foreach ($entryName in $textEntries.Keys) {
                    $e = $zip.CreateEntry($entryName)
                    $writer = [IO.StreamWriter]::new($e.Open(), [Text.UTF8Encoding]::new($false))
                    try { $writer.Write($textEntries[$entryName]) } finally { $writer.Dispose() }
                }
            } finally { $zip.Dispose() }
            $zip = [IO.Compression.ZipFile]::OpenRead($tempZip)
            try {
                if ($zip.Entries.Count -ne ($modEntries.Count + $textEntries.Count)) { throw 'Unexpected player package entries' }
                foreach ($e in $zip.Entries) {
                    if ($e.FullName -match 'Probe|Backrooms|Assembly-CSharp|\.exe$') { throw "Forbidden entry in player package: $($e.FullName)" }
                }
                foreach ($entryName in $modEntries.Keys) {
                    $e = $zip.GetEntry($entryName)
                    if (!$e) { throw "Missing $entryName in player package" }
                    $stream = $e.Open()
                    try { $hash = (Get-FileHash -InputStream $stream -Algorithm SHA256).Hash }
                    finally { $stream.Dispose() }
                    if ($hash -cne (Get-FileHash -LiteralPath $modEntries[$entryName]).Hash) { throw "Player package hash mismatch: $entryName" }
                }
            } finally { $zip.Dispose() }
            [IO.File]::Move($tempZip, $playerZip, $true)
            "$(Split-Path $playerZip -Leaf) $((Get-FileHash -LiteralPath $playerZip).Hash)"
    }
} finally { Pop-Location }
