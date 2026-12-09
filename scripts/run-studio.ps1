# Dev harness: installs the freshly built BustSquish.dll, starts HS2 Studio (only if it is not running), runs a dev job.
#   powershell -File scripts/run-studio.ps1 -Job "dump;dent 20" [-NoQuit] [-TimeoutMin 20]
# Without -NoQuit the job should end in "quit" (the plugin answers Studio's exit confirmation); the script stops the
# process only if it is still alive 90 s after the job finished.
param(
    [Parameter(Mandatory = $true)][string]$Job,
    [int]$TimeoutMin = 20,
    [switch]$NoQuit,
    [ValidateSet("Free", "Plus")][string]$Edition = "Plus"
)
$ErrorActionPreference = "Stop"
$Game = "D:\Honey Select"
$Exe = Join-Path $Game "StudioNEOV2.exe"
$JobFile = Join-Path $Game "BepInEx\config\BustSquish.devjob.txt"
$InstallDir = Join-Path $Game "BepInEx\plugins\BustSquish"
$Built = Join-Path $PSScriptRoot "..\bin\Release\$Edition\BustSquish.dll"

if (Get-Process StudioNEOV2 -ErrorAction SilentlyContinue) { Write-Output "ABORT: Studio is running - nothing touched."; exit 2 }
New-Item -ItemType Directory -Force $InstallDir | Out-Null
Copy-Item $Built (Join-Path $InstallDir "BustSquish.dll") -Force
if (Test-Path "$JobFile.log") { Remove-Item "$JobFile.log" }
$lines = $Job.Split(";") | ForEach-Object { $_.Trim() } | Where-Object { $_ }
Set-Content -Path $JobFile -Value $lines -Encoding UTF8

$r = Invoke-CimMethod -ClassName Win32_Process -MethodName Create -Arguments @{ CommandLine = "`"$Exe`""; CurrentDirectory = $Game }
if ($r.ReturnValue -ne 0) { Write-Output "ABORT: could not start Studio"; exit 4 }
$p = Get-Process -Id $r.ProcessId
Write-Output "started Studio pid $($p.Id) at $(Get-Date -Format HH:mm:ss)"
$deadline = (Get-Date).AddMinutes($TimeoutMin)
while ((Get-Date) -lt $deadline) {
    Start-Sleep -Seconds 5
    if ((Test-Path "$JobFile.log") -and (Select-String -Path "$JobFile.log" -Pattern "^-- done" -Quiet)) { break }
    if ($p.HasExited) { break }
}
if (Test-Path "$JobFile.log") { Get-Content "$JobFile.log" } else { Write-Output "no job log (timeout or crash)" }
Write-Output "ready at $(Get-Date -Format HH:mm:ss)"
if (-not $NoQuit) {
    if (-not $p.WaitForExit(90000)) { Write-Output "stopping own Studio pid $($p.Id)"; Stop-Process -Id $p.Id -Force }
    else { Write-Output "Studio exited" }
}
