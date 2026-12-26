function Get-ReadySteamBuild([string]$Acf, [string]$Expected) {
    if ($Acf -notmatch '"StateFlags"\s+"4"' -or $Acf -notmatch '"buildid"\s+"(\d+)"') {
        throw 'Steam has not finished installing this game.'
    }
    $build = $Matches[1]
    if ($build -cne $Expected) { throw 'Unsupported Steam build. Recheck game and patch targets.' }
    if ($Acf -match '"TargetBuildID"\s+"(\d+)"' -and $Matches[1] -notin '0',$build) {
        throw 'A different Steam build is queued.'
    }
    return $build
}

function Test-OwnLaunch([string]$CommandLine, [string]$Ticket) {
    $parts = $CommandLine -split '\s+' | ForEach-Object { $_.Trim('"') }
    return $Ticket -cmatch '^--hulin-test=[a-f0-9]{32}$' -and $Ticket -cin $parts -and
        '-guest' -cin $parts -and '--hulin-sandbox' -cin $parts
}

function Test-LaunchProcess($Process, [string]$Exe, [datetime]$Since, [string]$Ticket) {
    if ($Process.StartTime.ToUniversalTime() -lt $Since -or $Process.Path -ne $Exe) { return $false }
    $row = Get-CimInstance Win32_Process -Filter "ProcessId = $($Process.Id)" -OperationTimeoutSec 3
    return $row.ExecutablePath -eq $Exe -and (Test-OwnLaunch $row.CommandLine $Ticket) -and !$Process.HasExited
}
