# Tests, builds every Revit year and refreshes dist.
param([int[]]$Years = @(2023, 2024, 2025, 2026))
$ErrorActionPreference = 'Stop'
Set-Location $PSScriptRoot
# The template is optional and is not part of this repository. Half of it is a mistake.
if (Test-Path template) { foreach ($file in 'Template ARCH-AR-2026.rte', 'الملاحظات المرمزة.txt') { if (-not (Test-Path -LiteralPath (Join-Path 'template' $file))) { throw "template\$file is missing." } } }
if (Test-Path dist) { Remove-Item dist -Recurse -Force }
dotnet test Qareen.Tests -v q; if ($LASTEXITCODE) { throw 'Tests failed.' }
dotnet build Qareen.Link -c Release -v q -nologo; if ($LASTEXITCODE) { throw 'Link failed.' }
foreach ($year in $Years) {
    dotnet build Qareen.Revit -c Release -p:RevitYear=$year -v q -nologo; if ($LASTEXITCODE) { throw "Build $year failed." }
    New-Item -ItemType Directory -Force "dist\$year" | Out-Null
    Copy-Item "Qareen.Revit\bin\Release\$year\*" "dist\$year" -Force -Exclude *.pdb
    # The link uses the same Qareen.Core.dll that is already there.
    Copy-Item 'Qareen.Link\bin\Release\net48\QareenLink.exe', 'Qareen.Link\SKILL.md' "dist\$year" -Force
}
# One installer that carries everything, and its hash: it shows a damaged download, not who published it.
dotnet build Qareen.Setup -c Release --no-incremental -v q -nologo; if ($LASTEXITCODE) { throw 'Setup failed.' }
Copy-Item 'Qareen.Setup\bin\Release\net48\Qareen-Setup.exe' . -Force
(Get-FileHash 'Qareen-Setup.exe' -Algorithm SHA256).Hash | Set-Content 'Qareen-Setup.sha256.txt'
Write-Host "Ready: $($Years -join ', ')"
