$ErrorActionPreference = 'Stop'
$base = $PSScriptRoot
$framework = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
$compiler = Join-Path $framework 'csc.exe'
if (-not (Test-Path -LiteralPath $compiler)) { throw 'This build requires 64-bit Windows with .NET Framework 4.8.' }
New-Item -ItemType Directory -Force -Path "$base\out" | Out-Null
$refs = @(
    'System.dll', 'System.Core.dll', 'System.Xaml.dll', 'System.Xml.dll',
    'System.Xml.Linq.dll', 'System.IO.Compression.dll',
    'WPF\WindowsBase.dll', 'WPF\PresentationCore.dll', 'WPF\PresentationFramework.dll'
) | ForEach-Object { "/reference:$(Join-Path $framework $_)" }
$source = @(Get-ChildItem -LiteralPath "$base\src" -Filter '*.cs' -File | Sort-Object Name | ForEach-Object { $_.FullName })
if (-not (Test-Path -LiteralPath "$base\src\PartsDesk.ico" -PathType Leaf)) { throw 'PartsDesk application icon is required.' }
$icon = @("/win32icon:$base\src\PartsDesk.ico")
& $compiler /nologo /codepage:65001 /warn:4 /langversion:5 /optimize+ /platform:x64 /target:winexe "/out:$base\out\PartsDesk.exe" "/resource:$base\src\Theme.xaml,PartsDesk.Theme" @icon @refs @source
if ($LASTEXITCODE -ne 0) { throw "C# build failed ($LASTEXITCODE)." }
foreach ($notice in @('LICENSE','COPYRIGHT','THIRD-PARTY-NOTICES.md')) {
    Copy-Item -LiteralPath (Join-Path $base $notice) -Destination (Join-Path "$base\out" $notice)
}
Write-Output "Built: $base\out\PartsDesk.exe"
