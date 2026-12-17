#requires -Version 5.1
<#
.SYNOPSIS
Install the optional local PDF worker for LinguaJet on 64-bit Windows.
.DESCRIPTION
Reuses an installed LinguaJet Python runtime. If unavailable, installs
a separate, CPU-only Python in bin\pdf. Never modifies system Python
or PATH. All downloads are checked against pinned SHA-256 digests.
PyMuPDF 1.28.2 by Artifex is dual-licensed under AGPL-3.0 or a
commercial license. See https://pypi.org/project/PyMuPDF/1.28.2/
and lib\pymupdf-1.28.2.dist-info\COPYING after installation.
Optional OCR data from https://github.com/tesseract-ocr/tessdata_fast
is distributed under Apache-2.0. The license is copied with the models.
.EXAMPLE
.\setup-pdf.ps1 -Ocr
.EXAMPLE
.\setup-pdf.ps1 -Ocr -CacheDir D:\pdf-cache -Offline
#>
[CmdletBinding()]
param(
    [string]$Destination,
    [string]$CacheDir = (Join-Path $PSScriptRoot '.local\pdfdep'),
    [switch]$Offline,
    [switch]$Ocr
)
$ErrorActionPreference = 'Stop'
if (![Environment]::Is64BitOperatingSystem) { throw 'Windows x64 is required.' }
$worker = Join-Path $PSScriptRoot 'src\pdf_worker.py'
if (![IO.File]::Exists($worker)) { throw "Missing $worker" }
$turbo = Join-Path $PSScriptRoot 'bin\turbo'
if (!$Destination) {
    $Destination = Join-Path $PSScriptRoot 'bin\pdf'
    if (![IO.File]::Exists((Join-Path $Destination 'py\python.exe')) -and
         [IO.File]::Exists((Join-Path $turbo 'py\python.exe'))) {
        $Destination = $turbo
    }
}
$Destination = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($Destination)
$CacheDir = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($CacheDir)
$py = Join-Path $Destination 'py'
$python = Join-Path $py 'python.exe'
$lib = Join-Path $Destination 'lib'
$data = Join-Path $Destination 'tessdata'
$wheel = 'pymupdf-1.28.2-cp310-abi3-win_amd64.whl'
$wheelUrl = "https://files.pythonhosted.org/packages/4a/61/d563bbccba262f9dd6d2d35ccb72593648184d886188efb12d9ce8f34dd6/$wheel"
$tess = 'https://raw.githubusercontent.com/tesseract-ocr/tessdata_fast/87416418657359cb625c412a48b6e1d6d41c29bd'
$models = @{
    'chi_sim.traineddata' = 'A5FCB6F0DB1E1D6D8522F39DB4E848F05984669172E584E8D76B6B3141E1F730'
    'eng.traineddata' = '7D4322BD2A7749724879683FC3912CB542F19906C83BCC1A52132556427170B2'
    'fra.traineddata' = 'CED037562E8C80C13122DECE28DD477D399AF80911A28791A66A63AC1E3445CA'
    'spa.traineddata' = '6F2E04D02774A18F01BED44B1111F2CD7F3BA7AC9DC4373CD3F898A40EA6B464'
    'LICENSE' = 'CFC7749B96F63BD31C3C42B5C471BF756814053E847C10F3EB003417BC523D30'
}
function Assert-LinguaJetPdfHash([string]$File, [string]$Digest) {
    if ((Get-FileHash -LiteralPath $File -Algorithm SHA256).Hash -ne $Digest) {
        throw "Unexpected SHA-256 for $File. The existing file was not replaced."
    }
}
function Get-LinguaJetPdfFile([string]$Name, [string]$Url, [string]$Digest) {
    $file = Join-Path $CacheDir $Name
    if ([IO.File]::Exists($file)) {
        Assert-LinguaJetPdfHash $file $Digest
        return $file
    }
    if ($Offline) { throw "Missing offline cache file: $file" }
    [IO.Directory]::CreateDirectory($CacheDir) | Out-Null
    $tmp = $file + '.' + [IO.Path]::GetRandomFileName()
    try {
        Write-Host "Downloading $Name"
        & curl.exe --fail --location --silent --show-error --retry 3 --connect-timeout 18 --max-time 360 --proto '=https' --proto-redir '=https' --output $tmp $Url
        if ($LASTEXITCODE) { throw "Download failed: $Url" }
        Assert-LinguaJetPdfHash $tmp $Digest
        [IO.File]::Move($tmp, $file)
    } finally {
        if ([IO.File]::Exists($tmp)) { [IO.File]::Delete($tmp) }
    }
    return $file
}
Add-Type -AssemblyName System.IO.Compression.FileSystem
[IO.Directory]::CreateDirectory($Destination) | Out-Null
if (![IO.File]::Exists($python)) {
    if ($Destination.TrimEnd('\') -eq $turbo -or [IO.Directory]::Exists($py)) {
        throw 'Incomplete runtime. Choose a fresh -Destination for standalone PDF support.'
    }
    $pyZip = Get-LinguaJetPdfFile 'py.zip' 'https://www.python.org/ftp/python/3.11.9/python-3.11.9-embed-amd64.zip' '009D6BF7E3B2DDCA3D784FA09F90FE54336D5B60F0E0F305C37F400BF83CFD3B'
    $staging = Join-Path $Destination ([IO.Path]::GetRandomFileName())
    [IO.Compression.ZipFile]::ExtractToDirectory($pyZip, $staging)
    [IO.File]::WriteAllLines((Join-Path $staging 'python311._pth'), [string[]]@('python311.zip','.','..\lib','..'), [Text.Encoding]::ASCII)
    [IO.Directory]::Move($staging, $py)
}
Assert-LinguaJetPdfHash $python '5F7B89A612C9B8AF1D6456CDFCD1DBE5CA630849E79AEBCED9BEE9A6694952EC'
$wheelPath = Get-LinguaJetPdfFile ($wheel + '.zip') $wheelUrl 'ebd244918798502d7b4504c90410d1711a4d7675a32584ca30f1bab419ecbffe'
# Keep the existing GPU modules unchanged. Validate installed files against
# the verified archive and allow repeated or interrupted installations.
$archive = [IO.Compression.ZipFile]::OpenRead($wheelPath)
try {
    foreach ($entry in $archive.Entries) {
        if (!$entry.Name) { continue }
        if ($entry.FullName -notmatch '^(pymupdf|fitz|pymupdf-1\.28\.2\.dist-info)/' -or $entry.FullName.Contains('..')) {
            throw "Unexpected wheel path: $($entry.FullName)"
        }
        $path = Join-Path $lib $entry.FullName
        if (![IO.File]::Exists($path)) {
            [IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($path)) | Out-Null
            [IO.Compression.ZipFileExtensions]::ExtractToFile($entry, $path, $false)
        } else {
            $stream = $entry.Open()
            try { $hash = (Get-FileHash -InputStream $stream -Algorithm SHA256).Hash }
            finally { $stream.Dispose() }
            Assert-LinguaJetPdfHash $path $hash
        }
    }
} finally { $archive.Dispose() }
if ($Ocr) {
    [IO.Directory]::CreateDirectory($data) | Out-Null
    foreach ($name in $models.Keys) {
        $path = Join-Path $data $name
        if (![IO.File]::Exists($path)) {
            $file = Get-LinguaJetPdfFile $name "$tess/$name" $models[$name]
            [IO.File]::Copy($file, $path)
        }
        Assert-LinguaJetPdfHash $path $models[$name]
    }
}
& $python -I -B -c "import pymupdf as p; assert p.VersionBind == '1.28.2'; print('Verified PyMuPDF', p.VersionBind)"
if ($LASTEXITCODE) { throw 'Cannot load PyMuPDF. Check the Windows x64 Visual C++ runtime.' }
Copy-Item -LiteralPath $worker -Destination (Join-Path $Destination 'pdf_worker.py') -Force
Write-Output "Ready: $Destination"
