#requires -Version 5.1
<#
.SYNOPSIS
Build LinguaJet's private CTranslate2 worker and Chinese-to-English model.
.DESCRIPTION
Use -AllLanguages for zh-en, en-zh, en-fr, fr-en, en-es, es-en.
Requires the existing CUDA 12 libraries from local Ollama or the CUDA toolkit.
Downloads from Python.org, PyPI, Hugging Face and (optionally) Argos via curl.exe.
No CUDA installation, system Python, GPU calls or model inference.
For -Offline, preserve the cache layout: py.zip, *.whl.zip, one directory
per tiny pair (e.g. zh-en\config.json, model.safetensors, source.spm,
target.spm and vocab.json) and, with -AllLanguages, en-zh.zip.
.EXAMPLE
.\setup-turbo.ps1 -AllLanguages
.EXAMPLE
.\setup-turbo.ps1 -Offline -CacheDir D:\cache -Destination D:\demo\turbo -CudaDir D:\CUDA\bin
#>
[CmdletBinding()]
param(
    [string]$Destination = (Join-Path $PSScriptRoot 'bin\turbo'),
    [string]$CacheDir = (Join-Path $PSScriptRoot '.local\runtime-cache'),
    [string]$CudaDir,
    [switch]$Offline,
    [switch]$AllLanguages
)
$ErrorActionPreference = 'Stop'
$Destination = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($Destination)
$CacheDir = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($CacheDir)
$manifest = Join-Path $PSScriptRoot 'models\tiny-manifest.json'
$converter = Join-Path $PSScriptRoot 'tests\convert_tiny.py'
$models = Join-Path $Destination 'models'
$python = Join-Path $Destination 'py\python.exe'
$expected = @{
    'zh-en' = 'C50702812274A434F82C7F0DC1D13C26A6E2383ECAD17D89F6B09D51CAE8270D'
    'en-fr' = '462056375675D4178DE1CE3FCA45570EA2D4727DD0DCAAB359EE35ABE42B1215'
    'fr-en' = '48D2E049FCD070C49F3DD77358D5E232449E9D898451234CBD21595706903173'
    'en-es' = '8B47C69127DCB40AB7530D24DC70E4B09481ED248AFDDD48A7BE8C53275BF93E'
    'es-en' = 'A5D2F91D9D5BFC7EA2B2D1691CDFAB12AAFE508B144FA173BC7906DDEA8B1E0D'
    'en-zh' = '1A039114D9456B6528FABB65B455B6F156319634A0F984B1F6018F7737D67598'
}

function Test-LinguaJetCuda([string]$Dir) {
    foreach ($dll in 'cublas64_12.dll','cublasLt64_12.dll','cudart64_12.dll') {
        if (![IO.File]::Exists((Join-Path $Dir $dll))) { return $false }
    }
    return $true
}
if (!$CudaDir) {
    $ollama = Get-Command ollama.exe -CommandType Application -ErrorAction SilentlyContinue | Select-Object -First 1
    $options = @()
    if ($ollama) { $options += Join-Path (Split-Path $ollama.Source) 'lib\ollama\cuda_v12' }
    if ($env:CUDA_PATH) { $options += Join-Path $env:CUDA_PATH 'bin' }
    $CudaDir = $options | Where-Object { Test-LinguaJetCuda $_ } | Select-Object -First 1
}
if (!$CudaDir -or !(Test-LinguaJetCuda $CudaDir)) {
    throw 'Missing CUDA 12 DLLs. Set -CudaDir to a CUDA 12 bin directory with cuBLAS, cuBLASLt and cudart.'
}
$CudaDir = (Resolve-Path -LiteralPath $CudaDir).ProviderPath

function Get-LinguaJetArchive([string]$Url, [string]$Path, [string]$Digest) {
    if ($Digest -notmatch '^[a-f0-9]{64}$') { throw "Invalid SHA-256 for $Path" }
    if (![IO.File]::Exists($Path)) {
        if ($Offline) { throw "Missing file in offline cache: $Path" }
        [IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($Path)) | Out-Null
        $tmp = $Path + '.' + [IO.Path]::GetRandomFileName()
        try {
            Write-Output "Downloading $Url"
            & curl.exe --fail --location --silent --show-error --retry 2 --connect-timeout 20 --max-time 600 --proto '=https' --proto-redir '=https' --output $tmp $Url
            if ($LASTEXITCODE -ne 0) { throw "Download failed: $Url" }
            if ((Get-FileHash -LiteralPath $tmp -Algorithm SHA256).Hash -ne $Digest) {
                throw "Download hash mismatch: $Url"
            }
            [IO.File]::Move($tmp, $Path)
        } finally {
            if ([IO.File]::Exists($tmp)) { [IO.File]::Delete($tmp) }
        }
    }
    if ((Get-FileHash -LiteralPath $Path -Algorithm SHA256).Hash -ne $Digest) {
        throw "Cache hash mismatch: $Path"
    }
}

