#requires -Version 5.1
<#
.SYNOPSIS
Install LinguaJet's embedded x64 runtime without changing the system Python.
.DESCRIPTION
Obtains Python 3.11.9 from Python.org and five pinned wheels from PyPI.
No pip, model download, CUDA installation, or system PATH changes.
Cached files use py.zip and the original wheel names plus .zip.
.EXAMPLE
.\setup-turbo-runtime.ps1
.EXAMPLE
.\setup-turbo-runtime.ps1 -Destination D:\LinguaJetTest\turbo -CacheDir D:\Downloads\linguajet -Offline
#>
[CmdletBinding()]
param(
    [string]$Destination = (Join-Path $PSScriptRoot 'bin\turbo'),
    [string]$CacheDir = (Join-Path $PSScriptRoot '.local\runtime-cache'),
    [switch]$Offline
)
$ErrorActionPreference = 'Stop'
if (-not [Environment]::Is64BitOperatingSystem) { throw 'Windows x64 is required.' }
$Destination = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($Destination)
$CacheDir = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($CacheDir)
$py = Join-Path $Destination 'py'
$lib = Join-Path $Destination 'lib'
$pth = "python311.zip" + [Environment]::NewLine + "." + [Environment]::NewLine +
       "..\lib" + [Environment]::NewLine + ".." + [Environment]::NewLine
$archives = @(
    @{
        File = 'py.zip'
        Url = 'https://www.python.org/ftp/python/3.11.9/python-3.11.9-embed-amd64.zip'
        Sha256 = '009D6BF7E3B2DDCA3D784FA09F90FE54336D5B60F0E0F305C37F400BF83CFD3B'
    }
    @{
        File = 'ctranslate2-4.6.3-cp311-cp311-win_amd64.whl.zip'
        Url = 'https://files.pythonhosted.org/packages/08/55/4aeb91b5f72883327d59f3f5bcbf03f65328abecfda5261320cc21a648f4/ctranslate2-4.6.3-cp311-cp311-win_amd64.whl'
        Sha256 = 'fa2f3dcda893a3f4dedeb32b5059e4085738934d93ea8dccdce4bbef2be5d3dc'
    }
    @{
        File = 'sentencepiece-0.2.1-cp311-cp311-win_amd64.whl.zip'
        Url = 'https://files.pythonhosted.org/packages/32/b8/f709977f5fda195ae1ea24f24e7c581163b6f142b1005bc3d0bbfe4d7082/sentencepiece-0.2.1-cp311-cp311-win_amd64.whl'
        Sha256 = '82d9ead6591015f009cb1be1cb1c015d5e6f04046dbb8c9588b931e869a29728'
    }
    @{
        File = 'numpy-1.26.4-cp311-cp311-win_amd64.whl.zip'
        Url = 'https://files.pythonhosted.org/packages/3f/6b/5610004206cf7f8e7ad91c5a85a8c71b2f2f8051a0c0c4d5916b76d6cbb2/numpy-1.26.4-cp311-cp311-win_amd64.whl'
        Sha256 = 'cd25bcecc4974d09257ffcd1f098ee778f7834c3ad767fe5db785be9a4aa9cb2'
    }
    @{
        File = 'pyyaml-6.0.3-cp311-cp311-win_amd64.whl.zip'
        Url = 'https://files.pythonhosted.org/packages/da/e3/ea007450a105ae919a72393cb06f122f288ef60bba2dc64b26e2646fa315/pyyaml-6.0.3-cp311-cp311-win_amd64.whl'
        Sha256 = '9f3bfb4965eb874431221a3ff3fdcddc7e74e3b07799e0e84ca4a0f867d449bf'
    }
    @{
        File = 'setuptools-78.1.1-py3-none-any.whl.zip'
        Url = 'https://files.pythonhosted.org/packages/90/99/158ad0609729111163fc1f674a5a42f2605371a4cf036d0441070e2f7455/setuptools-78.1.1-py3-none-any.whl'
        Sha256 = 'c3a9c4211ff4c309edb8b8c4f1cbfa7ae324c4ba9f91ff254e3d305b9fd54561'
    }
)
$installed = @(
    'py\python.exe', 'py\python311.dll', 'py\python311.zip', 'py\python311._pth',
    'lib\ctranslate2\_ext.cp311-win_amd64.pyd', 'lib\sentencepiece\_sentencepiece.cp311-win_amd64.pyd',
    'lib\numpy\__init__.py', 'lib\yaml\__init__.py', 'lib\setuptools\__init__.py'
)
if ((Test-Path -LiteralPath $py) -or (Test-Path -LiteralPath $lib)) {
    $missing = $installed | Where-Object { -not [IO.File]::Exists((Join-Path $Destination $_)) }
    if (!$missing -and [IO.File]::ReadAllText((Join-Path $py 'python311._pth')).Trim() -eq $pth.Trim()) {
        Write-Output "Runtime already present at $Destination"
        return
    }
    throw "Destination already contains a different or incomplete py or lib directory. Choose a fresh -Destination."
}

# Validate every archive before extracting any native code. Never overwrite an
# existing cache file on a hash mismatch or an interrupted download.
Add-Type -AssemblyName System.IO.Compression.FileSystem
foreach ($archive in $archives) {
    $file = Join-Path $CacheDir $archive.File
    if (-not [IO.File]::Exists($file)) {
        if ($Offline) { throw "Missing archive in offline cache: $file" }
        [IO.Directory]::CreateDirectory($CacheDir) | Out-Null
        $download = $file + '.' + [IO.Path]::GetRandomFileName()
        try {
            Write-Output "Downloading $($archive.File)"
            & curl.exe --fail --location --silent --show-error --retry 2 --connect-timeout 20 --max-time 480 --proto '=https' --proto-redir '=https' --output $download $archive.Url
            if ($LASTEXITCODE -ne 0) { throw "Download failed: $($archive.Url)" }
            if ((Get-FileHash -LiteralPath $download -Algorithm SHA256).Hash -ne $archive.Sha256) {
                throw "SHA-256 mismatch for download: $($archive.File)"
            }
            [IO.File]::Move($download, $file)
        } finally {
            if ([IO.File]::Exists($download)) { [IO.File]::Delete($download) }
        }
    }
    if ((Get-FileHash -LiteralPath $file -Algorithm SHA256).Hash -ne $archive.Sha256) {
        throw "SHA-256 mismatch in cache: $file"
    }
}
# A short staging path works with Windows PowerShell's older path length limit.
$stage = Join-Path $Destination ([IO.Path]::GetRandomFileName())
[IO.Directory]::CreateDirectory($stage) | Out-Null
foreach ($archive in $archives) {
    $folder = if ($archive.File -eq 'py.zip') { 'py' } else { 'lib' }
    [IO.Compression.ZipFile]::ExtractToDirectory((Join-Path $CacheDir $archive.File), (Join-Path $stage $folder))
}
[IO.File]::WriteAllText((Join-Path $stage 'py\python311._pth'), $pth, [Text.Encoding]::ASCII)
foreach ($relative in $installed) {
    if (-not [IO.File]::Exists((Join-Path $stage $relative))) { throw "Missing extracted file: $relative" }
}
[IO.Directory]::Move((Join-Path $stage 'lib'), $lib)
[IO.Directory]::Move((Join-Path $stage 'py'), $py)
[IO.Directory]::Delete($stage)
Write-Output "Python and CTranslate2 installed at $Destination"
