# Builds the Android APK into Build/Android/PainterIO.apk.
#
#   pwsh -NoProfile -File tools/build_apk.ps1
#
# The build goes through tools/unity.ps1 (the project lock), so it waits when another Unity job runs. It is started with
# -buildTarget Android (so the VIBRATE Gradle callback is compiled in), compiles the project first (a compile error fails
# the build and the first errors are printed), and then reads android.permission.VIBRATE back from the APK's binary
# manifest. The first build after a long pause can take several minutes (Gradle). Exit code 0 = built and checked, 1 = failed.
param(
    [string]$Agent = "build"
)

$ErrorActionPreference = "Stop"
$root = Split-Path -Parent $PSScriptRoot
Set-Location $root

function Get-FirstErrors([string]$text, [int]$count) {
    $found = @([regex]::Matches($text, '(?m)^.*(error CS\d{4}|\[Builder\].*(FAIL|fail|threw).*|Build Finished, Result: Failure.*|FAILURE: .*).*$') |
        ForEach-Object { $_.Value.Trim() } | Select-Object -Unique -First $count)
    return $found
}

function Test-ApkPermission([string]$apk, [string]$permission) {
    Add-Type -AssemblyName System.IO.Compression.FileSystem
    $zip = [System.IO.Compression.ZipFile]::OpenRead($apk)
    try {
        $entry = $zip.GetEntry("AndroidManifest.xml")
        if (-not $entry) { return $null }
        $stream = $entry.Open()
        $ms = [System.IO.MemoryStream]::new()
        try { $stream.CopyTo($ms) } finally { $stream.Dispose() }
        $bytes = $ms.ToArray()
        # Binary XML string pools are UTF-16LE (or UTF-8 when flagged): look for both encodings.
        $u16 = [System.Text.Encoding]::Unicode.GetString($bytes)
        $u16odd = if ($bytes.Length -gt 1) { [System.Text.Encoding]::Unicode.GetString($bytes, 1, $bytes.Length - 1) } else { "" }
        $u8 = [System.Text.Encoding]::UTF8.GetString($bytes)
        return ($u16.Contains($permission) -or $u16odd.Contains($permission) -or $u8.Contains($permission))
    }
    finally { $zip.Dispose() }
}

$apk = Join-Path $root "Build/Android/PainterIO.apk"
$logRel = "Logs/${Agent}_apk.log"
$logPath = Join-Path $root $logRel
Remove-Item -LiteralPath $logPath -ErrorAction SilentlyContinue
$start = Get-Date
$unityArgs = "run . --timeout 3600 -- -buildTarget Android -executeMethod PainterIO.Editor.Builder.BuildAndroid -logFile $logRel"
Write-Host "Building the Android APK (this takes a few minutes)..."
& pwsh -NoProfile -File (Join-Path $PSScriptRoot "unity.ps1") -Agent $Agent -UnityArgs $unityArgs *>&1 | Out-Null
$code = $LASTEXITCODE
$text = if (Test-Path -LiteralPath $logPath) { Get-Content -LiteralPath $logPath -Raw } else { "" }
if ($null -eq $text) { $text = "" }

if ($code -ne 0) {
    Write-Host "FAIL: the APK build did not complete (exit=$code, log: $logRel)."
    foreach ($line in (Get-FirstErrors $text 5)) { Write-Host "  $line" }
    exit 1
}
if (-not (Test-Path -LiteralPath $apk)) { Write-Host "FAIL: exit=0 but $apk is missing."; exit 1 }
$file = Get-Item -LiteralPath $apk
if ($file.LastWriteTime -lt $start.AddSeconds(-5)) { Write-Host "FAIL: exit=0 but the APK is older than this run."; exit 1 }
$permission = "android.permission.VIBRATE"
$has = $null
try { $has = Test-ApkPermission $apk $permission } catch { $has = $null }
if ($null -eq $has) { Write-Host "FAIL: APK built but its AndroidManifest.xml could not be read."; exit 1 }
if (-not $has) { Write-Host "FAIL: APK built but $permission is missing from its manifest."; exit 1 }
$mb = [Math]::Round($file.Length / 1MB, 1)
Write-Host "OK: Build/Android/PainterIO.apk ($mb MB, $($file.LastWriteTime)), $permission present in the APK manifest."
exit 0
