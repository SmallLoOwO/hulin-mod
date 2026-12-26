#requires -Version 7
$ErrorActionPreference = 'Stop'
$run = Join-Path $PSScriptRoot Invoke-Rules.ps1
Add-Type -Path "$PSScriptRoot/../src/HulinProgress/bin/Release/netstandard2.1/HulinProgress.dll"
$memory = [HulinLab.ProgressStore]::new()
if ($memory.FileName -or $memory.Record(8,$false).BestFloor -ne 8) { throw 'Memory mode' }
$id = [guid]::NewGuid().ToString('N').Substring(0,16)
$a = [HulinLab.ProgressStore]::new("test-a-$id")
$b = [HulinLab.ProgressStore]::new("test-b-$id")
if ((Test-Path $a.FileName) -or (Test-Path $b.FileName)) { throw 'Unexpected existing slot' }
try {
    & (Join-Path $PSHOME pwsh.exe) -NoProfile -File $run -Slot "test-a-$id" -Floor 13 -Node boss | Out-Null
    if ($LASTEXITCODE -ne 0) { throw 'Child process' }
    $read = [HulinLab.ProgressStore]::new("test-a-$id").Current
    if ($read.LastFloor -ne 13 -or $read.ClearedRuns -ne 0) { throw 'Cross-process read' }
    $null = & $run -Slot "test-a-$id" -Floor 13 -Node boss -Cleared
    $p = $a.Record(2,$false)
    if ($p.BestFloor -ne 13 -or $p.LastFloor -ne 2 -or $p.ClearedRuns -ne 1) { throw 'Progress' }
    if ((Get-Content -Raw -LiteralPath ($a.FileName+'.bak') | ConvertFrom-Json).ClearedRuns -ne 1) { throw 'Backup' }
    if ($b.Record(4,$false).BestFloor -ne 4) { throw 'Slot isolation' }
    [IO.File]::WriteAllText($b.FileName,'{broken')
    $failed = $false
    try { $null = $b.Record(6,$false) } catch { $failed = $true }
    if (!$failed -or [IO.File]::ReadAllText($b.FileName) -ne '{broken') { throw 'Corruption handling' }
    $failed = $false
    try { $null = [HulinLab.ProgressStore]::new('../escape') } catch { $failed = $true }
    if (!$failed) { throw 'Unsafe path' }
    'PASS: memory, separate process, clear count, backup, independent slots, corrupt file, invalid path'
} finally {
    foreach ($file in $a.FileName,$b.FileName) {
        foreach ($path in $file,($file+'.bak')) {
            if (Test-Path -LiteralPath $path) { Remove-Item -LiteralPath $path }
        }
    }
}

