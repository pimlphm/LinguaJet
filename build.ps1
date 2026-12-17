param([switch]$Test,[switch]$Benchmark,[switch]$Long,[switch]$Small,[switch]$TurboTest,[switch]$IdleTest,[switch]$VolumeTest,[switch]$PdfTest,[switch]$Showcase)
$ErrorActionPreference='Stop'
Push-Location $PSScriptRoot
try {
    $fx = Join-Path $env:windir 'Microsoft.NET\Framework64\v4.0.30319'
    $cc = Join-Path $fx 'csc.exe'
    if (!(Test-Path $cc)) { throw 'Use Windows x64 with .NET Framework 4.8.' }
    New-Item -ItemType Directory -Force bin | Out-Null
    $shared = @('/nologo','/optimize+','/platform:x64','/codepage:65001',"/lib:$fx\WPF",'/r:PresentationFramework.dll,PresentationCore.dll,WindowsBase.dll,System.Xaml.dll,System.Speech.dll,UIAutomationTypes.dll,UIAutomationClient.dll,System.Web.Extensions.dll','/resource:src\Main.xaml,Main.xaml')
    function Build-LinguaJetTarget([string]$Name, [string]$TestPath) {
        [string[]]$flags = if ($TestPath) { @('/target:exe',"/main:LinguaJet.$Name",$TestPath) } else { @('/target:winexe') }
        & $cc "/out:bin\$Name.exe" @shared @flags "src\*.cs"
        if ($LASTEXITCODE -ne 0) { throw "Compiler failed for $Name" }
    }
    $app = if (Get-Process -Name LinguaJet -ErrorAction SilentlyContinue | Where-Object { $_.Path -eq (Join-Path $PSScriptRoot 'bin\LinguaJet.exe') }) { 'LinguaJet.next' } else { 'LinguaJet' }
    Build-LinguaJetTarget $app ''
    if ($app -ne 'LinguaJet') { Write-Warning "Running app preserved. New build is bin\$app.exe" }
    New-Item -ItemType Directory -Force bin\turbo | Out-Null
    Copy-Item -LiteralPath src\turbo.py -Destination bin\turbo\turbo.py -Force
    if (Test-Path -LiteralPath src\pdf_worker.py) { Copy-Item -LiteralPath src\pdf_worker.py -Destination bin\turbo\pdf_worker.py -Force }
    if ((Test-Path bin\pdf) -and (Test-Path src\pdf_worker.py)) { Copy-Item -LiteralPath src\pdf_worker.py -Destination bin\pdf\pdf_worker.py -Force }
    if ($Showcase) {
        Build-LinguaJetTarget 'Showcase' 'tests\Showcase.cs'
        & .\bin\Showcase.exe
        if ($LASTEXITCODE -ne 0) { throw 'Example capture failed' }
    }
    if ($VolumeTest) {
        Build-LinguaJetTarget 'VolumeTest' 'tests\VolumeTest.cs'
        & .\bin\VolumeTest.exe
        if ($LASTEXITCODE -ne 0) { throw '100,000 Han desktop benchmark failed or missed the three-second target' }
    }
    if ($PdfTest) {
        Build-LinguaJetTarget 'PdfTest' 'tests\PdfTest.cs'
        & .\bin\PdfTest.exe
        if ($LASTEXITCODE -ne 0) { throw 'Document check failed' }
    }
    if ($Test) {
        foreach ($suite in 'EngineTest','VoiceTest','SelectionTest','DesktopTest','ShortcutTest') {
            Build-LinguaJetTarget $suite "tests\$suite.cs"
            & ".\bin\$suite.exe"
            if ($LASTEXITCODE -ne 0) { throw "Test failed for $suite" }
        }
    }
    if ($IdleTest) {
        Build-LinguaJetTarget 'TurboIdleTest' 'tests\TurboIdleTest.cs'
        & .\bin\TurboIdleTest.exe
        if ($LASTEXITCODE -ne 0) { throw 'GPU idle release test failed' }
        & .\bin\TurboIdleTest.exe --pin
        if ($LASTEXITCODE -ne 0) { throw 'GPU stay-ready test failed' }
    }
    if ($TurboTest) {
        Build-LinguaJetTarget 'LiveTest' 'tests\LiveTest.cs'
        & .\bin\LiveTest.exe
        if ($LASTEXITCODE -ne 0) { throw 'GPU live typing test failed' }
        if (!$Test) { Build-LinguaJetTarget 'ShortcutTest' 'tests\ShortcutTest.cs' }
        & .\bin\ShortcutTest.exe --gpu
        if ($LASTEXITCODE -ne 0) { throw 'GPU double-copy test failed' }
        Build-LinguaJetTarget 'Benchmark' 'tests\Benchmark.cs'
        & .\bin\Benchmark.exe fixture
        if ($LASTEXITCODE -ne 0) { throw 'Fixture generation failed' }
        Build-LinguaJetTarget 'TurboTest' 'tests\TurboTest.cs'
        & .\bin\TurboTest.exe
        if ($LASTEXITCODE -ne 0) { throw 'GPU desktop test failed' }
    }
    if ($Benchmark -or $Long) {
        Build-LinguaJetTarget 'Benchmark' 'tests\Benchmark.cs'
        $flags = @()
        if ($Long) { $flags += 'long' }
        if ($Small) { $flags += 'small' }
        Push-Location bin
        try {
            & .\Benchmark.exe @flags
            if ($LASTEXITCODE -ne 0) { throw 'Benchmark failed' }
        } finally { Pop-Location }
    }
} finally { Pop-Location }
