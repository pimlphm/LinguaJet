param([switch]$Test,[switch]$Benchmark,[switch]$Long,[switch]$Small,[switch]$TurboTest,[switch]$IdleTest)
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
    Build-LinguaJetTarget 'LinguaJet' ''
    New-Item -ItemType Directory -Force bin\turbo | Out-Null
    Copy-Item -LiteralPath src\turbo.py -Destination bin\turbo\turbo.py -Force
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
