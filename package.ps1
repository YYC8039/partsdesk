param(
    [string]$OutputFolder,
    [string]$ExpectedExeSha256
)
$ErrorActionPreference = 'Stop'
$version = '0.1.0-beta'
if ([string]::IsNullOrWhiteSpace($OutputFolder)) { $OutputFolder = Join-Path $PSScriptRoot "out\portable-$version" }
$OutputFolder = [IO.Path]::GetFullPath($OutputFolder)
$exe = Join-Path $PSScriptRoot 'out\PartsDesk.exe'
if (-not (Test-Path -LiteralPath $exe -PathType Leaf)) { throw 'Build and test PartsDesk.exe first.' }
$info = [Diagnostics.FileVersionInfo]::GetVersionInfo($exe)
if ($info.FileVersion -ne '0.1.0.0' -or $info.ProductVersion -ne $version) { throw 'Unexpected PartsDesk version; rebuild and retest.' }
$hash = (Get-FileHash -LiteralPath $exe -Algorithm SHA256).Hash
if ($ExpectedExeSha256 -and $hash -ne $ExpectedExeSha256) { throw 'Expected tested executable hash does not match.' }
$binary = [IO.File]::OpenRead($exe)
try {
    $reader = New-Object IO.BinaryReader($binary)
    $binary.Position = 0x3c; $binary.Position = $reader.ReadInt32()
    if ($reader.ReadUInt32() -ne 0x4550 -or $reader.ReadUInt16() -ne 0x8664) { throw 'Package input is not the x64 PE.' }
} finally { $binary.Dispose() }
Add-Type -AssemblyName System.Drawing
$icon = [Drawing.Icon]::ExtractAssociatedIcon($exe)
if ($null -eq $icon) { throw 'Executable icon is missing.' }
$icon.Dispose()
Add-Type -AssemblyName System.IO.Compression
Add-Type -AssemblyName System.IO.Compression.FileSystem
if (Test-Path -LiteralPath $OutputFolder) {
    if ((Get-Item -LiteralPath $OutputFolder).Attributes -band [IO.FileAttributes]::ReparsePoint) { throw 'Do not use a linked output directory.' }
    if (@(Get-ChildItem -LiteralPath $OutputFolder -Force).Count) { throw 'Use a new empty package output directory.' }
} else { New-Item -ItemType Directory -Path $OutputFolder | Out-Null }
$name = "PartsDesk-$version-windows-x64.zip"
$pending = Join-Path $OutputFolder '.PartsDesk-package-building'
$archive = Join-Path $OutputFolder $name
$whitelist = @('samples/bom-demo.csv','samples/stock-import-demo.csv','samples/stock-paste-demo.csv')
try {
    $stream = [IO.File]::Open($pending,[IO.FileMode]::CreateNew)
    try {
        $z = New-Object IO.Compression.ZipArchive($stream,[IO.Compression.ZipArchiveMode]::Create,$true)
        try {
            $null = [IO.Compression.ZipFileExtensions]::CreateEntryFromFile($z,$exe,'PartsDesk.exe',[IO.Compression.CompressionLevel]::Optimal)
            foreach ($sample in $whitelist) {
                $file = Join-Path $PSScriptRoot $sample
                $null = [IO.Compression.ZipFileExtensions]::CreateEntryFromFile($z,$file,$sample,[IO.Compression.CompressionLevel]::Optimal)
            }
            $marker = $z.CreateEntry('PartsDesk.portable').Open()
            try {
                $bytes = [Text.Encoding]::ASCII.GetBytes("PartsDesk.Portable.1" + [Environment]::NewLine)
                $marker.Write($bytes,0,$bytes.Length)
            } finally { $marker.Dispose() }
            $null = [IO.Compression.ZipFileExtensions]::CreateEntryFromFile($z,(Join-Path $PSScriptRoot 'docs\PORTABLE-START.txt'),'QUICK-START.txt',[IO.Compression.CompressionLevel]::Optimal)
        } finally { $z.Dispose() }
    } finally { $stream.Dispose() }
    [IO.File]::Move($pending,$archive)
} finally { if (Test-Path -LiteralPath $pending) { [IO.File]::Delete($pending) } }
$archiveHash = (Get-FileHash -LiteralPath $archive -Algorithm SHA256).Hash.ToLowerInvariant()
$lines = @("$archiveHash  $name",("$($hash.ToLowerInvariant())  PartsDesk.exe"))
[IO.File]::WriteAllLines((Join-Path $OutputFolder 'SHA256SUMS.txt'),$lines,[Text.Encoding]::ASCII)
"ZIP $archive"
$lines
"FILE_VERSION $($info.FileVersion); PRODUCT_VERSION $($info.ProductVersion)"
"AUTHENTICODE $((Get-AuthenticodeSignature -LiteralPath $exe).Status)"
