$ErrorActionPreference = 'Stop'
$run = Join-Path $PSScriptRoot 'Invoke-Rules.ps1'
foreach ($floor in 1..12) {
    $normal = & $run -Floor $floor
    $expected = if ($floor -le 4) {0} elseif ($floor -le 8) {1} else {2}
    if ($normal.Pool -ne $expected -or $normal.MilestoneFloor -ne ($floor % 4 -eq 0)) { throw "Floor $floor" }
    $singles = 0
    foreach ($roll in 0..99) {
        $case = & $run -Floor $floor -Node elite -Roll $roll
        if ($case.Encounter -eq 'elite-single') {
            $singles++
            if ($case.TargetMods -ne 1) { throw 'Single mods' }
        } elseif ($case.TargetMods -ne (1 + [int]($floor -ge 9))) { throw 'Group mods' }
    }
    if ($singles -ne (25 + 40 * [int]($floor -ge 9))) { throw "Chance $floor" }
    if ((& $run -Floor $floor -Node elite -EmptyBossPool).Encounter -ne 'elite-group') { throw 'Fallback' }
}
if ($null -ne (& $run -Floor 13 -Node boss).Pool) { throw 'Final' }
'PASS: floors 1-12, 1200 elite draws, empty pools, floor 13'
