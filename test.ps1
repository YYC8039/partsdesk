param(
    [switch]$CoreOnly,
    [switch]$Benchmark,
    [string]$ProofRoot
)
$ErrorActionPreference = 'Stop'
$base = $PSScriptRoot
& "$base\build.ps1"
$fw = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
$csc = Join-Path $fw 'csc.exe'
$zipRefs = @("/r:$fw\System.IO.Compression.dll", "/r:$fw\System.Xml.Linq.dll")
function Run-Core($name, [string[]]$modules, [string[]]$refs = @()) {
    $exe = Join-Path "$base\out" "$name.exe"
    $sources = @($modules | ForEach-Object { Join-Path "$base\src" "$_.cs" })
    & $csc /nologo /codepage:65001 /langversion:5 /platform:x64 /optimize+ "/out:$exe" @refs @sources "$base\tests\$name.cs"
    if ($LASTEXITCODE -ne 0) { throw "$name compilation failed." }
    & $exe
    if ($LASTEXITCODE -ne 0) { throw "$name failed." }
}
$inventory = @('InventoryDomain', 'InventoryStore', 'InventoryMovements', 'Recovery')
$bom = @('Bom','BomImportMapping','TabularFiles')
Run-Core InventoryTests $inventory
Run-Core MovementTests $inventory
Run-Core RecoveryTests $inventory
Run-Core SafetyInventoryTests $inventory
Run-Core AutomaticBackupTests ($inventory + @('Startup','AutoBackup'))
Run-Core BomTests $bom $zipRefs
Run-Core BomReleaseTests $bom $zipRefs
Run-Core TabularTests $bom $zipRefs
Run-Core ImportSafetyTests $bom $zipRefs
if ($Benchmark) { Run-Core BomScale $bom $zipRefs }
if ($CoreOnly) { return }
if ([string]::IsNullOrWhiteSpace($ProofRoot)) { $ProofRoot = Join-Path $base 'out' }
$campaign = 'proof-' + (Get-Date -Format 'yyyyMMdd-HHmmss-fff') + '-' + [Guid]::NewGuid().ToString('N').Substring(0,8)
function Run-Desktop($mode, $suffix, [string[]]$viewport = @()) {
    $proof = Join-Path $ProofRoot ($campaign + $suffix)
    $cli = @($mode,$proof) + $viewport
    & "$base\out\PartsDesk.exe" @cli | Out-Null
    $report = Join-Path $proof 'verification.txt'
    $failure = Join-Path $proof 'verification-failed.txt'
    if ($LASTEXITCODE -ne 0 -or -not (Test-Path -LiteralPath $report)) {
        if (Test-Path -LiteralPath $failure) { Get-Content -Encoding UTF8 -LiteralPath $failure }
        throw "Desktop verification failed: $proof"
    }
    Write-Output $proof
    Get-Content -Encoding UTF8 -LiteralPath $report
    $viewportLog = Join-Path $proof 'viewport.txt'
    if (Test-Path -LiteralPath $viewportLog) { Get-Content -LiteralPath $viewportLog }
}
Run-Desktop --verify-clean '-inventory'
Run-Desktop --verify '-wide'
Run-Desktop --verify '-1092x580' @('1092','580')
Run-Desktop --verify '-910x483' @('910','483')
Run-Desktop --verify '-750x418' @('750','418')
