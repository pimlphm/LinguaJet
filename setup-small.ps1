# Optional, local translation model. Requires Ollama, Windows curl and about 2.3 GB during import.
$ErrorActionPreference='Stop'
Push-Location $PSScriptRoot
try {
    $name='linguajet-hymt:1.8b'
    $tags=(Invoke-RestMethod -Uri 'http://127.0.0.1:11434/api/tags').models
    if($tags.name -contains $name){Write-Output "$name is already present.";return}
    if ($env:OLLAMA_HOST -and $env:OLLAMA_HOST -notmatch '^(http://)?(127\.0\.0\.1|localhost)(:11434)?/?$') {
        throw 'Use the local default Ollama server on port 11434.'
    }
    New-Item -ItemType Directory -Path .local -Force | Out-Null
    Set-Location .local
    $hash='4383ac0c3c8e476de98ff979c2a3f069f8c4fb385e7860cf2d28da896cc477c7'
    $file='HY-MT1.5-1.8B-Q4_K_M.gguf'
    $mirrors=@(
        "https://huggingface.co/tencent/HY-MT1.5-1.8B-GGUF/resolve/265b2e615a7dc9b06c435dc878829ad99a512ba2/$file",
        "https://www.modelscope.cn/models/Tencent-Hunyuan/HY-MT1.5-1.8B-GGUF/resolve/master/$file"
    )
    $verified=$false
    foreach($url in $mirrors){
        curl.exe -fL --proto '=https' --proto-redir '=https' --connect-timeout 15 --max-time 1200 -o hymt.gguf $url
        if(!$LASTEXITCODE -and (Get-FileHash -LiteralPath .\hymt.gguf -Algorithm SHA256).Hash -eq $hash){
            $verified=$true
            break
        }
    }
    if(!$verified){ throw 'Model unavailable or SHA-256 mismatch. Import canceled.' }
    Copy-Item -LiteralPath ..\Modelfile -Destination .\Modelfile -Force
    & ollama create $name -f .\Modelfile
    if($LASTEXITCODE -ne 0) {throw 'Ollama import failed.'}
    if ((Invoke-RestMethod -Uri 'http://127.0.0.1:11434/api/tags').models.name -contains $name) {
        Remove-Item -LiteralPath .\hymt.gguf
        Write-Output "Ready: $name"
    }
} finally { Pop-Location }
