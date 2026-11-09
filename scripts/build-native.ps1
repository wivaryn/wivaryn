param(
    [ValidateSet('x64', 'arm64', 'x86')]
    [string]$Architecture = 'x64'
)

$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
$sdkProject = Join-Path $root 'native\WebView2Sdk.csproj'
$sdkAssets = Join-Path $root 'native\obj\project.assets.json'
$sdkVersion = ([xml](Get-Content -LiteralPath $sdkProject -Raw)).Project.ItemGroup.PackageDownload.Version.Trim([char[]]'[]')

if (-not (Test-Path -LiteralPath $sdkAssets)) {
    & dotnet restore $sdkProject
    if ($LASTEXITCODE -ne 0) { throw 'Restoring the pinned WebView2 SDK failed.' }
}
$assets = Get-Content -LiteralPath $sdkAssets -Raw | ConvertFrom-Json
$sdkDirectory = $null
foreach ($folder in $assets.packageFolders.PSObject.Properties.Name) {
    $candidate = Join-Path $folder "microsoft.web.webview2\$sdkVersion\build\native"
    if (Test-Path -LiteralPath (Join-Path $candidate 'include\WebView2.h')) {
        $sdkDirectory = $candidate
        break
    }
}
if ($null -eq $sdkDirectory) {
    throw "WebView2 SDK $sdkVersion is missing. Restore native\WebView2Sdk.csproj, then retry."
}

$vswhere = Join-Path ${env:ProgramFiles(x86)} 'Microsoft Visual Studio\Installer\vswhere.exe'
if (-not (Test-Path -LiteralPath $vswhere)) { throw 'Visual Studio Installer and the C++ desktop workload are required.' }
$installation = & $vswhere -latest -prerelease -products '*' -requires Microsoft.VisualStudio.Component.VC.Tools.x86.x64 -property installationPath
if (-not $installation) { throw 'No Visual Studio C++ desktop toolchain was found.' }
$vcvars = Join-Path $installation 'VC\Auxiliary\Build\vcvarsall.bat'
$cmake = (Get-Command cmake -ErrorAction Stop).Source
$target = switch ($Architecture) { 'arm64' { 'x64_arm64' } 'x86' { 'x64_x86' } default { 'x64' } }
$build = Join-Path $root "artifacts\build\nmake-win-$Architecture"
$output = Join-Path $root "artifacts\native\win-$Architecture"
$source = Join-Path $root 'native'
$command = "call `"$vcvars`" $target >nul && `"$cmake`" -S `"$source`" -B `"$build`" -G `"NMake Makefiles`" -DCMAKE_BUILD_TYPE=Release -DWEBVIEW2_SDK_DIR=`"$sdkDirectory`" -DWB_OUTPUT_DIR=`"$output`" && `"$cmake`" --build `"$build`""
& $env:ComSpec /d /c $command
if ($LASTEXITCODE -ne 0) { throw "Native build failed for win-$Architecture." }
Write-Output "Native ABI 4 bridge built: $output"
