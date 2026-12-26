$env:DOTNET_ROOT = Join-Path $PSScriptRoot '.tools'
$env:PATH = "$env:DOTNET_ROOT;$env:PATH"
$env:DOTNET_CLI_HOME = Join-Path $env:DOTNET_ROOT 'home'
$env:NUGET_PACKAGES = Join-Path $env:DOTNET_ROOT 'packages'
$env:DOTNET_CLI_TELEMETRY_OPTOUT = '1'
$env:DOTNET_NOLOGO = '1'
