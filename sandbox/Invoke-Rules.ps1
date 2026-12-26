param(
    [ValidateRange(1,13)][int]$Floor = 1,
    [ValidateSet('fight','elite','boss')][string]$Node = 'fight',
    [ValidateRange(0,99)][int]$Roll = 0,
    [switch]$EmptyBossPool,
    [ValidatePattern('\A[a-z0-9_-]{1,32}\z')][string]$Slot,
    [switch]$Cleared
)
$ErrorActionPreference = 'Stop'
if (($Floor -eq 13) -ne ($Node -eq 'boss')) { throw 'Floor 13 is reserved for the final encounter.' }
$pool = [math]::Floor(($Floor-1)/4)
$mods = 0
$kind = $Node
if ($Node -eq 'boss') { $pool = $null; $mods = $null }
if ($Node -eq 'elite') {
    $chance = if ($Floor -lt 9) {25} else {65}
    if (!$EmptyBossPool -and $Roll -lt $chance) {
        $kind = 'elite-single'
        $pool = [math]::Max(1,[int]$pool)
        $mods = 1
    } else {
        $kind = 'elite-group'
        $pool = [math]::Min(2,[int]$pool+1)
        $mods = if ($Floor -lt 9) {1} else {2}
    }
}
$result = [pscustomobject]@{
    Simulation = 'local-rules-v1'
    Floor = $Floor
    Encounter = $kind
    Pool = $pool
    TargetMods = $mods
    MilestoneFloor = $Floor -in 4,8,12
}
if ($Cleared -and $Node -ne 'boss') { throw 'Only a final encounter can clear a run.' }
if ($PSBoundParameters.ContainsKey('Slot')) {
    Add-Type -Path "$PSScriptRoot/../src/HulinProgress/bin/Release/netstandard2.1/HulinProgress.dll"
    $store = [HulinLab.ProgressStore]::new($Slot)
    $result | Add-Member -NotePropertyName Progress -NotePropertyValue ($store.Record($Floor, $Cleared.IsPresent))
}
$result
