<#
.SYNOPSIS
Builds the watch face APK with the Android SDK's own tools.

.DESCRIPTION
A Watch Face Format face may hold no code, and .NET for Android always adds some, so this isn't a .NET project.
The SDK and JDK come from ANDROID_HOME and JAVA_HOME, or Visual Studio's default folders. Without a key store it
signs with the debug key .NET for Android uses on this machine.
#>
param(
    [string]$KeyStore,
    [string]$KeyAlias = 'androiddebugkey',
    # The environment variable holding the key store's password, so it never appears in a command line.
    [string]$PasswordVariable,
    [string]$Output = (Join-Path $PSScriptRoot 'bin')
)

$ErrorActionPreference = 'Stop'

function Invoke-Tool([string]$Tool, [string[]]$Arguments) {
    & $Tool @Arguments
    if ($LASTEXITCODE -ne 0) { throw "$(Split-Path $Tool -Leaf) failed with exit code $LASTEXITCODE." }
}

# The newest folder by the first version number in its name, such as 37.0.0 or jdk-21.0.13.1.
function Get-Newest([string]$Folder, [string]$MustHold) {
    Get-ChildItem $Folder -Directory -ErrorAction SilentlyContinue |
        Where-Object { $_.Name -match '\d+(\.\d+){0,3}' -and (Test-Path (Join-Path $_.FullName $MustHold)) } |
        Sort-Object { $null = $_.Name -match '\d+(\.\d+){0,3}'; $v = $Matches[0]; if ($v -notmatch '\.') { $v += '.0' }; [version]$v } |
        Select-Object -Last 1 -ExpandProperty FullName
}

# The phone app's project is the one place the version is set.
$repo = Split-Path $PSScriptRoot -Parent
$phone = Get-Content (Join-Path $repo 'Weather.Android\Weather.Android.csproj') -Raw
$versionName = [regex]::Match($phone, '<ApplicationDisplayVersion>(.+?)<').Groups[1].Value
$versionCode = [regex]::Match($phone, '<ApplicationVersion>(\d+)<').Groups[1].Value
if (-not $versionName -or -not $versionCode) { throw 'No version in Weather.Android.csproj.' }

$sdk = if ($env:ANDROID_HOME) { $env:ANDROID_HOME } else { Join-Path ${env:ProgramFiles(x86)} 'Android\android-sdk' }
$tools = Get-Newest (Join-Path $sdk 'build-tools') 'aapt2.exe'
$platform = Get-Newest (Join-Path $sdk 'platforms') 'android.jar'
if (-not $tools -or -not $platform) { throw "No Android build tools or platform in $sdk. Set ANDROID_HOME to your Android SDK." }

if (-not $env:JAVA_HOME) {
    $env:JAVA_HOME = Get-Newest (Join-Path $env:ProgramFiles 'Android\openjdk') 'bin\java.exe'
    if (-not $env:JAVA_HOME) { throw 'No JDK found. Set JAVA_HOME.' }
}

if (-not $KeyStore) {
    $KeyStore = Join-Path $env:LOCALAPPDATA 'Xamarin\Mono for Android\debug.keystore'
    if (-not (Test-Path $KeyStore)) { throw 'No debug key yet. Build Weather.Android or Weather.Watch once to create it.' }
}

New-Item -ItemType Directory -Force $Output | Out-Null
$compiled = Join-Path $Output 'resources.zip'
$unsigned = Join-Path $Output 'unsigned.apk'
$aligned = Join-Path $Output 'aligned.apk'
$apk = Join-Path $Output 'com.mhayes1983.weather.watchface-Signed.apk'

$aapt2 = Join-Path $tools 'aapt2.exe'
Invoke-Tool $aapt2 @('compile', '--dir', (Join-Path $PSScriptRoot 'res'), '-o', $compiled)
Invoke-Tool $aapt2 @('link', '-o', $unsigned, '-I', (Join-Path $platform 'android.jar'),
    '--manifest', (Join-Path $PSScriptRoot 'AndroidManifest.xml'),
    '--min-sdk-version', '34', '--target-sdk-version', '35',
    '--version-code', $versionCode, '--version-name', $versionName, $compiled)
Invoke-Tool (Join-Path $tools 'zipalign.exe') @('-f', '-p', '4', $unsigned, $aligned)

$password = if ($PasswordVariable) { "env:$PasswordVariable" } else { 'pass:android' }
Invoke-Tool (Join-Path $tools 'apksigner.bat') @('sign', '--ks', $KeyStore, '--ks-key-alias', $KeyAlias,
    '--ks-pass', $password, '--key-pass', $password, '--out', $apk, $aligned)

Remove-Item $compiled, $unsigned, $aligned
Write-Output $apk
