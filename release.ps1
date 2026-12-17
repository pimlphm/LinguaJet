#requires -Version 5.1
<#
.SYNOPSIS
Package an existing Windows x64 build, without running setup or downloading dependencies.
.DESCRIPTION
Build with .\build.ps1 first. The archive uses a fixed entry order and timestamps.
With identical inputs and the same .NET ZIP implementation, repeat runs are byte-identical.
Only the application, setup scripts, source workers, manifests and quick start are shipped.
.EXAMPLE
.\release.ps1 -Check
.EXAMPLE
.\release.ps1
#>
[CmdletBinding()]
param([switch]$Check)

$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
Add-Type -AssemblyName System.IO.Compression
$version = '1.1.1'
$name = "LinguaJet-$version-windows-x64.zip"
$out = Join-Path $PSScriptRoot 'bin\dist'
$inputs = @(
    'docs/QUICKSTART.txt', 'bin/LinguaJet.exe',
    'setup-small.ps1', 'Modelfile',
    'setup-turbo-runtime.ps1', 'setup-turbo.ps1', 'src/turbo.py',
    'tests/convert_tiny.py', 'models/tiny-manifest.json', 'models/en-zh.json',
    'setup-pdf.ps1', 'src/pdf_worker.py',
    'setup-voice.ps1', 'src/voice_worker.py'
)

# Keep the list explicit. Never recurse into the build, download or model directories.
$missing = @($inputs | Where-Object { ![IO.File]::Exists((Join-Path $PSScriptRoot $_)) })
if ($missing.Count) { throw "Missing release files: $($missing -join ', ')" }
$exe = Get-Item -LiteralPath (Join-Path $PSScriptRoot 'bin\LinguaJet.exe')
$identity = [Reflection.AssemblyName]::GetAssemblyName($exe.FullName)
if ($identity.Name -cne 'LinguaJet') { throw 'Unexpected executable. Run build.ps1 first.' }
$buildInputs = @(Get-ChildItem -LiteralPath (Join-Path $PSScriptRoot 'src') -File |
    Where-Object { $_.Extension -in '.cs','.xaml' })
foreach ($path in 'build.ps1','bin/LinguaJet.next.exe') {
    $file = Join-Path $PSScriptRoot $path
    if ([IO.File]::Exists($file)) { $buildInputs += Get-Item -LiteralPath $file }
}
if ($buildInputs | Where-Object { $_.LastWriteTimeUtc -gt $exe.LastWriteTimeUtc }) {
    throw 'Stale executable. Close the running app and run build.ps1 again.'
}

function Assert-PackagePrivacy([string]$Text, [string]$Path) {
    if ($Text -match '(?i)[a-z]:[\\/](Users|Documents and Settings)[\\/]|/(Users|home)/[^/]+/|-----BEGIN [A-Z ]*PRIVATE KEY-----') {
        throw "Personal path or private key in $Path"
    }
    foreach ($match in [regex]::Matches($Text, '(?i)[\w.+-]+@[\w.-]+\.[a-z]{2,}')) {
        if ($match.Value -ne 'weikun.deng@cityu-dg.edu.cn') { throw "Unexpected email in $Path" }
    }
}

$files = [ordered]@{}
$utf8 = [Text.UTF8Encoding]::new($false, $true)
foreach ($relative in $inputs) {
    $path = Join-Path $PSScriptRoot $relative
    $bytes = [IO.File]::ReadAllBytes($path)
    if (!$bytes.Length) { throw "Empty release file: $relative" }
    if ($relative -eq 'bin/LinguaJet.exe') {
        $pe = [BitConverter]::ToInt32($bytes, 60)
        if ([BitConverter]::ToUInt16($bytes, $pe + 4) -ne 0x8664) { throw 'Expected an x64 executable.' }
        Assert-PackagePrivacy ([Text.Encoding]::ASCII.GetString($bytes)) $relative
        foreach ($offset in 0,1) {
            Assert-PackagePrivacy ([Text.Encoding]::Unicode.GetString($bytes,$offset,$bytes.Length-$offset)) $relative
        }
    } else {
        $text = $utf8.GetString($bytes).TrimStart([char]0xfeff)
        Assert-PackagePrivacy $text $relative
        if ($relative.EndsWith('.ps1')) {
            $errors = $null
            [void][Management.Automation.Language.Parser]::ParseInput($text,[ref]$null,[ref]$errors)
            if ($errors.Count) { throw "Invalid script $relative ($($errors[0].Message))" }
        }
        if ($relative.EndsWith('.json')) {
            $entries = ConvertFrom-Json -InputObject $text
            $actualPairs = foreach ($entry in $entries) { $entry.pair }
            $pairs = if ($relative -eq 'models/en-zh.json') { 'en-zh' } else { 'en-es,en-fr,es-en,fr-en,zh-en' }
            if ((($actualPairs | Sort-Object) -join ',') -cne $pairs) { throw "Unexpected model pairs in $relative" }
        }
    }
    $entryName = if ($relative -eq 'docs/QUICKSTART.txt') { 'QUICKSTART.txt' } else { $relative }
    $files.Add($entryName, $bytes)
}

$buffer = [IO.MemoryStream]::new()
$sha = [Security.Cryptography.SHA256]::Create()
try {
    $archive = [IO.Compression.ZipArchive]::new($buffer, [IO.Compression.ZipArchiveMode]::Create, $true)
    try {
        foreach ($item in $files.GetEnumerator()) {
            $entry = $archive.CreateEntry($item.Key, [IO.Compression.CompressionLevel]::Optimal)
            $entry.LastWriteTime = [DateTimeOffset]::new(2000,1,1,0,0,0,[TimeSpan]::Zero)
            $stream = $entry.Open()
            try { $stream.Write($item.Value,0,$item.Value.Length) } finally { $stream.Dispose() }
        }
    } finally { $archive.Dispose() }
    $buffer.Position = 0
    $archive = [IO.Compression.ZipArchive]::new($buffer, [IO.Compression.ZipArchiveMode]::Read, $true)
    try {
        if ($archive.Entries.Count -ne $files.Count) { throw 'Incomplete ZIP archive.' }
        foreach ($item in $files.GetEnumerator()) {
            $entry = $archive.GetEntry($item.Key)
            if (!$entry -or $entry.Length -ne $item.Value.Length) { throw "Missing or truncated $($item.Key)" }
            $stream = $entry.Open()
            try { $actual = [BitConverter]::ToString($sha.ComputeHash($stream)) } finally { $stream.Dispose() }
            if ($actual -ne [BitConverter]::ToString($sha.ComputeHash($item.Value))) { throw "Corrupt $($item.Key)" }
        }
    } finally { $archive.Dispose() }
    $zip = $buffer.ToArray()
    $digest = [BitConverter]::ToString($sha.ComputeHash($zip)).Replace('-','').ToLowerInvariant()
} finally { $buffer.Dispose(); $sha.Dispose() }

Write-Output "Verified $($files.Count) entries, $($zip.Length) bytes"
$checksum = "$digest  $name"
Write-Output $checksum
if (!$Check) {
    [IO.Directory]::CreateDirectory($out) | Out-Null
    [IO.File]::WriteAllBytes((Join-Path $out $name), $zip)
    [IO.File]::WriteAllLines((Join-Path $out 'SHA256SUMS'), [string[]]@($checksum), [Text.Encoding]::ASCII)
    Write-Output "Saved to $out"
}
