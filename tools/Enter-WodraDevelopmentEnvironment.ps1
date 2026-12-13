param([switch]$RequireEpicOnlineServices)
$ErrorActionPreference = 'Stop'

$repoRoot = [System.IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..'))
$devRoot = Split-Path -Parent $repoRoot
while ($devRoot -and -not (Test-Path -LiteralPath (Join-Path $devRoot 'toolchains\Godot-4.8'))) {
    $devRoot = Split-Path -Parent $devRoot
}
if (-not $devRoot) {
    throw 'Could not find the Wodra development root containing toolchains\Godot-4.8.'
}
$env:WODRA_DEV_ROOT = $devRoot

$godot = Join-Path $devRoot 'toolchains\Godot-4.8\Godot_v4.8-stable_mono_win64\Godot_v4.8-stable_mono_win64_console.exe'
$godotEditor = Join-Path $devRoot 'toolchains\Godot-4.8\Godot_v4.8-stable_mono_win64\Godot_v4.8-stable_mono_win64.exe'
$eosSdk = Join-Path $devRoot 'toolchains\EOS-SDK'
$eosConfig = Join-Path $devRoot 'config\eos-client.json'
foreach ($required in @($godot, $godotEditor)) {
    if (-not (Test-Path -LiteralPath $required -PathType Leaf)) {
        throw "Wodra development dependency is missing: $required"
    }
}
if (Test-Path -LiteralPath (Join-Path $eosSdk 'SDK\Source\Generated\Bindings.cs') -PathType Leaf) { $env:EOS_SDK_ROOT = $eosSdk }
if (Test-Path -LiteralPath $eosConfig -PathType Leaf) { $env:EOS_CLIENT_CONFIG_PATH = $eosConfig }
if ($RequireEpicOnlineServices -and (-not (Test-Path -LiteralPath (Join-Path $eosSdk 'SDK\Source\Generated\Bindings.cs') -PathType Leaf) -or -not (Test-Path -LiteralPath $eosConfig -PathType Leaf))) {
    throw 'EOS SDK and config are required for this operation; install them under the development root or set EOS_SDK_ROOT and EOS_CLIENT_CONFIG_PATH.'
}

$localDotnetHome = Join-Path $devRoot '.dotnet'
$localNugetRoot = Join-Path $devRoot '.nuget'
$localTempRoot = Join-Path $devRoot 'temp'
$localAppData = Join-Path $devRoot 'userdata\Local'
$localRoamingAppData = Join-Path $devRoot 'userdata\Roaming'
New-Item -ItemType Directory -Path $localDotnetHome, $localNugetRoot, $localTempRoot, $localAppData, $localRoamingAppData -Force | Out-Null

$env:DOTNET_CLI_HOME = $localDotnetHome
$env:NUGET_PACKAGES = (Join-Path $localNugetRoot 'packages') + [System.IO.Path]::DirectorySeparatorChar
$env:NUGET_HTTP_CACHE_PATH = Join-Path $localNugetRoot 'http-cache'
$env:LOCALAPPDATA = $localAppData
$env:APPDATA = $localRoamingAppData
$env:TEMP = $localTempRoot
$env:TMP = $localTempRoot
$env:GODOT_PATH = $godot
$env:GODOT_EDITOR_PATH = $godotEditor
$env:WODRA_ASSET_ROOT = Join-Path $devRoot 'wodra_bikes'
$env:WODRA_PUBLISH_ROOT = Join-Path $devRoot 'wodra_publish'
$env:WODRA_TEMP_ROOT = $localTempRoot

Write-Host "Wodra environment is scoped to this PowerShell process: $devRoot"
Write-Host "NuGet cache: $env:NUGET_PACKAGES"
Write-Host "Temporary build files: $env:TEMP"
