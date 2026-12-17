# Optional CPU-only voice inference. Run with a normal user account.
[CmdletBinding()]
param(
    [string] $Python,
    [switch] $Offline
)
$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
$root = Join-Path $PSScriptRoot 'bin\voice-model'
$runtime = Join-Path $root 'Scripts\python.exe'
$source = Join-Path $PSScriptRoot 'src\voice_worker.py'
$worker = Join-Path $root 'voice_worker.py'
$model = Join-Path $root 'model'
if (-not [IO.File]::Exists($source)) { throw "Missing $source" }

function Invoke-LinguaJetVoicePip {
    param([string[]] $Packages)
    & $runtime -I -B -m pip --isolated install --disable-pip-version-check --no-cache-dir --no-compile --timeout 90 @Packages
    if ($LASTEXITCODE) { throw 'Voice installation failed. Rerun setup-voice.ps1 to resume.' }
}

if (-not [IO.File]::Exists($runtime)) {
    if ($Offline) { throw 'The local voice environment has not been installed.' }
    $launcher = @()
    if (-not $Python) {
        if (Get-Command py.exe -ErrorAction SilentlyContinue) {
            $Python = 'py.exe'
            $launcher = @('-3.12')
            & $Python @launcher -V 2>$null
            if ($LASTEXITCODE) { $launcher = @('-3.11') }
        } else {
            $Python = 'python.exe'
        }
    }
    & $Python @launcher -I -B -c "import sys; assert sys.version_info[:2] in ((3,11),(3,12)) and sys.maxsize>2**32"
    if ($LASTEXITCODE) { throw 'Use -Python with the full path to 64-bit Python 3.11 or 3.12.' }
    & $Python @launcher -I -B -m venv $root
    if ($LASTEXITCODE) { throw 'Unable to create the local voice environment.' }
}
if (-not $Offline) {
    # Resolve the CPU wheel dependencies from PyPI after installing the CPU wheels.
    Invoke-LinguaJetVoicePip @('--no-deps','--only-binary=:all:','--index-url','https://download.pytorch.org/whl/cpu',
        'torch==2.10.0+cpu','torchaudio==2.10.0+cpu')
    # The upstream package declares its web demo as a dependency. This desktop
    # worker needs the inference libraries only.
    Invoke-LinguaJetVoicePip @('torch==2.10.0+cpu','torchaudio==2.10.0+cpu',
        'transformers==4.57.3','accelerate==1.12.0','librosa==0.11.0','soundfile==0.13.1',
        'sox==1.5.0','onnxruntime>=1.22,<2','einops>=0.8,<1','numpy>=1.26,<2.3')
    Invoke-LinguaJetVoicePip @('--no-deps','qwen-tts==0.1.1')
}
& $runtime -I -B -c "import torch,torchaudio,soundfile; from qwen_tts import Qwen3TTSModel; assert torch.version.cuda is None"
if ($LASTEXITCODE) { throw 'Voice runtime failed its import check. Verify the x64 Visual C++ runtime and Python version.' }

# Pin the upstream revision and verify every file, including both weight files.
$fetch = @"
import hashlib, pathlib, sys, time, urllib.request
dest = pathlib.Path(sys.argv[1])
offline = sys.argv[2] == "True"
base = "https://huggingface.co/Qwen/Qwen3-TTS-12Hz-0.6B-Base/resolve/5d83992436eae1d760afd27aff78a71d676296fc/"
files = [
    ("config.json", 4494, "2e714c787c8edb98b05432685cddb634add2de4d4e645f653d68251ef72ba011"),
    ("generation_config.json", 245, "f1b90b4513f3b34c62851049e2492d7b4c5940daf1276f89c82b8ef04127f3aa"),
    ("merges.txt", 1671839, "599bab54075088774b1733fde865d5bd747cbcc7a547c5bc12610e874e26f5e3"),
    ("model.safetensors", 1829344272, "180b3b10eb1c9f1b4db7806d5475bae3071c0243c299d49926bab1da3b6946f6"),
    ("preprocessor_config.json", 127, "efdde1022ea9d76928bf7a9cd53139138f5ba2e466e837f08f6105ab1af1c119"),
    ("speech_tokenizer/config.json", 2336, "ee65bb901c876664ab8707c487157aa1a6ee57c65969b28fb5ec9dc211e68167"),
    ("speech_tokenizer/configuration.json", 76, "6bc26d64eb5024b4d1dab5a52371958b429256d6c9d59787f1f5294a54e0cebd"),
    ("speech_tokenizer/model.safetensors", 682293092, "836b7b357f5ea43e889936a3709af68dfe3751881acefe4ecf0dbd30ba571258"),
    ("speech_tokenizer/preprocessor_config.json", 234, "fcb3805e597e786d4067706e602f6688524640f8d3396790e2e09b5942fcbdfb"),
    ("tokenizer_config.json", 7344, "dc3c31c3bdaedd5016382bb3cbe07323026775ad51f5a4fb564505992ae4a670"),
    ("vocab.json", 2776833, "ca10d7e9fb3ed18575dd1e277a2579c16d108e32f27439684afa0e10b1440910"),
]


def valid(path, size, digest):
    if not path.is_file() or path.stat().st_size != size:
        return False
    with path.open("rb") as stream:
        return hashlib.file_digest(stream, "sha256").hexdigest() == digest


def fetch(name, size, digest):
    path = dest / name
    if valid(path, size, digest):
        return
    if offline:
        raise RuntimeError("Missing or changed local model file: " + name)
    path.parent.mkdir(parents=True, exist_ok=True)
    part = path.with_name(path.name + ".partial")
    for attempt in range(4):
        if valid(part, size, digest):
            part.replace(path)
            return
        offset = part.stat().st_size if part.is_file() else 0
        if offset >= size:
            offset = 0
        print("Downloading", name, "from byte", offset, "of", size, flush=True)
        try:
            headers = {"Range": "bytes=%d-" % offset} if offset else {}
            req = urllib.request.Request(base + name, headers=headers)
            with urllib.request.urlopen(req, timeout=120) as response:
                if response.status == 200:
                    offset = 0
                elif not response.headers.get("Content-Range", "").startswith("bytes %d-" % offset):
                    raise OSError("Unexpected byte range")
                with part.open("ab" if offset else "wb") as stream:
                    while True:
                        chunk = response.read(1024 * 1024)
                        if not chunk:
                            break
                        if stream.tell() + len(chunk) > size:
                            raise OSError("Unexpected file length")
                        stream.write(chunk)
            if not valid(part, size, digest):
                raise OSError("Incomplete or damaged model file")
            part.replace(path)
            return
        except OSError:
            if attempt == 3:
                raise
            time.sleep(2 ** attempt)


for entry in files:
    fetch(*entry)
"@
$fetch | & $runtime -I -B - $model ([string]$Offline.IsPresent)
if ($LASTEXITCODE) { throw 'Model verification failed. Rerun setup-voice.ps1 to resume the download.' }
Copy-Item -LiteralPath $source -Destination $worker -Force
Write-Output "Local voice model ready in $root"
