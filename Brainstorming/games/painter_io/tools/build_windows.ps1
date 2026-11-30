# Builds the Windows player and refreshes the copy that tools\play.cmd launches.
#
#   pwsh -NoProfile -File tools/build_windows.ps1                 build into Build/Windows, then mirror it to Build/Play
#   pwsh -NoProfile -File tools/build_windows.ps1 -NoPlayCopy     build into Build/Windows only
#
# The build goes through tools/unity.ps1 (the project lock), so it waits when another Unity job runs. It compiles the
# project first (a compile error fails the build and the first errors are printed). When a PainterIO.exe is running from
# Build\Windows the exe cannot be replaced (Windows refuses to delete it): the player is then built into Build\WindowsNext,
# mirrored to Build\Play and the temporary folder removed; the running exe is never closed by this script. A player running
# from Build\Play blocks the mirror step, which is then skipped with a warning.
# Exit code 0 = built (and mirrored unless skipped), 1 = failed.
param(
    [switch]$NoPlayCopy,
    [string]$Agent = "build"
)

$ErrorActionPreference = "Stop"
$root = Split-Path -Parent $PSScriptRoot
Set-Location $root

function Get-RunningFrom([string]$folder) {
    $full = [IO.Path]::GetFullPath((Join-Path $root $folder)).TrimEnd('\') + '\'
    return @(Get-Process -Name PainterIO -ErrorAction SilentlyContinue | Where-Object {
        $_.Path -and $_.Path.StartsWith($full, [StringComparison]::OrdinalIgnoreCase)
    })
}

function Get-FirstErrors([string]$text, [int]$count) {
    $found = @([regex]::Matches($text, '(?m)^.*(error CS\d{4}|\[Builder\].*(FAIL|fail|threw).*|Build Finished, Result: Failure.*).*$') |
        ForEach-Object { $_.Value.Trim() } | Select-Object -Unique -First $count)
    return $found
}

$outRel = "Build/Windows"
if ((Get-RunningFrom "Build\Windows").Count -gt 0) {
    $outRel = "Build/WindowsNext"
    Write-Host "WARNING: a PainterIO.exe is running from Build\Windows and cannot be replaced; building into $outRel instead (that exe is left running and stays on the old version)."
}
$tempBuild = $outRel -ne "Build/Windows"
$out = Join-Path $root $outRel

$logRel = "Logs/${Agent}_windows.log"
$logPath = Join-Path $root $logRel
Remove-Item -LiteralPath $logPath -ErrorAction SilentlyContinue
$start = Get-Date
$buildOut = if ($tempBuild) { "-buildOut $outRel " } else { "" }
$unityArgs = "run . --timeout 1800 -- ${buildOut}-executeMethod PainterIO.Editor.Builder.BuildWindows -logFile $logRel"
Write-Host "Building the Windows player into $outRel (this takes about a minute)..."
& pwsh -NoProfile -File (Join-Path $PSScriptRoot "unity.ps1") -Agent $Agent -UnityArgs $unityArgs *>&1 | Out-Null
$code = $LASTEXITCODE
$text = if (Test-Path -LiteralPath $logPath) { Get-Content -LiteralPath $logPath -Raw } else { "" }
if ($null -eq $text) { $text = "" }

$exe = Join-Path $out "PainterIO.exe"
$ok = $code -eq 0 -and (Test-Path -LiteralPath $exe)
if ($ok) {
    # The exe keeps the engine's old date: freshness is judged on the newest file of PainterIO_Data.
    $newest = Get-ChildItem -LiteralPath (Join-Path $out "PainterIO_Data") -Recurse -File -ErrorAction SilentlyContinue |
        Sort-Object LastWriteTime -Descending | Select-Object -First 1
    if (-not $newest -or $newest.LastWriteTime -lt $start.AddSeconds(-5)) { $ok = $false }
}
if (-not $ok) {
    Write-Host "FAIL: the Windows build did not complete (exit=$code, log: $logRel)."
    foreach ($line in (Get-FirstErrors $text 5)) { Write-Host "  $line" }
    exit 1
}
$mb = [Math]::Round(((Get-ChildItem -LiteralPath $out -Recurse -File | Measure-Object Length -Sum).Sum / 1MB), 1)
Write-Host "OK: $outRel/PainterIO.exe built ($mb MB)."

if ($NoPlayCopy) { Write-Host "Build/Play not refreshed (-NoPlayCopy)."; exit 0 }

if ((Get-RunningFrom "Build\Play").Count -gt 0) {
    Write-Host "WARNING: a PainterIO.exe is running from Build\Play: close it, then mirror $outRel to Build\Play (robocopy /MIR) or run this script again."
    exit 0
}
robocopy $out (Join-Path $root "Build/Play") /MIR /NFL /NDL /NJH /NJS /NP | Out-Null
if ($LASTEXITCODE -ge 8) {
    Write-Host "FAIL: robocopy to Build/Play failed (exit $LASTEXITCODE)."
    exit 1
}
$global:LASTEXITCODE = 0
if ($tempBuild) { Remove-Item -LiteralPath $out -Recurse -Force -Confirm:$false }
$playExe = Get-Item -LiteralPath (Join-Path $root "Build/Play/PainterIO.exe")
Write-Host "OK: Build/Play refreshed ($($playExe.LastWriteTime)). Play it with tools\play.cmd."
exit 0
