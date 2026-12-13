param(
    [Parameter(ValueFromRemainingArguments = $true)]
    [string[]]$GodotArguments = @()
)

$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'Enter-WodraDevelopmentEnvironment.ps1')

$projectDir = Join-Path (Split-Path -Parent $PSScriptRoot) 'src\IndoorCycling.Game'
$userProfile = Join-Path $env:WODRA_DEV_ROOT 'userdata'
$roaming = Join-Path $userProfile 'Roaming'
$local = Join-Path $userProfile 'Local'
New-Item -ItemType Directory -Path $roaming, $local -Force | Out-Null

$previousAppData = $env:APPDATA
$previousLocalAppData = $env:LOCALAPPDATA
try {
    $env:APPDATA = $roaming
    $env:LOCALAPPDATA = $local
    & $env:GODOT_PATH --path $projectDir @GodotArguments
    exit $LASTEXITCODE
}
finally {
    $env:APPDATA = $previousAppData
    $env:LOCALAPPDATA = $previousLocalAppData
}
