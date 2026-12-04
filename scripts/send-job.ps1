# Sends a dev job to the running Studio (BustSquish polls every second) and prints the results.
#   powershell -File scripts/send-job.ps1 -Job "dump;dent 20" [-TimeoutSec 120]
param(
    [Parameter(Mandatory = $true)][string]$Job,
    [int]$TimeoutSec = 120
)
$JobFile = "D:\Honey Select\BepInEx\config\BustSquish.devjob.txt"
if (-not (Get-Process StudioNEOV2 -ErrorAction SilentlyContinue)) { Write-Output "ABORT: Studio is not running"; exit 2 }
$before = if (Test-Path "$JobFile.log") { (Get-Content "$JobFile.log").Count } else { 0 }
$lines = $Job.Split(";") | ForEach-Object { $_.Trim() } | Where-Object { $_ }
Set-Content -Path $JobFile -Value $lines -Encoding UTF8
$deadline = (Get-Date).AddSeconds($TimeoutSec)
while ((Get-Date) -lt $deadline) {
    Start-Sleep -Milliseconds 500
    if (-not (Test-Path "$JobFile.log")) { continue }
    $new = Get-Content "$JobFile.log" | Select-Object -Skip $before
    if ($new | Where-Object { $_ -like "-- done*" }) { $new; exit 0 }
}
Write-Output "timeout; partial:"; if (Test-Path "$JobFile.log") { Get-Content "$JobFile.log" | Select-Object -Skip $before }
exit 1
