param([Parameter(Mandatory)][string]$Path)
$ErrorActionPreference = 'Stop'
$config = @{}
$issues = [Collections.Generic.List[string]]::new()
foreach ($line in Get-Content -LiteralPath $Path) {
    if ($line -match '^\s*(#|$)') { continue }
    if ($line -notmatch '^\s*([\w.:-]+)\s*=\s*"([^"]*)"\s*$') {
        $issues.Add('Unparsed VMX setting')
        continue
    }
    $key = $Matches[1]
    if ($config.ContainsKey($key)) { $issues.Add("Duplicate $key") }
    $config[$key] = $Matches[2]
}
foreach ($key in 'isolation.tools.hgfs.disable','isolation.tools.copy.disable','isolation.tools.paste.disable','isolation.tools.dnd.disable') {
    if ($config[$key] -ne 'TRUE') { $issues.Add("Require $key = TRUE") }
}
foreach ($key in 'usb.present','ehci.present','usb_xhci.present') {
    if ($config[$key] -ne 'FALSE') { $issues.Add("Require $key = FALSE") }
}
foreach ($key in $config.Keys) {
    if ($key -match '^(ethernet\d+|serial\d+|parallel\d+|pciPassthru\d+)\.') {
        $device = $Matches[1]
        if ($config["$device.present"] -ne 'FALSE') { $issues.Add("Remove $device") }
    }
    if ($key -match '^sharedFolder\d+\.') { $issues.Add('Remove mapped folders') }
}
if ($config['guestOS'] -notmatch '^windows') { $issues.Add('Expected Windows guest') }
[pscustomobject]@{
    StaticChecksPassed = ($issues.Count -eq 0)
    Issues = @($issues | Sort-Object -Unique)
    RuntimeVerified = $false
}
