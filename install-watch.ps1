<#
.SYNOPSIS
Builds the watch app and watch face with this machine's debug key and installs both on a connected watch.

.DESCRIPTION
Connect the watch first: turn on Wireless debugging in its Developer options, then run adb pair and adb connect.
The phone app must come from this machine too, because the phone and watch only share data when their signing keys
match. The app goes on before the face, so the face finds its weather when it's first chosen.
#>
param(
    # The watch's name from "adb devices". Needed only when several watches are connected.
    [string]$Device
)

$ErrorActionPreference = 'Stop'
$sdk = if ($env:ANDROID_HOME) { $env:ANDROID_HOME } else { Join-Path ${env:ProgramFiles(x86)} 'Android\android-sdk' }
$adb = Join-Path $sdk 'platform-tools\adb.exe'

if (-not $Device) {
    # A phone is usually attached as well, so only watches count.
    $watches = @(& $adb devices | Select-String '^(.+?)\s+device$' | ForEach-Object { $_.Matches[0].Groups[1].Value } |
        Where-Object { (& $adb -s $_ shell getprop ro.build.characteristics) -match 'watch' })
    if ($watches.Count -ne 1) { throw "Found $($watches.Count) watches. Connect one, or pass -Device." }
    $Device = $watches[0]
}

& dotnet build (Join-Path $PSScriptRoot 'Weather.Watch\Weather.Watch.csproj') -c Release
if ($LASTEXITCODE -ne 0) { throw 'The watch app did not build.' }
$face = & (Join-Path $PSScriptRoot 'Weather.WatchFace\build.ps1') | Select-Object -Last 1
$app = Join-Path $PSScriptRoot 'Weather.Watch\bin\Release\net10.0-android\com.mhayes1983.weather-Signed.apk'

foreach ($apk in $app, $face) {
    & $adb -s $Device install -r $apk
    if ($LASTEXITCODE -ne 0) { throw "Installing $(Split-Path $apk -Leaf) failed." }
}
