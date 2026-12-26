#requires -Version 7
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'LaunchChecks.ps1')
$valid = '"StateFlags" "4" "buildid" "27624637" "TargetBuildID" "0"'
if ((Get-ReadySteamBuild $valid '27624637') -cne '27624637') { throw 'Valid Steam build rejected.' }
foreach ($changed in $valid.Replace('"4"','"6"'),$valid.Replace('"0"','"123"'),$valid.Replace('27624637','1'),'') {
    $rejected = $false
    try { $null = Get-ReadySteamBuild $changed '27624637' } catch { $rejected = $true }
    if (!$rejected) { throw 'Unexpected build accepted.' }
}
$ticket = '--hulin-test=' + [guid]::NewGuid().ToString('N')
$launch = '"My Game.exe" -guest --hulin-sandbox ' + $ticket
if (!(Test-OwnLaunch $launch $ticket)) { throw 'Test launch not recognized.' }
foreach ($other in $launch.Replace('-guest',''),$launch.Replace('--hulin-sandbox',''),($launch+'1'),$launch.Replace($ticket,'') ) {
    if (Test-OwnLaunch $other $ticket) { throw 'Unrelated launch matched.' }
}
'PASS: Steam build, scheduled update, missing arguments and unrelated launch tickets'
