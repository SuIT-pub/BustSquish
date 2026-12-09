# Builds both editions (Release): bin/Release/Free/BustSquish.dll and bin/Release/Plus/BustSquish.dll.
#   powershell -File scripts/build-editions.ps1 [-Edition Free|Plus|Both]
param([ValidateSet("Free", "Plus", "Both")][string]$Edition = "Both")
$ErrorActionPreference = "Stop"
$Project = Join-Path $PSScriptRoot "..\src\BustSquish\BustSquish.csproj"
$Editions = if ($Edition -eq "Both") { @("Free", "Plus") } else { @($Edition) }
foreach ($e in $Editions) {
    dotnet build $Project -c Release -p:Edition=$e -nologo -v q
    if ($LASTEXITCODE -ne 0) { Write-Output "FAILED: $e"; exit 1 }
    $dll = Join-Path $PSScriptRoot "..\bin\Release\$e\BustSquish.dll"
    $version = [System.Reflection.AssemblyName]::GetAssemblyName((Resolve-Path $dll)).Version
    # Plus code lives in the BustSquish.Plus namespace (folders named Plus): the Free build must not carry any of it.
    $plusCode = Select-String -Path $dll -Pattern "BustSquish.Plus" -SimpleMatch -Quiet
    if ($e -eq "Free" -and $plusCode) { Write-Output "FAILED: the Free build contains Plus code"; exit 1 }
    Write-Output "$e -> $dll ($version)"
}
