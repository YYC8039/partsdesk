param(
    [string]$OutputFolder,
    [string]$ExpectedExeSha256,
    [string]$SourceCommit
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
$whitelist = @('LICENSE','COPYRIGHT','THIRD-PARTY-NOTICES.md','samples/bom-demo.csv','samples/stock-import-demo.csv','samples/stock-paste-demo.csv')
if ((Get-FileHash -LiteralPath (Join-Path $PSScriptRoot 'LICENSE') -Algorithm SHA256).Hash -ne '3972DC9744F6499F0F9B2DBF76696F2AE7AD8AF9B23DDE66D6AF86C9DFB36986') {
    throw 'The official unmodified GPLv3 license text is required for packaging.'
}
if (Test-Path -LiteralPath (Join-Path $PSScriptRoot '.git')) {
    $commitFromGit = git -C $PSScriptRoot rev-parse HEAD
    if ($LASTEXITCODE -ne 0 -or (git -C $PSScriptRoot status --porcelain)) { throw 'Package only a clean source checkout.' }
    if ($SourceCommit -and $SourceCommit -ne $commitFromGit) { throw 'SourceCommit does not match the checkout.' }
    $SourceCommit = $commitFromGit
}
if ($SourceCommit -notmatch '^[0-9a-f]{40}$') { throw 'An exact source commit is required for this portable package.' }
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
            $sourceNotice = $z.CreateEntry('SOURCE.txt').Open()
            try {
                $text = "PartsDesk - GPL-3.0-only. Read LICENSE, COPYRIGHT and THIRD-PARTY-NOTICES.md.`r`nCorresponding source: https://github.com/YYC8039/partsdesk/archive/$SourceCommit.zip`r`nCommit: $SourceCommit`r`nFor a local release candidate this URL may not yet exist. Do not distribute the binary until the exact corresponding source is publicly available alongside it and asset rights are cleared.`r`n"
                $bytes = [Text.Encoding]::ASCII.GetBytes($text)
                $sourceNotice.Write($bytes,0,$bytes.Length)
            } finally { $sourceNotice.Dispose() }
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
