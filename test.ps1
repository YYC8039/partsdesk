$ErrorActionPreference = 'Stop'
$base = $PSScriptRoot
& "$base\build.ps1"
$fw = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
$csc = Join-Path $fw 'csc.exe'
& $csc /nologo /codepage:65001 /langversion:5 /platform:x64 "/out:$base\out\InventoryTests.exe" "$base\src\InventoryDomain.cs" "$base\src\InventoryStore.cs" "$base\tests\InventoryTests.cs"
if ($LASTEXITCODE) { throw 'Inventory test compilation failed.' }
& "$base\out\InventoryTests.exe"
if ($LASTEXITCODE) { throw 'Inventory tests failed.' }
& $csc /nologo /codepage:65001 /langversion:5 /platform:x64 "/out:$base\out\BomTests.exe" "/r:$fw\System.IO.Compression.dll" "/r:$fw\System.Xml.Linq.dll" "$base\src\Bom.cs" "$base\tests\BomTests.cs"
if ($LASTEXITCODE) { throw 'BOM test compilation failed.' }
& "$base\out\BomTests.exe"
if ($LASTEXITCODE) { throw 'BOM tests failed.' }
$proof = Join-Path "$base\out" ("proof-"+(Get-Date -Format 'yyyyMMdd-HHmmss-fff'))
& "$base\out\PartsDesk.exe" --verify "$proof" | Out-Null
if (-not (Test-Path -LiteralPath "$proof\verification.txt")) {
    if (Test-Path -LiteralPath "$proof\verification-failed.txt") { Get-Content -LiteralPath "$proof\verification-failed.txt" }
    throw "Desktop verification failed: $proof"
}
Get-Content -LiteralPath "$proof\verification.txt"