function Expand-LinguaJetArgos([string]$Zip, [string]$Path) {
    # Use exact source names and fixed output paths. Omit all Stanza files.
    Add-Type -AssemblyName System.IO.Compression.FileSystem
    [IO.Directory]::CreateDirectory((Join-Path $Path 'model')) | Out-Null
    $archive = [IO.Compression.ZipFile]::OpenRead($Zip)
    try {
        foreach ($name in 'metadata.json','sentencepiece.model','README.md','model/model.bin',
                          'model/shared_vocabulary.json','model/config.json') {
            $item = $archive.GetEntry("translate-en_zh-1_9/$name")
            if (!$item -or $item.Length -lt 1 -or $item.Length -gt 100MB) {
                throw "Missing or unexpected Argos file: $name"
            }
            [IO.Compression.ZipFileExtensions]::ExtractToFile($item, (Join-Path $Path $name), $false)
        }
    } finally {
        $archive.Dispose()
    }
}

& (Join-Path $PSScriptRoot 'setup-turbo-runtime.ps1') -Destination $Destination -CacheDir $CacheDir -Offline:$Offline
[IO.Directory]::CreateDirectory($models) | Out-Null
$entries = Get-Content -LiteralPath $manifest -Encoding UTF8 -Raw | ConvertFrom-Json
$pairs = @('zh-en')
if ($AllLanguages) { $pairs += 'en-fr','fr-en','en-es','es-en','en-zh' }
foreach ($pair in $pairs) {
    $output = Join-Path $models $pair
    $bin = if ($pair -eq 'en-zh') { 'model\model.bin' } else { 'model.bin' }
    if ([IO.Directory]::Exists($output)) {
        $files = if ($pair -eq 'en-zh') {
            'model\model.bin','model\config.json','model\shared_vocabulary.json','sentencepiece.model'
        } else {
            'model.bin','source.spm','target.spm','config.json','shared_vocabulary.json'
        }
        foreach ($name in $files) {
            if (![IO.File]::Exists((Join-Path $output $name))) { throw "Incomplete model in $output" }
        }
        if ((Get-FileHash -LiteralPath (Join-Path $output $bin)).Hash -ne $expected[$pair]) {
            throw "Different model already installed in $output. Use a fresh -Destination."
        }
        Write-Output "Verified installed model $pair"
        continue
    }
    $stage = Join-Path $models ([IO.Path]::GetRandomFileName())
    if ($pair -eq 'en-zh') {
        $info = Get-Content -LiteralPath (Join-Path $PSScriptRoot 'models\en-zh.json') -Encoding UTF8 -Raw | ConvertFrom-Json
        if ($info.pair -ne $pair -or $info.url -notlike 'https://argos-net.com/*') { throw 'Invalid Argos manifest.' }
        $zip = Join-Path $CacheDir 'en-zh.zip'
        Get-LinguaJetArchive $info.url $zip $info.sha256
        Expand-LinguaJetArgos $zip $stage
    } else {
        $entry = @($entries | Where-Object { $_.pair -eq $pair })
        if ($entry.Count -ne 1 -or $entry[0].revision -notmatch '^[a-f0-9]{40}$' -or
            $entry[0].repo -notmatch '^Helsinki-NLP/opus-mt_tiny_[a-z]{3}-[a-z]{3}$') {
            throw "Invalid tiny model entry for $pair"
        }
        $info = $entry[0]
        $base = "https://huggingface.co/$($info.repo)/resolve/$($info.revision)"
        $source = Join-Path $CacheDir $pair
        foreach ($name in 'config.json','model.safetensors','source.spm','target.spm','vocab.json') {
            Get-LinguaJetArchive "$base/$name" (Join-Path $source $name) $info.files.$name
        }
        Write-Output "Converting $pair with the embedded Python runtime"
        & $python -B $converter --manifest $manifest --pair $pair $source $stage
        if ($LASTEXITCODE -ne 0) { throw "Conversion failed: $pair" }
    }
    if ((Get-FileHash -LiteralPath (Join-Path $stage $bin)).Hash -ne $expected[$pair]) {
        throw "Unexpected model.bin SHA-256 after conversion: $pair"
    }
    [IO.Directory]::Move($stage, $output)
    Write-Output "Installed and verified $pair"
}
Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'src\turbo.py') -Destination (Join-Path $Destination 'turbo.py') -Force
[IO.File]::WriteAllText((Join-Path $Destination 'cuda-path.txt'), $CudaDir, [Text.UTF8Encoding]::new($false))
Write-Output "Ready: $Destination"
