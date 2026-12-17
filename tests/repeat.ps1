# Run .\build.ps1 -Test and import the HY-MT profile first.
param([int]$Rounds=10)
$ErrorActionPreference='Stop'
Push-Location (Split-Path -Parent $PSScriptRoot)
try {
    $result = foreach ($i in 1..$Rounds) {
        $row = [ordered]@{Round=$i;Started=(Get-Date -Format s)}
        foreach ($test in 'EngineTest','SelectionTest','VoiceTest','DesktopTest') {
            $arguments=if ($test -eq 'DesktopTest') { 'live' } else { 'check' }
            $lines=& ".\bin\$test.exe" $arguments
            if($LASTEXITCODE -ne 0) {throw ("{0} failed in round {1}`n{2}" -f $test,$i,($lines -join " `n"))}
            $row[$test]='pass'
            foreach ($line in $lines) {
                if ($line -match '^(zh|en|fr|es) (\d+) ms ') {
                    $row[$Matches[1]+'_ms']=[int]$Matches[2]
                }
            }
        }
        if ($row.Count -ne 10){throw 'Did not receive all four translations.'}
        Write-Host "Round $i/$Rounds completed."
        [pscustomobject]$row
    }
    $result | Export-Csv -Path bin\repeat.csv -NoTypeInformation -Encoding UTF8
    $result | Format-Table
} finally {Pop-Location}
