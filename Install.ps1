# Installs or removes Qareen for one Revit year. Updating or removing needs Revit closed.
#   .\Install.ps1 -Year 2026
#   .\Install.ps1 -Year 2026 -Remove
[CmdletBinding(SupportsShouldProcess)]
param(
    [ValidateSet(2023, 2024, 2025, 2026)][int]$Year = 2026,
    [switch]$Remove,
    [string]$Root = (Join-Path $env:APPDATA 'Autodesk\Revit\Addins')
)
$ErrorActionPreference = 'Stop'
$addins = Join-Path $Root $Year
$target = Join-Path $addins 'Qareen'
$manifest = Join-Path $addins 'Qareen.addin'
# Revit locks an installed add-in; a first installation touches nothing in use.
$running = [bool](Get-Process Revit -ErrorAction SilentlyContinue)
if ($running -and (Test-Path $target)) {
    Write-Host 'Revit مفتوح. احفظ عملك وأغلقه، وسيكمل التثبيت وحده. لإلغاء الانتظار: Ctrl+C'
    while (Get-Process Revit -ErrorAction SilentlyContinue) { Start-Sleep 2 }
    $running = $false
}
if ($Remove) {
    foreach ($item in $manifest, $target) { if (Test-Path -LiteralPath $item) { Remove-Item -LiteralPath $item -Recurse -Force } }
    Write-Host "أُزيل القرين من Revit $Year."
    return
}
$source = Join-Path $PSScriptRoot "dist\$Year"
if (-not (Test-Path (Join-Path $source 'Qareen.Revit.dll'))) { throw "لا توجد نسخة جاهزة لعام $Year في $source" }
if ($PSCmdlet.ShouldProcess($target, 'تثبيت القرين')) {
    New-Item -ItemType Directory -Force $target | Out-Null
    Copy-Item (Join-Path $source '*') $target -Force
    @'
<?xml version="1.0" encoding="utf-8"?>
<RevitAddIns>
  <AddIn Type="Application">
    <Name>Qareen</Name>
    <Assembly>Qareen\Qareen.Revit.dll</Assembly>
    <AddInId>A2F4C0D7-3B1E-4C55-8E0B-6D9A51C7E204</AddInId>
    <FullClassName>Qareen.Revit.App</FullClassName>
    <VendorId>QRIN</VendorId>
    <AllowLoadingIntoExistingSession>No</AllowLoadingIntoExistingSession>
    <VendorDescription>Qareen, companion of the Arabic template</VendorDescription>
  </AddIn>
</RevitAddIns>
'@ | Set-Content -LiteralPath $manifest -Encoding UTF8
    Write-Host "ثُبّت القرين في Revit $Year. افتح Revit، ثم مشروعًا من التمبلت."
    if ($running) { Write-Host 'Revit مفتوح الآن: يظهر القرين بعد إعادة تشغيله.' }
}
